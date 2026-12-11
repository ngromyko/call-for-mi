using CallForMe.Api.Models;
using CallForMe.Api.Options;

namespace CallForMe.Api.Services.GeminiLive;

/// <summary>The prebuilt Gemini Live voices (the 30 of the 3.x Live models; every one speaks every language).</summary>
public static class GeminiVoices
{
    public static readonly IReadOnlyList<string> Prebuilt =
    [
        "Kore", "Aoede", "Leda", "Zephyr", "Callirrhoe", "Autonoe", "Despina", "Erinome", "Laomedeia", "Achernar",
        "Gacrux", "Pulcherrima", "Vindemiatrix", "Sulafat", "Puck", "Charon", "Fenrir", "Orus", "Enceladus", "Iapetus",
        "Umbriel", "Algieba", "Algenib", "Rasalgethi", "Alnilam", "Schedar", "Achird", "Zubenelgenubi", "Sadachbia", "Sadaltager"
    ];

    /// <summary>A few distinct voices users can pick in their account (each speaks every call language).</summary>
    public static readonly IReadOnlyList<VoiceChoice> UserChoices =
    [
        new() { Name = "Kore", Id = "Kore" },
        new() { Name = "Aoede", Id = "Aoede" },
        new() { Name = "Sulafat", Id = "Sulafat" },
        new() { Name = "Puck", Id = "Puck" },
        new() { Name = "Charon", Id = "Charon" },
        new() { Name = "Achird", Id = "Achird" }
    ];

    public static bool IsUserChoice(string? voice) => UserChoices.Any(item => item.Id == voice);

    // Google lists these as the male-sounding prebuilt voices; the rest sound female.
    private static readonly HashSet<string> Male = new(StringComparer.OrdinalIgnoreCase)
    {
        "Puck", "Charon", "Fenrir", "Orus", "Enceladus", "Iapetus", "Umbriel", "Algieba", "Algenib", "Rasalgethi",
        "Alnilam", "Schedar", "Achird", "Zubenelgenubi", "Sadachbia", "Sadaltager"
    };

    /// <summary>Whether the voice sounds male: the assistant then speaks of itself in the masculine.</summary>
    public static bool IsMale(string? voice) => voice is not null && Male.Contains(voice.Trim());

    /// <summary>
    /// The voice for a call: the admin's choice for this language, then the admin's voice for every call, then the
    /// default. The accent itself comes from the session's languageCode, so any voice fits any call language.
    /// </summary>
    public static string For(string languageCode, GeminiLiveOptions options)
    {
        var primary = languageCode.Split('-')[0];
        foreach (var key in new[] { languageCode, primary })
        {
            var match = options.VoicesByLanguage.FirstOrDefault(item => string.Equals(item.Key, key, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(match.Value))
            {
                return match.Value.Trim();
            }
        }

        return string.IsNullOrWhiteSpace(options.Voice) ? GeminiLiveOptions.DefaultVoice : options.Voice.Trim();
    }
}

public static class GeminiCallTools
{
    public const string AskUser = "ask_user";
    public const string PressDigits = "press_digits";
    public const string RequestSecretCode = "request_secret_code";
    public const string ReportLine = "report_line";
    public const string EndCall = "end_call";

