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

    [Fact]
    public void HoldMusicCountsAsSoundAndLineHissDoesNot()
    {
        var music = Enumerable.Range(0, 160).Select(index => (short)(2600 * Math.Sin(2 * Math.PI * 440 * index / 8000.0))).ToArray();
        var hiss = Enumerable.Range(0, 160).Select(index => (short)(index % 2 == 0 ? 60 : -60)).ToArray();
        Assert.True(GeminiCallBridge.IsSound(music));
        Assert.False(GeminiCallBridge.IsSound(hiss));
        Assert.False(GeminiCallBridge.IsSound(MuLaw.Decode(Enumerable.Repeat((byte)0xFF, 160).ToArray())));
    }

    [Theory]
    [InlineData("end_call(reason done)", "", "end_call", "reason", "done")]
    [InlineData("Do widzenia. end_call(reason=\"voicemail\")", "Do widzenia.", "end_call", "reason", "voicemail")]
    [InlineData("press_digits(digits: 2)", "", "press_digits", "digits", "2")]
    public void A_function_said_aloud_is_found_and_cut_from_the_line(string said, string rest, string name, string arg, string value)
    {
        var (text, call) = GeminiCallBridge.SplitSpokenTool(said);
        Assert.Equal(rest, text);
        Assert.NotNull(call);
        Assert.Equal(name, call!.Name);
        Assert.Equal(value, call.Arg(arg));
    }

    [Fact]
    public void Ordinary_speech_is_not_a_function()
    {
        Assert.Null(GeminiCallBridge.SplitSpokenTool("Proszę nacisnąć dwa, dziękuję.").Call);
    }

    [Theory]
    [InlineData("*(silence)*", true)]
    [InlineData("(cisza)", true)]
    [InlineData("Cisza w eterze, przepraszam.", false)]
    [InlineData("Dzień dobry.", false)]
    public void A_written_silence_marker_is_not_speech(string text, bool marker)
    {
        Assert.Equal(marker, GeminiCallBridge.IsSilenceMarker(text));
    }

    [Theory]
    [InlineData("gemini-4-live", true)]
    [InlineData("gemini-3.8-live", false)]
    public void Report_line_is_non_blocking_only_where_the_model_supports_it(string model, bool expected)
    {
        var call = new CallForMe.Api.Models.CallSession { PhoneNumber = "+48500000000", Prompt = "x", Language = "pl-PL" };
        var setup = GeminiCallPrompt.Setup(call, new CallForMe.Api.Options.GeminiLiveOptions { ApiKey = "k", Model = model });
        using var document = System.Text.Json.JsonDocument.Parse(GeminiLiveProtocol.Setup(setup));
        var declarations = document.RootElement.GetProperty("setup").GetProperty("tools")[0].GetProperty("functionDeclarations");
        var reportLine = declarations.EnumerateArray().First(item => item.GetProperty("name").GetString() == "report_line");
        var endCall = declarations.EnumerateArray().First(item => item.GetProperty("name").GetString() == "end_call");
        Assert.Equal(expected, reportLine.TryGetProperty("behavior", out _));
        Assert.False(endCall.TryGetProperty("behavior", out _));
    }

    [Theory]
    [InlineData("uk-UA 95\nАлло, ремонт телефонів, слухаю.", "uk-UA", true)]
    [InlineData("pl-PL 60\nHalo, remont telefonów, słucham.", "pl-PL", false)]
    [InlineData("de-DE\nGuten Tag, wie kann ich helfen?", "de-DE", false)]
    [InlineData("ru-RU 95\nХалё", null, false)]
    [InlineData("uk-UA 95\nAlo, remont telefoniv, slukhayu", null, false)]
    [InlineData("ru-RU 95\nАлло, ремонт телефонів, слухаю.", null, false)]
    [InlineData("unknown 0", null, false)]
    public void Language_guess_is_read_with_its_certainty(string answer, string? code, bool sure)
    {
        var guess = GeminiLanguageDetector.Parse(answer);
        Assert.Equal(code, guess?.Code);
        Assert.Equal(sure, guess?.Sure ?? false);
    }
}
