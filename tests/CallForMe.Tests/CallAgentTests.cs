using System.Collections.Concurrent;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace CallForMe.Tests;

public sealed class CallAgentTests
{
    private static readonly CallAgentOptions FastOptions = new()
    {
        ReplyDebounceMs = 60,
        OpeningDelayMs = 250,
        SilenceNudgeSeconds = 1,
        MaxSilenceNudges = 2,
        MaxHoldMinutes = 25,
        MaxCallMinutes = 40,
        ManualFillerSeconds = 1
    };

    [Fact]
    public async Task Stays_silent_on_hold_and_talks_when_a_person_returns()
    {
        var world = new World(text => text.Contains("hold") || text.Contains("important")
            ? Wait(RemoteKind.Hold)
            : Say("Hello, I am calling about the appointment."));
        world.Start();

        world.Hear("Thank you for calling. Please hold, all our agents are busy.");
        await world.Settle();
        for (var i = 0; i < 4; i++)
        {
            world.Hear("Your call is important to us. Please stay on the line.");
            await world.Settle();
        }

        Assert.Empty(world.Line.Spoken);
        Assert.Equal(CallPhase.OnHold, world.Call.Agent.Phase);
        Assert.Single(world.Call.Transcript, entry => entry.Source == AgentSources.HoldStart);

        // Silence on hold must not trigger "are you there?" checks.
        await Task.Delay(1500);
        Assert.Empty(world.Line.Spoken);

        world.Hear("Hi, this is Anna, how can I help you?");
        await world.Settle();

        Assert.Single(world.Line.Spoken);
        Assert.Equal(CallPhase.Talking, world.Call.Agent.Phase);
        Assert.Single(world.Call.Transcript, entry => entry.Source == AgentSources.HoldEnd);
        Assert.False(world.Hangup.Called);
    }

    [Fact]
    public async Task Moves_the_call_to_the_language_the_other_side_speaks()
    {
        // A Polish voice heard by Russian speech recognition comes out as gibberish.
        var world = new World(text => text.Contains("Ужитковник")
            ? Say("Dzień dobry, czy może Pan powtórzyć?") with { SpokenLanguage = "pl-PL" }
            : Say("Dziękuję.") with { SpokenLanguage = "pl-PL" });
        world.Call.Language = "ru-RU";
        world.Start();

        world.Hear("Ужитковник Доктюра Готзониш не стать неотповяда.");
        await world.Settle();

        Assert.Equal(["pl-PL"], world.Line.Languages);
        Assert.Equal("pl-PL", world.Call.Language);
        Assert.Single(world.Call.Transcript, entry => entry.Source == AgentSources.LanguageSwitch);
        Assert.Single(world.Line.Spoken);

        // Already in Polish: naming the same language again changes nothing.
        world.Hear("Tak, słucham.");
        await world.Settle();
        Assert.Single(world.Line.Languages);
    }

    [Fact]
    public async Task Presses_a_digit_in_a_phone_menu()
    {
        var world = new World(text => text.Contains("press")
            ? new AgentDecision(AgentAction.Press, "", "2", RemoteKind.Ivr, "")
            : Say("Hello."));
        world.Start();

        world.Hear("For sales press 1, for appointments press 2.");
        await world.Settle();

        Assert.Equal(["2"], world.Line.Digits);
        Assert.Empty(world.Line.Spoken);
        Assert.Equal(CallPhase.Menu, world.Call.Agent.Phase);
        Assert.Single(world.Call.Transcript, entry => entry.Source == AgentSources.DigitsSent && entry.Text == "2");
    }

    [Fact]
    public async Task Joins_a_sentence_split_by_speech_recognition_into_one_turn()
    {
        var world = new World(_ => Say("Friday works."));
        world.Start();

        world.Hear("We have a free slot tomorrow at ten thirty");
        await Task.Delay(20);
        world.Hear("or on Friday afternoon.");
        await world.Settle();

        Assert.Single(world.Call.Transcript, entry => entry.Speaker == TranscriptSpeaker.Remote);
        Assert.Equal(1, world.Brain.Decisions);
        Assert.Single(world.Line.Spoken);
    }

