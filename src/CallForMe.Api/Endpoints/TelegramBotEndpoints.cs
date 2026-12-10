using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Options;
using static CallForMe.Api.Endpoints.EndpointHelpers;

namespace CallForMe.Api.Endpoints;

public static class TelegramBotEndpoints
{
    public static void MapTelegramBotEndpoints(this WebApplication app)
    {
        // Telegram posts every message sent to the bot here (registered by TelegramBotService).
        app.MapPost(TelegramBotService.WebhookPath, async (HttpContext context, TelegramBotService bot) =>
        {
            if (!bot.Enabled)
            {
                return Results.NotFound();
            }

            var secret = context.Request.Headers["X-Telegram-Bot-Api-Secret-Token"].ToString();
            if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(bot.WebhookSecret)))
            {
                return Results.Unauthorized();
            }

            JsonNode? update;
            try
            {
                update = await JsonNode.ParseAsync(context.Request.Body, cancellationToken: context.RequestAborted);
            }
            catch (System.Text.Json.JsonException)
            {
                return Results.Ok();
            }

            bot.Accept(update, LoopbackUrl(context));
            return Results.Ok();
        });

        // The bot token is pasted on the admin page; it is never sent back to the page.
        app.MapPost("/api/config/telegram-bot", async (
            HttpRequest httpRequest,
            SaveTelegramBotRequest request,
            IOptionsMonitor<AdminOptions> admin,
            LocalSettingsWriter writer,
            CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(httpRequest, admin.CurrentValue))
            {
                return AdminRequired();
            }

            var secret = (request.LoginSecret ?? "").Trim();
            if (request.LoginSecret is not null)
            {
                if (secret.Length is < 8 or > 256 || secret.Any(char.IsWhiteSpace))
                {
                    return Results.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["loginSecret"] = ["Секрет входа выдаёт @BotFather в настройках Web Login бота."]
                    });
                }

                await writer.SaveTelegramLoginSecretAsync(secret, cancellationToken);
            }

            if (request.BotToken is null)
            {
                return Results.Ok(new { saved = true });
            }

            var token = request.BotToken.Trim();
            if (token.Length > 0 && !System.Text.RegularExpressions.Regex.IsMatch(token, @"^\d{5,}:[A-Za-z0-9_-]{30,}$"))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["botToken"] = ["Токен выглядит как 123456789:AA…, его выдаёт @BotFather."]
                });
            }

            await writer.SaveTelegramBotTokenAsync(token, cancellationToken);
            return Results.Ok(new { saved = true });
        });
    }

    private static string LoopbackUrl(HttpContext context)
    {
        var configured = context.RequestServices.GetRequiredService<IConfiguration>()["Mcp:LoopbackUrl"];
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return configured.TrimEnd('/');
        }

        var addresses = context.RequestServices.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()?.Addresses ?? [];
        var address = addresses.FirstOrDefault(item => item.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            ?? addresses.FirstOrDefault();
        if (address is null)
        {
            return $"{context.Request.Scheme}://{context.Request.Host}";
        }

        return address
            .Replace("://+", "://127.0.0.1", StringComparison.Ordinal)
            .Replace("://*", "://127.0.0.1", StringComparison.Ordinal)
            .Replace("://[::]", "://127.0.0.1", StringComparison.Ordinal)
            .Replace("://0.0.0.0", "://127.0.0.1", StringComparison.Ordinal)
            .TrimEnd('/');
    }
}
