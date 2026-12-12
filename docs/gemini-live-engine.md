# Gemini Live call engine

CallForMe has two engines that carry the voice of a call. The admin picks one on the Admin page
(Settings → Call engine). The choice applies to calls placed after it is saved.

| | ConversationRelay (default) | Gemini Live (new, off by default) |
|---|---|---|
| Twilio product | `<Connect><ConversationRelay>` | `<Connect><Stream>` (Media Streams, bidirectional) |
| Who hears | Twilio STT (Deepgram/Google) | Gemini (native audio in) |
| Who thinks | our LLM (`AiConversationService.DecideAsync`) | Gemini Live, with the same goal and rules in its system instruction |
| Who speaks | Twilio TTS (ElevenLabs/Google/Amazon) | Gemini (native audio out) |
| Transcript text | the recogniser's words | Gemini's input/output transcriptions |
| Translations, suggestions, summary, title | our LLM | our LLM (unchanged) |

## Flow of a Gemini Live call

1. `POST /api/calls` places the call with Twilio exactly as before (same status callbacks and billing).
2. When the callee answers, Twilio asks `POST /twilio/voice`. With `CallEngine:Engine = GeminiLive` **and** a Gemini
   key set, the answer is:
   ```xml
   <Response><Connect><Stream url="wss://<PublicBaseUrl>/twilio/media-stream">
     <Parameter name="callId" value="…"/><Parameter name="token" value="…"/>
   </Stream></Connect></Response>
   ```
   Twilio forbids query strings on a stream URL, so the call id and a token travel as custom parameters.
   The token is `HMAC-SHA256(TwilioAuthToken, "media-stream:" + callId)`; the server checks it on the `start`
   message, and checks `X-Twilio-Signature` on the WebSocket handshake whenever Twilio sends one.
3. `/twilio/media-stream` (`TwilioWebhookEndpoints.HandleMediaStreamAsync`) accepts the socket. On `start` it calls
   `ConversationOrchestrator.MarkConnectedAsync` (status InProgress, `AnsweredAt` set: the same moment the
   ConversationRelay `setup` message marks today, so minute billing and the no-answer refund behave as before) and
   starts a `GeminiCallBridge`.
4. The bridge (`Services/GeminiLive/GeminiCallBridge.cs`):
   - opens a Gemini Live session (`GeminiLiveConnector`) with the setup from `GeminiCallPrompt` (system instruction
     from the call's goal, attached documents, call language and the user's language; voice; `languageCode`;
     input and output transcription on; sliding-window context compression; session resumption; five tools);
   - phone → Gemini: 8 kHz μ-law → PCM16 → 16 kHz (linear interpolation) → `realtimeInput.audio`
     (`audio/pcm;rate=16000`). Audio that arrives before `setupComplete` is held (up to 3 s) so a quick "Hello?"
     is not lost;
   - Gemini → phone: 24 kHz PCM16 → 31-tap low-pass (3.4 kHz) → every third sample → μ-law → Twilio `media`;
   - barge-in: on `serverContent.interrupted` the bridge sends Twilio `clear` (drops queued audio), marks the
     assistant's line as talked over and tells the model how much of the reply was heard;
   - transcript: input transcription fragments are shown live (`RemotePartial` over SignalR) and become one
     `Remote` entry when Gemini starts answering or after 1.2 s without new words; output transcription becomes an
     `Assistant` entry (source `autopilot`) at `generationComplete`/`turnComplete`/`interrupted`. Both get a
     translation into the user's language from `ICallBrain` (the main AI), and in manual mode remote lines also get
     reply suggestions, exactly as on the text engine. Transcript writes go through an ordered queue so the audio
     path never waits on the database.
5. The call ends the way it does today: Twilio's status callback (`/twilio/status`) sets the final status, billing,
   cost refresh and summary. The bridge closes the Gemini session on Twilio `stop`, a closed socket, or a hang-up.

## Tools (function calling)

| Tool | What the bridge does |
|---|---|
| `ask_user(question)` | Sets `Agent.PendingQuestion` (UI question card + push). The user's reply arrives later as text. |
| `press_digits(digits)` | Plays DTMF tones in-band into the media stream (see below), writes a `dtmf-sent` line, phase → Menu. |
| `request_secret_code(what)` | Sets `Agent.PendingSecret`; the user types the code on their keypad. |
| `report_line(kind, speaker_name)` | Phase (Talking / Menu / OnHold / Voicemail, with the hold lines) and the speaker's name. |
| `end_call(reason)` | Waits until Gemini's turn is complete, sends a Twilio `mark`, and hangs up when Twilio echoes it (the goodbye has been played), at most 12 s later. Same `ICallHangup` path as the text engine; `voicemail` reason gives the voicemail line. |

