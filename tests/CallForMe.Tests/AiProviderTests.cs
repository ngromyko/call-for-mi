using System.Net;
using Xunit;
using System.Text;
using System.Text.Json;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CallForMe.Tests;

public class AiProviderTests
{
    [Fact]
    public async Task Claude_provider_sends_a_structured_messages_request_and_reads_the_decision()
    {
        var handler = new RecordingHandler("""
            {"id":"msg_1","type":"message","role":"assistant","model":"claude-haiku-5-5",
             "content":[{"type":"text","text":"{\"remoteKind\":\"hold\",\"action\":\"wait\",\"say\":\"\",\"digits\":\"\",\"askUser\":\"\"}"}],
             "stop_reason":"end_turn","stop_sequence":null,
             "usage":{"input_tokens":10,"output_tokens":5}}
            """);
        var options = new AiOptions { Enabled = true, ApiKey = "sk-ant-test" };
        options.Normalize();
        var service = new AiConversationService(new HttpClient(handler), new StaticOptions(options), NullLogger<AiConversationService>.Instance);

        var decision = await service.DecideAsync(
            new CallSession { PhoneNumber = "+15550100", Prompt = "Book a table", Language = "en-US", UserLanguage = "ru" },
            new AgentEvent(AgentEventKind.RemoteSpeech),
            CancellationToken.None);

        Assert.Equal(AgentAction.Wait, decision.Action);
        Assert.Equal(RemoteKind.Hold, decision.Kind);

        Assert.Equal(AiOptions.Anthropic, options.Provider);
        Assert.EndsWith("/v1/messages", handler.Uri!.AbsolutePath);
        Assert.True(handler.Headers!.Contains("x-api-key: sk-ant-test", StringComparison.OrdinalIgnoreCase) || handler.Headers.Contains("Authorization: Bearer sk-ant-test"), "the configured key was not sent");
        using var body = JsonDocument.Parse(handler.Body!);
        var root = body.RootElement;
        Assert.Equal("claude-haiku-5-5", root.GetProperty("model").GetString());
        Assert.Contains("Book a table", root.GetProperty("system").ToString());
        Assert.Equal("disabled", root.GetProperty("thinking").GetProperty("type").GetString());
        var output = root.GetProperty("output_config");
        Assert.Equal("low", output.GetProperty("effort").GetString());
        Assert.Equal("json_schema", output.GetProperty("format").GetProperty("type").GetString());
        Assert.Equal("object", output.GetProperty("format").GetProperty("schema").GetProperty("type").GetString());
    }

    [Fact]
    public void Provider_model_and_endpoint_are_filled_in_from_the_key()
    {
        var openAi = new AiOptions { ApiKey = "sk-proj-123" };
        openAi.Normalize();
        Assert.Equal(AiOptions.OpenAi, openAi.Provider);
        Assert.Equal(AiOptions.DefaultOpenAiModel, openAi.Model);
        Assert.Equal("https://api.openai.com/v1", openAi.BaseUrl);

        var claude = new AiOptions { Provider = "Claude", ApiKey = "sk-ant-1", Model = "gpt-5.4-mini", BaseUrl = "https://api.openai.com/v1" };
        claude.Normalize();
        Assert.True(claude.IsAnthropic);
        Assert.Equal(AiOptions.DefaultAnthropicModel, claude.Model);
        Assert.Equal("", claude.BaseUrl);
    }

    private sealed class StaticOptions(AiOptions value) : IOptionsMonitor<AiOptions>
    {
        public AiOptions CurrentValue => value;
        public AiOptions Get(string? name) => value;
        public IDisposable? OnChange(Action<AiOptions, string?> listener) => null;
    }

    private sealed class RecordingHandler(string responseJson) : HttpMessageHandler
    {
        public Uri? Uri { get; private set; }
        public string? Body { get; private set; }
        public string? Headers { get; private set; }
        public string? ApiKeyHeader { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Uri = request.RequestUri;
            Headers = request.Headers.ToString();
            ApiKeyHeader = request.Headers.TryGetValues("x-api-key", out var values) ? values.FirstOrDefault() : null;
            Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseJson, Encoding.UTF8, "application/json")
            };
        }
    }
}

