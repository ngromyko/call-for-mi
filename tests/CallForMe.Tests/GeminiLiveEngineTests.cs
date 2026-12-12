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
        Assert.Contains("Put the request itself in it", instruction);
        Assert.Contains("Introduce yourself once", instruction);
        Assert.Contains("never say that you will transfer the call", instruction);
        Assert.Contains("Never skip or hide that you are an AI assistant", instruction);
    }

    [Fact]
    public void Instruction_keeps_the_ai_notice_in_a_first_sentence_worded_by_the_goal_and_answers_a_person_who_calls_out()
    {
        var call = CallEngineChoiceTests.Call();
        // The goal of the real call: it worded the first sentence itself, without the AI notice.
        call.Prompt = "Na początku jest nagrana zapowiedź – milcz, aż odezwie się żywa osoba. W pierwszym zdaniu powiedz, że dzwonisz „w imieniu pacjenta, w sprawie zapisu na wizytę na NFZ”.";
        var instruction = GeminiCallPrompt.Instruction(call, "pl-PL");
        Assert.Contains("first sentence without it", instruction);
        Assert.Contains("A short call-out followed by silence", instruction);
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
    public void The_servers_voice_detection_and_waiting_are_read()
    {
        Assert.Equal(GeminiLiveProtocol.VoiceStarts, Parse("""{"voiceActivity":{"type":"ACTIVITY_START","audioOffset":"1.2s"}}""").VoiceActivity);
        Assert.Equal(GeminiLiveProtocol.VoiceEnds, Parse("""{"voiceActivity":{"type":"ACTIVITY_END"}}""").VoiceActivity);
        Assert.True(Parse("""{"serverContent":{"waitingForInput":true}}""").WaitingForInput);
        Assert.Null(Parse("""{"serverContent":{"turnComplete":true}}""").VoiceActivity);
    }

    [Fact]
    public void The_transcription_is_told_the_language_only_when_the_user_chose_it()
    {
        var call = CallEngineChoiceTests.Call();
        call.Language = "pl-PL";
        call.LanguageByUser = true;
        using var chosen = JsonDocument.Parse(GeminiLiveProtocol.Setup(GeminiCallPrompt.Setup(call, new GeminiLiveOptions())));
        var codes = chosen.RootElement.GetProperty("setup").GetProperty("inputAudioTranscription").GetProperty("languageCodes");
        Assert.Equal(new[] { "pl-PL" }, codes.EnumerateArray().Select(item => item.GetString()).ToArray());

        // A call that may still move to another language: the transcription finds the language by itself.
        call.Language = "auto";
        call.LanguageByUser = false;
        Assert.Null(GeminiCallPrompt.Setup(call, new GeminiLiveOptions()).TranscriptionLanguages);
        Assert.DoesNotContain("languageCodes", GeminiLiveProtocol.Setup(GeminiCallPrompt.Setup(call, new GeminiLiveOptions())));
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
        await Say(harness, "Dzień dobry, asystent AI: chcę zarezerwować stolik.", DateTimeOffset.UtcNow);
        await harness.Bridge.HandleAsync(new GeminiServerMessage
        {
            FunctionCalls = [new GeminiFunctionCall("c1", GeminiCallTools.AskUser, new Dictionary<string, string> { ["question"] = "На какое имя бронь?" })]
        });

        await Eventually(() => harness.Journal.PendingQuestion == "На какое имя бронь?");
        // The answer to the function waits for the end of the turn: the turn said nothing, so the model is to go on
        // and tell the other side that it is checking.
        Assert.DoesNotContain(harness.Gemini.Sent, json => json.Contains("toolResponse"));
        await harness.Bridge.HandleAsync(new GeminiServerMessage { TurnComplete = true });
        Assert.Contains(harness.Gemini.Sent, json => json.Contains("toolResponse") && json.Contains("\"c1\"") && json.Contains("WHEN_IDLE"));

        await harness.Bridge.SendUserMessageAsync("Иван", null, autoPilot: true, CancellationToken.None);
        await Eventually(() => harness.Journal.PendingQuestion is null);
        // Sent as JSON, where non-Latin letters are escaped: compare the decoded text.
        Assert.Contains(harness.Gemini.Sent, json => RealtimeText(json) == "[USER] Иван");
        Assert.Contains(harness.Journal.System, line => line == $"{AgentSources.UserInstruction}:Иван");
    }

    [Fact]
    public async Task While_the_client_is_asked_the_other_side_is_told_to_wait_on_and_is_not_kept_for_good()
    {
        await using var harness = await Harness.StartAsync(silenceSeconds: 7);
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        await Say(harness, "Dzień dobry, asystent AI: chcę zarezerwować stolik.", start);
        await harness.Bridge.HandleAsync(new GeminiServerMessage { InputTranscription = "Na jakie nazwisko?" }, start.AddSeconds(2));
        await harness.Bridge.HandleAsync(new GeminiServerMessage
        {
            FunctionCalls = [new GeminiFunctionCall("c1", GeminiCallTools.AskUser, new Dictionary<string, string> { ["question"] = "На какую фамилию бронь?" })]
        }, start.AddSeconds(3));
        await Say(harness, "Momencik, sprawdzam to z klientem.", start.AddSeconds(3));

        // The line is quiet because we asked them to wait: no "can you hear me?".
        await harness.Bridge.TickAsync(start.AddSeconds(8));
        Assert.Empty(Notes(harness));
        await harness.Bridge.TickAsync(start.AddSeconds(11));
        var first = Assert.Single(Notes(harness));
        Assert.Contains("Your client has not answered yet", first);
        Assert.DoesNotContain("Silence for about", first);

        await harness.Bridge.TickAsync(start.AddSeconds(26));
        Assert.Equal(2, Notes(harness).Length);
        // Nobody waits on a silent line for good: the third time the call is wrapped up without the answer.
        await harness.Bridge.TickAsync(start.AddSeconds(48));
        Assert.Equal(3, Notes(harness).Length);
        Assert.Contains("Your client has not answered for about", Notes(harness)[2]);
        Assert.Contains("end_call", Notes(harness)[2]);
    }

    [Fact]
    public async Task What_the_other_side_says_while_the_client_is_asked_is_not_answered_with_a_promise()
    {
        await using var harness = await Harness.StartAsync(silenceSeconds: 7);
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        await Say(harness, "Dzień dobry, asystent AI: chcę zarezerwować stolik.", start);
        await harness.Bridge.HandleAsync(new GeminiServerMessage
        {
            FunctionCalls = [new GeminiFunctionCall("c1", GeminiCallTools.AskUser, new Dictionary<string, string> { ["question"] = "На какую фамилию бронь?" })]
        }, start.AddSeconds(1));
        await Say(harness, "Momencik, sprawdzam to z klientem.", start.AddSeconds(1));

        // "Fine, I'll wait", and the model rightly says nothing.
        await harness.Bridge.HandleAsync(new GeminiServerMessage { InputTranscription = "Dobrze, czekam." }, start.AddSeconds(3));
        await harness.Bridge.HandleAsync(new GeminiServerMessage { TurnComplete = true }, start.AddSeconds(3.2));
        await harness.Bridge.TickAsync(start.AddSeconds(6));
        var note = Assert.Single(Notes(harness));
        Assert.Contains("while you wait for your client's answer", note);
        Assert.Contains("If they only agreed to wait, stay silent", note);

        // The client answers: from here on, quiet on the line is ordinary silence again.
        await harness.Bridge.SendUserMessageAsync("Ковальский", null, autoPilot: true, CancellationToken.None);
        await Say(harness, "Na nazwisko Kowalski.", start.AddSeconds(8));
        await harness.Bridge.TickAsync(start.AddSeconds(17));
        Assert.Contains("Silence for about 7 seconds", Notes(harness).Last());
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
        // The model believes it said all of it; the line had played none.
        Assert.Contains(harness.Gemini.Sent, json => RealtimeText(json)?.Contains("They heard none of it") == true);
    }

    [Fact]
    public async Task A_reply_cut_off_tells_the_model_and_the_transcript_how_much_of_it_was_heard()
    {
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        // Three seconds of speech arrive at once; the other side talks over it one second in.
        await harness.Bridge.HandleAsync(new GeminiServerMessage { Audio = [new byte[24000 * 2 * 3]], OutputTranscription = "Tak, pasuje nam wtorek o dziesiątej rano, bardzo dziękuję." }, start);
        await harness.Bridge.HandleAsync(new GeminiServerMessage { Interrupted = true }, start.AddSeconds(1));

        await Eventually(() => harness.Journal.Interrupted);
        Assert.Equal("Tak, pasuje nam", harness.Journal.HeardText);
        var note = Assert.Single(Notes(harness));
        Assert.Contains("They heard only this much of it: \"Tak, pasuje nam\"", note);
        Assert.Contains("cut off after 1.0 s of 3.0 s", harness.Bridge.Trace.ToString());
        // The timeline has no words of the call, the note's quote included.
        Assert.DoesNotContain("pasuje", harness.Bridge.Trace.ToString());
    }

    [Fact]
    public async Task A_reply_cut_off_at_its_very_end_needs_no_note()
    {
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        await harness.Bridge.HandleAsync(new GeminiServerMessage { Audio = [new byte[24000 * 2 * 2]], OutputTranscription = "Dobrze, dziękuję bardzo." }, start);
        await harness.Bridge.HandleAsync(new GeminiServerMessage { Interrupted = true }, start.AddSeconds(1.9));

        await Eventually(() => harness.Journal.Interrupted);
        Assert.Null(harness.Journal.HeardText);
        Assert.Empty(Notes(harness));
    }

    [Theory]
    [InlineData("Jeden dwa trzy cztery", 1.0, 4.0, "Jeden")]
    [InlineData("Jeden dwa trzy cztery", 2.2, 4.0, "Jeden dwa")]
    [InlineData("Jeden dwa trzy cztery", 0.0, 4.0, "")]
    [InlineData("Jeden dwa trzy cztery", 3.7, 4.0, null)]
    [InlineData("", 1.0, 4.0, null)]
    [InlineData("Jeden", 1.0, 0.0, null)]
    public void The_heard_part_of_a_reply_ends_at_a_whole_word(string reply, double played, double sent, string? expected) =>
        Assert.Equal(expected, GeminiCallBridge.HeardPart(reply, played, sent));

    [Fact]
    public async Task A_function_in_a_turn_that_spoke_is_answered_silently()
    {
        await using var harness = await Harness.StartAsync();
        await harness.Bridge.HandleAsync(new GeminiServerMessage { Audio = [new byte[480]], OutputTranscription = "Chwileczkę, zapytam klienta." });
        await harness.Bridge.HandleAsync(new GeminiServerMessage
        {
            FunctionCalls = [new GeminiFunctionCall("c1", GeminiCallTools.AskUser, new Dictionary<string, string> { ["question"] = "Какой адрес?" })]
        });
        await harness.Bridge.HandleAsync(new GeminiServerMessage { TurnComplete = true });

        Assert.Contains(harness.Gemini.Sent, json => json.Contains("\"c1\"") && json.Contains("SILENT"));
        Assert.DoesNotContain(harness.Gemini.Sent, json => json.Contains("WHEN_IDLE"));
    }

    [Fact]
    public async Task Hold_reported_without_a_word_is_answered_silently()
    {
        await using var harness = await Harness.StartAsync();
        await harness.Bridge.HandleAsync(new GeminiServerMessage
        {
            FunctionCalls = [new GeminiFunctionCall("c1", "report_line", new Dictionary<string, string> { ["kind"] = "hold" })]
        });
        await harness.Bridge.HandleAsync(new GeminiServerMessage { TurnComplete = true });

        Assert.Contains(harness.Gemini.Sent, json => json.Contains("\"c1\"") && json.Contains("SILENT"));
    }

    [Fact]
    public async Task A_menu_that_wants_a_code_is_not_spoken_to()
    {
        await using var harness = await Harness.StartAsync();
        await harness.Bridge.HandleAsync(new GeminiServerMessage
        {
            FunctionCalls =
            [
                new GeminiFunctionCall("c1", "report_line", new Dictionary<string, string> { ["kind"] = "ivr" }),
                new GeminiFunctionCall("c2", GeminiCallTools.RequestSecretCode, new Dictionary<string, string> { ["what"] = "PIN" })
            ]
        });
        await harness.Bridge.HandleAsync(new GeminiServerMessage { TurnComplete = true });

        Assert.Equal(2, harness.Gemini.Sent.Count(json => json.Contains("toolResponse") && json.Contains("SILENT")));
        Assert.DoesNotContain(harness.Gemini.Sent, json => json.Contains("WHEN_IDLE"));
    }

    [Fact]
    public async Task A_reply_stopped_by_a_message_of_ours_is_not_called_talked_over()
    {
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        // The server reports voices on this line, and none is speaking now.
        await harness.Bridge.HandleAsync(new GeminiServerMessage { VoiceActivity = GeminiLiveProtocol.VoiceStarts }, start);
        await harness.Bridge.HandleAsync(new GeminiServerMessage { VoiceActivity = GeminiLiveProtocol.VoiceEnds }, start.AddSeconds(1));
        await harness.Bridge.HandleAsync(new GeminiServerMessage { Audio = [new byte[24000 * 2 * 3]], OutputTranscription = "Chwileczkę, już sprawdzam to u mojego klienta." }, start.AddSeconds(2));
        await harness.Bridge.SendUserMessageAsync("Скажи, что в пятницу", null, autoPilot: true, CancellationToken.None);
        await harness.Bridge.HandleAsync(new GeminiServerMessage { Interrupted = true }, start.AddSeconds(3));

        var note = Notes(harness)[^1];
        Assert.Contains("The message above stopped your last reply", note);
        Assert.DoesNotContain("talked over", note);
        Assert.Contains("by a message to the model", harness.Bridge.Trace.ToString());
        // Nobody on the line said anything: no "you have not answered" follows.
        await harness.Bridge.TickAsync(start.AddSeconds(8));
        Assert.DoesNotContain(Notes(harness), text => text.Contains("you have not answered"));
    }

    [Fact]
    public async Task Music_the_model_did_not_report_as_hold_is_not_silence()
    {
        await using var harness = await Harness.StartAsync(silenceSeconds: 7);
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        await Say(harness, "Dzień dobry, asystent AI: chcę zapytać o lek.", start);
        // "One moment" by the server's voice detection, then music, which it does not report at all.
        await harness.Bridge.HandleAsync(new GeminiServerMessage { VoiceActivity = GeminiLiveProtocol.VoiceStarts }, start.AddSeconds(1));
        await harness.Bridge.HandleAsync(new GeminiServerMessage { VoiceActivity = GeminiLiveProtocol.VoiceEnds }, start.AddSeconds(2));
        for (var frame = 0; frame < 20 * 50; frame++)
        {
            await harness.Bridge.OnPhoneAudioAsync(Music, start.AddSeconds(2).AddMilliseconds(frame * 20));
        }

        await harness.Bridge.TickAsync(start.AddSeconds(12));
        await harness.Bridge.TickAsync(start.AddSeconds(21));
        Assert.Empty(Notes(harness));
        // The music stops and nothing follows: now it is silence.
        await harness.Bridge.TickAsync(start.AddSeconds(30));
        Assert.Contains("Silence for about 7 seconds", Assert.Single(Notes(harness)));
    }

    [Fact]
    public async Task An_announcement_over_hold_music_gets_no_note()
    {
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        await Say(harness, "Dzień dobry, asystent AI: chcę zapytać o lek.", start);
        await harness.Bridge.HandleAsync(new GeminiServerMessage
        {
            FunctionCalls = [new GeminiFunctionCall("c1", "report_line", new Dictionary<string, string> { ["kind"] = "hold" })]
        }, start.AddSeconds(1));
        await harness.Bridge.HandleAsync(new GeminiServerMessage { TurnComplete = true }, start.AddSeconds(1));
        await harness.Bridge.HandleAsync(new GeminiServerMessage { VoiceActivity = GeminiLiveProtocol.VoiceStarts }, start.AddSeconds(2));
        await Hear(harness, "Państwa połączenie jest dla nas ważne.", start.AddSeconds(3));
        await harness.Bridge.HandleAsync(new GeminiServerMessage { VoiceActivity = GeminiLiveProtocol.VoiceEnds }, start.AddSeconds(4));
        for (var frame = 0; frame < 8 * 50; frame++)
        {
            await harness.Bridge.OnPhoneAudioAsync(Music, start.AddSeconds(2).AddMilliseconds(frame * 20));
        }

        await harness.Bridge.TickAsync(start.AddSeconds(9.9));
        Assert.Empty(Notes(harness));
    }

    [Fact]
    public async Task A_function_called_after_its_turn_ended_is_still_answered()
    {
        await using var harness = await Harness.StartAsync();
        await harness.Bridge.HandleAsync(new GeminiServerMessage
        {
            FunctionCalls = [new GeminiFunctionCall("c1", "report_line", new Dictionary<string, string> { ["kind"] = "ivr" })]
        });
        await harness.Bridge.TickAsync(DateTimeOffset.UtcNow.AddSeconds(1));
        Assert.DoesNotContain(harness.Gemini.Sent, json => json.Contains("toolResponse"));
        await harness.Bridge.TickAsync(DateTimeOffset.UtcNow.AddSeconds(3));
        Assert.Contains(harness.Gemini.Sent, json => json.Contains("toolResponse") && json.Contains("\"c1\""));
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
    public async Task A_voicemail_message_spoken_over_by_the_beep_is_played_to_the_end()
    {
        await using var harness = await Harness.StartAsync();
        // Three seconds of message, and end_call with it, as the model does.
        await harness.Bridge.HandleAsync(new GeminiServerMessage
        {
            Audio = [Pcm16.ToBytes(new short[24000 * 3])],
            OutputTranscription = "Dzień dobry, asystent AI w imieniu doktora Kowalskiego, w sprawie oferty."
        });
        await harness.Bridge.HandleAsync(new GeminiServerMessage
        {
            FunctionCalls = [new GeminiFunctionCall("c4", GeminiCallTools.EndCall, new Dictionary<string, string> { ["reason"] = "voicemail" })]
        });
        await harness.Bridge.HandleAsync(new GeminiServerMessage { Interrupted = true });

        // Nothing queued is dropped, the line is not marked as cut, and the call ends once it has all been played.
        Assert.DoesNotContain("clear", harness.Phone.Events);
        Assert.Contains("mark:hangup", harness.Phone.Events);
        Assert.Contains("played to the end", harness.Bridge.Trace.ToString());
        Assert.DoesNotContain(Notes(harness), note => note.Contains("talked over"));
        Assert.False(harness.Journal.Interrupted);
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

    // However the frames fall on the clock: the line's 20 ms and ours are never in step.
    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(7)]
    [InlineData(10)]
    [InlineData(13)]
    [InlineData(17)]
    public async Task The_assistants_own_voice_coming_back_on_the_line_does_not_reach_the_model(int offsetMs)
    {
        await using var harness = await Harness.StartAsync();
        var soon = DateTimeOffset.UtcNow.AddSeconds(5);
        var start = new DateTimeOffset(soon.UtcTicks / TimeSpan.TicksPerSecond * TimeSpan.TicksPerSecond, TimeSpan.Zero).AddMilliseconds(offsetMs);
        var random = new Random(7);
        // 20 ms of speech-like sound from Gemini (24 kHz): noise that rises and falls like syllables of uneven
        // length and loudness (an even beat would fit at several delays at once, as speech never does).
        var syllables = EchoGuardTests.Syllables(7, 450);
        byte[] Speech(int frame) => Pcm16.ToBytes(Enumerable.Range(0, 480)
            .Select(_ => (short)((random.NextDouble() * 2 - 1) * 20000 * syllables[frame])).ToArray());
        // What the line returns at a frame: what it played 240 ms before, at a third of the level. The line plays
        // frames 0-199 (the first sentence) and 250-449 (a later reply), and nothing in between.
        byte[] Returned(int frame)
        {
            var source = frame - 12;
            var index = source is >= 0 and < 200 ? source : source is >= 250 and < 450 ? source - 50 : -1;
            short[] played;
            lock (harness.Phone.Played)
            {
                played = MuLaw.Decode(harness.Phone.Played.Skip(Math.Max(index, 0) * 160).Take(index < 0 ? 0 : 160).ToArray());
            }

            return MuLaw.Encode(Enumerable.Range(0, 160).Select(index => (short)(index < played.Length ? played[index] * 0.35 : 0)).ToArray());
        }

        bool Silent(string json)
        {
            using var document = JsonDocument.Parse(json);
            return Convert.FromBase64String(document.RootElement.GetProperty("realtimeInput").GetProperty("audio").GetProperty("data").GetString()!).All(value => value == 0);
        }

        var sent = 0;
        int OnTheLine()
        {
            lock (harness.Phone.Played)
            {
                return harness.Phone.Played.Count;
            }
        }

        async Task Reply(int from, int frames, string words)
        {
            for (var frame = from; frame < from + frames + 30; frame++)
            {
                var at = start.AddMilliseconds(frame * 20);
                if (frame < from + frames)
                {
                    await harness.Bridge.HandleAsync(new GeminiServerMessage { Audio = [Speech(frame)], OutputTranscription = frame == from ? words : null }, at);
                    // The phone gets it on another thread: wait, so that what comes back is the same on every run.
                    sent++;
                    await Eventually(() => OnTheLine() >= sent * 160);
                }
                else if (frame == from + frames)
                {
                    await harness.Bridge.HandleAsync(new GeminiServerMessage { GenerationComplete = true, TurnComplete = true }, at);
                }

                await harness.Bridge.OnPhoneAudioAsync(Returned(frame), at);
            }
        }

        // The first sentence: by its end the echo is known, and what came back over it is not passed on as speech.
        await Reply(0, 200, "Dzień dobry, asystent AI: chciałbym umówić wizytę.");
        Assert.Contains("line: returns the assistant's own voice", harness.Bridge.Trace.ToString());
        Assert.True(harness.Bridge.Trace.ToString().Contains("the assistant's own voice came back over the first sentence") ||
                    harness.Bridge.Trace.ToString().Contains("is not passed on"), harness.Bridge.Trace.ToString());

        // A later reply: nothing of its echo reaches Gemini, and the line counts as quiet.
        var before = harness.Gemini.Sent.Count();
        await Reply(250, 200, "Pasuje mi wtorek o dziesiątej.");
        var leaked = harness.Gemini.Sent.Skip(before).Where(json => json.Contains("\"audio\"")).Select((json, index) => Silent(json) ? -1 : index).Where(index => index >= 0).ToList();
        Assert.True(leaked.Count == 0, $"frames of echo that reached the model: {string.Join(",", leaked)}\n{harness.Bridge.Trace}");
        // (The first second and a half of the call, before the echo was recognised, did count as sound.)
        var trace = harness.Bridge.Trace.ToString();
        Assert.DoesNotContain("line: sound", trace[trace.IndexOf("turn over", StringComparison.Ordinal)..]);

        // The other side answers afterwards: heard as ever.
        await Sound(harness, start.AddMilliseconds(490 * 20), 0.5, Voice);
        Assert.False(Silent(harness.Gemini.Sent.Last(json => json.Contains("\"audio\""))));
    }

    [Fact]
    public async Task Speech_the_server_holds_open_over_a_quiet_line_is_ended_by_telling_it_the_audio_paused()
    {
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        // "Hello?", and the server hears speech; then only quiet talk in the room behind, under the sound level.
        await harness.Bridge.HandleAsync(new GeminiServerMessage { VoiceActivity = GeminiLiveProtocol.VoiceStarts }, start.AddSeconds(0.1));
        await Sound(harness, start, 0.4, Voice);
        var quiet = MuLaw.Encode(Enumerable.Range(0, 160).Select(index => (short)(index % 2 == 0 ? 120 : -120)).ToArray());
        for (var frame = 0; frame < 40; frame++)
        {
            await harness.Bridge.OnPhoneAudioAsync(quiet, start.AddSeconds(0.4).AddMilliseconds(frame * 20));
        }

        Assert.DoesNotContain(harness.Gemini.Sent, json => json.Contains("audioStreamEnd"));
        for (var frame = 40; frame < 100; frame++)
        {
            await harness.Bridge.OnPhoneAudioAsync(quiet, start.AddSeconds(0.4).AddMilliseconds(frame * 20));
        }

        // Once, after a second of quiet, and the audio goes on.
        Assert.Single(harness.Gemini.Sent, json => json.Contains("audioStreamEnd"));
        Assert.Contains("told it the audio has paused", harness.Bridge.Trace.ToString());
        var after = harness.Gemini.Sent.ToList().FindLastIndex(json => json.Contains("audioStreamEnd"));
        Assert.Contains(harness.Gemini.Sent.Skip(after + 1), json => json.Contains("\"audio\""));
    }

    [Fact]
    public async Task Someone_who_keeps_talking_is_not_told_off_as_paused()
    {
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        await harness.Bridge.HandleAsync(new GeminiServerMessage { VoiceActivity = GeminiLiveProtocol.VoiceStarts }, start.AddSeconds(0.1));
        // Four seconds of speech with short breaths between words, and a server that ends it in its own time.
        for (var word = 0; word < 8; word++)
        {
            await Sound(harness, start.AddSeconds(word * 0.5), 0.3, Voice);
            await Sound(harness, start.AddSeconds(word * 0.5 + 0.3), 0.2, _ => 0);
        }

        await harness.Bridge.HandleAsync(new GeminiServerMessage { VoiceActivity = GeminiLiveProtocol.VoiceEnds }, start.AddSeconds(4.5));
        await Sound(harness, start.AddSeconds(4.5), 2, _ => 0);
        Assert.DoesNotContain(harness.Gemini.Sent, json => json.Contains("audioStreamEnd"));
    }

    [Fact]
    public async Task Music_is_not_checked_for_a_language()
    {
        var probes = 0;
        await using var harness = await Harness.StartAsync(languageByUser: false,
            detect: (_, _) => { Interlocked.Increment(ref probes); return Task.FromResult<LanguageGuess?>(new LanguageGuess("en-US", true)); });
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        // The server reports voices on this line; then ten seconds of music, which it does not call speech.
        await harness.Bridge.HandleAsync(new GeminiServerMessage { VoiceActivity = GeminiLiveProtocol.VoiceStarts }, start);
        await harness.Bridge.HandleAsync(new GeminiServerMessage { VoiceActivity = GeminiLiveProtocol.VoiceEnds }, start.AddSeconds(0.2));
        for (var frame = 0; frame < 500; frame++)
        {
            await harness.Bridge.OnPhoneAudioAsync(Music, start.AddSeconds(1).AddMilliseconds(frame * 20));
        }

        await Task.Delay(200);
        Assert.Equal(0, probes);
        // A voice over it is checked.
        await harness.Bridge.HandleAsync(new GeminiServerMessage { VoiceActivity = GeminiLiveProtocol.VoiceStarts }, start.AddSeconds(11));
        for (var frame = 0; frame < 250; frame++)
        {
            await harness.Bridge.OnPhoneAudioAsync(Music, start.AddSeconds(11).AddMilliseconds(frame * 20));
        }

        await Eventually(() => probes == 1);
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
    public async Task Words_left_without_an_answer_get_one_note_each()
    {
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        // A recording of seven seconds: too long for a person who waits.
        await Sound(harness, start, 7, Voice);
        await Hear(harness, "Rozmowy są nagrywane. Za chwilę nastąpi połączenie z rejestracją.", start.AddSeconds(8));
        await harness.Bridge.TickAsync(start.AddSeconds(11));
        Assert.Empty(Notes(harness));

        await Sound(harness, start.AddSeconds(15), 0.6, Voice);
        await Hear(harness, "Czekam, proszę.", start.AddSeconds(16.5));
        await harness.Bridge.TickAsync(start.AddSeconds(18));
        Assert.Empty(Notes(harness));
        await harness.Bridge.TickAsync(start.AddSeconds(18.6));
        Assert.Contains("you have not answered", Assert.Single(Notes(harness)));
        await harness.Bridge.TickAsync(start.AddSeconds(25));
        Assert.Single(Notes(harness));

        await Hear(harness, "Halo?", start.AddSeconds(26));
        await harness.Bridge.TickAsync(start.AddSeconds(28.1));
        Assert.Equal(2, Notes(harness).Length);
    }

    [Fact]
    public async Task An_empty_line_is_left_after_two_checks()
    {
        await using var harness = await Harness.StartAsync(silenceSeconds: 10);
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        await Say(harness, "Dzień dobry, asystent AI.", start);
        await harness.Bridge.TickAsync(start.AddSeconds(15));
        Assert.DoesNotContain("last check", Assert.Single(Notes(harness)));
        await harness.Bridge.TickAsync(start.AddSeconds(26));
        Assert.Contains("last check", Notes(harness)[^1]);
    }

    [Fact]
    public async Task A_person_the_model_only_reported_is_answered_at_once()
    {
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        await Sound(harness, start, 0.3, Voice);
        await Hear(harness, "Halo.", start.AddSeconds(1.5));
        await harness.Bridge.HandleAsync(new GeminiServerMessage
        {
            FunctionCalls = [new GeminiFunctionCall("c1", "report_line", new Dictionary<string, string> { ["kind"] = "human" })]
        }, start.AddSeconds(1.6));
        await harness.Bridge.HandleAsync(new GeminiServerMessage { TurnComplete = true }, start.AddSeconds(1.6));
        // The turn held only the function: its answer lets the model go on and speak, with no second prompt on top.
        Assert.Contains(harness.Gemini.Sent, json => json.Contains("\"c1\"") && json.Contains("WHEN_IDLE") && json.Contains("answer them now"));
        await harness.Bridge.TickAsync(start.AddSeconds(2.2));
        Assert.Empty(Notes(harness));
        // Still nothing two seconds after the words: now it is told.
        await harness.Bridge.TickAsync(start.AddSeconds(3.6));
        Assert.Contains("you have not answered", Assert.Single(Notes(harness)));
    }

    [Fact]
    public async Task A_turn_without_a_word_or_a_function_is_asked_for_an_answer_after_half_a_second()
    {
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        await Say(harness, "Dzień dobry, asystent AI: chcę umówić wizytę.", start);
        await Hear(harness, "Tak?", start.AddSeconds(2));
        await SilentTurn(harness, start.AddSeconds(2.1));
        await harness.Bridge.TickAsync(start.AddSeconds(2.3));
        Assert.Empty(Notes(harness));
        await harness.Bridge.TickAsync(start.AddSeconds(2.6));
        var note = Assert.Single(Notes(harness));
        // The first sentence is out: the note must not bring the introduction back.
        Assert.Contains("do not introduce yourself again", note);
    }

    [Fact]
    public async Task Before_the_first_sentence_the_note_asks_for_it()
    {
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        await Hear(harness, "Halo?", start);
        await harness.Bridge.TickAsync(start.AddSeconds(2.1));
        Assert.Contains("starting with your first sentence", Assert.Single(Notes(harness)));
    }

    [Fact]
    public async Task On_a_noisy_line_the_servers_voice_detection_decides_when_the_other_side_is_done()
    {
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        await Say(harness, "Dzień dobry, asystent AI: chcę zamówić pizzę.", start);
        await harness.Bridge.HandleAsync(new GeminiServerMessage { VoiceActivity = GeminiLiveProtocol.VoiceStarts }, start.AddSeconds(1));
        await Hear(harness, "Na jaki adres?", start.AddSeconds(2));
        // The line never goes quiet: by its level the other side would be talking for ever.
        await Sound(harness, start.AddSeconds(1), 6, Voice);
        await harness.Bridge.TickAsync(start.AddSeconds(5));
        Assert.Empty(Notes(harness));
        await harness.Bridge.HandleAsync(new GeminiServerMessage { VoiceActivity = GeminiLiveProtocol.VoiceEnds }, start.AddSeconds(5));
        await harness.Bridge.TickAsync(start.AddSeconds(6.5));
        Assert.Empty(Notes(harness));
        await harness.Bridge.TickAsync(start.AddSeconds(7.1));
        Assert.Contains("you have not answered", Assert.Single(Notes(harness)));
        Assert.Contains("gemini hears: speech ends", harness.Bridge.Trace.ToString());
    }

    [Fact]
    public async Task A_short_sound_that_gave_no_words_makes_the_assistant_go_on()
    {
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        await Say(harness, "Dzień dobry, asystent AI: chcę sprawdzić dostępność butów.", start);
        // "Mhm": a third of a second of sound, which the server neither reports as speech nor transcribes.
        await Sound(harness, start.AddSeconds(1), 0.3, Voice);
        await harness.Bridge.TickAsync(start.AddSeconds(2.5));
        Assert.Empty(Notes(harness));
        await harness.Bridge.TickAsync(start.AddSeconds(3.4));
        Assert.Contains("short sound", Assert.Single(Notes(harness)));
        await harness.Bridge.TickAsync(start.AddSeconds(4));
        Assert.Single(Notes(harness));
    }

    [Fact]
    public async Task A_short_sound_that_did_give_words_gets_only_the_usual_note()
    {
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        await Say(harness, "Dzień dobry, asystent AI: chcę sprawdzić dostępność butów.", start);
        await Sound(harness, start.AddSeconds(1), 0.3, Voice);
        await Hear(harness, "Tak?", start.AddSeconds(1.5));
        await harness.Bridge.TickAsync(start.AddSeconds(3.6));
        Assert.Contains("you have not answered", Assert.Single(Notes(harness)));
    }

    [Fact]
    public async Task What_is_said_as_the_first_sentence_ends_reaches_the_model_afterwards()
    {
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        await harness.Bridge.HandleAsync(new GeminiServerMessage { Audio = [new byte[96000]], OutputTranscription = "Dzień dobry, jestem asystentem AI." }, start);
        await harness.Bridge.HandleAsync(new GeminiServerMessage { GenerationComplete = true, TurnComplete = true }, start.AddSeconds(0.3));
        // A question over the second half of the sentence, which plays until start + 2.
        await Sound(harness, start.AddSeconds(1.2), 0.6, Voice);
        var before = harness.Gemini.Sent.Count(json => json.Contains("\"audio\""));
        await harness.Bridge.OnPhoneAudioAsync(Enumerable.Repeat((byte)0xFF, 160).ToArray(), start.AddSeconds(2.1));
        // The held 0.6 s in one message, then the frame that just came.
        Assert.Equal(before + 2, harness.Gemini.Sent.Count(json => json.Contains("\"audio\"")));
        Assert.Contains("0.6 s said over the first sentence go to the model", harness.Bridge.Trace.ToString());
    }

    [Fact]
    public async Task A_hello_early_in_the_first_sentence_is_not_passed_on_once_they_listened_to_the_rest()
    {
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        // Six seconds of first sentence; "Halo?" in its first second, then they listen.
        await harness.Bridge.HandleAsync(new GeminiServerMessage { Audio = [new byte[24000 * 2 * 6]], OutputTranscription = "Dzień dobry, asystent AI: chciałbym zapisać pacjenta do stomatologa." }, start);
        await harness.Bridge.HandleAsync(new GeminiServerMessage { GenerationComplete = true, TurnComplete = true }, start.AddSeconds(0.3));
        await Sound(harness, start.AddSeconds(0.5), 0.5, Voice);
        var before = harness.Gemini.Sent.Count(json => json.Contains("\"audio\""));
        await harness.Bridge.OnPhoneAudioAsync(Enumerable.Repeat((byte)0xFF, 160).ToArray(), start.AddSeconds(6.1));
        Assert.Equal(before + 1, harness.Gemini.Sent.Count(json => json.Contains("\"audio\"")));
        Assert.Contains("is not passed on", harness.Bridge.Trace.ToString());
    }

    [Fact]
    public async Task The_assistant_speaking_to_whoever_picked_up_makes_it_a_conversation()
    {
        await using var harness = await Harness.StartAsync();
        Assert.Equal(CallPhase.Connecting, harness.Journal.Phase);
        await Say(harness, "Dzień dobry, asystent AI: chcę umówić wizytę.", DateTimeOffset.UtcNow);
        await Eventually(() => harness.Journal.Phase == CallPhase.Talking);
    }

    [Theory]
    [InlineData(LineEnd.Stopped, AgentSources.RemoteHangup)]
    [InlineData(LineEnd.Lost, AgentSources.LineLost)]
    [InlineData(LineEnd.ServerStopping, AgentSources.ServiceRestart)]
    public async Task The_transcript_says_how_the_line_went_away(LineEnd lineEnd, string source)
    {
        var harness = await Harness.StartAsync();
        harness.Journal.Call.TestMode = null;
        harness.Bridge.LineEnd = lineEnd;
        await harness.Bridge.DisposeAsync();

        Assert.Contains(harness.Journal.System, line => line.StartsWith(source + ":", StringComparison.Ordinal));
        Assert.Contains("line closed:", harness.Bridge.Trace.ToString());
    }

    [Fact]
    public async Task Phone_audio_can_go_to_gemini_at_the_lines_own_rate()
    {
        await using var harness = await Harness.StartAsync(inputRate: 8000);
        await harness.Bridge.OnPhoneAudioAsync(Enumerable.Repeat((byte)0xFF, 160).ToArray());
        using var document = JsonDocument.Parse(harness.Gemini.Sent.First(json => json.Contains("audio/pcm;rate=8000")));
        Assert.Equal(320, Convert.FromBase64String(document.RootElement.GetProperty("realtimeInput").GetProperty("audio").GetProperty("data").GetString()!).Length);
    }

    [Fact]
    public async Task Words_the_assistant_answers_get_no_note()
    {
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        await Hear(harness, "Halo?", start);
        await Say(harness, "Dzień dobry, tu asystent AI.", start.AddSeconds(1));
        await harness.Bridge.TickAsync(start.AddSeconds(5));
        Assert.Empty(Notes(harness));
    }

    [Fact]
    public async Task A_reply_that_was_cut_off_and_not_started_again_gets_a_note()
    {
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        await harness.Bridge.HandleAsync(new GeminiServerMessage { Audio = [new byte[4800]], OutputTranscription = "Dzień dobry, tu" }, start);
        await harness.Bridge.HandleAsync(new GeminiServerMessage { Interrupted = true, TurnComplete = true }, start.AddSeconds(0.1));
        await Sound(harness, start.AddSeconds(0.2), 0.4, Voice);
        await harness.Bridge.TickAsync(start.AddSeconds(2));
        Assert.Empty(Notes(harness));
        await harness.Bridge.TickAsync(start.AddSeconds(3));
        Assert.Single(Notes(harness));
    }

    [Fact]
    public async Task A_menu_gets_no_note()
    {
        await using var harness = await Harness.StartAsync();
        var start = DateTimeOffset.UtcNow.AddSeconds(5);
        await harness.Bridge.HandleAsync(new GeminiServerMessage
        {
            FunctionCalls = [new GeminiFunctionCall("c1", "report_line", new Dictionary<string, string> { ["kind"] = "ivr" })]
        }, start);
        await Hear(harness, "Aby umówić wizytę, naciśnij jeden.", start.AddSeconds(1));
        await harness.Bridge.TickAsync(start.AddSeconds(4));
        Assert.Empty(Notes(harness));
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
        await harness.Bridge.TickAsync(start.AddSeconds(6.1));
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

        public static async Task<Harness> StartAsync(bool ready = true, bool failConnect = false, bool languageByUser = true, Func<byte[], CancellationToken, Task<LanguageGuess?>>? detect = null, int silenceSeconds = 600, int inputRate = 16000)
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
                new GeminiLiveOptions { ApiKey = "AIzaTestKeyTestKeyTestKey", InputSampleRate = inputRate },
                // No opening or silence nudges during these tests.
                new CallAgentOptions { OpeningDelayMs = 600_000, SilenceNudgeSeconds = silenceSeconds },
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
        /// <summary>Everything played to the line, as μ-law.</summary>
        public List<byte> Played { get; } = [];

        public Task SendAsync(byte[] message, CancellationToken cancellationToken)
        {
            using var document = JsonDocument.Parse(message);
            var root = document.RootElement;
            var name = root.GetProperty("event").GetString()!;
            if (name == "media")
            {
                var payload = Convert.FromBase64String(root.GetProperty("media").GetProperty("payload").GetString()!);
                Interlocked.Add(ref _mediaBytes, payload.Length);
                lock (Played)
                {
                    Played.AddRange(payload);
                }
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
        public string? HeardText { get; private set; }
        public CallSession Call => call;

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
            HeardText = heardText;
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
