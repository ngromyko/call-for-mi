using CallForMe.Api.Services.GeminiLive;
using Xunit;

namespace CallForMe.Tests;

public class EchoGuardTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// How loud each 20 ms of speech is, from 0 to 1: syllables of uneven length and loudness with a pause now and
    /// then. (An even beat would fit at several delays at once, as speech never does.)
    /// </summary>
    internal static double[] Syllables(int seed, int frames)
    {
        var random = new Random(seed * 7919 + 1);
        var levels = new double[frames];
        var frame = 0;
        while (frame < frames)
        {
            var length = random.Next(4, 16);
            var peak = random.NextDouble() < 0.12 ? 0 : 0.3 + 0.7 * random.NextDouble();
            for (var index = 0; index < length && frame < frames; index++, frame++)
            {
                levels[frame] = peak * (0.2 + 0.8 * Math.Sin(Math.PI * (index + 0.5) / length));
            }
        }

        return levels;
    }

    /// <summary>Speech-like sound: noise shaped by <see cref="Syllables"/>.</summary>
    private static short[][] Voice(int seed, int frames, int loudness = 4000)
    {
        var random = new Random(seed);
        var levels = Syllables(seed, frames);
        return levels.Select(level => Enumerable.Range(0, 160).Select(_ => (short)((random.NextDouble() * 2 - 1) * loudness * level)).ToArray()).ToArray();
    }

    private static short[] Mix(short[] one, short[]? other, double share) =>
        one.Select((sample, index) => (short)Math.Clamp(sample * share + (other?[index] ?? 0), short.MinValue, short.MaxValue)).ToArray();

    private static readonly short[] Silence = new short[160];

    /// <summary>Plays the assistant's voice frame by frame and feeds back what the line returns for each frame.</summary>
    private static List<bool> Run(EchoGuard guard, short[][] assistant, Func<int, short[]> line, int from = 0)
    {
        var verdicts = new List<bool>();
        for (var frame = from; frame < assistant.Length; frame++)
        {
            guard.Played(Start.AddMilliseconds(frame * 20), assistant[frame]);
            verdicts.Add(guard.Heard(Start.AddMilliseconds(frame * 20), line(frame)));
        }

        return verdicts;
    }

    [Fact]
    public void A_line_without_echo_is_left_alone()
    {
        var guard = new EchoGuard();
        var assistant = Voice(1, 1500);
        var person = Voice(2, 1500, 3000);
        // The other side listens, answers, and sometimes talks over the assistant.
        var verdicts = Run(guard, assistant, frame => frame % 400 < 250 ? Silence : person[frame]);
        Assert.False(guard.On);
        Assert.DoesNotContain(true, verdicts);
        Assert.Equal(0, guard.HeldBackSeconds);
    }

    [Fact]
    public void The_assistants_voice_coming_back_is_found_and_held_back()
    {
        var guard = new EchoGuard();
        var assistant = Voice(3, 600);
        // A third of the level, 240 ms later.
        short[] Echo(int frame) => frame < 12 ? Silence : Mix(assistant[frame - 12], null, 0.35);
        Run(guard, assistant[..200], Echo);
        Assert.True(guard.On);
        Assert.InRange(guard.DelayMs, 220, 260);
        Assert.InRange(guard.Gain, 0.25, 0.45);

        var later = Run(guard, assistant, Echo, from: 200);
        var loud = Enumerable.Range(200, 400).Where(frame => EchoGuard.Level(Echo(frame)) > 500).ToList();
        var missed = loud.Count(frame => !later[frame - 200]);
        Assert.True(missed <= loud.Count / 50, $"{missed} of {loud.Count} echo frames got through");
    }

    [Fact]
    public void Someone_speaking_up_over_the_echo_is_heard()
    {
        var guard = new EchoGuard();
        var assistant = Voice(4, 500);
        var person = Voice(5, 500, 6000);
        short[] Echo(int frame) => frame < 12 ? Silence : Mix(assistant[frame - 12], null, 0.3);
        Run(guard, assistant[..250], Echo);
        Assert.True(guard.On);

        var verdicts = Run(guard, assistant, frame => Mix(assistant[frame - 12], person[frame], 0.3), from: 250);
        var speaking = Enumerable.Range(250, 250).Where(frame => EchoGuard.Level(person[frame]) > 1500).ToList();
        var lost = speaking.Count(frame => verdicts[frame - 250]);
        Assert.True(lost <= speaking.Count / 10, $"{lost} of {speaking.Count} frames of the other side were taken for echo");
        // And the echo is still known afterwards.
        Assert.True(guard.On);
    }

    [Fact]
    public void What_is_said_once_the_assistant_has_stopped_is_heard_even_when_quiet()
    {
        var guard = new EchoGuard();
        var assistant = Voice(6, 250);
        Run(guard, assistant, frame => frame < 12 ? Silence : Mix(assistant[frame - 12], null, 0.35));
        Assert.True(guard.On);

        var person = Voice(7, 100, 800);
        // Half a second after the last of the assistant's voice (and of its echo).
        for (var frame = 0; frame < 100; frame++)
        {
            Assert.False(guard.Heard(Start.AddMilliseconds((250 + 25 + frame) * 20), person[frame]));
        }
    }

    [Fact]
    public void Speech_dropped_from_the_line_leaves_no_echo_to_expect()
    {
        var guard = new EchoGuard();
        var assistant = Voice(8, 250);
        Run(guard, assistant, frame => frame < 12 ? Silence : Mix(assistant[frame - 12], null, 0.35));
        Assert.True(guard.On);

        // Three more seconds are queued, then the other side cuts in and the queue is dropped after 200 ms.
        var queued = Voice(9, 150);
        for (var frame = 0; frame < 150; frame++)
        {
            guard.Played(Start.AddMilliseconds((250 + frame) * 20), queued[frame]);
        }

        guard.Dropped(Start.AddMilliseconds(260 * 20));
        var person = Voice(10, 100, 700);
        for (var frame = 0; frame < 100; frame++)
        {
            Assert.False(guard.Heard(Start.AddMilliseconds((290 + frame) * 20), person[frame]));
        }
    }

    [Fact]
    public void An_echo_that_goes_away_is_forgotten()
    {
        var guard = new EchoGuard();
        var assistant = Voice(11, 900);
        Run(guard, assistant[..250], frame => frame < 12 ? Silence : Mix(assistant[frame - 12], null, 0.35));
        Assert.True(guard.On);

        // The speakerphone is switched off: only a faint hiss comes back while the assistant talks on.
        var hiss = Voice(12, 900, 60);
        Run(guard, assistant, frame => hiss[frame], from: 250);
        Assert.False(guard.On);
    }

    [Fact]
    public void A_long_delay_is_found_too()
    {
        var guard = new EchoGuard();
        var assistant = Voice(13, 300);
        Run(guard, assistant, frame => frame < 40 ? Silence : Mix(assistant[frame - 40], null, 0.15));
        Assert.True(guard.On);
        Assert.InRange(guard.DelayMs, 780, 820);
    }
}
