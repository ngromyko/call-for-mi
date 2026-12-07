using CallForMe.Api.Contracts;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using CallForMe.Api.Services.GeminiLive;
using Microsoft.Extensions.Options;
using static CallForMe.Api.Endpoints.EndpointHelpers;
using static CallForMe.Api.Endpoints.PaymentHelpers;

namespace CallForMe.Api.Endpoints;

public static class AdminEndpoints
{
    public static void MapAdminEndpoints(this WebApplication app)
    {
        app.MapGet("/api/admin/status", (HttpRequest request, IOptionsMonitor<AdminOptions> admin) => Results.Ok(new
        {
            configured = admin.CurrentValue.IsConfigured,
            authenticated = IsAdmin(request, admin.CurrentValue)
        }));

        app.MapGet("/api/admin/users", async (
            HttpRequest request,
            IOptionsMonitor<AdminOptions> admin,
            IUserRepository users,
            CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(request, admin.CurrentValue))
            {
                return AdminRequired();
            }

            return Results.Ok(await users.ListWithStatsAsync(cancellationToken));
        });

        app.MapGet("/api/admin/promocodes", async (
            HttpRequest request,
            IOptionsMonitor<AdminOptions> admin,
            IBillingRepository billing,
            CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(request, admin.CurrentValue))
            {
                return AdminRequired();
            }

            return Results.Ok(await billing.ListPromoCodesAsync(cancellationToken));
        });

        app.MapPost("/api/admin/promocodes", async (
            CreatePromoCodeRequest request,
            HttpRequest httpRequest,
            IOptionsMonitor<AdminOptions> admin,
            IBillingRepository billing,
            CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(httpRequest, admin.CurrentValue))
            {
                return AdminRequired();
            }

            var errors = ValidateCreatePromoCode(request);
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            var promo = await billing.CreatePromoCodeAsync(
                request.Code.Trim(),
                request.Amount,
                request.MaxRedemptions,
                request.ExpiresAt,
                cancellationToken);
            return Results.Created($"/api/admin/promocodes/{promo.Id}", promo);
        });

        app.MapPatch("/api/admin/promocodes/{id:guid}", async (
            Guid id,
            SetPromoCodeActiveRequest request,
            HttpRequest httpRequest,
            IOptionsMonitor<AdminOptions> admin,
            IBillingRepository billing,
            CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(httpRequest, admin.CurrentValue))
            {
                return AdminRequired();
            }

            var promo = await billing.SetPromoCodeActiveAsync(id, request.Active, cancellationToken);
            return promo is null ? Results.NotFound() : Results.Ok(promo);
        });

        app.MapGet("/api/admin/ton-payments", async (
            HttpRequest request,
            IOptionsMonitor<AdminOptions> admin,
            IBillingRepository billing,
            CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(request, admin.CurrentValue))
            {
                return AdminRequired();
            }

            return Results.Ok(await billing.ListTonPaymentsAsync(null, cancellationToken));
        });

        // Opens one Gemini Live session with the saved key and model, asks for a short spoken reply and reports what
        // came back and how fast, so the engine can be checked without placing a phone call. The key is never returned.
        app.MapPost("/api/admin/gemini-selftest", async (
            HttpRequest request,
            IOptionsMonitor<AdminOptions> admin,
            IOptionsMonitor<GeminiLiveOptions> gemini,
            IGeminiLiveConnector connector,
            CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(request, admin.CurrentValue))
            {
                return AdminRequired();
            }

            var options = gemini.CurrentValue;
            var language = Query(request, "lang", "ru-RU");
            var voice = Query(request, "voice", string.IsNullOrWhiteSpace(options.Voice) ? GeminiLiveOptions.DefaultVoice : options.Voice.Trim());
            var probe = await GeminiProbe.RunAsync(connector, options, voice, language, "Поздоровайся и скажи, что связь работает.", cancellationToken);
            return Results.Ok(new
            {
                ok = probe.Error is null && probe.Audio.Length > 0,
                stage = probe.Stage,
                error = probe.Error,
                model = options.ModelOrDefault,
                voice,
                language,
                setupMs = probe.SetupMs,
                firstAudioMs = probe.FirstAudioMs,
                replyMs = probe.ReplyMs,
                audioSeconds = Math.Round(probe.Audio.Length / 2.0 / GeminiLiveProtocol.OutputSampleRate, 2),
                transcript = probe.Transcript
            });
        });

        // A sample of one Gemini voice as the other side of a phone call hears it (8 kHz, through the same filter and
        // mu-law as a real call), so the admin can pick a voice by ear. Admin only: every sample is a paid Gemini turn.
        app.MapGet("/api/admin/gemini-voice-sample", async (
            HttpRequest request,
            IOptionsMonitor<AdminOptions> admin,
            IOptionsMonitor<GeminiLiveOptions> gemini,
            IGeminiLiveConnector connector,
            CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(request, admin.CurrentValue))
            {
                return AdminRequired();
            }

            var voice = GeminiVoices.Prebuilt.FirstOrDefault(name =>
                string.Equals(name, Query(request, "voice", ""), StringComparison.OrdinalIgnoreCase));
            if (voice is null)
            {
                return Results.BadRequest(new { detail = "Unknown voice." });
            }

            var language = Query(request, "lang", "ru-RU");
            var text = language.StartsWith("pl", StringComparison.OrdinalIgnoreCase)
                ? "Powiedz naturalnie, jak w rozmowie telefonicznej: Dzień dobry, dzwonię w imieniu klienta, chciałbym umówić wizytę na piątek po południu. Czy to możliwe?"
                : language.StartsWith("en", StringComparison.OrdinalIgnoreCase)
                    ? "Say naturally, as on a phone call: Hello, I'm calling on behalf of a client, I'd like to book an appointment for Friday afternoon. Is that possible?"
                    : "Скажи естественно, как в телефонном разговоре: Здравствуйте, я звоню по поручению клиента, хотел бы записаться на приём в пятницу после обеда. Это возможно?";
            var probe = await GeminiProbe.RunAsync(connector, gemini.CurrentValue, voice, language, text, cancellationToken);
            if (probe.Audio.Length == 0)
            {
                return Results.Problem(title: "No audio", detail: probe.Error ?? "Gemini returned no audio.", statusCode: StatusCodes.Status502BadGateway);
            }

            var phone = new Downsampler24To8().ProcessBytes(probe.Audio);
            var heard = MuLaw.Decode(MuLaw.Encode(phone));
            return Results.File(Wav(Pcm16.ToBytes(heard), 8000), "audio/wav");
        });
    }

    private static string Query(HttpRequest request, string name, string fallback) =>
        request.Query[name].ToString().Trim() is { Length: > 0 and <= 40 } value ? value : fallback;

    private static byte[] Wav(byte[] pcm16, int sampleRate)
    {
        using var stream = new MemoryStream(44 + pcm16.Length);
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(36 + pcm16.Length);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(sampleRate);
        writer.Write(sampleRate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(pcm16.Length);
        writer.Write(pcm16);
        writer.Flush();
        return stream.ToArray();
    }
}