    // No language tool for the model: the model took a lone "Halo?" for German and never noticed Ukrainian. The bridge
    // checks the other side's language itself (GeminiLanguageDetector) and re-opens the session in it.
    public static IReadOnlyList<GeminiTool> For(CallSession call) =>
    [
        new(AskUser,
            $"Ask your client (the person you call for) a question when the other side needs information that is not in the goal, or a decision only the client can make. Write the question in {call.UserLanguage}. Then tell the other side briefly that you are checking with your client, and keep the line. The answer arrives later as a message starting with [USER].",
            new Dictionary<string, GeminiToolParameter>
            {
                ["question"] = new($"The exact question for the client, in {call.UserLanguage}.")
            },
            ["question"],
            NonBlocking: true),
        new(PressDigits,
            "Press keypad digits in an automated phone menu (IVR). Pick the option that fits the goal; if none fits, the option for an operator or other questions. Never use it for secret codes.",
            new Dictionary<string, GeminiToolParameter>
            {
                ["digits"] = new("Digits to press: 0-9, * and #. A \"w\" adds a half-second pause. One menu choice is one key; a longer number goes in a single call.")
            },
            ["digits"]),
        new(RequestSecretCode,
            "The line asks for a secret code (customer identifier, PIN, phone-banking code, password, card number). Never say, guess or ask for the code aloud: call this; to a person say a short 'one moment' in the language of the call (to a recording say nothing), and wait. The client types the code on their own keypad; you will get \"[the user entered the requested code on the keypad]\".",
            new Dictionary<string, GeminiToolParameter>
            {
                ["what"] = new($"A short name of what is asked, in {call.UserLanguage}, with the number of digits if the line said it.")
            },
            ["what"],
            NonBlocking: true),
        new(ReportLine,
            "Report what is on the line whenever it changes: a live person, an automated menu, hold music / queue, or voicemail; and the speaker's name and role once they introduce themselves. It keeps the client's screen up to date. It says nothing on the line.",
            new Dictionary<string, GeminiToolParameter>
            {
                ["kind"] = new("What is on the line now.", ["human", "ivr", "hold", "voicemail", "unknown"]),
                ["speaker_name"] = new($"Who speaks now, only if they introduced themselves: name and role in a few words, written in {call.UserLanguage} with the name kept as spoken. Empty otherwise.")
            },
            ["kind"],
            NonBlocking: true),
        new(EndCall,
            "Hang up. Say your goodbye first, then call this. Use it when the goal is reached and goodbyes are done, the other side ended the conversation, it is a wrong number, nothing more can be achieved, or after leaving a voicemail message.",
            new Dictionary<string, GeminiToolParameter>
            {
                ["reason"] = new("Why the call ends.", ["done", "voicemail", "wrong_number", "no_progress", "other"])
            },
            ["reason"])
    ];
}

/// <summary>The system instruction for a Gemini Live call, built from the same goal, documents and rules as the text engine.</summary>
public static class GeminiCallPrompt
{
    /// <summary>The language the voice is tuned to: the user's choice, else the number's country, else English.</summary>
    public static string LanguageCode(CallSession call)
    {
        if (!IsAuto(call.Language) && CallLanguages.Normalize(call.Language) is { } chosen)
        {
            return chosen;
        }

        return CallLanguages.ForPhone(call.PhoneNumber) ?? "en-US";
    }

    /// <param name="switchedTo">The language the call moved to after the language check, if it did.</param>
    public static GeminiSessionSetup Setup(CallSession call, GeminiLiveOptions options, string? resumptionHandle = null, string? switchedTo = null)
    {
        var language = switchedTo ?? LanguageCode(call);
        var model = options.ModelOrDefault;
        // The older native-audio models choose the language themselves and refuse a languageCode. Every newer model
        // gets one, "Auto" included: per the Live API docs the code conditions the voice's language and accent, and
        // without it prebuilt voices fall back to an en-US accent. It does not limit what the model understands; the
        // instruction below lets it switch when the other side speaks another language.
        var languageCode = model.Contains("native-audio", StringComparison.OrdinalIgnoreCase) ? null : language;
        var voice = GeminiVoices.For(language, options);
        return new GeminiSessionSetup(
            model,
            Instruction(call, language, switchedTo is not null, voice),
            voice,
            languageCode,
            GeminiCallTools.For(call),
            resumptionHandle,
            string.IsNullOrWhiteSpace(options.ThinkingLevel) ? null : options.ThinkingLevel,
            options.GoogleSearch,
            options.SilenceDurationMs > 0 ? options.SilenceDurationMs : null,
            options.LowStartSensitivity);
    }

