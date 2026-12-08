namespace CallForMe.Api.Services.GeminiLive;

/// <summary>
/// The sound of a voice trial (the user plays the other side in the browser, so there is no third party to ask):
/// both sides on one 8 kHz timeline, kept so the user can listen back to how the call went.
/// <list type="bullet">
/// <item>The phone side arrives in real time, frame after frame (silence included), so its length is the clock.</item>
/// <item>The assistant's audio is sent ahead of time in bursts and played in order: it goes after what is already
/// queued, never before "now". When the other side talks over it, what was still queued is dropped.</item>
/// </list>
/// Real calls are not recorded.
/// </summary>
public sealed class TrialRecording
{
    private const int Rate = 8000;
    /// <summary>Ten minutes, the longest trial an admin gets.</summary>
    private const int MaxSamples = Rate * 60 * 10;

    private readonly object _gate = new();
    private readonly List<short> _remote = [];
    private short[] _agent = new short[Rate * 30];
    private int _agentEnd;

    public static string Directory { get; } = Path.GetFullPath(Path.Combine("data", "trial-recordings"));

    public static string PathFor(Guid callId) => Path.Combine(Directory, $"{callId:N}.wav");

    public void AddRemote(ReadOnlySpan<short> samples)
    {
        lock (_gate)
        {
            if (_remote.Count + samples.Length > MaxSamples)
            {
                return;
            }

            foreach (var sample in samples)
            {
                _remote.Add(sample);
            }
        }
    }

    public void AddAgent(ReadOnlySpan<short> samples)
    {
        lock (_gate)
        {
            var from = Math.Max(_agentEnd, _remote.Count);
            var to = from + samples.Length;
            if (to > MaxSamples)
            {
                return;
            }

            if (to > _agent.Length)
            {
                Array.Resize(ref _agent, Math.Min(MaxSamples, Math.Max(to, _agent.Length * 2)));
            }

            samples.CopyTo(_agent.AsSpan(from));
            _agentEnd = to;
        }
    }

    /// <summary>The other side talked over the assistant: what Twilio had not played yet is gone.</summary>
    public void DropQueuedAgent()
    {
        lock (_gate)
        {
            var now = _remote.Count;
            if (_agentEnd > now)
            {
                Array.Clear(_agent, now, _agentEnd - now);
                _agentEnd = now;
            }
        }
    }

    /// <summary>Both sides mixed into a WAV file, or null when nothing was heard.</summary>
    public byte[]? ToWav()
    {
        lock (_gate)
        {
            var length = Math.Max(_remote.Count, _agentEnd);
            if (length < Rate)
            {
                return null;
            }

            var wav = new byte[44 + length * 2];
            WriteHeader(wav, length);
            for (var index = 0; index < length; index++)
            {
                var remote = index < _remote.Count ? _remote[index] : 0;
                var agent = index < _agentEnd ? _agent[index] : 0;
                var mixed = Math.Clamp(remote + agent, short.MinValue, short.MaxValue);
                wav[44 + index * 2] = (byte)mixed;
                wav[45 + index * 2] = (byte)(mixed >> 8);
            }

            return wav;
        }
    }

    public async Task SaveAsync(Guid callId, ILogger logger)
    {
        try
        {
            if (ToWav() is not { } wav)
            {
                return;
            }

            System.IO.Directory.CreateDirectory(Directory);
            await File.WriteAllBytesAsync(PathFor(callId), wav);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not save the recording of trial call {CallId}.", callId);
        }
    }

    private static void WriteHeader(byte[] wav, int samples)
    {
        void Text(int offset, string value)
        {
            for (var index = 0; index < value.Length; index++)
            {
                wav[offset + index] = (byte)value[index];
            }
        }

        void Int(int offset, int value) => BitConverter.TryWriteBytes(wav.AsSpan(offset, 4), value);
        void Short(int offset, short value) => BitConverter.TryWriteBytes(wav.AsSpan(offset, 2), value);

        Text(0, "RIFF");
        Int(4, 36 + samples * 2);
        Text(8, "WAVEfmt ");
        Int(16, 16);
        Short(20, 1);
        Short(22, 1);
        Int(24, Rate);
        Int(28, Rate * 2);
        Short(32, 2);
        Short(34, 16);
        Text(36, "data");
        Int(40, samples * 2);
    }
}
