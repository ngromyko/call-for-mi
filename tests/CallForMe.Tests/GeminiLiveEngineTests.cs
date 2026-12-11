using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using System.Xml.Linq;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using CallForMe.Api.Services.GeminiLive;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace CallForMe.Tests;

public class TelephonyAudioTests
{
    [Fact]
    public void MuLaw_known_codes_match_G711()
    {
        Assert.Equal(0xFF, MuLaw.Encode(0));
        Assert.Equal(0, MuLaw.Decode(0xFF));
        Assert.Equal(0, MuLaw.Decode(0x7F));
        Assert.Equal(-32124, MuLaw.Decode(0x00));
        Assert.Equal(32124, MuLaw.Decode(0x80));
        Assert.Equal(0x00, MuLaw.Encode(short.MinValue));
        Assert.Equal(0x80, MuLaw.Encode(short.MaxValue));
    }

    [Fact]
    public void MuLaw_round_trip_stays_within_the_codec_step()
    {
        for (var value = -32000; value <= 32000; value += 37)
        {
            var decoded = MuLaw.Decode(MuLaw.Encode((short)value));
            // One μ-law step is at most about 1/16 of the value's segment (a few units around zero).
            Assert.True(Math.Abs(decoded - value) <= Math.Max(16, Math.Abs(value) * 0.065), $"{value} -> {decoded}");
        }
    }

    [Fact]
    public void Every_mu_law_code_survives_decode_then_encode()
    {
        for (var code = 0; code < 256; code++)
        {
            var decoded = MuLaw.Decode((byte)code);
            var again = MuLaw.Encode(decoded);
            // 0x7F (-0) comes back as 0xFF (+0); every other code is exact.
            Assert.Equal(code == 0x7F ? 0xFF : code, again);
        }
    }

    [Fact]
    public void Pcm16_is_little_endian()
    {
        var bytes = Pcm16.ToBytes(new short[] { 0x1234, -2 });
        Assert.Equal(new byte[] { 0x34, 0x12, 0xFE, 0xFF }, bytes);
        Assert.Equal(new short[] { 0x1234, -2 }, Pcm16.FromBytes(bytes));
    }

    [Fact]
    public void Upsampler_doubles_the_rate_and_joins_chunks_smoothly()
    {
        var upsampler = new Upsampler8To16();
        var first = upsampler.Process(new short[] { 0, 100, 200 });
        var second = upsampler.Process(new short[] { 300 });

        Assert.Equal(new short[] { 0, 0, 50, 100, 150, 200 }, first);
        // The first new sample is interpolated from the last sample of the previous chunk.
        Assert.Equal(new short[] { 250, 300 }, second);
    }

    [Fact]
    public void Downsampler_keeps_speech_band_and_removes_what_the_phone_cannot_carry()
    {
        Assert.InRange(Rms(Downsample(Sine(1000, 24000, 4800))), 0.85 * Rms(Sine(1000, 24000, 4800)), 1.05 * Rms(Sine(1000, 24000, 4800)));
        // 6 kHz would alias to 2 kHz at 8 kHz without the filter.
        Assert.True(Rms(Downsample(Sine(6000, 24000, 4800))) < 0.05 * Rms(Sine(6000, 24000, 4800)));
    }

    [Fact]
    public void Downsampler_output_length_is_a_third_across_uneven_chunks_with_odd_bytes()
    {
        var downsampler = new Downsampler24To8();
        var bytes = Pcm16.ToBytes(Sine(440, 24000, 2400));
        var total = 0;
        var offset = 0;
        foreach (var size in new[] { 1, 999, 2, 1001, 7, bytes.Length })
        {
            var take = Math.Min(size, bytes.Length - offset);
            if (take <= 0)
            {
                break;
            }

            total += downsampler.ProcessBytes(bytes.AsSpan(offset, take)).Length;
            offset += take;
        }

        Assert.Equal(800, total);
    }

    [Fact]
    public void Dtmf_tones_carry_the_right_frequency_pair()
    {
        var tones = DtmfTones.Generate("5");
        var tone = tones.AsSpan(0, 1280).ToArray();
        var expected = new[] { 770.0, 1336.0 };
        var others = new[] { 697.0, 852.0, 941.0, 1209.0, 1477.0 };
        var weakestExpected = expected.Min(frequency => Goertzel(tone, frequency));
        var strongestOther = others.Max(frequency => Goertzel(tone, frequency));
        Assert.True(weakestExpected > 20 * strongestOther);
        Assert.True(tones.Max(sample => Math.Abs((int)sample)) < short.MaxValue);
    }

    [Fact]
    public void Dtmf_accepts_only_keypad_characters_and_pauses()
    {
        Assert.True(DtmfTones.IsValid("12w#*0"));
        Assert.False(DtmfTones.IsValid("12a"));
        Assert.False(DtmfTones.IsValid(""));
        // "w" is a half-second of silence.
        Assert.Equal(4000, DtmfTones.Generate("w").Length);
    }

    private static short[] Downsample(short[] input)
    {
        var downsampler = new Downsampler24To8();
        var output = new List<short>();
        for (var offset = 0; offset < input.Length; offset += 480)
        {
            output.AddRange(downsampler.Process(input.AsSpan(offset, Math.Min(480, input.Length - offset))));
        }

        // Skip the filter's start-up.
        return output.Skip(20).ToArray();
    }

    private static short[] Sine(double frequency, int rate, int count) =>
        Enumerable.Range(0, count).Select(index => (short)(10000 * Math.Sin(2 * Math.PI * frequency * index / rate))).ToArray();

    private static double Rms(short[] samples) => Math.Sqrt(samples.Average(sample => (double)sample * sample));

    private static double Goertzel(short[] samples, double frequency)
    {
        var coefficient = 2 * Math.Cos(2 * Math.PI * frequency / DtmfTones.SampleRate);
        double previous = 0, beforePrevious = 0;
        foreach (var sample in samples)
        {
            var current = sample + coefficient * previous - beforePrevious;
            beforePrevious = previous;
            previous = current;
        }

        return previous * previous + beforePrevious * beforePrevious - coefficient * previous * beforePrevious;
    }
}

public class CallEngineChoiceTests
{
    private static readonly TwilioOptions Twilio = new()
    {
        Enabled = true,
        AccountSid = "AC00000000000000000000000000000000",
        AuthToken = "test-auth-token",
        FromNumber = "+15550000000",
        PublicBaseUrl = "https://calls.callforme.test"
    };

    [Fact]
    public void ConversationRelay_is_the_default_engine()
    {
        Assert.Equal(CallEngineOptions.ConversationRelay, new CallEngineOptions().EffectiveEngine(new GeminiLiveOptions()));
        Assert.Equal(CallEngineOptions.ConversationRelay, new CallEngineOptions().EffectiveEngine(new GeminiLiveOptions { ApiKey = "AIzaTestKeyTestKeyTestKey" }));
    }

    [Fact]
    public void Gemini_live_is_used_only_when_chosen_and_it_has_a_key()
    {
        var chosen = new CallEngineOptions { Engine = "geminilive" };
        Assert.Equal(CallEngineOptions.ConversationRelay, chosen.EffectiveEngine(new GeminiLiveOptions()));
        Assert.Equal(CallEngineOptions.GeminiLive, chosen.EffectiveEngine(new GeminiLiveOptions { ApiKey = "AIzaTestKeyTestKeyTestKey" }));
        Assert.Equal(CallEngineOptions.ConversationRelay, CallEngineOptions.Normalize("something else"));
    }

    [Fact]
    public void Gemini_twiml_connects_a_bidirectional_stream_with_call_id_and_token()
    {
        var call = Call();
        var xml = XDocument.Parse(MediaStreamTwiml.Create(call, Twilio));
        var stream = xml.Root!.Element("Connect")!.Element("Stream")!;

        Assert.Equal("wss://calls.callforme.test/twilio/media-stream", stream.Attribute("url")!.Value);
        Assert.Null(xml.Root.Descendants("ConversationRelay").FirstOrDefault());
        var parameters = stream.Elements("Parameter").ToDictionary(item => item.Attribute("name")!.Value, item => item.Attribute("value")!.Value);
        Assert.Equal(call.Id.ToString(), parameters["callId"]);
        Assert.True(MediaStreamProtocol.IsValidToken(call.Id, parameters["token"], Twilio.AuthToken));
        Assert.False(MediaStreamProtocol.IsValidToken(Guid.NewGuid(), parameters["token"], Twilio.AuthToken));
        Assert.False(MediaStreamProtocol.IsValidToken(call.Id, parameters["token"], "another-token"));
        Assert.False(MediaStreamProtocol.IsValidToken(call.Id, null, Twilio.AuthToken));
    }

    [Fact]
    public void ConversationRelay_twiml_is_unchanged_by_the_new_engine()
    {
        var xml = XDocument.Parse(TwimlFactory.CreateConversationRelay(Call(), Twilio));
        var relay = xml.Root!.Element("Connect")!.Element("ConversationRelay")!;
        Assert.Equal("wss://calls.callforme.test/twilio/conversation-relay", relay.Attribute("url")!.Value);
        Assert.Null(xml.Root.Descendants("Stream").FirstOrDefault());
    }