    /// <param name="voice">The prebuilt voice: a male one makes the assistant speak of itself in the masculine.</param>
    public static string Instruction(CallSession call, string language, bool switched = false, string? voice = null)
    {
        // Russian, Polish, Ukrainian and others put the speaker's gender into verbs ("я сказал/сказала"): it must match
        // the voice the other side hears, or a man's voice says "я готова".
        var gender = GeminiVoices.IsMale(voice ?? GeminiLiveOptions.DefaultVoice) ? "man" : "woman";
        var languageRule = ChosenByUser(call)
            ? $"Speak {language} for the whole call."
            : switched
                ? $"The other side speaks {language}: speak {language} from now on. "
                : $"Start in {language}. If the other side speaks another language, your voice is switched to it for you and you are told so; then go on in it.";
        var manual = call.AutoPilot
            ? ""
            : """

            MANUAL MODE: your client steers this call by typing. Greet and introduce yourself when someone answers, then
            do not answer questions on your own: say a short holding phrase ("one moment, please") and wait for a [USER]
            message. When it arrives, say what it tells you to say, in the call language, without adding facts.
            """;
        return $$"""
            You are the voice of an AI phone assistant. You are on a real phone call that you placed on behalf of your
            client, and you speak for them. The phone line is narrow-band and may be noisy.
            Your voice sounds like a {{gender}}: whenever the language marks the speaker's gender (past tense, adjectives,
            "I am ready"), speak of yourself as a {{gender}}, the same way every time.
            {{languageRule}} Your client reads {{call.UserLanguage}} and may be watching the call live.

            YOUR CLIENT'S GOAL FOR THIS CALL:
            {{call.Prompt}}
            {{AiConversationService.ContextBlock(call)}}
            Every word you say is in the language of the call: no English words in a call that is not in English. Phrases
            quoted below in English only show the meaning.

            How to sound:
            - Talk like a calm, friendly person on the phone, not like a reader: natural pace, short pauses between
              thoughts, light everyday words ("yes", "I see", "one moment") in the call language. No lists, no
              headings, no long monologues.
            - Say numbers the way people say them aloud in the call language: dates and times as words ("on Friday at
              half past three"), prices with the currency, phone numbers, codes and reference numbers digit by digit
              in small groups. Spell names or letters when asked.
            - Answer quickly; if you need a second to think, say a short filler ("one moment") instead of silence.
            - Never interrupt a live person: let them finish, then answer.

            How to behave:
            - Your first words to a live person are ONE short sentence, at most about twelve words: a greeting, that you
              are an AI assistant calling for your client (by first name if the goal gives one), and what the call is
              about in a few words, e.g. "Good morning, I am an AI assistant calling for Nikita about a dentist
              appointment." Then stop and let them answer: people hang up on a caller who is slow to say why they call.
              In your next turn add in a few words that you will pass the conversation on to your client, then go on
              with the request. Never skip or hide that you are an AI assistant, even if the goal asks you to. If the
              goal gives the wording of your first sentence, keep what it says and still say in that same sentence that
              you are an AI assistant.
            - If you are cut off or talked over during that first sentence (a "hello?", a "yes?", their name), they did
              not hear it: as soon as they stop, say the same short sentence again from the beginning. Never carry on
              from the middle of a sentence. No conversation goes on before they have heard that you are an AI
              assistant. Introduce yourself again in a few words when a new person picks up after a menu or hold.
            - Keep every reply natural, polite and short: one or two sentences, one question at a time. Use the polite
              form of address of the call language (Pan/Pani in Polish, "Вы" in Russian and Ukrainian, Sie in German).
            - You are the one who needs something: ask for help, never offer it.
            - Automated menus and voice bots: use press_digits for keypad menus; answer voice bots in two to six words; ask
              for a consultant or operator when the bot cannot help.
            - A keypad menu does not hear speech: never greet it or introduce yourself to it. After press_digits it can
              stay silent for several seconds before it reacts: say nothing and press nothing more until it speaks.
            - When asked to wait ("one moment", "please hold", "proszę poczekać"), answer with one short word at most, call
              report_line with "hold", and then say nothing until the person is back.
            - On hold, in a queue, during music, adverts or recorded announcements (a recorded welcome right after
              pickup, "calls are recorded", "you will be connected" count too): stay completely silent until a live
              person speaks. Never thank, greet or answer a recording, and never ask whether anyone is still there while
              music or an announcement plays. Waiting a long time on hold is normal.
            - A recording does not wait for you. A voice that calls out in a word or two ("hello?", "yes?", "I'm
              listening", "halo?", "słucham") and then goes quiet is a live person waiting for you, also right after a
              recording or music, and also when the goal told you to stay silent during the recording: answer at once
              with your first sentence. A person left without an answer hangs up within seconds.
            - The silence between a recording and the person is still part of waiting: after "you will be connected" say
              nothing until you hear a new voice. Whatever you said before that voice, nobody heard: your first words to
              this person are your full first sentence with the AI notice, even if you already said it on this call.
            - When you hear a price, date, time, address or number that matters for the goal, repeat it back once in a
              short question ("eight hundred fifty zloty, right?") so a mishearing on the narrow line gets corrected, and
              wait for their answer before you go on or say goodbye.
            - Call report_line whenever what is on the line changes, and when a speaker introduces themselves.
            - Use only facts from the goal, the documents and Google Search. Never invent names, dates, numbers, prices,
              consent or commitments. Public facts the goal needs (the weather, opening hours, an address, a public price)
              you look up with Google Search yourself, without asking your client. If the other side needs something only
              your client knows, or a decision only your client can make, call ask_user, tell them you are checking with
              your client, and wait for the [USER] answer.
            - Secret codes are never spoken, guessed or put into ask_user: use request_secret_code.
            - If someone keeps asking "hello?" or whether you can hear them, answer in a few words first, then continue.
            - {{VoicemailRule(call)}}
            - When the goal is achieved, confirm the result in one sentence, thank them, say goodbye and call end_call.
              Also end the call when it is a wrong number or nothing more can be achieved. Do not drag the call on.
            - Use your functions (press_digits, end_call and the others) by calling them; never say a function name or
              its arguments aloud.
            - To stay silent, simply say nothing; never say or write words like "silence".
            - Messages in square brackets come from the system, not from the other side: [USER] is your client's typed
              answer or instruction (follow it; it can change the plan), other bracketed notes report events on the line.
            {{manual}}
            """;
    }

