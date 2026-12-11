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
   - barge-in: on `serverContent.interrupted` the bridge sends Twilio `clear` (drops queued audio) and marks the
     assistant's line as talked over;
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
`SilenceNudgeSeconds × n` of silence (the first check after 0.6 of it; not on hold), up to `MaxSilenceNudges`, the last one asking it to hang up.
`MaxCallMinutes` and `MaxHoldMinutes` are enforced as on the text engine.

A person who calls out: whether a voice is a person or a recording is the model's own decision, and the silence
notes above only start after 10 seconds without any sound. So the bridge also watches for a call-out
(`GeminiCallBridge.HailNote`): one of the last six words heard since the assistant last spoke is "halo", "hallo",
"hello", "allô", "алло", "słucham", "слушаю" and the like, the line then goes quiet (a recording, a menu or music
would go on), and no answer has begun. The model is then told that a live person is waiting and to answer now: with
its first sentence, AI notice included, if it has not yet said a whole sentence, else in a few words. The wait is
`Gemini:HailAnswerMs` (default 1500, 0 = off) after the last sound or word, or 500 ms when the model's turn has
already ended without a sound. At most two notes, 3 seconds apart, until the assistant speaks. Never on voicemail,
while keypad tones or the assistant's own words are still playing. It needs the line to go quiet, so on a line with
constant loud noise it does not act.

A voice the model did not hear: in a rehearsal (recorded welcome, 5 quiet seconds, "Czekam, proszę. Halo?") Gemini once
neither transcribed nor answered the person for 27 seconds. `UnheardVoice` watches the sound itself: 0.3 to 6 seconds of
changing pitch (ringing and menu tones keep one pitch), then `HailAnswerMs` + 1 second of quiet without any words from
Gemini, and the model is told that someone is waiting. It shares the two-note limit above. The rehearsal scenario is
`recorded-welcome`.

The first sentence is said to the end: on a real call the receptionist's "Dobry" and "Halo" over it stopped the assistant
three times and she hung up. Until the first uncut turn has been played (at most 8 seconds, not in menus or on
voicemail) Gemini receives silence instead of the line. The recording keeps everything.

Words a live person left unanswered: after `report_line` "human" the model sometimes says nothing. `HailAnswerMs` + 0.5
seconds later it gets one note to answer.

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
  "HailAnswerMs": 1500,                               // a "Halo?" left unanswered this long gets a note; 0 = off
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

A later call the same day went the other way: after a recorded welcome the receptionist said "Czekam, proszę",
"Halo? Proszę", "Halo? Halo?" into silence and hung up on the first sentence. Nothing in the bridge made the model
answer: the model kept quiet (most likely it took her for more of the recording; its goal also said to stay silent
until a live person speaks), and the first silence note comes after 10 quiet seconds, counted again from each
"Halo?". Now
the bridge tells the model that a live person is waiting (see "A person who calls out" above), and the instruction
says that a short call-out followed by quiet is a person, also right after a recording. The same note asks for the
first sentence from the beginning when a "Halo?" cut the opening off and the model did not start again by itself.
The goal of that call also worded the first sentence ("say that you call on behalf of the patient ..."), and the
assistant said exactly that, without the AI notice: the instruction now says to keep the goal's wording and still
say in that sentence that it is an AI assistant.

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