    [Fact]
    public async Task Drops_a_stale_answer_when_the_other_side_keeps_talking()
    {
        var world = new World(text => Say(text.Contains("actually") ? "Tuesday then." : "Monday is fine."), decideDelayMs: 400);
        world.Start();

        world.Hear("Can you come on Monday?");
        await Task.Delay(200);
        world.Hear("Oh sorry, actually Monday is full, only Tuesday.");
        await world.Settle(1500);

        Assert.Equal(["Tuesday then."], world.Line.Spoken);
    }

    [Fact]
    public async Task Survives_an_ai_failure_without_dropping_the_call()
    {
        var failing = true;
        var world = new World(_ => failing ? throw new InvalidOperationException("boom") : Say("I am back."));
        world.Start();

        world.Hear("Hello, who is this?");
        await world.Settle();

        Assert.Empty(world.Line.Spoken);
        Assert.False(world.Hangup.Called);
        Assert.Single(world.Call.Transcript, entry => entry.Source == AgentSources.AiError);

        failing = false;
        world.Hear("Hello? Are you there?");
        await world.Settle();

        Assert.Equal(["I am back."], world.Line.Spoken);
    }

    [Fact]
    public async Task Opens_the_conversation_when_the_callee_picks_up_silently()
    {
        var world = new World(_ => Say("unused"), opening: "Good morning, I am an AI assistant calling for a client.");
        world.Prepare();
        await Task.Delay(50);
        world.Start();

        await Task.Delay(600);

        Assert.Equal(["Good morning, I am an AI assistant calling for a client."], world.Line.Spoken);
        Assert.Equal(0, world.Brain.Decisions);
    }

    [Fact]
    public async Task Answers_a_short_hello_with_the_prepared_opening_at_once()
    {
        var world = new World(_ => Say("unused"), opening: "Good morning, I am an AI assistant.", decideDelayMs: 2000);
        world.Prepare();
        await Task.Delay(50);
        world.Start();

        world.Hear("Hello?");
        await world.Settle(300);

        Assert.Equal(["Good morning, I am an AI assistant."], world.Line.Spoken);
        Assert.Equal(0, world.Brain.Decisions);
    }

    [Fact]
    public async Task Says_goodbye_and_hangs_up_when_the_goal_is_reached()
    {
        var world = new World(_ => new AgentDecision(AgentAction.Hangup, "Thanks, bye!", "", RemoteKind.Human, ""));
        world.Start();

        world.Hear("Great, you are booked for Friday at three.");
        await world.Settle(2500);

        Assert.Equal(["Thanks, bye!"], world.Line.Spoken);
        Assert.True(world.Hangup.Called);
        Assert.Equal(CallPhase.Ended, world.Call.Agent.Phase);
    }

    [Fact]
    public async Task Hangs_up_on_voicemail_without_talking()
    {
        var world = new World(_ => new AgentDecision(AgentAction.Hangup, "", "", RemoteKind.Voicemail, ""));
        world.Start();

        world.Hear("You have reached the voicemail of the clinic. Leave a message after the tone.");
        await world.Settle(1000);

        Assert.Empty(world.Line.Spoken);
        Assert.True(world.Hangup.Called);
        Assert.Single(world.Call.Transcript, entry => entry.Source == AgentSources.Voicemail);
    }

    [Fact]
    public async Task Hangs_up_on_voicemail_without_a_message_when_the_caller_said_so()
    {
        // The model wants to leave a message, but the caller chose "hang_up".
        var world = new World(_ => new AgentDecision(AgentAction.Say, "Hello, this is an AI assistant calling about...", "", RemoteKind.Voicemail, ""));
        world.Call.Voicemail = CallLimits.VoicemailHangUp;
        world.Start();

        world.Hear("You have reached the voicemail of the clinic. Leave a message after the tone.");
        await world.Settle(1000);

        Assert.Empty(world.Line.Spoken);
        Assert.True(world.Hangup.Called);
        Assert.Single(world.Call.Transcript, entry => entry.Source == AgentSources.Voicemail);
    }

