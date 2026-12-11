namespace CallForMe.Api.Services.GeminiLive;

/// <summary>
/// Notices a short piece of speech on the line by its sound alone. After a recording and a long quiet Gemini sometimes
/// does not hear a person at all: "Halo?" is neither transcribed nor answered. Ringing, busy and menu tones keep one
/// pitch and do not count; music and recordings go on for longer than a call-out.
/// </summary>
internal sealed class UnheardVoice
{
    private static readonly TimeSpan Gap = TimeSpan.FromSeconds(1);
    private const int MinFrames = 15;  // 300 ms of sound
    private const int MaxFrames = 300; // 6 s
    private readonly object _lock = new();
    // Zero crossings of each loud 20 ms frame: steady for a tone, all over the place for speech.
    private readonly List<int> _crossings = [];
    private DateTimeOffset _from;
    private DateTimeOffset _to = DateTimeOffset.MinValue;
    private int _frames;

    public void Add(ReadOnlySpan<short> samples, DateTimeOffset now)
    {
        var crossings = 0;
        for (var index = 1; index < samples.Length; index++)
        {
            crossings += (samples[index - 1] >= 0) != (samples[index] >= 0) ? 1 : 0;
        }

        lock (_lock)
        {
            if (_frames == 0 || now - _to > Gap)
            {
                _crossings.Clear();
                _frames = 0;
                _from = now;
            }

            _to = now;
            if (++_frames <= MaxFrames)
            {
                _crossings.Add(crossings);
            }
        }
    }

    /// <summary>What was said so far has been heard or answered.</summary>
    public void Clear()
    {
        lock (_lock)
        {
            _crossings.Clear();
            _frames = 0;
        }
    }

    /// <summary>The last piece of sound, when it is short and sounds like a voice.</summary>
    public (DateTimeOffset From, DateTimeOffset To)? Last()
    {
        lock (_lock)
        {
            if (_frames is < MinFrames or > MaxFrames)
            {
                return null;
            }

            var median = _crossings.Order().ElementAt(_crossings.Count / 2);
            var steady = _crossings.Count(value => Math.Abs(value - median) <= 2);
            return steady >= _crossings.Count * 0.75 ? null : (_from, _to);
        }
    }
}