/// <summary>One short Gemini Live turn outside a call: for the admin's self-test and voice samples.</summary>
internal static class GeminiProbe
{
    internal sealed record Result(string Stage, string? Error, long? SetupMs, long? FirstAudioMs, long? ReplyMs, byte[] Audio, string Transcript);

    public static async Task<Result> RunAsync(
        IGeminiLiveConnector connector,
        GeminiLiveOptions options,
        string voice,
        string language,
        string ask,
        CancellationToken cancellationToken)
    {
        if (!options.IsConfigured)
        {
            return new Result("key", "Gemini API key is not set.", null, null, null, [], "");
        }

        var setup = new GeminiSessionSetup(
            options.ModelOrDefault,
            "You are a phone assistant. Answer with one or two natural sentences in the requested language, as you would speak on a phone call.",
            voice,
            language,
            [],
            ThinkingLevel: string.IsNullOrWhiteSpace(options.ThinkingLevel) ? null : options.ThinkingLevel);

        var clock = System.Diagnostics.Stopwatch.StartNew();
        long? setupMs = null, firstAudioMs = null, doneMs = null;
        using var audio = new MemoryStream();
        var transcript = new System.Text.StringBuilder();
        string? error = null;
        var stage = "connect";
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(25));
        try
        {
            await using var session = await connector.ConnectAsync(setup, timeout.Token);
            stage = "setup";
            while (true)
            {
                var message = await session.ReceiveAsync(timeout.Token);
                if (message is null)
                {
                    error ??= "Gemini closed the session.";
                    break;
                }

                if (message.Error is not null)
                {
                    error = message.Error;
                    break;
                }

                if (message.SetupComplete && setupMs is null)
                {
                    setupMs = clock.ElapsedMilliseconds;
                    stage = "reply";
                    await session.SendAsync(GeminiLiveProtocol.Text(ask), timeout.Token);
                }

                foreach (var chunk in message.Audio)
                {
                    firstAudioMs ??= clock.ElapsedMilliseconds;
                    audio.Write(chunk);
                }

                if (!string.IsNullOrEmpty(message.OutputTranscription))
                {
                    transcript.Append(message.OutputTranscription);
                }

                if (message.TurnComplete && setupMs is not null)
                {
                    doneMs = clock.ElapsedMilliseconds;
                    stage = "done";
                    break;
                }
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            error = $"Timed out at stage '{stage}' after {clock.ElapsedMilliseconds} ms.";
        }
        catch (GeminiLiveException exception)
        {
            error = exception.Message;
        }

        return new Result(
            stage,
            error,
            setupMs,
            firstAudioMs is null || setupMs is null ? null : firstAudioMs - setupMs,
            doneMs is null || setupMs is null ? null : doneMs - setupMs,
            audio.ToArray(),
            transcript.ToString().Trim());
    }
}