public class TwimlTests
{
    [Fact]
    public void Relay_filters_echo_by_default_and_turn_detection_is_opt_in()
    {
        var call = new CallForMe.Api.Models.CallSession { PhoneNumber = "+48123456789", Prompt = "x", Language = "pl-PL" };
        var options = new CallForMe.Api.Options.TwilioOptions { PublicBaseUrl = "https://example.test" };

        var plain = CallForMe.Api.Services.TwimlFactory.CreateConversationRelay(call, options);
        Assert.Contains("echoPromptFiltering=\"true\"", plain);
        Assert.DoesNotContain("turnDetection", plain);

        options.TurnDetection = true;
        options.EchoPromptFiltering = false;
        var tuned = CallForMe.Api.Services.TwimlFactory.CreateConversationRelay(call, options);
        Assert.Contains("turnDetection=\"true\"", tuned);
        Assert.DoesNotContain("echoPromptFiltering", tuned);
    }

    [Theory]
    [InlineData("ru-RU", true)]
    [InlineData("en-US", true)]
    [InlineData("de-DE", true)]
    [InlineData("pl-PL", false)]
    [InlineData("uk-UA", false)]
    [InlineData("cs-CZ", false)]
    public void Flux_is_used_only_for_languages_it_supports(string language, bool flux)
    {
        var call = new CallForMe.Api.Models.CallSession { PhoneNumber = "+48123456789", Prompt = "x", Language = language };
        var options = new CallForMe.Api.Options.TwilioOptions { PublicBaseUrl = "https://example.test" };

        var twiml = CallForMe.Api.Services.TwimlFactory.CreateConversationRelay(call, options);

        var relay = System.Xml.Linq.XDocument.Parse(twiml).Descendants("ConversationRelay").Single();
        Assert.Equal(flux ? "flux" : null, relay.Attribute("speechModel")?.Value);
        Assert.Equal(flux ? "Deepgram" : null, relay.Attribute("transcriptionProvider")?.Value);
    }

    [Fact]
    public void Every_supported_language_is_declared_so_the_call_can_switch_to_it()
    {
        var call = new CallForMe.Api.Models.CallSession { PhoneNumber = "+48123456789", Prompt = "x", Language = "ru-RU" };
        var options = new CallForMe.Api.Options.TwilioOptions { PublicBaseUrl = "https://example.test" };

        var languages = System.Xml.Linq.XDocument.Parse(CallForMe.Api.Services.TwimlFactory.CreateConversationRelay(call, options))
            .Descendants("Language")
            .ToDictionary(item => item.Attribute("code")!.Value, item => item.Attribute("speechModel")!.Value);

        Assert.Equal(CallForMe.Api.Services.CallLanguages.Supported.Order(), languages.Keys.Order());
        Assert.Equal("flux", languages["de-DE"]);
        Assert.Equal("nova-3-general", languages["pl-PL"]);
        Assert.Equal("flux", languages["nl-NL"]);
        Assert.Equal("nova-3-general", languages["sv-SE"]);

        options.LanguageSwitching = false;
        Assert.DoesNotContain("<Language", CallForMe.Api.Services.TwimlFactory.CreateConversationRelay(call, options));
    }

    [Theory]
    [InlineData("+48732786917", "pl-PL")]
    [InlineData("+375291234567", "ru-RU")]
    [InlineData("+41441234567", "de-DE")]
    [InlineData("+31201234567", "nl-NL")]
    [InlineData("+46812345678", "sv-SE")]
    [InlineData("+4532123456", "da-DK")]
    [InlineData("+4722123456", "nb-NO")]
    [InlineData("+3725123456", null)]
    public void The_country_of_the_number_gives_the_first_language(string phone, string? language) =>
        Assert.Equal(language, CallForMe.Api.Services.CallLanguages.ForPhone(phone));

    [Fact]
    public void Explicit_speech_settings_win_over_flux()
    {
        var call = new CallForMe.Api.Models.CallSession { PhoneNumber = "+48123456789", Prompt = "x", Language = "ru-RU" };
        var options = new CallForMe.Api.Options.TwilioOptions
        {
            PublicBaseUrl = "https://example.test",
            TranscriptionProvider = "Google",
            SpeechModel = "telephony"
        };

        var twiml = CallForMe.Api.Services.TwimlFactory.CreateConversationRelay(call, options);

        Assert.DoesNotContain("flux", twiml);
        Assert.Contains("transcriptionProvider=\"Google\"", twiml);
    }