    [Fact]
    public async Task Ends_the_call_on_hold_at_once_when_the_caller_allowed_no_waiting()
    {
        var world = new World(_ => Wait(RemoteKind.Hold));
        world.Call.MaxHoldMinutes = 0;
        world.Start();

        world.Hear("Please hold, all our agents are busy.");
        await world.Settle(1000);

        Assert.Empty(world.Line.Spoken);
        Assert.True(world.Hangup.Called);
        Assert.Single(world.Call.Transcript, entry => entry.Source == CallLimits.HoldLimitSource);
        Assert.DoesNotContain(world.Call.Transcript, entry => entry.Source == AgentSources.HoldTimeout);
    }

    [Fact]
    public async Task Checks_the_line_after_silence_and_gives_up_eventually()
    {
        var world = new World((_, agentEvent) => agentEvent.Kind == AgentEventKind.Silence
            ? agentEvent.LastChance
                ? new AgentDecision(AgentAction.Hangup, "", "", RemoteKind.Unknown, "")
                : Say("Hello, can you hear me?")
            : Say("Hi, I am calling about an appointment."));
        world.Start();

        world.Hear("Clinic, good morning, how can I help?");
        await world.Settle(10000);

        Assert.Equal(["Hi, I am calling about an appointment.", "Hello, can you hear me?"], world.Line.Spoken);
        Assert.True(world.Hangup.Called);
    }

    [Fact]
    public async Task In_manual_mode_only_translates_and_suggests()
    {
        var world = new World(_ => Say("must not be spoken"), autoPilot: false);
        world.Start();

        world.Hear("Mamy wolne miejsce jutro o 10:30.");
        await world.Settle();

        Assert.Empty(world.Line.Spoken);
        Assert.Equal(0, world.Brain.Decisions);
        Assert.Equal("translated", world.Call.Transcript.Single(entry => entry.Speaker == TranscriptSpeaker.Remote).Translation);
        Assert.Single(world.Call.Suggestions);
    }

    [Fact]
    public async Task In_manual_mode_asks_the_other_side_to_wait_while_the_user_types()
    {
        var world = new World(_ => Say("must not be spoken"), autoPilot: false);
        world.Call.Language = "pl-PL";
        world.Start();

        world.Hear("Mamy wolne miejsce jutro o 10:30.");
        await world.Settle(700);
        Assert.Empty(world.Line.Spoken);

        await world.Settle(1500);
        Assert.Equal([FillerPhrases.For("pl-PL")], world.Line.Spoken);

        // Once per turn only.
        await world.Settle(2500);
        Assert.Single(world.Line.Spoken);
    }

    [Fact]
    public async Task In_manual_mode_stays_quiet_when_the_user_answers_in_time()
    {
        var world = new World(_ => Say("must not be spoken"), autoPilot: false);
        world.Start();

        world.Hear("Mamy wolne miejsce jutro o 10:30.");
        await world.Settle(400);
        world.Post(AgentSignal.OperatorSpoke("Tak, poproszę."));
        await world.Settle(2000);

        Assert.Empty(world.Line.Spoken);
    }

    [Fact]
    public async Task Remembers_what_was_heard_when_interrupted()
    {
        var world = new World(_ => Say("We would like Friday afternoon, around three o'clock if possible."));
        world.Start();

        world.Hear("Which day would you like?");
        await world.Settle();
        world.Post(AgentSignal.Interrupted("We would like Friday"));
        await world.Settle(200);

        var spoken = world.Call.Transcript.Single(entry => entry.Speaker == TranscriptSpeaker.Assistant);
        Assert.True(spoken.Interrupted);
        Assert.Equal("We would like Friday", spoken.HeardText);
        Assert.Contains("heard only: \"We would like Friday\"", AiConversationService.RenderTranscript(world.Call, 10));
    }