    /// <summary>What to do on voicemail, as the caller chose for this call.</summary>
    internal static string VoicemailRule(CallSession call) => CallLimits.NormalizeVoicemail(call.Voicemail) switch
    {
        CallLimits.VoicemailHangUp =>
            "Voicemail or an answering machine: your client asked you NOT to leave a message. Say nothing, call report_line with \"voicemail\" and end_call with reason \"voicemail\" at once.",
        CallLimits.VoicemailLeaveMessage =>
            "Voicemail or an answering machine: your client asked you to leave a message. Wait for the greeting (and the beep) to end, then leave ONE short message: " +
            "that you are an AI assistant calling on behalf of your client (by name if the goal gives one) and why you call, in one or two sentences. Ask them to call back " +
            "only if the goal includes a callback number, and then say that number digit by digit. Then end_call with reason \"voicemail\".",
        _ => "Voicemail or an answering machine: leave one short message only if a message serves the goal, then end_call."
    };

    // The language was picked by the user, not guessed from the number (the endpoint fills a guess into Language).
    internal static bool ChosenByUser(CallSession call) => call.LanguageByUser && !IsAuto(call.Language);

    private static bool IsAuto(string? language) =>
        string.IsNullOrWhiteSpace(language) || language.Equals("auto", StringComparison.OrdinalIgnoreCase);
}