User actions reach a live Gemini call through `GeminiBridgeRegistry`:

- `POST /api/calls/{id}/messages` (page, Telegram bot, MCP): sent to Gemini as `realtimeInput.text`
  `"[USER] …"`, which also clears the pending question. With a suggestion's `spokenText` or in manual mode it tells
  Gemini to say it. The typed text is kept as a `user-instruction` note line; what Gemini actually says comes in
  through its transcription.
- `POST /api/calls/{id}/secret-digits`: DTMF tones only. The digits never reach Gemini or the transcript (`•••`).
- `POST /api/calls/{id}/autopilot`: Gemini is told that manual mode started or ended.
- Keypad presses by the other side (`dtmf` events) are written down and passed to Gemini as a note.

Silence: Gemini only speaks when it hears something, so the bridge sends notes like the text engine's events:
after `CallAgent:OpeningDelayMs` with nobody talking ("start the conversation"), and after
`SilenceNudgeSeconds × n` of silence (not on hold), up to `MaxSilenceNudges`, the last one asking it to hang up. If nobody has said a word since the
pickup, the second check, 10 seconds after the first, is the last.
`MaxCallMinutes` and `MaxHoldMinutes` are enforced as on the text engine.

Words left without an answer: whether a voice is a person or a recording is the model's own decision, and it once left a
receptionist saying "Halo?" until she hung up. So when the other side has said something (a piece of sound under 5
seconds; longer is a recording), the line has been quiet for `CallAgent:AnswerNudgeMs` (2000, 0 = off) and the assistant
has not started to speak, the model is told once that someone is waiting. Not in menus or on voicemail. When the model has
just reported a live person and ended its turn without a word (a real call: "Halo. Halo." and they hung up after 9
seconds), it is told after half a second.

The first sentence is said to the end: on a real call the receptionist's "Dobry" and "Halo" over it stopped the assistant
three times and she hung up. Until the first uncut turn has been played (at most 8 seconds, not in menus or on
voicemail) Gemini receives silence instead of the line. A recording, if kept, has everything.

Failures: if the Gemini session cannot open, or closes and cannot be resumed (up to 3 resumptions with the last
`sessionResumptionUpdate` handle, also used on `goAway`), the bridge writes an `ai-error` line and hangs up: without
Gemini nobody speaks on the line.

### Why in-band DTMF

Media Streams has no "send digits" message. Updating the live call with `<Play digits>` replaces its TwiML, which
ends the `<Connect><Stream>` and with it the Gemini session (it could be reconnected with a resumption handle, but the
gap and the reconnect are worse). So the bridge synthesises the standard DTMF tone pairs (160 ms tone, 90 ms gap,
about −9 dBFS per tone, `w` = 0.5 s pause) and plays them as audio in the stream. Over G.711 this is how in-band DTMF
works and IVRs normally detect it; it must be confirmed on real menus (see below).

## Configuration

Saved from the Admin page into `appsettings.Local.json` by `LocalSettingsWriter.SaveCallEngineAsync`
(`POST /api/config/call-engine`, admin only). The key is never sent back to the page or logged; an empty key field
keeps the saved one.

```json
"CallEngine": { "Engine": "ConversationRelay" },     // or "GeminiLive"
"Gemini": {
  "ApiKey": "",                                       // or env GEMINI_API_KEY
  "Model": "gemini-3.8-live",                         // stable Live model as of Dec 2026; gemini-4-live is newer
  "Voice": "",                                        // empty = per language, then "Kore"
  "VoicesByLanguage": { "ru": "Aoede" },              // optional, file only
  "ThinkingLevel": "",                                // optional, gemini-4-live only (MINIMAL…HIGH)
  "Endpoint": "wss://generativelanguage.googleapis.com/ws/google.ai.generativelanguage.v1beta.GenerativeService.BidiGenerateContent"
}
```

Gemini Live is only used when the engine is `GeminiLive` **and** a key is set; otherwise calls stay on
ConversationRelay. The key goes in the `key` query parameter of the WebSocket URL (the documented method); socket
errors are replaced by messages that cannot contain the URL.

Voice: the 3.x Live models have 30 prebuilt voices, all multilingual. The accent comes from `languageCode`, set to the
call language (the user's choice, else the number's country, else en-US). Older `*native-audio*` models get no
`languageCode`, as they reject it. The user's ElevenLabs voice choice does not apply to this engine.

## Costs (per minute of call, list prices Dec 2026)