    [Fact]
    public async Task Speaks_through_once_after_being_cut_off()
    {
        var replies = new Queue<string>(["Good evening, I am calling about a blocked card.", "Yes, I can hear you. It is about a blocked card.", "Thank you."]);
        var world = new World(_ => Say(replies.Dequeue()));
        world.Start();

        world.Hear("Good evening, how can I help?");
        await world.Settle();
        world.Post(AgentSignal.Interrupted("Good"));
        world.Hear("Hello? Can you hear me?");
        await world.Settle();
        world.Hear("Yes, go on.");
        await world.Settle();

        Assert.Equal(3, world.Line.Spoken.Length);
        Assert.Equal(["Yes, I can hear you. It is about a blocked card."], world.Line.Protected);
    }

    [Fact]
    public async Task Does_not_say_the_same_sentence_twice_in_a_row()
    {
        var world = new World(_ => Say("Please connect me to a consultant."));
        world.Start();

        world.Hear("Please give me your identifier.");
        await world.Settle();
        world.Hear("You can type it on the keypad or just say it.");
        await world.Settle();

        Assert.Single(world.Line.Spoken);
    }

    [Fact]
    public async Task Secret_code_goes_to_the_line_as_tones_and_is_never_written_down()
    {
        var world = new World(_ => new AgentDecision(AgentAction.Say, "One moment, please.", "", RemoteKind.Ivr, "", "8-значный идентификатор"));
        world.Start();

        world.Hear("Please enter your eight digit identifier.");
        await world.Settle();
        Assert.Equal("8-значный идентификатор", world.Call.Agent.PendingSecret);

        world.Post(AgentSignal.SecretDigits("12345678"));
        await world.Settle(300);

        Assert.Contains("12345678", world.Line.Digits);
        Assert.Null(world.Call.Agent.PendingSecret);
        Assert.DoesNotContain(world.Call.Transcript, entry => entry.Text.Contains("12345678"));
        Assert.Contains(world.Call.Transcript, entry => entry.Source == AgentSources.SecretDigits);
        Assert.Contains("entered the requested code", AiConversationService.RenderTranscript(world.Call, 10));
        Assert.DoesNotContain("12345678", AiConversationService.RenderTranscript(world.Call, 10));
    }

    [Fact]
    public async Task Tracks_who_is_speaking_when_a_bot_hands_over_to_a_person()
    {
        var decisions = new Queue<AgentDecision>([
            new(AgentAction.Say, "A blocked card.", "", RemoteKind.Ivr, "", "", "Marek, бот mBank"),
            new(AgentAction.Say, "Consultant, please.", "", RemoteKind.Ivr, "", "", "Marek, бот mBank"),
            new(AgentAction.Say, "Good evening, it is about a card.", "", RemoteKind.Human, "", "", ""),
            new(AgentAction.Say, "Thank you, Marta.", "", RemoteKind.Human, "", "", "Marta, консультант")
        ]);
        var world = new World(_ => decisions.Dequeue());
        world.Start();

        foreach (var line in new[] { "I am Marek, the bank bot.", "Which card?", "Good evening.", "My name is Marta." })
        {
            world.Hear(line);
            await world.Settle();
        }

        Assert.Equal(["Marek, бот mBank", null, "Marta, консультант"], world.Journal.RemoteNames);
        Assert.Equal("Marta, консультант", world.Call.Agent.RemoteName);
    }

    [Fact]
    public async Task Stores_the_question_for_the_user()
    {
        var world = new World(_ => new AgentDecision(AgentAction.Say, "One moment, I will check.", "", RemoteKind.Human, "Какая у вас дата рождения?"));
        world.Start();

        world.Hear("What is the patient's date of birth?");
        await world.Settle();

        Assert.Equal("Какая у вас дата рождения?", world.Call.Agent.PendingQuestion);
    }

    private static AgentDecision Say(string text) => new(AgentAction.Say, text, "", RemoteKind.Human, "");
    private static AgentDecision Wait(RemoteKind kind) => new(AgentAction.Wait, "", "", kind, "");

    private sealed class World
    {
        private readonly CallAgentManager _manager;
        private CallAgentSession? _session;

        public World(Func<string, AgentDecision> decide, int decideDelayMs = 0, string? opening = null, bool autoPilot = true)
            : this((text, _) => decide(text), decideDelayMs, opening, autoPilot)
        {
        }

