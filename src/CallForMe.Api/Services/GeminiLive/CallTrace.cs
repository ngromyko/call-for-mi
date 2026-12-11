using System.Globalization;
using System.Text;

namespace CallForMe.Api.Services.GeminiLive;

/// <summary>
/// A timeline of one call in tenths of a second, to find out why the assistant was late, silent or cut off: when there
/// was sound on the line, when words came back, when the assistant spoke, was cut off or was given a note. It holds no
/// words of the conversation, only lengths and times; the transcript stays where it is.
/// </summary>
public sealed class CallTrace(DateTimeOffset startedAt)
{
    private const int MaxLines = 2000;
    private static readonly TimeSpan SoundGap = TimeSpan.FromMilliseconds(300);
    private readonly object _lock = new();
    private readonly List<(double At, string What)> _lines = [];
    private DateTimeOffset? _soundFrom;
    private DateTimeOffset _soundTo;
    private bool _soundHeld;

    public void Add(DateTimeOffset now, string what)
    {
        lock (_lock)
        {
            AddLine(now, what);
        }
    }

    /// <summary>One frame of the other side's audio.</summary>
    /// <param name="heldBack">The model got silence instead (the assistant was saying its first sentence).</param>
    public void Line(DateTimeOffset now, bool sound, bool heldBack)
    {
        lock (_lock)
        {
            if (sound)
            {
                _soundFrom ??= now;
                _soundTo = now;
                _soundHeld |= heldBack;
            }
            else if (_soundFrom is not null && now - _soundTo > SoundGap)
            {
                EndSound();
            }
        }
    }

    public override string ToString()
    {
        lock (_lock)
        {
            EndSound();
            var text = new StringBuilder();
            foreach (var (at, what) in _lines.OrderBy(line => line.At))
            {
                text.Append(at.ToString("0.0", CultureInfo.InvariantCulture)).Append(' ').Append(what).Append('\n');
            }

            return text.ToString();
        }
    }

    /// <summary>What a note to the model was about, without anything it quotes.</summary>
    public static string Subject(string note)
    {
        var end = note.IndexOfAny([':', ']', '.', '"', '\n']);
        var subject = end > 0 ? note[..end] : note;
        return subject.Length > 70 ? subject[..70] : subject;
    }

    private void EndSound()
    {
        if (_soundFrom is { } from)
        {
            AddLine(from, $"line: sound for {(_soundTo - from).TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s{(_soundHeld ? " (held back)" : "")}");
        }

        _soundFrom = null;
        _soundHeld = false;
    }

    private void AddLine(DateTimeOffset now, string what)
    {
        if (_lines.Count < MaxLines)
        {
            _lines.Add(((now - startedAt).TotalSeconds, what));
        }
    }
}

/// <summary>Keeps the timelines of recent calls next to the database, for two weeks.</summary>
public sealed class CallTraceStore(string folder)
{
    private static readonly TimeSpan Keep = TimeSpan.FromDays(14);

    public async Task SaveAsync(Guid callId, string trace)
    {
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(PathOf(callId), trace);
        foreach (var old in Directory.EnumerateFiles(folder, "*.log").Where(file => File.GetLastWriteTimeUtc(file) < DateTime.UtcNow - Keep))
        {
            File.Delete(old);
        }
    }

    public async Task<string?> FindAsync(Guid callId, CancellationToken cancellationToken) =>
        File.Exists(PathOf(callId)) ? await File.ReadAllTextAsync(PathOf(callId), cancellationToken) : null;

    private string PathOf(Guid callId) => Path.Combine(folder, callId.ToString("N") + ".log");
}