    [Fact]
    public void Swear_words_are_not_masked_by_default()
    {
        var call = new CallForMe.Api.Models.CallSession { PhoneNumber = "+48123456789", Prompt = "x", Language = "ru-RU" };
        var options = new CallForMe.Api.Options.TwilioOptions { PublicBaseUrl = "https://example.test" };

        var twiml = CallForMe.Api.Services.TwimlFactory.CreateConversationRelay(call, options);
        Assert.Contains("profanityFilter=\"false\"", twiml);
        Assert.Contains("reportInputDuringAgentSpeech=\"any\"", twiml);
        options.ProfanityFilter = true;
        Assert.Contains("profanityFilter=\"true\"", CallForMe.Api.Services.TwimlFactory.CreateConversationRelay(call, options));
    }

    [Fact]
    public void A_users_voice_is_used_only_when_it_is_on_the_admins_list()
    {
        var call = new CallForMe.Api.Models.CallSession { PhoneNumber = "+48123456789", Prompt = "x", Language = "pl-PL" };
        var options = new CallForMe.Api.Options.TwilioOptions
        {
            PublicBaseUrl = "https://example.test",
            TtsProvider = "ElevenLabs",
            Voice = "defaultVoice",
            Voices = [new CallForMe.Api.Options.VoiceChoice { Name = "Anna", Id = "annaVoice" }]
        };

        var languages = System.Xml.Linq.XDocument.Parse(
                CallForMe.Api.Services.TwimlFactory.CreateConversationRelay(call, options, "annaVoice"))
            .Descendants("Language").ToList();
        Assert.NotEmpty(languages);
        // The chosen voice speaks the call's language, and the languages that have no native voice of their own (Dutch,
        // the Scandinavian ones); the others get native speakers on the same model.
        Assert.Equal("annaVoice-v4-1.0_0.45_0.8", languages.Single(item => item.Attribute("code")?.Value == "pl-PL").Attribute("voice")?.Value);
        Assert.Equal("annaVoice-v4-1.0_0.45_0.8", languages.Single(item => item.Attribute("code")?.Value == "sv-SE").Attribute("voice")?.Value);
        Assert.All(languages.Where(item => item.Attribute("code")?.Value is { } code && code != "pl-PL" && CallForMe.Api.Services.ElevenLabsVoices.NativeFor(code) is not null),
            item => Assert.DoesNotContain("annaVoice", item.Attribute("voice")?.Value));

        Assert.Contains("voice=\"defaultVoice-v4-1.0_0.45_0.8\"", CallForMe.Api.Services.TwimlFactory.CreateConversationRelay(call, options, "removedVoice"));
        Assert.DoesNotContain("annaVoice", CallForMe.Api.Services.TwimlFactory.CreateConversationRelay(call, options, null));

        // Google and Amazon voices belong to one language, so users cannot pick them.
        options.TtsProvider = "Google";
        Assert.DoesNotContain("annaVoice", CallForMe.Api.Services.TwimlFactory.CreateConversationRelay(call, options, "annaVoice"));
    }

    [Theory]
    [InlineData("no", "nb-NO")]
    [InlineData("nn-NO", "nb-NO")]
    [InlineData("nb", "nb-NO")]
    [InlineData("sv", "sv-SE")]
    [InlineData("da_DK", "da-DK")]
    [InlineData("nl-BE", "nl-NL")]
    [InlineData("fi", null)]
    public void Norwegian_in_any_spelling_and_the_new_languages_are_recognised(string code, string? expected) =>
        Assert.Equal(expected, CallForMe.Api.Services.CallLanguages.Normalize(code));

    [Fact]
    public void A_language_without_a_native_elevenlabs_voice_speaks_through_the_english_one()
    {
        var voice = CallForMe.Api.Services.ElevenLabsVoices.For("sv-SE", "sv-SE", null, "v4");
        Assert.StartsWith(CallForMe.Api.Services.ElevenLabsVoices.NativeFor("en-US")!, voice);
    }
}