        public World(Func<string, AgentEvent, AgentDecision> decide, int decideDelayMs = 0, string? opening = null, bool autoPilot = true)
        {
            Call = new CallSession
            {
                Id = Guid.NewGuid(),
                PhoneNumber = "+48123456789",
                Prompt = "Book an appointment",
                AutoPilot = autoPilot,
                Status = CallStatus.InProgress
            };
            Journal = new FakeJournal(Call, Line);
            Brain = new FakeBrain(decide, decideDelayMs, opening);
            _manager = new CallAgentManager(
                Brain,
                Journal,
                Line,
                Hangup,
                new StaticOptions(FastOptions),
                NullLoggerFactory.Instance);
        }

        public CallSession Call { get; }
        public FakeLine Line { get; } = new();
        public FakeHangup Hangup { get; } = new();
        public FakeJournal Journal { get; }
        public FakeBrain Brain { get; }

        public void Prepare() => _manager.PrepareOpening(Call);
        public void Start() => _session = _manager.Start(Call.Id);
        public void Hear(string text) => _session!.Post(AgentSignal.Final(text));
        public void Post(AgentSignal signal) => _session!.Post(signal);
        public Task Settle(int milliseconds = 500) => Task.Delay(milliseconds);
    }

    private sealed class StaticOptions(CallAgentOptions value) : IOptionsMonitor<CallAgentOptions>
    {
        public CallAgentOptions CurrentValue => value;
        public CallAgentOptions Get(string? name) => value;
        public IDisposable? OnChange(Action<CallAgentOptions, string?> listener) => null;
    }

    private sealed class FakeBrain(Func<string, AgentEvent, AgentDecision> decide, int delayMs, string? opening) : ICallBrain
    {
        private int _decisions;
        public int Decisions => _decisions;

        public async Task<AgentDecision> DecideAsync(CallSession call, AgentEvent agentEvent, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _decisions);
            if (delayMs > 0)
            {
                await Task.Delay(delayMs, cancellationToken);
            }

            var last = call.Transcript.LastOrDefault(entry => entry.Speaker == TranscriptSpeaker.Remote)?.Text ?? "";
            return decide(last, agentEvent);
        }

        public Task<RemoteAnnotation> AnnotateAsync(CallSession call, string remoteText, bool withSuggestions, CancellationToken cancellationToken) =>
            Task.FromResult(new RemoteAnnotation(
                "translated",
                withSuggestions ? [new ReplySuggestion("Да", "Tak")] : []));

        public Task<string> TranslateAsync(string text, string targetLanguage, CancellationToken cancellationToken) =>
            Task.FromResult("translated");

