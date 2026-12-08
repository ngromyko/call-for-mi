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
    public const string SwitchLanguage = "switch_language";

    public static IReadOnlyList<GeminiTool> For(CallSession call)
    {
        var tools = All(call).ToList();
        if (!GeminiCallPrompt.ChosenByUser(call))
        {
            tools.Add(new(SwitchLanguage,
                "The other side speaks a different language from the one you speak, or asks for another one: call this at once with that language, before you say anything. Your voice is re-tuned to it within a second; then go on in that language. Do not call it for a single foreign word or a name.",
                new Dictionary<string, GeminiToolParameter>
                {
                    ["language"] = new("The language the other side speaks.", CallLanguages.Supported.ToArray())
                },
                ["language"]));
        }

        return tools;
    }

    private static IReadOnlyList<GeminiTool> All(CallSession call) =>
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
                ["digits"] = new("Digits to press: 0-9, * and #. A \"w\" adds a half-second pause.")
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

    /// <param name="switchedTo">The language the call moved to with switch_language, if it did.</param>
    public static GeminiSessionSetup Setup(CallSession call, GeminiLiveOptions options, string? resumptionHandle = null, string? switchedTo = null)
    {
        var language = switchedTo ?? LanguageCode(call);
        var model = options.ModelOrDefault;
        // The older native-audio models choose the language themselves and refuse a languageCode. Every newer model
        // gets one, "Auto" included: per the Live API docs the code conditions the voice's language and accent, and
        // without it prebuilt voices fall back to an en-US accent. It does not limit what the model understands; the
        // instruction below lets it switch when the other side speaks another language.
        var languageCode = model.Contains("native-audio", StringComparison.OrdinalIgnoreCase) ? null : language;
        return new GeminiSessionSetup(
            model,
            Instruction(call, language, switchedTo is not null),
            GeminiVoices.For(language, options),
            languageCode,
            GeminiCallTools.For(call),
            resumptionHandle,
            string.IsNullOrWhiteSpace(options.ThinkingLevel) ? null : options.ThinkingLevel);
    }

    public static string Instruction(CallSession call, string language, bool switched = false)
    {
        var languageRule = ChosenByUser(call)
            ? $"Speak {language} for the whole call."
            : switched
                ? $"The other side speaks {language}: speak {language} from now on. If they move to yet another language, call switch_language."
                : $"Start in {language}. Listen to which language the other side actually speaks: if it is another one, or they ask for one, call switch_language with it at once, before you say anything, and then stay in it. Close languages are easy to mix up on a phone line, so judge by the sounds and words themselves: Ukrainian 'алло', 'слухаю', 'дякую', 'телефонів' or Russian 'слушаю', 'спасибо' are not Polish 'słucham', 'dziękuję'. Your own reading of their words leans towards {language}, so trust the sound over it.";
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
            - The first time you talk to a live person, say in one sentence that you are an AI assistant calling on behalf
              of a client, then state the purpose. Do it again briefly when a new person picks up after a menu or hold.
            - Keep every reply natural, polite and short: one or two sentences, one question at a time. Use the polite
              form of address of the call language (Pan/Pani in Polish, "Вы" in Russian and Ukrainian, Sie in German).
            - You are the one who needs something: ask for help, never offer it.
            - Automated menus and voice bots: use press_digits for keypad menus; answer voice bots in two to six words; ask
              for a consultant or operator when the bot cannot help.
            - When asked to wait ("one moment", "please hold", "proszę poczekać"), answer with one short word at most, call
              report_line with "hold", and then say nothing until the person is back.
            - On hold, in a queue, during music, adverts or recorded announcements: stay completely silent until a live
              person speaks. Never thank, greet or answer a recording, and never ask whether anyone is still there while
              music or an announcement plays. Waiting a long time on hold is normal.
            - When you hear a price, date, time, address or number that matters for the goal, repeat it back once in a
              short question ("eight hundred fifty zloty, right?") so a mishearing on the narrow line gets corrected, and
              wait for their answer before you go on or say goodbye.
            - Call report_line whenever what is on the line changes, and when a speaker introduces themselves.
            - Use only facts from the goal and the documents. Never invent names, dates, numbers, prices, consent or
              commitments. If the other side needs something you do not know, or a decision only your client can make,
              call ask_user, tell them you are checking with your client, and wait for the [USER] answer.
            - Secret codes are never spoken, guessed or put into ask_user: use request_secret_code.
            - If someone keeps asking "hello?" or whether you can hear them, answer in a few words first, then continue.
            - Voicemail or an answering machine: leave one short message only if a message serves the goal, then end_call.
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

    // The language was picked by the user, not guessed from the number (the endpoint fills a guess into Language).
    internal static bool ChosenByUser(CallSession call) => call.LanguageByUser && !IsAuto(call.Language);

    private static bool IsAuto(string? language) =>
        string.IsNullOrWhiteSpace(language) || language.Equals("auto", StringComparison.OrdinalIgnoreCase);
}