| | ConversationRelay | Gemini Live |
|---|---|---|
| Twilio voice (outbound, US) | ~$0.014 | ~$0.014 |
| Twilio add-on | ConversationRelay $0.07 | Media Streams ~$0.004 |
| Speech + LLM | TTS/STT included above; our LLM per turn | Gemini audio in $0.005/min (≈$3 / 1M tokens) + audio out $0.018/min of speech (≈$12 / 1M tokens) |
| Translations / summary | our LLM | our LLM (same) |

Gemini bills listening for the whole call and speaking only while it talks, so a typical call is roughly
$0.005 + $0.018 × (share of time the assistant talks) per minute. Token counts per call are logged when the bridge
closes. `CallBilling` still estimates provider cost with ConversationRelay rates (the engine is not stored on the
call); the customer price is unchanged.

## The opening (December 2026)

Three real calls to dental receptions ended within 15 to 45 seconds: the assistant spent its first sentence on
"I am an AI assistant ... and I will pass our conversation on", a "halo?" cut it off, it carried on from the middle,
and the receptionist hung up without hearing why it called. The instruction now asks for one short first sentence
(greeting, AI assistant for the client, the purpose in a few words), a restart from the beginning when cut off, and
the "I will pass the conversation on" notice in the next turn. Recorded welcomes ("calls are recorded, you will be
connected") are named as recordings to stay silent on.

A later call the same day went the other way: after a recorded welcome the receptionist said "Czekam, proszę", "Halo?"
into silence and hung up on the first sentence. See "Words left without an answer" above.

## What a day of real calls showed (11 December 2026)

41 real calls and their timelines were read, then the same faults were reproduced in rehearsals. What changed:

- **Who is speaking is decided by Gemini's own voice detection.** The server sends `voiceActivity`
  (`ACTIVITY_START` / `ACTIVITY_END`) for the audio it hears. The checks "words were left without an answer" and
  "the line is silent" now count from those marks; the line's sound level is used only until the first mark arrives.
  On a noisy line the level never drops, and the checks used to wait for ever (100 s of silence in a rehearsal).
- **The model is told how much of a cut-off reply was heard.** The bridge knows how many seconds of the reply the
  line has played, takes that share of the reply's words (whole words) and sends a note: "They heard only this much
  of it: …". The transcript keeps the heard part. Before, the model believed it had said all of it and went on from
  the end. A reply cut off in its last tenth gets no note.
- **What is said over the first sentence is kept.** The first sentence is still said to the end, but the sound that
  came during it is held (up to 8 s) and sent to the model once the sentence is over, unless the other side then
  listened to the rest in silence for 2.5 s or more (a lone "Halo?" at the start needs no second answer).
- **One introduction.** The prompt says "Introduce yourself once"; the notes that ask for an answer say "do not
  introduce yourself again" once the first sentence is out. The model no longer says it will "pass the call on to
  the client", which people took for a transfer and waited.
- **A function that is the whole turn no longer ends in silence.** `ask_user`, `request_secret_code` and
  `report_line` are answered when the turn ends: `SILENT` when the turn spoke, `WHEN_IDLE` when it held only the
  function and words are due. Answered at once, gemini-4-live often ended the turn without a sound.
- **A short sound that gave no words** ("mhm" the server neither marks as speech nor transcribes) gets a note after
  `AnswerNudgeMs`, so the assistant goes on instead of waiting for the silence check.
- **The silence check comes after 7 s** (`CallAgent:SilenceNudgeSeconds`), not 10.
- **How the line went away is written down.** `remote-hangup` only when Twilio sent `stop`; `line-lost` when the
  socket closed without it; `service-restart` when our process was stopping. Twilio gives no reason for a `stop`
  in real time (Voice Insights has `disconnected_by`, paid and late). Two of the day's calls were cut by a deploy:
  the deploy now waits (up to 5 min) until `/health` reports `activeCalls: 0`.
- **Transcription is told the language only when the user chose it** (`inputAudioTranscription.languageCodes`).
  On a call whose language is open it gets no hint. A lone "halo/hallo/alo" is not taken as a reason to switch
  language.
- **The silence note says "speak now" first**, and "unless asked to wait" as the exception. Worded the other way
  round, the model sat through two checks and 33 s of dead air after its own question.
- **The language check hears only speech.** Hold music the model had not reported was read as French, then twice
  as English, and the call went on in English. Once the server reports voices, only what it marks as speech is sent
  to the check.
- **A voicemail message says who is calling** in the default mode too (it did only in "leave a message" mode).
- **A function-only turn is followed by speech only when a person is on the line.** Made to go on after
  `request_secret_code` on a bank menu, the model said its own instruction aloud.
- **A reply stopped by our own message is told apart from one talked over.** Text sent to the model (a typed
  instruction, the note about the code) stops its speech and the server reports `interrupted`; when the server hears
  no voice at that moment, the note says the message stopped the reply, not the other side.
- **Music is not silence.** The silence check goes by the sound on the line (so hold music the model did not
  report still counts as sound); only "has the other side finished speaking" goes by the server's voice detection.

Measured, 18 rehearsal calls each: with phone audio sent as 16 kHz the reply comes a median 1.03 s after the other
side's last word (90 % within 1.38 s); sent as 8 kHz (`Gemini:InputSampleRate = 8000`) it is 1.30 s / 1.92 s and
sessions were aborted by the server (aborts were later seen at 16 kHz as well, two calls at the same instant, so
they may not be the rate's doing). 16 kHz stays the default. Of that second, 0.5 s is `SilenceDurationMs`.

Twilio's `<Stream>` has no echo or noise setting; `echoPromptFiltering`, `ignoreBackchannel` and
`interruptSensitivity` belong to ConversationRelay only. Gemini Live cancels no echo either.

### Echo of the assistant's own voice

A speakerphone or a poor line returns what we play, a fraction of a second later and quieter. The server takes it for
the other side: in the `echo` rehearsal (a third of the level, 240 ms late) the assistant was cut off after half a
second 11 and 25 times in two calls, and its own words were written down as theirs.

`EchoGuard` (one per call) keeps how loud each 20 ms we played was (`Played`, with the moment the line starts
playing it; `Dropped` when the queue is cleared) and compares it with the level of what comes back, at every delay
from 40 ms to 1.2 s. When one delay fits (correlation of 0.65 or more over about 1.5 s of the assistant's speech), an
incoming frame no louder than 2.5 times the echo expected at that moment is the echo: the model gets silence for it,
and it does not count as sound for any check on the line. A person speaking up over the echo is louder and passes.
The echo is taken for gone when most frames come back far quieter than expected. On a line without echo nothing
fits and nothing is held back. What was kept during the first sentence is judged again once the sentence is over,
as the echo is often recognised only halfway through it. The timeline says when the guard switches on, with the
delay and the level it found.

### Where a reply's second goes

Measured in rehearsals (no phone network): about 0.85 s from the end of the other side's speech to the server's
"speech ended", of which 0.5 s is `Gemini:SilenceDurationMs`; then 0.1 to 0.3 s to the first audio. A real call adds
the way to Twilio and back, twice per exchange. The bridge sends one `mark` with nothing to play before it when the
session is ready; the timeline line "a round trip to Twilio takes N ms" shows that distance for each real call. The
account uses Twilio's default region (US1) while the server is in Germany.

`SilenceDurationMs` 300 instead of 500 did not make replies faster: median 1.09 s against 1.03 s, 90 % within 1.51 s
against 1.22 s (12 calls, `short-answers` and `hesitant`, 11 December 2026). The server's wait for the end of speech
does not follow the setting in that range, so it stays at 500. `Gemini:HighEndSensitivity` (the API's
`END_SENSITIVITY_HIGH`) is there to try next and is off: no call has run with it yet. In `hesitant` (pauses in the
middle of every sentence) the assistant did not once answer into a pause, at 500 or at 300.

In the live `echo` rehearsal the guard found the echo within the first two seconds of the assistant's speech (220 to
240 ms, 28 to 32 %) and the assistant was not cut off once in three calls.

### Speech the server holds open

On 11 December two of a paying client's first four calls (US numbers, through Claude) opened with 6.5 and 11 s of
silence after "Hello?": the server reported "speech starts" at the hello and "speech ends" only 6 to 10 s later,
while the line carried nothing above the sound level, and the model waits for the end of speech. One person hung up.
The `office` rehearsal (quiet talk in the room behind, under the sound level) does the same, 3 calls of 3: speech
held 5.4 to 8.5 s. `END_SENSITIVITY_HIGH` did not help (5.1 and 7.1 s); with `START_SENSITIVITY_LOW` as well it was
1.9 and 4.6 s.

What the bridge does: after a second of nothing on the line under the server's "speech", it sends `audioStreamEnd`,
as the API asks of a client whose audio pauses, once per piece of speech, and goes on sending audio. The server ended
the speech 0.1 to 0.2 s later in 3 calls of 3, and the first words came at 2.8 to 2.9 s instead of 6.6 to 10. The
timeline says "told it the audio has paused" each time.

The echo guard acts only on an echo of at least 8 % of the level: background talk once fitted at 3 %, and holding
back everything up to 2.5 times so weak an echo would hide quiet speech.

### Waiting for the client's answer

After `ask_user` the other side has been told to wait, so quiet on the line is our own doing. Until the client
answers, the silence checks say so instead of "ask whether they can hear you": twice the model is told to say it is
still waiting (after about 7 and 21 s of quiet), and the third time (about 42 s) to say it could not get the answer,
settle what it can without it and end the call. What the other side says meanwhile gets a note of its own: stay
silent if they only agreed to wait, and do not say the answer is coming. Before this the model asked a person who
was waiting whether they could hear it, and in a rehearsal it kept promising "one more moment" until the time ran out.

### Rehearsals

`CallRehearsal` has 27 scenarios (four of them, `dutch`, `swedish`, `danish` and `norwegian`, check the languages added in December 2026); eight are there to break the engine: `echo` (the line returns the assistant's voice),
`noise-bursts` (clicks over its speech), `cant-hear`, `screening` ("who is this? a robot?"), `interrupt-hard`
(every reply talked over), `pause-mid` (the other side gone for 12 s), `hesitant` (pauses in the middle of every
sentence) and `voicemail-late-beep` (the beep comes 1.5 s after the greeting; the model has so far always started its
message in that gap, 0.5 to 0.8 s before the beep, and the beep never cut it off). Each report now measures, frame by frame,
the longest silence on the line, how long both sides spoke at once, the assistant's longest stretch of speech and how
often the other side had to speak again because no reply came. `tests/CallForMe.Tests/LiveRehearsalProbe.cs` runs
them against the real API without a server (`CALLFORME_GEMINI_KEY`, `CALLFORME_REHEARSALS`, `CALLFORME_REHEARSAL_RUNS`)
and prints reply-time percentiles and the checks that fail most.

## Timeline of a call

`GET /api/admin/calls/{id}/trace`: one line per event with seconds since pickup (sound on the line, words back from
Gemini, the assistant starting, being cut off, functions, notes sent to the model). No words of the conversation. Kept
14 days in `data/call-traces`.

## What still needs checking on a real call

Nothing here has been tried on a real phone call yet; the tests cover the codec, message formats, TwiML choice,
settings and the bridge logic against fakes.

- **Protocol details against the live API**: the exact nesting of `speechConfig`, that `scheduling` values `SILENT`
  and `WHEN_IDLE` are accepted in tool responses, that `toolCall` arrives as expected for `gemini-3.8-live` (tools are
  non-blocking by default there), and that the chosen model id exists for the key's project. A refused setup shows
  in the log as "Gemini Live closed the session … <reason>" and the call ends with an `ai-error` line.
- **Twilio handshake signature**: whether Twilio signs the Media Streams WebSocket handshake. If it does and
  validation fails because of URL formatting, calls end at once; the per-call token alone is enough to authenticate.
- **Latency**: time from the callee's last word to the first audio back (Gemini VAD end-of-speech plus generation).
  `Gemini:SilenceDurationMs` (default 500, 0 = server default of about 800) and `Gemini:LowStartSensitivity`
  (default off) are sent as `realtimeInputConfig.automaticActivityDetection`. The log line "first assistant audio
  N ms after pickup" shows how long the other side waited for a voice.
- **Voicemail and IVR behaviour**: whether Gemini stays silent on hold music and recorded announcements, recognises
  voicemail beeps, and whether IVRs detect the in-band DTMF tones (tone length and level may need tuning; some
  carriers strip in-band tones if RFC 2833 is negotiated).
- **Voice quality**: 24 kHz → 8 kHz downsampling and μ-law, echo of the assistant's own voice coming back on the line
  (Twilio sends only the callee's track, but a speakerphone can echo it), barge-in sensitivity on noisy lines.
- **Manual mode**: Gemini answers whenever it hears speech, so manual mode relies on the instruction to hold and wait
  for `[USER]` messages; check that it really does.
- **Long calls**: session resumption on `goAway` near the 15-minute session limit, and transcript continuity across it.
- **Transcript quality**: Gemini's input transcription on phone audio vs. Deepgram, and the 1.2 s line-splitting rule.
- **Billing estimate**: `CallBilling` provider-cost figures still use ConversationRelay rates for Gemini calls.

## Another carrier later

The bridge talks to the phone side only through `IMediaStreamSink` and `MediaStreamProtocol` (Twilio's JSON with
base64 μ-law). A Telnyx media stream or a SIP/BYOC gateway would need its own message parser/builder, TwiML-equivalent
and hang-up call; the audio conversion, Gemini session, tools and transcript handling stay the same.