        public Task<string?> OpeningAsync(CallSession call, CancellationToken cancellationToken) =>
            Task.FromResult(opening);
    }

    private sealed class FakeLine : ICallLine
    {
        private readonly ConcurrentQueue<string> _spoken = new();
        private readonly ConcurrentQueue<string> _digits = new();
        public string[] Spoken => _spoken.ToArray();
        public string[] Digits => _digits.ToArray();
        public bool Ended { get; private set; }

        private readonly ConcurrentQueue<string> _protectedSpeech = new();
        private bool _protectNext;
        public string[] Protected => _protectedSpeech.ToArray();

        public void ProtectNextSpeech(Guid callId) => _protectNext = true;

        public Task<bool> SendTextAsync(Guid callId, string text, CancellationToken cancellationToken)
        {
            _spoken.Enqueue(text);
            if (_protectNext)
            {
                _protectNext = false;
                _protectedSpeech.Enqueue(text);
            }

            return Task.FromResult(true);
        }

        public Task<bool> SendDigitsAsync(Guid callId, string digits, CancellationToken cancellationToken)
        {
            _digits.Enqueue(digits);
            return Task.FromResult(true);
        }

        public Task<bool> SendEndAsync(Guid callId, CancellationToken cancellationToken)
        {
            Ended = true;
            return Task.FromResult(true);
        }

        private readonly ConcurrentQueue<string> _languages = new();
        public string[] Languages => _languages.ToArray();

        public Task<bool> SendLanguageAsync(Guid callId, string language, CancellationToken cancellationToken)
        {
            _languages.Enqueue(language);
            return Task.FromResult(true);
        }
    }

    private sealed class FakeHangup : ICallHangup
    {
        public bool Called { get; private set; }

        public Task HangUpAsync(Guid callId, CancellationToken cancellationToken)
        {
            Called = true;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeJournal(CallSession call, FakeLine line) : ICallJournal
    {
        private readonly object _gate = new();

        public Task<CallSession?> GetCallAsync(Guid callId, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                // Hand out a snapshot, like the real repository does.
                return Task.FromResult<CallSession?>(new CallSession
                {
                    Id = call.Id,
                    PhoneNumber = call.PhoneNumber,
                    Language = call.Language,
                    Prompt = call.Prompt,
                    AutoPilot = call.AutoPilot,
                    MaxMinutes = call.MaxMinutes,
                    MaxHoldMinutes = call.MaxHoldMinutes,
                    Voicemail = call.Voicemail,
                    Status = call.Status,
                    Agent = call.Agent,
                    Transcript = call.Transcript.ToList(),
                    Suggestions = call.Suggestions.ToList()
                });
            }
        }

        public Task SetLanguageAsync(Guid callId, string language, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                call.Language = language;
            }

            return Task.CompletedTask;
        }

        public Task<TranscriptEntry?> AddRemoteAsync(Guid callId, string text, CancellationToken cancellationToken) =>
            Task.FromResult<TranscriptEntry?>(Add(TranscriptSpeaker.Remote, text, "conversation-relay"));

        public Task AnnotateRemoteAsync(Guid callId, Guid entryId, RemoteAnnotation annotation, bool replaceSuggestions, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                call.Transcript.First(entry => entry.Id == entryId).Translation = annotation.Translation;
                if (replaceSuggestions)
                {
                    call.Suggestions = annotation.Suggestions.ToList();
                }
            }

            return Task.CompletedTask;
        }

        public async Task<TranscriptEntry?> SayAsync(Guid callId, string spokenText, string? translation, string source, CancellationToken cancellationToken)
        {
            await line.SendTextAsync(callId, spokenText, cancellationToken);
            return Add(TranscriptSpeaker.Assistant, spokenText, source);
        }

        public Task SetTranslationAsync(Guid callId, Guid entryId, string translation, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                call.Transcript.First(entry => entry.Id == entryId).Translation = translation;
            }

            return Task.CompletedTask;
        }

        public Task AddSystemAsync(Guid callId, string text, string source, CancellationToken cancellationToken)
        {
            Add(TranscriptSpeaker.System, text, source);
            return Task.CompletedTask;
        }

        public Task SetRemoteNameAsync(Guid callId, string? name, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                call.Agent.RemoteName = name;
                RemoteNames.Add(name);
            }

            return Task.CompletedTask;
        }

        public List<string?> RemoteNames { get; } = [];

        public Task SetPendingSecretAsync(Guid callId, string? label, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                call.Agent.PendingSecret = label;
            }

            return Task.CompletedTask;
        }

        public Task SetAgentStateAsync(Guid callId, CallPhase phase, string? pendingQuestion, bool updateQuestion, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                call.Agent.Phase = phase;
                if (updateQuestion)
                {
                    call.Agent.PendingQuestion = pendingQuestion;
                }
            }

            return Task.CompletedTask;
        }

        public Task MarkInterruptedAsync(Guid callId, string? heardText, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                var last = call.Transcript.Last(entry => entry.Speaker == TranscriptSpeaker.Assistant);
                last.Interrupted = true;
                last.HeardText = heardText;
            }

            return Task.CompletedTask;
        }

        private TranscriptEntry Add(TranscriptSpeaker speaker, string text, string source)
        {
            var entry = new TranscriptEntry { Speaker = speaker, Text = text, Source = source };
            lock (_gate)
            {
                call.Transcript.Add(entry);
            }

            return entry;
        }
    }
}
