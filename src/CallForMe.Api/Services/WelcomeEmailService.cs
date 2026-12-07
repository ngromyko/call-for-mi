using System.Net.Http.Json;
using CallForMe.Api.Options;
using Microsoft.Extensions.Options;

namespace CallForMe.Api.Services;

public sealed record MailRequest(
    string Template,
    string To,
    string Language,
    IReadOnlyDictionary<string, string> Data,
    string? IdempotencyKey = null);

/// <summary>Sends one templated mail through the shared mail service.</summary>
public interface IMailSender
{
    Task SendAsync(MailRequest request, CancellationToken cancellationToken);
}

// One HTTP call to the mailer: POST {ServiceUrl}/send with the project key. The mailer renders the
// branded template in the language asked for and hands it to the mail provider.
public sealed class HttpMailSender(IHttpClientFactory httpFactory, IOptionsMonitor<MailOptions> options) : IMailSender
{
    public async Task SendAsync(MailRequest request, CancellationToken cancellationToken)
    {
        var settings = options.CurrentValue;
        using var message = new HttpRequestMessage(HttpMethod.Post, settings.ServiceUrl.TrimEnd('/') + "/send")
        {
            Content = JsonContent.Create(new
            {
                template = request.Template,
                to = request.To,
                language = request.Language,
                data = request.Data,
                idempotencyKey = request.IdempotencyKey
            })
        };
        message.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", settings.ProjectKey);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        using var response = await httpFactory.CreateClient(nameof(HttpMailSender)).SendAsync(message, timeout.Token);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException($"Mail service answered {(int)response.StatusCode}: {body[..Math.Min(body.Length, 300)]}");
        }
    }
}

/// <summary>
/// The welcome mail, once per account, after the first sign-in that gives an email (Google today).
/// Never in the way of signing in: Queue returns at once, and a failure is only logged.
/// </summary>
public sealed class WelcomeEmailService(
    IUserRepository users,
    IMailSender mail,
    IOptionsMonitor<MailOptions> options,
    ILogger<WelcomeEmailService> logger)
{
    public static readonly IReadOnlySet<string> Languages = new HashSet<string> { "ru", "uk", "en", "pl", "es", "de" };

    /// <summary>The UI language as the site sent it, or null when it is not one of the six.</summary>
    public static string? NormalizeLanguage(string? language)
    {
        var code = (language ?? "").Trim().ToLowerInvariant();
        code = code.Length >= 2 ? code[..2] : code;
        return Languages.Contains(code) ? code : null;
    }

    /// <summary>Fire-and-forget: starts the send in the background and returns.</summary>
    public void Queue(Guid userId)
    {
        if (!options.CurrentValue.IsConfigured)
        {
            return;
        }

        _ = Task.Run(() => SendAsync(userId, CancellationToken.None));
    }

    /// <summary>Sends the welcome mail if this account has an email and has not had it yet. True when it went out.</summary>
    public async Task<bool> SendAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (!options.CurrentValue.IsConfigured)
        {
            return false;
        }

        WelcomeEmailTarget? target;
        try
        {
            // Marks the account first, so two sign-ins at the same moment cannot both send.
            target = await users.ClaimWelcomeEmailAsync(userId, cancellationToken);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not check the welcome email for user {UserId}.", userId);
            return false;
        }

        if (target is null)
        {
            return false;
        }

        try
        {
            var data = new Dictionary<string, string>();
            if (FirstName(target.DisplayName, target.Email) is { } name)
            {
                data["name"] = name;
            }

            await mail.SendAsync(
                new MailRequest("welcome", target.Email, target.Language ?? "en", data, $"welcome-{userId:N}"),
                cancellationToken);
            logger.LogInformation("Welcome email sent to user {UserId}.", userId);
            return true;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Welcome email to user {UserId} failed; it will be tried again at the next sign-in.", userId);
            try
            {
                await users.ReleaseWelcomeEmailAsync(userId, CancellationToken.None);
            }
            catch (Exception releaseException)
            {
                logger.LogError(releaseException, "Could not reset the welcome email mark for user {UserId}.", userId);
            }

            return false;
        }
    }

    // "Olena Kovalenko" -> "Olena". No name when all we have is the address or a placeholder.
    public static string? FirstName(string? displayName, string email)
    {
        var name = (displayName ?? "").Trim();
        if (name.Length == 0 || name.Contains('@') || string.Equals(name, "Google", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(name, email, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var first = name.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
        return first.Length > 40 ? first[..40] : first;
    }
}
