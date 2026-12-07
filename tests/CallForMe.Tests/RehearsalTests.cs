using CallForMe.Api.Services.GeminiLive;
using Xunit;

namespace CallForMe.Tests;

public class RehearsalTests
{
    private static string Detect(short[] pcm)
    {
        var detector = new DtmfDetector();
        var heard = "";
        // Through μ-law, as on the line, in 20 ms frames.
        var line = MuLaw.Decode(MuLaw.Encode(pcm));
        for (var offset = 0; offset + 160 <= line.Length; offset += 160)
        {
            if (detector.Push(line[offset..(offset + 160)]) is { } digit)
            {
                heard += digit;
            }
        }

        return heard;
    }

    [Fact]
    public void KeypadTonesAreHeardOncePerPress()
    {
        Assert.Equal("2019*#", Detect(DtmfTones.Generate("2019*#")));
    }

    [Fact]
    public void SpeechLikeSoundIsNotAKey()
    {
        var samples = new short[8000];
        var random = new Random(7);
        for (var index = 0; index < samples.Length; index++)
        {
            var t = index / 8000.0;
            // A voice-like mix: a 140 Hz fundamental with harmonics and noise.
            samples[index] = (short)(3000 * Math.Sin(2 * Math.PI * 140 * t) + 1500 * Math.Sin(2 * Math.PI * 280 * t) +
                                     900 * Math.Sin(2 * Math.PI * 700 * t) + random.Next(-800, 800));
        }

        Assert.Equal("", Detect(samples));
    }

    [Fact]
    public void EveryScenarioHasAPersonaAndAGoal()
    {
        Assert.All(CallRehearsals.Scenarios, scenario =>
        {
            Assert.False(string.IsNullOrWhiteSpace(scenario.Goal));
            Assert.False(string.IsNullOrWhiteSpace(scenario.CalleePersona));
            Assert.Contains(scenario.CalleeVoice, GeminiVoices.Prebuilt);
        });
    }
}