    [Fact]
    public async Task Engine_setting_round_trips_through_the_local_settings_file()
    {
        var folder = Directory.CreateTempSubdirectory("callforme-engine-").FullName;
        try
        {
            var configuration = new ConfigurationBuilder()
                .AddJsonFile(Path.Combine(folder, "appsettings.Local.json"), optional: true, reloadOnChange: false)
                .Build();
            var writer = new LocalSettingsWriter(
                new Host(folder),
                new Monitor<AiOptions>(new AiOptions()),
                new Monitor<TwilioOptions>(new TwilioOptions()),
                new Monitor<TonPaymentsOptions>(new TonPaymentsOptions()),
                new Monitor<UsdtPaymentsOptions>(new UsdtPaymentsOptions()),
                new Monitor<StripePaymentsOptions>(new StripePaymentsOptions()),
                configuration);

            Assert.Equal(CallEngineOptions.ConversationRelay, Bind<CallEngineOptions>(configuration, CallEngineOptions.SectionName).Engine);

            await writer.SaveCallEngineAsync("GeminiLive", "AIzaTestKeyTestKeyTestKey", "gemini-4-live", "Puck", CancellationToken.None);
            var engine = Bind<CallEngineOptions>(configuration, CallEngineOptions.SectionName);
            var gemini = Bind<GeminiLiveOptions>(configuration, GeminiLiveOptions.SectionName);
            Assert.Equal(CallEngineOptions.GeminiLive, engine.EffectiveEngine(gemini));
            Assert.Equal("gemini-4-live", gemini.Model);
            Assert.Equal("Puck", gemini.Voice);

            // Switching back without typing the key keeps the key for later.
            await writer.SaveCallEngineAsync("ConversationRelay", "", null, null, CancellationToken.None);
            engine = Bind<CallEngineOptions>(configuration, CallEngineOptions.SectionName);
            gemini = Bind<GeminiLiveOptions>(configuration, GeminiLiveOptions.SectionName);
            Assert.Equal(CallEngineOptions.ConversationRelay, engine.EffectiveEngine(gemini));
            Assert.Equal("AIzaTestKeyTestKeyTestKey", gemini.ApiKey);
            Assert.Equal("gemini-4-live", gemini.Model);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static T Bind<T>(IConfiguration configuration, string section) where T : new()
    {
        var value = new T();
        configuration.GetSection(section).Bind(value);
        return value;
    }

    internal static CallSession Call() => new()
    {
        Id = Guid.NewGuid(),
        PhoneNumber = "+48123456789",
        Prompt = "Book a table for two at 7 pm.",
        Language = "pl-PL",
        UserLanguage = "ru-RU",
        LanguageByUser = true,
        Status = CallStatus.InProgress,
        CreatedAt = DateTimeOffset.UtcNow
    };

    private sealed class Host(string root) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Test";
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class Monitor<T>(T value) : IOptionsMonitor<T>
    {
        public T CurrentValue => value;
        public T Get(string? name) => value;
        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }
}

public class GeminiLiveProtocolTests
{
    [Fact]
    public void Server_content_with_audio_transcriptions_and_flags_is_parsed()
    {
        var audio = Convert.ToBase64String(new byte[] { 1, 2, 3, 4 });
        var message = Parse($$$"""
            {"serverContent":{
              "modelTurn":{"parts":[{"inlineData":{"mimeType":"audio/pcm;rate=24000","data":"{{{audio}}}"}}]},
              "inputTranscription":{"text":"Dzień dobry"},
              "outputTranscription":{"text":"Hello"},
              "generationComplete":true,
              "turnComplete":true
            },
            "usageMetadata":{"promptTokenCount":120,"responseTokenCount":40}}
            """);

        Assert.Equal(new byte[] { 1, 2, 3, 4 }, Assert.Single(message.Audio));
        Assert.Equal("Dzień dobry", message.InputTranscription);
        Assert.Equal("Hello", message.OutputTranscription);
        Assert.True(message.GenerationComplete);
        Assert.True(message.TurnComplete);
        Assert.False(message.Interrupted);
        Assert.Equal(120, message.PromptTokens);
        Assert.Equal(40, message.ResponseTokens);
    }

    [Fact]
    public void Interruption_setup_goAway_and_resumption_are_parsed()
    {
        Assert.True(Parse("""{"serverContent":{"interrupted":true}}""").Interrupted);
        Assert.True(Parse("""{"setupComplete":{}}""").SetupComplete);
        Assert.Equal("30s", Parse("""{"goAway":{"timeLeft":"30s"}}""").GoAwayTimeLeft);
        Assert.Equal("handle-1", Parse("""{"sessionResumptionUpdate":{"newHandle":"handle-1","resumable":true}}""").ResumptionHandle);
        Assert.Null(Parse("""{"sessionResumptionUpdate":{"newHandle":"","resumable":false}}""").ResumptionHandle);
        Assert.Null(Parse("""{"setupComplete":{}}""").GoAwayTimeLeft);
    }

    [Fact]
    public void Tool_calls_and_cancellations_are_parsed()
    {
        var message = Parse("""
            {"toolCall":{"functionCalls":[
              {"id":"call-1","name":"press_digits","args":{"digits":"2"}},
              {"id":"call-2","name":"report_line","args":{"kind":"human","speaker_name":"Marta","extra":3}}
            ]}}
            """);

        Assert.Equal(2, message.FunctionCalls.Count);
        Assert.Equal("call-1", message.FunctionCalls[0].Id);
        Assert.Equal("press_digits", message.FunctionCalls[0].Name);
        Assert.Equal("2", message.FunctionCalls[0].Arg("digits"));
        Assert.Equal("Marta", message.FunctionCalls[1].Arg("speaker_name"));
        Assert.Equal("3", message.FunctionCalls[1].Arg("extra"));
        Assert.Equal("", message.FunctionCalls[1].Arg("missing"));

        Assert.Equal(new[] { "call-1" }, Parse("""{"toolCallCancellation":{"ids":["call-1"]}}""").CancelledCallIds);
    }

    [Fact]
    public void Instruction_gives_the_assistant_the_gender_of_its_voice()
    {
        var call = CallEngineChoiceTests.Call();
        var male = GeminiCallPrompt.Setup(call, new GeminiLiveOptions { Voice = "Achird" });
        var female = GeminiCallPrompt.Setup(call, new GeminiLiveOptions { Voice = "Kore" });

        Assert.Contains("sounds like a man", male.SystemInstruction);
        Assert.Contains("sounds like a woman", female.SystemInstruction);
    }

    [Fact]
    public void Setup_carries_the_voice_activity_settings()
    {
        var call = CallEngineChoiceTests.Call();
        var defaults = GeminiCallPrompt.Setup(call, new GeminiLiveOptions());
        using var document = JsonDocument.Parse(GeminiLiveProtocol.Setup(defaults));
        var detection = document.RootElement.GetProperty("setup").GetProperty("realtimeInputConfig").GetProperty("automaticActivityDetection");
        Assert.Equal(500, detection.GetProperty("silenceDurationMs").GetInt32());
        Assert.False(detection.TryGetProperty("startOfSpeechSensitivity", out _));

        var tuned = GeminiCallPrompt.Setup(call, new GeminiLiveOptions { SilenceDurationMs = 0, LowStartSensitivity = true });
        Assert.Contains("START_SENSITIVITY_LOW", GeminiLiveProtocol.Setup(tuned));
        Assert.DoesNotContain("silenceDurationMs", GeminiLiveProtocol.Setup(tuned));

        var serverDefaults = GeminiCallPrompt.Setup(call, new GeminiLiveOptions { SilenceDurationMs = 0 });
        Assert.DoesNotContain("realtimeInputConfig", GeminiLiveProtocol.Setup(serverDefaults));
    }

    [Fact]
    public void Instruction_opens_with_one_short_sentence_that_names_the_purpose()
    {
        var instruction = GeminiCallPrompt.Instruction(CallEngineChoiceTests.Call(), "pl-PL");
        Assert.Contains("ONE short sentence", instruction);
        Assert.Contains("from the beginning", instruction);
        Assert.Contains("Never skip or hide that you are an AI assistant", instruction);
    }

    [Fact]
    public void Instruction_keeps_the_ai_notice_in_a_first_sentence_worded_by_the_goal_and_answers_a_person_who_calls_out()
    {
        var call = CallEngineChoiceTests.Call();
        // The goal of the real call: it worded the first sentence itself, without the AI notice.
        call.Prompt = "Na początku jest nagrana zapowiedź – milcz, aż odezwie się żywa osoba. W pierwszym zdaniu powiedz, że dzwonisz „w imieniu pacjenta, w sprawie zapisu na wizytę na NFZ”.";
        var instruction = GeminiCallPrompt.Instruction(call, "pl-PL");
        Assert.Contains("still say in that same sentence that", instruction);
        Assert.Contains("A recording does not wait for you", instruction);
        Assert.Contains("also when the goal told you to stay silent during the recording", instruction);
        // What the earlier fixes put there stays.
        Assert.Contains("stay completely silent until a live", instruction);
        Assert.Contains("A keypad menu does not hear speech", instruction);
    }

    [Fact]
    public void Setup_carries_model_voice_language_transcription_and_tools()
    {
        var call = CallEngineChoiceTests.Call();
        var setup = GeminiCallPrompt.Setup(call, new GeminiLiveOptions { ApiKey = "AIzaTestKeyTestKeyTestKey", VoicesByLanguage = { ["pl"] = "Aoede" } });
        using var document = JsonDocument.Parse(GeminiLiveProtocol.Setup(setup));
        var root = document.RootElement.GetProperty("setup");

        Assert.Equal("models/" + GeminiLiveOptions.DefaultModel, root.GetProperty("model").GetString());
        var generation = root.GetProperty("generationConfig");
        Assert.Equal("AUDIO", generation.GetProperty("responseModalities")[0].GetString());
        var speech = generation.GetProperty("speechConfig");
        Assert.Equal("Aoede", speech.GetProperty("voiceConfig").GetProperty("prebuiltVoiceConfig").GetProperty("voiceName").GetString());
        Assert.Equal("pl-PL", speech.GetProperty("languageCode").GetString());
        Assert.Equal(JsonValueKind.Object, root.GetProperty("inputAudioTranscription").ValueKind);
        Assert.Equal(JsonValueKind.Object, root.GetProperty("outputAudioTranscription").ValueKind);
        Assert.Equal(JsonValueKind.Object, root.GetProperty("contextWindowCompression").GetProperty("slidingWindow").ValueKind);
        Assert.Contains(call.Prompt, root.GetProperty("systemInstruction").GetProperty("parts")[0].GetProperty("text").GetString());
        var tools = root.GetProperty("tools")[0].GetProperty("functionDeclarations").EnumerateArray()
            .Select(tool => tool.GetProperty("name").GetString()).ToList();
        Assert.Equal(new[] { "ask_user", "press_digits", "request_secret_code", "report_line", "end_call" }, tools);
    }

    [Fact]
    public void Voice_falls_back_from_language_to_admin_choice_to_default()
    {
        Assert.Equal("Kore", GeminiVoices.For("ru-RU", new GeminiLiveOptions()));
        Assert.Equal("Puck", GeminiVoices.For("ru-RU", new GeminiLiveOptions { Voice = "Puck" }));
        Assert.Equal("Leda", GeminiVoices.For("ru-RU", new GeminiLiveOptions { Voice = "Puck", VoicesByLanguage = { ["ru"] = "Leda" } }));
    }

    [Fact]
    public void Automatic_language_starts_in_the_numbers_country_language()
    {
        var call = CallEngineChoiceTests.Call();
        call.Language = "auto";
        call.LanguageByUser = false;
        Assert.Equal("pl-PL", GeminiCallPrompt.LanguageCode(call));
        call.PhoneNumber = "+999123";
        Assert.Equal("en-US", GeminiCallPrompt.LanguageCode(call));
    }

    [Fact]
    public void Older_native_audio_models_get_no_language_code()
    {
        var setup = GeminiCallPrompt.Setup(CallEngineChoiceTests.Call(), new GeminiLiveOptions { Model = "gemini-2.5-flash-native-audio-preview-12-2025" });
        Assert.Null(setup.LanguageCode);
        Assert.DoesNotContain("languageCode", GeminiLiveProtocol.Setup(setup));
    }

    [Fact]
    public void Client_messages_have_the_documented_shape()
    {
        using var audio = JsonDocument.Parse(GeminiLiveProtocol.Audio(new byte[] { 0, 1 }));
        Assert.Equal("audio/pcm;rate=16000", audio.RootElement.GetProperty("realtimeInput").GetProperty("audio").GetProperty("mimeType").GetString());
        Assert.Equal("AAE=", audio.RootElement.GetProperty("realtimeInput").GetProperty("audio").GetProperty("data").GetString());

        using var response = JsonDocument.Parse(GeminiLiveProtocol.ToolResponse("id-1", "end_call", "ok", "SILENT"));
        var item = response.RootElement.GetProperty("toolResponse").GetProperty("functionResponses")[0];
        Assert.Equal("id-1", item.GetProperty("id").GetString());
        Assert.Equal("SILENT", item.GetProperty("scheduling").GetString());

        using var text = JsonDocument.Parse(GeminiLiveProtocol.Text("[USER] yes"));
        Assert.Equal("[USER] yes", text.RootElement.GetProperty("realtimeInput").GetProperty("text").GetString());
    }

    [Fact]
    public void Twilio_media_stream_messages_are_parsed_and_built()
    {
        var start = MediaStreamProtocol.Parse(Encoding.UTF8.GetBytes("""
            {"event":"start","sequenceNumber":"1","streamSid":"MZ1","start":{"streamSid":"MZ1","callSid":"CA1","tracks":["inbound"],
             "customParameters":{"callId":"6c7a4f43-7c0e-4bf7-9c9e-111111111111","token":"abc"},
             "mediaFormat":{"encoding":"audio/x-mulaw","sampleRate":8000,"channels":1}}}
            """));
        Assert.Equal(MediaStreamEventKind.Start, start.Kind);
        Assert.Equal("MZ1", start.StreamSid);
        Assert.Equal("CA1", start.CallSid);
        Assert.Equal("abc", start.Parameters!["token"]);

        var media = MediaStreamProtocol.Parse(Encoding.UTF8.GetBytes("""{"event":"media","streamSid":"MZ1","media":{"track":"inbound","chunk":"1","timestamp":"5","payload":"/38="}}"""));
        Assert.Equal(new byte[] { 0xFF, 0x7F }, media.Audio);

        Assert.Equal("hangup", MediaStreamProtocol.Parse(Encoding.UTF8.GetBytes("""{"event":"mark","streamSid":"MZ1","mark":{"name":"hangup"}}""")).MarkName);
        Assert.Equal("5", MediaStreamProtocol.Parse(Encoding.UTF8.GetBytes("""{"event":"dtmf","streamSid":"MZ1","dtmf":{"track":"inbound_track","digit":"5"}}""")).Digit);
        Assert.Equal(MediaStreamEventKind.Stop, MediaStreamProtocol.Parse(Encoding.UTF8.GetBytes("""{"event":"stop","streamSid":"MZ1","stop":{"callSid":"CA1"}}""")).Kind);

        using var clear = JsonDocument.Parse(MediaStreamProtocol.Clear("MZ1"));
        Assert.Equal("clear", clear.RootElement.GetProperty("event").GetString());
        using var outbound = JsonDocument.Parse(MediaStreamProtocol.Media("MZ1", new byte[] { 0xFF }));
        Assert.Equal("/w==", outbound.RootElement.GetProperty("media").GetProperty("payload").GetString());
    }

    private static GeminiServerMessage Parse(string json) => GeminiLiveProtocol.Parse(Encoding.UTF8.GetBytes(json));
}

public class GeminiCallBridgeTests
{
    [Fact]
    public async Task Speech_on_both_sides_becomes_translated_transcript_lines_in_order()
    {
        await using var harness = await Harness.StartAsync();
        await harness.Bridge.HandleAsync(new GeminiServerMessage { InputTranscription = "Dzień " });
        await harness.Bridge.HandleAsync(new GeminiServerMessage { InputTranscription = "dobry" });
        await harness.Bridge.HandleAsync(new GeminiServerMessage { Audio = [Pcm16.ToBytes(new short[240])], OutputTranscription = "Dzień dobry, " });
        await harness.Bridge.HandleAsync(new GeminiServerMessage { OutputTranscription = "dzwonię w sprawie stolika.", GenerationComplete = true, TurnComplete = true });

        await Eventually(() => harness.Journal.Lines.Count(line => line.Translation is not null) == 2);
        Assert.Equal(new[] { "remote:Dzień dobry", "assistant:Dzień dobry, dzwonię w sprawie stolika." }, harness.Journal.Lines.Select(line => line.Key).ToArray());
        Assert.All(harness.Journal.Lines, line => Assert.StartsWith("ru:", line.Translation));
        Assert.Contains("Dzień dobry", harness.Partials);
        // 240 samples at 24 kHz are 80 samples (bytes of μ-law) at 8 kHz.
        Assert.Equal(80, harness.Phone.MediaBytes);
    }

    [Fact]
    public async Task Barge_in_clears_twilio_and_marks_the_line_interrupted()
    {
        await using var harness = await Harness.StartAsync();
        await harness.Bridge.HandleAsync(new GeminiServerMessage { Audio = [Pcm16.ToBytes(new short[480])], OutputTranscription = "Chciałbym zarezerwować" });
        await harness.Bridge.HandleAsync(new GeminiServerMessage { Interrupted = true });

        await Eventually(() => harness.Journal.Interrupted);
        Assert.Contains("clear", harness.Phone.Events);
        Assert.Equal("assistant:Chciałbym zarezerwować", Assert.Single(harness.Journal.Lines).Key);
    }

    [Fact]
    public async Task Ask_user_puts_the_question_on_screen_and_the_answer_goes_back_to_gemini()
    {
        await using var harness = await Harness.StartAsync();
        await harness.Bridge.HandleAsync(new GeminiServerMessage
        {
            FunctionCalls = [new GeminiFunctionCall("c1", GeminiCallTools.AskUser, new Dictionary<string, string> { ["question"] = "На какое имя бронь?" })]
        });

        await Eventually(() => harness.Journal.PendingQuestion == "На какое имя бронь?");
        Assert.Contains(harness.Gemini.Sent, json => json.Contains("toolResponse") && json.Contains("\"c1\""));

        await harness.Bridge.SendUserMessageAsync("Иван", null, autoPilot: true, CancellationToken.None);
        await Eventually(() => harness.Journal.PendingQuestion is null);
        // Sent as JSON, where non-Latin letters are escaped: compare the decoded text.
        Assert.Contains(harness.Gemini.Sent, json => RealtimeText(json) == "[USER] Иван");
        Assert.Contains(harness.Journal.System, line => line == $"{AgentSources.UserInstruction}:Иван");
    }

    [Fact]
    public async Task Press_digits_plays_tones_and_writes_the_digits()
    {
        await using var harness = await Harness.StartAsync();
        await harness.Bridge.HandleAsync(new GeminiServerMessage
        {
            FunctionCalls = [new GeminiFunctionCall("c2", GeminiCallTools.PressDigits, new Dictionary<string, string> { ["digits"] = "2" })]
        });

        await Eventually(() => harness.Journal.System.Contains($"{AgentSources.DigitsSent}:2"));
        // Twilio plays real DTMF: the digits go as a "dtmf" message, not as tones in our audio.
        Assert.Equal(["dtmf:2"], harness.Phone.Events.Where(e => e.StartsWith("dtmf:")));
        Assert.Equal(0, harness.Phone.MediaBytes);
        Assert.Equal(CallPhase.Menu, harness.Journal.Phase);
    }

    [Fact]
    public async Task Talking_over_the_end_of_a_finished_reply_stops_the_line()
    {
        await using var harness = await Harness.StartAsync();
        // Three seconds of speech arrive at once and the turn is over, but the line is still playing it.
        await harness.Bridge.HandleAsync(new GeminiServerMessage { Audio = [new byte[24000 * 2 * 3]], OutputTranscription = "Dzień dobry, dzwonię w sprawie wizyty." });
        await harness.Bridge.HandleAsync(new GeminiServerMessage { TurnComplete = true });
        await harness.Bridge.HandleAsync(new GeminiServerMessage { InputTranscription = "Chwileczkę" });

        Assert.Contains("clear", harness.Phone.Events);
        await Eventually(() => harness.Journal.Interrupted);
        Assert.Contains(harness.Gemini.Sent, json => RealtimeText(json)?.Contains("cut in") == true);
    }

    [Fact]
    public async Task Talking_after_the_reply_has_played_is_not_an_interruption()
    {
        await using var harness = await Harness.StartAsync();
        await harness.Bridge.HandleAsync(new GeminiServerMessage { Audio = [new byte[480]], OutputTranscription = "Tak." });
        await harness.Bridge.HandleAsync(new GeminiServerMessage { TurnComplete = true });
        await Task.Delay(400);
        await harness.Bridge.HandleAsync(new GeminiServerMessage { InputTranscription = "Dobrze" });

        Assert.DoesNotContain("clear", harness.Phone.Events);
    }

    [Fact]
    public async Task A_barge_in_does_not_wipe_keypad_tones_still_on_the_line()
    {
        await using var harness = await Harness.StartAsync();
        await harness.Bridge.SendSecretDigitsAsync("4821#", CancellationToken.None);
        await harness.Bridge.HandleAsync(new GeminiServerMessage { Audio = [new byte[4800]], OutputTranscription = "Chwileczkę" });
        await harness.Bridge.HandleAsync(new GeminiServerMessage { Interrupted = true });

        Assert.DoesNotContain("clear", harness.Phone.Events);
    }

    [Fact]
    public async Task A_code_already_asked_for_is_not_asked_again()
    {
        await using var harness = await Harness.StartAsync();
        var ask = new Dictionary<string, string> { ["what"] = "PIN" };
        await harness.Bridge.HandleAsync(new GeminiServerMessage { FunctionCalls = [new GeminiFunctionCall("s1", GeminiCallTools.RequestSecretCode, ask)] });
        await harness.Bridge.HandleAsync(new GeminiServerMessage { FunctionCalls = [new GeminiFunctionCall("s2", GeminiCallTools.RequestSecretCode, ask)] });

        Assert.Contains(harness.Gemini.Sent, json => json.Contains("\"s2\"") && json.Contains("already being asked"));
    }

    [Fact]
    public async Task The_same_press_twice_in_a_row_is_played_once()
    {
        await using var harness = await Harness.StartAsync();
        var press = new Dictionary<string, string> { ["digits"] = "2" };
        await harness.Bridge.HandleAsync(new GeminiServerMessage { FunctionCalls = [new GeminiFunctionCall("c1", GeminiCallTools.PressDigits, press)] });
        await harness.Bridge.HandleAsync(new GeminiServerMessage { FunctionCalls = [new GeminiFunctionCall("c2", GeminiCallTools.PressDigits, press)] });

        await Eventually(() => harness.Gemini.Sent.Count(json => json.Contains("toolResponse")) == 2);
        Assert.Single(harness.Phone.Events, e => e.StartsWith("dtmf:"));
        Assert.Contains(harness.Gemini.Sent, json => json.Contains("\"c2\"") && json.Contains("Already pressed"));
    }

    [Fact]
    public async Task Another_key_before_the_menu_answers_is_not_played()
    {
        // A second key while the menu is still acting on the first is read together with it ("30"): it must wait.
        await using var harness = await Harness.StartAsync();
        await harness.Bridge.HandleAsync(new GeminiServerMessage { FunctionCalls = [new GeminiFunctionCall("c1", GeminiCallTools.PressDigits, new Dictionary<string, string> { ["digits"] = "3" })] });
        await harness.Bridge.HandleAsync(new GeminiServerMessage { FunctionCalls = [new GeminiFunctionCall("c2", GeminiCallTools.PressDigits, new Dictionary<string, string> { ["digits"] = "0" })] });

        await Eventually(() => harness.Gemini.Sent.Count(json => json.Contains("toolResponse")) == 2);
        Assert.Equal(["dtmf:3"], harness.Phone.Events.Where(e => e.StartsWith("dtmf:")));
        Assert.Contains(harness.Gemini.Sent, json => json.Contains("\"c2\"") && json.Contains("Already pressed 3"));
    }

    [Fact]
    public async Task The_tail_of_the_prompt_cut_by_a_key_is_not_the_menus_answer()
    {
        await using var harness = await Harness.StartAsync();
        var press = new Dictionary<string, string> { ["digits"] = "3" };
        await harness.Bridge.HandleAsync(new GeminiServerMessage { FunctionCalls = [new GeminiFunctionCall("c1", GeminiCallTools.PressDigits, press)] });
        // The words the menu was saying when the key went out are transcribed a moment later.
        await harness.Bridge.HandleAsync(new GeminiServerMessage { InputTranscription = "Aby powtórzyć" });
        await harness.Bridge.HandleAsync(new GeminiServerMessage { FunctionCalls = [new GeminiFunctionCall("c2", GeminiCallTools.PressDigits, press)] });

        await Eventually(() => harness.Gemini.Sent.Count(json => json.Contains("toolResponse")) == 2);
        Assert.Single(harness.Phone.Events, e => e.StartsWith("dtmf:"));
        Assert.Contains(harness.Gemini.Sent, json => json.Contains("\"c2\"") && json.Contains("Already pressed"));
    }

    [Fact]
    public async Task A_key_is_played_once_the_menu_has_answered_the_one_before()
    {
        await using var harness = await Harness.StartAsync();
        await harness.Bridge.HandleAsync(new GeminiServerMessage { FunctionCalls = [new GeminiFunctionCall("c1", GeminiCallTools.PressDigits, new Dictionary<string, string> { ["digits"] = "1" })] });
        // The submenu starts talking after the tone has played: that is the answer.
        await Task.Delay(2200);
        await harness.Bridge.HandleAsync(new GeminiServerMessage { InputTranscription = "Aby zmienić termin dostawy, naciśnij trzy." });
        await harness.Bridge.HandleAsync(new GeminiServerMessage { FunctionCalls = [new GeminiFunctionCall("c2", GeminiCallTools.PressDigits, new Dictionary<string, string> { ["digits"] = "3" })] });

        await Eventually(() => harness.Gemini.Sent.Count(json => json.Contains("toolResponse")) == 2);
        Assert.Equal(["dtmf:1", "dtmf:3"], harness.Phone.Events.Where(e => e.StartsWith("dtmf:")));
    }

    [Fact]
    public async Task A_number_typed_right_after_a_key_is_played()
    {
        await using var harness = await Harness.StartAsync();
        await harness.Bridge.HandleAsync(new GeminiServerMessage { FunctionCalls = [new GeminiFunctionCall("c1", GeminiCallTools.PressDigits, new Dictionary<string, string> { ["digits"] = "1" })] });
        await harness.Bridge.HandleAsync(new GeminiServerMessage { FunctionCalls = [new GeminiFunctionCall("c2", GeminiCallTools.PressDigits, new Dictionary<string, string> { ["digits"] = "48213#" })] });

        await Eventually(() => harness.Gemini.Sent.Count(json => json.Contains("toolResponse")) == 2);
        Assert.Equal(["dtmf:1", "dtmf:48213#"], harness.Phone.Events.Where(e => e.StartsWith("dtmf:")));
    }

    [Fact]
    public async Task Secret_digits_reach_the_line_but_never_gemini_or_the_transcript()
    {
        await using var harness = await Harness.StartAsync();
        await harness.Bridge.SendSecretDigitsAsync("4711", CancellationToken.None);

        await Eventually(() => harness.Journal.System.Contains($"{AgentSources.SecretDigits}:•••"));
        await Eventually(() => harness.Phone.Events.Contains("dtmf:4711"));
        Assert.DoesNotContain(harness.Gemini.Sent, json => json.Contains("4711"));
        Assert.DoesNotContain(harness.Journal.System, line => line.Contains("4711"));
    }

    [Fact]
    public async Task End_call_hangs_up_after_the_goodbye_has_been_played()
    {
        await using var harness = await Harness.StartAsync();
        await harness.Bridge.HandleAsync(new GeminiServerMessage { Audio = [Pcm16.ToBytes(new short[480])], OutputTranscription = "Do widzenia!" });
        await harness.Bridge.HandleAsync(new GeminiServerMessage
        {
            FunctionCalls = [new GeminiFunctionCall("c3", GeminiCallTools.EndCall, new Dictionary<string, string> { ["reason"] = "done" })]
        });

        // Still talking: no mark yet, no hang-up.
        Assert.DoesNotContain("mark:hangup", harness.Phone.Events);
        await harness.Bridge.HandleAsync(new GeminiServerMessage { GenerationComplete = true, TurnComplete = true });
        Assert.Contains("mark:hangup", harness.Phone.Events);
        await Task.Delay(400);
        Assert.Equal(0, harness.Hangup.Count);

        await harness.Bridge.OnPhoneMarkAsync("hangup");
        await Eventually(() => harness.Hangup.Count == 1);
        Assert.Contains(harness.Journal.System, line => line.StartsWith(AgentSources.AgentHangup + ":"));
        Assert.Equal(CallPhase.Ended, harness.Journal.Phase);
    }

    [Fact]
    public async Task The_language_heard_in_the_first_words_reopens_the_session_in_it()
    {
        var probes = 0;
        await using var harness = await Harness.StartAsync(languageByUser: false, detect: (pcm, _) =>
        {
            Interlocked.Increment(ref probes);
            return Task.FromResult<LanguageGuess?>(pcm.Length > 0 ? new LanguageGuess("uk-UA", true) : null);
        });
        var loud = Enumerable.Repeat((byte)0x00, 160).ToArray();
        var quiet = Enumerable.Repeat((byte)0xFF, 160).ToArray();
        // One phrase is not enough to switch: the second has to agree.
        for (var phrase = 1; phrase <= 2; phrase++)
        {
            for (var frame = 0; frame < 130; frame++)
            {
                await harness.Bridge.OnPhoneAudioAsync(loud);
            }

            for (var frame = 0; frame < 40; frame++)
            {
                await harness.Bridge.OnPhoneAudioAsync(quiet);
            }

            var expected = phrase;
            await Eventually(() => Volatile.Read(ref probes) == expected);
            await Task.Delay(50);
            Assert.Equal(phrase, harness.Gemini.Setups.Count);
        }
        var reopened = harness.Gemini.Setups.Last();
        Assert.Equal("uk-UA", reopened.LanguageCode);
        Assert.Null(reopened.ResumptionHandle);
        Assert.Contains("speak uk-UA from now on", reopened.SystemInstruction);
        Assert.Equal(2, probes);
        harness.Gemini.Push(new GeminiServerMessage { SetupComplete = true });
        await Eventually(() => harness.Gemini.Sent.Any(json => RealtimeText(json)?.Contains("speak only uk-UA") == true));
        Assert.Contains("clear", harness.Phone.Events);
    }

    [Fact]
    public async Task Russian_on_both_sides_of_the_transcript_reopens_the_session_in_russian()
    {
        await using var harness = await Harness.StartAsync(languageByUser: false);
        Assert.NotEqual("ru-RU", harness.Gemini.Setups.First().LanguageCode);
        await harness.Bridge.HandleAsync(new GeminiServerMessage { InputTranscription = "Привет, ну давай поболтаем." });
        await harness.Bridge.HandleAsync(new GeminiServerMessage { Audio = [Pcm16.ToBytes(new short[240])], OutputTranscription = "Здравствуйте, я ассистент, звоню по делу." });
        await harness.Bridge.HandleAsync(new GeminiServerMessage { GenerationComplete = true, TurnComplete = true });

        await Eventually(() => harness.Gemini.Setups.Count == 2);
        Assert.Equal("ru-RU", harness.Gemini.Setups.Last().LanguageCode);
        // The model already spoke Russian: its words on the line are not cut.
        Assert.DoesNotContain("clear", harness.Phone.Events);
    }

    [Fact]
    public async Task Polish_on_both_sides_keeps_the_session()
    {
        await using var harness = await Harness.StartAsync(languageByUser: false);
        await harness.Bridge.HandleAsync(new GeminiServerMessage { InputTranscription = "Dzień dobry, w czym mogę pomóc?" });
        await harness.Bridge.HandleAsync(new GeminiServerMessage { Audio = [Pcm16.ToBytes(new short[240])], OutputTranscription = "Dzień dobry, dzwonię w sprawie wizyty." });
        await harness.Bridge.HandleAsync(new GeminiServerMessage { GenerationComplete = true, TurnComplete = true });
        await Task.Delay(200);
        Assert.Single(harness.Gemini.Setups);
    }

    [Fact]
    public async Task A_language_the_user_chose_is_not_checked()
    {
        var probes = 0;
        await using var harness = await Harness.StartAsync(detect: (_, _) => { Interlocked.Increment(ref probes); return Task.FromResult<LanguageGuess?>(new LanguageGuess("uk-UA", true)); });
        for (var frame = 0; frame < 250; frame++)
        {
            await harness.Bridge.OnPhoneAudioAsync(Enumerable.Repeat((byte)0x00, 160).ToArray());
        }

        await Task.Delay(200);
        Assert.Equal(0, probes);
        Assert.Single(harness.Gemini.Setups);
    }

    [Fact]
    public async Task Phone_audio_is_held_until_gemini_is_ready_then_sent_at_16_kHz()
    {
        await using var harness = await Harness.StartAsync(ready: false);
        await harness.Bridge.OnPhoneAudioAsync(Enumerable.Repeat((byte)0xFF, 160).ToArray());
        Assert.DoesNotContain(harness.Gemini.Sent, json => json.Contains("realtimeInput"));

        harness.Gemini.Push(new GeminiServerMessage { SetupComplete = true });
        await Eventually(() => harness.Gemini.Sent.Any(json => json.Contains("audio/pcm;rate=16000")));
        using var document = JsonDocument.Parse(harness.Gemini.Sent.First(json => json.Contains("audio/pcm")));
        var data = document.RootElement.GetProperty("realtimeInput").GetProperty("audio").GetProperty("data").GetString()!;
        // 160 μ-law samples (20 ms at 8 kHz) -> 320 samples at 16 kHz -> 640 bytes.
        Assert.Equal(640, Convert.FromBase64String(data).Length);
    }

    [Fact]
    public async Task Gemini_that_will_not_connect_ends_the_call_with_an_ai_error()
    {
        await using var harness = await Harness.StartAsync(ready: false, failConnect: true);
        await Eventually(() => harness.Hangup.Count == 1);
        Assert.Contains(harness.Journal.System, line => line.StartsWith(AgentSources.AiError + ":"));
    }

    // ---- a person calls out ("Halo?") and the model keeps quiet ---------------------------------------------
    // These tests run on their own clock: every message and tick carries its time, later than the real one, so the
    // bridge's own timer never acts in between.

    [Fact]
    public async Task A_person_who_calls_out_after_a_recorded_welcome_is_answered_at_once()
    {
        // The real call of 11 December 2026: a recorded welcome, then the receptionist, three times, and a hang-up.
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        const string welcome = "Witamy w stomatologicznej spółdzielni pracy Dentystyka. Informujemy, że w trosce o najwyższą jakość świadczonych przez nas usług rozmowy są nagrywane. Za chwilę nastąpi połączenie z rejestracją.";
        await Hear(harness, welcome, start);
        // The model takes its turn and rightly says nothing to a recording.
        await SilentTurn(harness, start.AddSeconds(0.7));
        await harness.Bridge.TickAsync(start.AddSeconds(1));
        await harness.Bridge.TickAsync(start.AddSeconds(4));
        Assert.Empty(Notes(harness));

        // No word that calls out to the line: it may be a queue message, the model decides.
        await Hear(harness, "Proszę chwileczkę.", start.AddSeconds(6));
        await SilentTurn(harness, start.AddSeconds(6.7));
        await harness.Bridge.TickAsync(start.AddSeconds(7));
        await harness.Bridge.TickAsync(start.AddSeconds(9));
        Assert.Empty(Notes(harness));

        await Hear(harness, "Halo? Proszę.", start.AddSeconds(10));
        await harness.Bridge.TickAsync(start.AddSeconds(10.25));
        Assert.Empty(Notes(harness));
        // The model keeps quiet again: its turn ends without a sound, and the bridge speaks up within the second.
        await SilentTurn(harness, start.AddSeconds(10.7));
        await harness.Bridge.TickAsync(start.AddSeconds(10.75));
        var note = Assert.Single(Notes(harness));
        Assert.Contains("A live person is on the line", note);
        Assert.Contains("\"Halo? Proszę.\"", note);
        Assert.Contains("your first sentence from the beginning", note);
        Assert.Contains("that you are an AI assistant", note);

        await Say(harness, "Dzień dobry, jestem asystentem AI, dzwonię w imieniu pacjenta w sprawie zapisu na wizytę na NFZ.", start.AddSeconds(11.4));
        await harness.Bridge.TickAsync(start.AddSeconds(14));
        await harness.Bridge.TickAsync(start.AddSeconds(20));
        Assert.Single(Notes(harness));
        await harness.Bridge.FlushJournalForTestsAsync();
        Assert.Equal(
            new[]
            {
                "remote:" + welcome,
                "remote:Proszę chwileczkę.",
                "remote:Halo? Proszę.",
                "assistant:Dzień dobry, jestem asystentem AI, dzwonię w imieniu pacjenta w sprawie zapisu na wizytę na NFZ."
            },
            harness.Journal.Lines.Select(line => line.Key).ToArray());
    }

    [Fact]
    public async Task A_call_out_is_answered_after_a_second_and_a_half_when_the_model_gives_no_sign()
    {
        // No turn of the model at all (its voice detection may have missed the short word): the longer wait applies.
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        await Hear(harness, "Halo? Halo?", start);
        await harness.Bridge.TickAsync(start.AddSeconds(1.25));
        Assert.Empty(Notes(harness));
        await harness.Bridge.TickAsync(start.AddSeconds(1.5));
        Assert.Contains("\"Halo? Halo?\"", Assert.Single(Notes(harness)));
    }

    [Fact]
    public async Task A_model_that_stays_quiet_is_told_once_more_and_then_left_alone()
    {
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        await Hear(harness, "Halo?", start);
        await harness.Bridge.TickAsync(start.AddSeconds(1.5));
        Assert.Single(Notes(harness));
        // Too soon for another: the model needs a moment to answer the first.
        await Hear(harness, " Halo? Halo?", start.AddSeconds(2));
        await harness.Bridge.TickAsync(start.AddSeconds(3.6));
        Assert.Single(Notes(harness));
        await harness.Bridge.TickAsync(start.AddSeconds(4.5));
        Assert.Equal(2, Notes(harness).Length);
        await Hear(harness, " Halo?", start.AddSeconds(6));
        await harness.Bridge.TickAsync(start.AddSeconds(9));
        await harness.Bridge.TickAsync(start.AddSeconds(15));
        Assert.Equal(2, Notes(harness).Length);
    }

    [Fact]
    public async Task A_recorded_announcement_alone_gets_no_note()
    {
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        await Hear(harness, "Witamy w przychodni. Informujemy, że rozmowy są nagrywane. Za chwilę nastąpi połączenie z rejestracją.", start);
        await SilentTurn(harness, start.AddSeconds(0.7));
        // A welcome that begins with a greeting is still a recording: it does not end with it and wait.
        await Hear(harness, " Hello and welcome to Acme Dental. Your call may be recorded. Please hold for the next available agent.", start.AddSeconds(3));
        await SilentTurn(harness, start.AddSeconds(3.7));
        foreach (var seconds in new[] { 4, 4.5, 5, 6, 9, 15, 30 })
        {
            await harness.Bridge.TickAsync(start.AddSeconds(seconds));
        }

        Assert.Empty(Notes(harness));
        Assert.Equal(0, harness.Phone.MediaBytes);
    }

    [Fact]
    public async Task Hold_music_and_queue_messages_get_no_note()
    {
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        await harness.Bridge.HandleAsync(new GeminiServerMessage
        {
            FunctionCalls = [new GeminiFunctionCall("h1", GeminiCallTools.ReportLine, new Dictionary<string, string> { ["kind"] = "hold" })]
        }, start);
        await Hear(harness, "Wszyscy konsultanci są zajęci. Proszę czekać na połączenie.", start);
        await SilentTurn(harness, start.AddSeconds(0.7));
        await harness.Bridge.TickAsync(start.AddSeconds(3));
        await Hear(harness, " Jesteś pierwszy w kolejce.", start.AddSeconds(4));
        await harness.Bridge.TickAsync(start.AddSeconds(7));
        Assert.Empty(Notes(harness));

        // A song on hold whose words come back as "hello, hello": the music plays on, so nobody is waiting.
        await Hear(harness, " Hello, hello.", start.AddSeconds(8));
        await SilentTurn(harness, start.AddSeconds(8.7));
        for (var seconds = 8.0; seconds <= 20; seconds += 0.5)
        {
            await harness.Bridge.OnPhoneAudioAsync(Music, start.AddSeconds(seconds));
            await harness.Bridge.TickAsync(start.AddSeconds(seconds + 0.25));
        }

        Assert.Empty(Notes(harness));
    }

    [Fact]
    public async Task A_person_back_from_hold_who_calls_out_is_answered()
    {
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        // The assistant has introduced itself and was then asked to wait.
        await Say(harness, "Dzień dobry, jestem asystentem AI i dzwonię w sprawie wizyty.", start);
        await Hear(harness, "Chwileczkę, proszę poczekać.", start.AddSeconds(5));
        await harness.Bridge.HandleAsync(new GeminiServerMessage
        {
            FunctionCalls = [new GeminiFunctionCall("h1", GeminiCallTools.ReportLine, new Dictionary<string, string> { ["kind"] = "hold" })],
            TurnComplete = true
        }, start.AddSeconds(5.7));
        for (var seconds = 6.0; seconds <= 12; seconds += 0.5)
        {
            await harness.Bridge.OnPhoneAudioAsync(Music, start.AddSeconds(seconds));
        }

        await harness.Bridge.TickAsync(start.AddSeconds(12.25));
        Assert.Empty(Notes(harness));

        await Hear(harness, "Halo? Jest pan tam?", start.AddSeconds(13));
        await SilentTurn(harness, start.AddSeconds(13.7));
        await harness.Bridge.TickAsync(start.AddSeconds(13.75));
        var note = Assert.Single(Notes(harness));
        Assert.Contains("\"Halo? Jest pan tam?\"", note);
        // It has introduced itself already: a few words, not the opening again.
        Assert.Contains("Answer right now in a few words", note);
        Assert.DoesNotContain("from the beginning", note);
    }

    [Fact]
    public async Task An_opening_cut_off_by_halo_is_asked_for_again_from_the_beginning()
    {
        // The second and third real call: "Dzień dobry, w" / "Halo. Halo. Halo." and no AI notice afterwards.
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        await Hear(harness, "dermatología Sugam", start);
        await harness.Bridge.HandleAsync(new GeminiServerMessage { Audio = [new byte[24000 * 2]], OutputTranscription = "Dzień dobry, w" }, start.AddSeconds(1));
        await Hear(harness, "Halo. Halo. Halo.", start.AddSeconds(1.6));
        await harness.Bridge.HandleAsync(new GeminiServerMessage { Interrupted = true }, start.AddSeconds(1.7));
        await harness.Bridge.HandleAsync(new GeminiServerMessage { TurnComplete = true }, start.AddSeconds(1.75));
        Assert.Contains("clear", harness.Phone.Events);

        // The model is given its usual time to start again by itself.
        await harness.Bridge.TickAsync(start.AddSeconds(2.75));
        Assert.Empty(Notes(harness));
        await harness.Bridge.TickAsync(start.AddSeconds(3.25));
        var note = Assert.Single(Notes(harness));
        Assert.Contains("\"Halo. Halo. Halo.\"", note);
        Assert.Contains("your first sentence from the beginning", note);
        Assert.Contains("that you are an AI assistant", note);
    }

    [Fact]
    public async Task An_opening_the_model_says_again_by_itself_gets_no_note()
    {
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        await Hear(harness, "dobre", start);
        await harness.Bridge.HandleAsync(new GeminiServerMessage { Audio = [new byte[24000 * 2]], OutputTranscription = "Dzień dobry," }, start.AddSeconds(1));
        await Hear(harness, "Halo. Halo.", start.AddSeconds(1.6));
        await harness.Bridge.HandleAsync(new GeminiServerMessage { Interrupted = true, TurnComplete = true }, start.AddSeconds(1.7));
        await harness.Bridge.TickAsync(start.AddSeconds(2.5));
        // As the instruction asks: the same sentence again from the beginning, about a second after they stopped.
        await Say(harness, "Dzień dobry, jestem asystentem AI dzwoniącym w sprawie wizyty stomatologicznej dla Nikity.", start.AddSeconds(2.6));
        foreach (var seconds in new[] { 3.25, 4, 6, 9, 15 })
        {
            await harness.Bridge.TickAsync(start.AddSeconds(seconds));
        }

        Assert.Empty(Notes(harness));
    }

    [Fact]
    public async Task A_greeting_the_model_answers_gets_no_note()
    {
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        await Hear(harness, "Halo?", start);
        await harness.Bridge.TickAsync(start.AddSeconds(0.75));
        await harness.Bridge.HandleAsync(new GeminiServerMessage { Audio = [new byte[24000 * 2]], OutputTranscription = "Dzień dobry, jestem asystentem AI." }, start.AddSeconds(0.9));
        // The end of their greeting is written down late, while the answer to it is already being spoken.
        await Hear(harness, " Słucham.", start.AddSeconds(1.1));
        await harness.Bridge.HandleAsync(new GeminiServerMessage { GenerationComplete = true, TurnComplete = true }, start.AddSeconds(1.9));
        foreach (var seconds in new[] { 2.0, 3.5, 6, 9, 15 })
        {
            await harness.Bridge.TickAsync(start.AddSeconds(seconds));
        }

        Assert.Empty(Notes(harness));
    }

    [Fact]
    public async Task A_menu_that_is_silent_after_a_key_gets_no_note()
    {
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        await Hear(harness, "Dzień dobry, tu Przychodnia Zdrowie. Aby odwołać wizytę, naciśnij dwa.", start);
        await harness.Bridge.HandleAsync(new GeminiServerMessage
        {
            FunctionCalls = [new GeminiFunctionCall("c1", GeminiCallTools.PressDigits, new Dictionary<string, string> { ["digits"] = "2" })],
            TurnComplete = true
        }, start.AddSeconds(1));
        await Hear(harness, " Aby powtórzyć", start.AddSeconds(1.3));
        await SilentTurn(harness, start.AddSeconds(2));
        foreach (var seconds in new[] { 2.25, 3, 5, 7.5 })
        {
            await harness.Bridge.TickAsync(start.AddSeconds(seconds));
        }

        Assert.Empty(Notes(harness));
        Assert.Equal(["dtmf:2"], harness.Phone.Events.Where(e => e.StartsWith("dtmf:")));
    }

    [Fact]
    public async Task A_late_fragment_of_what_the_assistant_said_does_not_leave_it_talking()
    {
        // Output transcription can trail its turn. It used to mark the model as still talking, which stopped every
        // check until the next turn ended.
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        await harness.Bridge.HandleAsync(new GeminiServerMessage { Audio = [new byte[480]], OutputTranscription = "Dzień dobry, jestem asystentem AI" }, start);
        await harness.Bridge.HandleAsync(new GeminiServerMessage { TurnComplete = true }, start.AddSeconds(0.5));
        await harness.Bridge.HandleAsync(new GeminiServerMessage { OutputTranscription = " i dzwonię w sprawie wizyty." }, start.AddSeconds(0.6));
        await Hear(harness, "Halo?", start.AddSeconds(4));
        await harness.Bridge.TickAsync(start.AddSeconds(5.5));
        Assert.Single(Notes(harness));
    }

    // 20 ms of a tone; a voice is imitated by a pitch that changes from frame to frame.
    private static byte[] Tone(double hertz) =>
        MuLaw.Encode(Enumerable.Range(0, 160).Select(index => (short)(6000 * Math.Sin(2 * Math.PI * hertz * index / 8000.0))).ToArray());

    private static async Task Sound(Harness harness, DateTimeOffset from, double seconds, Func<int, double> hertz)
    {
        for (var frame = 0; frame < seconds * 50; frame++)
        {
            await harness.Bridge.OnPhoneAudioAsync(Tone(hertz(frame)), from.AddMilliseconds(frame * 20));
        }
    }

    private static double Voice(int frame) => 200 + frame * 37 % 9 * 150;

    [Fact]
    public async Task A_voice_the_model_did_not_hear_is_answered()
    {
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        await Hear(harness, "Rozmowy są nagrywane. Za chwilę nastąpi połączenie z recepcją.", start);
        await SilentTurn(harness, start.AddSeconds(1));
        await Sound(harness, start.AddSeconds(6), 1.5, Voice);
        await harness.Bridge.TickAsync(start.AddSeconds(9));
        Assert.Empty(Notes(harness));
        await harness.Bridge.TickAsync(start.AddSeconds(10.2));
        Assert.Contains("first sentence", Assert.Single(Notes(harness)));
        // Once per piece of speech.
        await harness.Bridge.TickAsync(start.AddSeconds(20));
        Assert.Single(Notes(harness));
    }

    [Fact]
    public async Task Ringing_long_recordings_and_transcribed_words_are_not_an_unheard_voice()
    {
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        await Sound(harness, start, 1, _ => 425);
        await harness.Bridge.TickAsync(start.AddSeconds(4.5));
        await Sound(harness, start.AddSeconds(5), 1, _ => 425);
        await harness.Bridge.TickAsync(start.AddSeconds(9.5));
        await Sound(harness, start.AddSeconds(10), 9, Voice);
        await harness.Bridge.TickAsync(start.AddSeconds(23));
        await Sound(harness, start.AddSeconds(25), 1.5, Voice);
        await Hear(harness, "Proszę czekać na połączenie.", start.AddSeconds(27.5));
        await harness.Bridge.TickAsync(start.AddSeconds(31));
        Assert.Empty(Notes(harness));
    }

    [Fact]
    public async Task The_first_sentence_is_not_cut_off_by_a_hello_over_it()
    {
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        bool LastIsSilence()
        {
            using var document = JsonDocument.Parse(harness.Gemini.Sent.Last(json => json.Contains("\"audio\"")));
            var pcm = Convert.FromBase64String(document.RootElement.GetProperty("realtimeInput").GetProperty("audio").GetProperty("data").GetString()!);
            return pcm.All(value => value == 0);
        }

        // Two seconds of speech, made at once and played until start + 2.
        await harness.Bridge.HandleAsync(new GeminiServerMessage { Audio = [new byte[96000]], OutputTranscription = "Dzień dobry, jestem asystentem AI." }, start);
        await harness.Bridge.HandleAsync(new GeminiServerMessage { GenerationComplete = true, TurnComplete = true }, start.AddSeconds(0.3));
        await Sound(harness, start.AddSeconds(0.8), 0.5, Voice);
        Assert.True(LastIsSilence());
        Assert.Contains("held back", harness.Bridge.Trace.ToString());
        Assert.DoesNotContain("asystentem", harness.Bridge.Trace.ToString());
        // From then on the other side is heard, also over later replies.
        await Sound(harness, start.AddSeconds(2.1), 0.5, Voice);
        Assert.False(LastIsSilence());
        await harness.Bridge.HandleAsync(new GeminiServerMessage { Audio = [new byte[96000]], OutputTranscription = "Chcę umówić wizytę." }, start.AddSeconds(4));
        await Sound(harness, start.AddSeconds(4.5), 0.5, Voice);
        Assert.False(LastIsSilence());
    }

    [Fact]
    public async Task A_first_sentence_that_was_cut_off_and_not_started_again_gets_a_note()
    {
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        await harness.Bridge.HandleAsync(new GeminiServerMessage { Audio = [new byte[4800]], OutputTranscription = "Dzień dobry, jestem" }, start);
        await harness.Bridge.HandleAsync(new GeminiServerMessage { Interrupted = true, TurnComplete = true }, start.AddSeconds(0.1));
        await Sound(harness, start.AddSeconds(0.1), 0.2, Voice);
        await harness.Bridge.TickAsync(start.AddSeconds(1.2));
        Assert.Empty(Notes(harness));
        await harness.Bridge.TickAsync(start.AddSeconds(2));
        Assert.Contains("was cut off", Assert.Single(Notes(harness)));
        await harness.Bridge.TickAsync(start.AddSeconds(6));
        Assert.Single(Notes(harness));
    }

    [Fact]
    public async Task A_live_person_left_without_an_answer_gets_one()
    {
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        await Hear(harness, "Restauracja Pod Aniołami, w czym mogę pomóc?", start);
        await harness.Bridge.HandleAsync(new GeminiServerMessage
        {
            FunctionCalls = [new GeminiFunctionCall("c1", "report_line", new Dictionary<string, string> { ["kind"] = "human" })]
        }, start.AddSeconds(0.2));
        await SilentTurn(harness, start.AddSeconds(0.3));
        await harness.Bridge.TickAsync(start.AddSeconds(1.5));
        Assert.Empty(Notes(harness));
        await harness.Bridge.TickAsync(start.AddSeconds(2.1));
        Assert.Contains("you have not answered", Assert.Single(Notes(harness)));
        await harness.Bridge.TickAsync(start.AddSeconds(6));
        Assert.Single(Notes(harness));
    }

    [Fact]
    public async Task The_call_out_check_can_be_switched_off()
    {
        await using var harness = await Harness.StartAsync(hailAnswerMs: 0);
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        await Hear(harness, "Halo? Halo?", start);
        await SilentTurn(harness, start.AddSeconds(0.7));
        await harness.Bridge.TickAsync(start.AddSeconds(3));
        Assert.Empty(Notes(harness));
    }

    [Theory]
    [InlineData("Halo? Proszę.", true)]
    [InlineData("Halo? Halo?", true)]
    [InlineData("Halo, czy ktoś tam jest?", true)]
    [InlineData("Rejestracja, słucham.", true)]
    [InlineData("Witamy. Rozmowy są nagrywane. Za chwilę nastąpi połączenie z rejestracją. Czekam, proszę. Halo? Proszę.", true)]
    [InlineData("Алло?", true)]
    [InlineData("HALLO", true)]
    [InlineData("Czekam, proszę.", true)]
    [InlineData("Proszę czekać, wszyscy konsultanci są zajęci.", false)]
    [InlineData("Witamy. Rozmowy są nagrywane. Za chwilę nastąpi połączenie z rejestracją.", false)]
    [InlineData("Hello and welcome to Acme Dental. For appointments, press one.", false)]
    [InlineData("Dziękujemy, że nas słuchasz. Nie rozłączaj się.", false)]
    [InlineData("", false)]
    public void Only_the_last_words_heard_tell_a_call_out(string heard, bool hail)
    {
        Assert.Equal(hail, GeminiCallBridge.HailIn(heard) is not null);
    }

    // Loud sound on the line (full-scale μ-law), as hold music is; 20 ms.
    private static readonly byte[] Music = new byte[160];

    private static Task Hear(Harness harness, string words, DateTimeOffset at) =>
        harness.Bridge.HandleAsync(new GeminiServerMessage { InputTranscription = words }, at);

    /// <summary>The model's turn ends without a sound: it chose to say nothing.</summary>
    private static Task SilentTurn(Harness harness, DateTimeOffset at) =>
        harness.Bridge.HandleAsync(new GeminiServerMessage { TurnComplete = true }, at);

    /// <summary>A short reply of the assistant, made and played to the end.</summary>
    private static async Task Say(Harness harness, string words, DateTimeOffset at)
    {
        await harness.Bridge.HandleAsync(new GeminiServerMessage { Audio = [new byte[480]], OutputTranscription = words }, at);
        await harness.Bridge.HandleAsync(new GeminiServerMessage { GenerationComplete = true, TurnComplete = true }, at.AddSeconds(0.3));
    }

    /// <summary>The notes the bridge sent to the model (not audio, not function results).</summary>
    private static string[] Notes(Harness harness) => harness.Gemini.Sent.Select(RealtimeText).OfType<string>().ToArray();

    private static string? RealtimeText(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.TryGetProperty("realtimeInput", out var input) && input.TryGetProperty("text", out var text)
            ? text.GetString()
            : null;
    }

    private static async Task Eventually(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 100 && !condition(); attempt++)
        {
            await Task.Delay(30);
        }

        Assert.True(condition());
    }

    private sealed class Harness : IAsyncDisposable
    {
        public required GeminiCallBridge Bridge { get; init; }
        public required FakeJournal Journal { get; init; }
        public required FakePhone Phone { get; init; }
        public required FakeGemini Gemini { get; init; }
        public required FakeHangup Hangup { get; init; }
        public ConcurrentBag<string> Partials { get; } = [];

        public static async Task<Harness> StartAsync(bool ready = true, bool failConnect = false, bool languageByUser = true, Func<byte[], CancellationToken, Task<LanguageGuess?>>? detect = null, int? hailAnswerMs = null)
        {
            var call = CallEngineChoiceTests.Call();
            call.LanguageByUser = languageByUser;
            var journal = new FakeJournal(call);
            var phone = new FakePhone();
            var gemini = new FakeGemini();
            var hangup = new FakeHangup();
            Harness? harness = null;
            var bridge = new GeminiCallBridge(call.Id, "MZ1", phone, new GeminiBridgeServices(
                new FakeConnector(gemini, failConnect),
                journal,
                new FakeBrain(),
                hangup,
                new GeminiLiveOptions { ApiKey = "AIzaTestKeyTestKeyTestKey", HailAnswerMs = hailAnswerMs ?? new GeminiLiveOptions().HailAnswerMs },
                // No opening or silence nudges during these tests.
                new CallAgentOptions { OpeningDelayMs = 600_000, SilenceNudgeSeconds = 600 },
                (_, text, _) => { harness?.Partials.Add(text); return Task.CompletedTask; },
                NullLogger.Instance,
                detect));
            harness = new Harness { Bridge = bridge, Journal = journal, Phone = phone, Gemini = gemini, Hangup = hangup };
            bridge.Start();
            if (ready)
            {
                gemini.Push(new GeminiServerMessage { SetupComplete = true });
                await Eventually(() => gemini.Connected && gemini.Received >= 1);
                await Task.Delay(50);
            }

            return harness;
        }

        public ValueTask DisposeAsync() => Bridge.DisposeAsync();
    }

    private sealed class FakePhone : IMediaStreamSink
    {
        private int _mediaBytes;
        public ConcurrentQueue<string> Events { get; } = new();
        public int MediaBytes => _mediaBytes;

        public Task SendAsync(byte[] message, CancellationToken cancellationToken)
        {
            using var document = JsonDocument.Parse(message);
            var root = document.RootElement;
            var name = root.GetProperty("event").GetString()!;
            if (name == "media")
            {
                Interlocked.Add(ref _mediaBytes, Convert.FromBase64String(root.GetProperty("media").GetProperty("payload").GetString()!).Length);
            }
            else if (name == "mark")
            {
                Events.Enqueue("mark:" + root.GetProperty("mark").GetProperty("name").GetString());
            }
            else if (name == "dtmf")
            {
                Events.Enqueue("dtmf:" + root.GetProperty("dtmf").GetProperty("digits").GetString());
            }
            else
            {
                Events.Enqueue(name);
            }

            return Task.CompletedTask;
        }
    }

    private sealed class FakeGemini : IGeminiLiveConnection
    {
        private readonly Channel<GeminiServerMessage?> _incoming = Channel.CreateUnbounded<GeminiServerMessage?>();
        private int _received;
        public ConcurrentQueue<string> Sent { get; } = new();
        public ConcurrentQueue<GeminiSessionSetup> Setups { get; } = new();
        public bool Connected { get; set; }
        public int Received => _received;

        public void Push(GeminiServerMessage? message) => _incoming.Writer.TryWrite(message);

        public Task SendAsync(string json, CancellationToken cancellationToken)
        {
            Sent.Enqueue(json);
            return Task.CompletedTask;
        }

        public async Task<GeminiServerMessage?> ReceiveAsync(CancellationToken cancellationToken)
        {
            var message = await _incoming.Reader.ReadAsync(cancellationToken);
            Interlocked.Increment(ref _received);
            return message;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FakeConnector(FakeGemini gemini, bool fail) : IGeminiLiveConnector
    {
        public Task<IGeminiLiveConnection> ConnectAsync(GeminiSessionSetup setup, CancellationToken cancellationToken)
        {
            if (fail)
            {
                throw new GeminiLiveException("refused");
            }

            gemini.Connected = true;
            gemini.Setups.Enqueue(setup);
            return Task.FromResult<IGeminiLiveConnection>(gemini);
        }
    }

    private sealed class FakeHangup : ICallHangup
    {
        private int _count;
        public int Count => _count;

        public Task HangUpAsync(Guid callId, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _count);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeBrain : ICallBrain
    {
        public Task<AgentDecision> DecideAsync(CallSession call, AgentEvent agentEvent, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("The Gemini engine never asks the text brain to decide.");

        public Task<RemoteAnnotation> AnnotateAsync(CallSession call, string remoteText, bool withSuggestions, CancellationToken cancellationToken) =>
            Task.FromResult(new RemoteAnnotation("ru:" + remoteText, []));

        public Task<string> TranslateAsync(string text, string targetLanguage, CancellationToken cancellationToken) =>
            Task.FromResult("ru:" + text);

        public Task<string?> OpeningAsync(CallSession call, CancellationToken cancellationToken) => Task.FromResult<string?>(null);
    }

    private sealed class FakeJournal(CallSession call) : ICallJournal
    {
        private readonly object _lock = new();
        public List<Line> Lines { get; } = [];
        public List<string> System { get; } = [];
        public string? PendingQuestion { get; private set; }
        public CallPhase Phase { get; private set; } = CallPhase.Connecting;
        public bool Interrupted { get; private set; }

        public Task<CallSession?> GetCallAsync(Guid callId, CancellationToken cancellationToken) => Task.FromResult<CallSession?>(call);

        public Task<TranscriptEntry?> AddRemoteAsync(Guid callId, string text, CancellationToken cancellationToken) =>
            Task.FromResult<TranscriptEntry?>(Add("remote", text));

        public Task AnnotateRemoteAsync(Guid callId, Guid entryId, RemoteAnnotation annotation, bool replaceSuggestions, CancellationToken cancellationToken) =>
            SetTranslationAsync(callId, entryId, annotation.Translation, cancellationToken);

        public Task<TranscriptEntry?> SayAsync(Guid callId, string spokenText, string? translation, string source, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Gemini speaks for itself; nothing may be sent as text to speech.");

        public Task<TranscriptEntry?> RecordSpokenAsync(Guid callId, string spokenText, string source, CancellationToken cancellationToken) =>
            Task.FromResult<TranscriptEntry?>(Add("assistant", spokenText));

        public Task SetTranslationAsync(Guid callId, Guid entryId, string translation, CancellationToken cancellationToken)
        {
            lock (_lock)
            {
                Lines.First(line => line.Id == entryId).Translation = translation;
            }

            return Task.CompletedTask;
        }

        public Task AddSystemAsync(Guid callId, string text, string source, CancellationToken cancellationToken)
        {
            lock (_lock)
            {
                System.Add($"{source}:{text}");
            }

            return Task.CompletedTask;
        }

        public Task SetAgentStateAsync(Guid callId, CallPhase phase, string? pendingQuestion, bool updateQuestion, CancellationToken cancellationToken)
        {
            Phase = phase;
            if (updateQuestion)
            {
                PendingQuestion = pendingQuestion;
            }

            return Task.CompletedTask;
        }

        public Task MarkInterruptedAsync(Guid callId, string? heardText, CancellationToken cancellationToken)
        {
            Interrupted = true;
            return Task.CompletedTask;
        }

        private TranscriptEntry Add(string speaker, string text)
        {
            var entry = new TranscriptEntry { Text = text, Source = speaker, Timestamp = DateTimeOffset.UtcNow };
            lock (_lock)
            {
                Lines.Add(new Line(entry.Id, $"{speaker}:{text}"));
            }

            return entry;
        }

        public sealed class Line(Guid id, string key)
        {
            public Guid Id { get; } = id;
            public string Key { get; } = key;
            public string? Translation { get; set; }
        }
    }
}
