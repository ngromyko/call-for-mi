using CallForMe.Api.Contracts;
using CallForMe.Api.Models;
using CallForMe.Api.Options;
using CallForMe.Api.Services;

namespace CallForMe.Api.Endpoints;

internal static class CallHelpers
{
    internal static string NormalizeCallLanguage(string? language, string? phoneNumber)
    {
        if (!string.IsNullOrWhiteSpace(language) &&
            !language.Equals("auto", StringComparison.OrdinalIgnoreCase))
        {
            return language.Trim();
        }

        // "Auto": speech recognition and the voice both need one concrete language, otherwise Twilio
        // falls back to English and mishears everything else. The country code is the best first guess.
        return CallLanguages.ForPhone(phoneNumber) ?? "auto";
    }

    // The user's language is free text from the request and reaches AI prompts: keep it short, one line, no quotes.
    internal static string CleanUserLanguage(string? language)
    {
        var text = new string((language ?? "").Where(character => char.IsLetterOrDigit(character) || character is '-' or '_' or ' ').ToArray()).Trim();
        return text.Length == 0 ? "ru-RU" : text.Length > 32 ? text[..32] : text;
    }

    internal static bool ShouldClearCallError(CallStatus status) => status is
        CallStatus.Queued or
        CallStatus.Calling or
        CallStatus.Ringing or
        CallStatus.InProgress or
        CallStatus.Completed;

    internal static bool IsAlreadyEndedTwilioError(TwilioApiException exception) =>
        (exception.StatusCode == StatusCodes.Status400BadRequest ||
         exception.StatusCode == StatusCodes.Status404NotFound) &&
        (exception.Message.Contains("completed", StringComparison.OrdinalIgnoreCase) ||
         exception.Message.Contains("not in-progress", StringComparison.OrdinalIgnoreCase) ||
         exception.Message.Contains("not found", StringComparison.OrdinalIgnoreCase) ||
         exception.TwilioCode is 20001 or 21220);

    internal static int StatusRank(CallStatus status) => status switch
    {
        CallStatus.Created => 0,
        CallStatus.Queued => 1,
        CallStatus.Calling => 2,
        CallStatus.Ringing => 3,
        CallStatus.InProgress => 4,
        _ => 5
    };

    internal static bool IsLiveStatus(CallStatus status) => status is
        CallStatus.Created or
        CallStatus.Queued or
        CallStatus.Calling or
        CallStatus.Ringing or
        CallStatus.InProgress;

    internal static void AddTerminalStatusMessage(CallSession call, DateTimeOffset timestamp)
    {
        if (IsLiveStatus(call.Status) || call.Status == CallStatus.Completed)
        {
            return;
        }

        var text = call.Status switch
        {
            CallStatus.NoAnswer => "Собеседник не поднял трубку.",
            CallStatus.Busy => "Линия была занята.",
            CallStatus.Canceled => "Звонок отменён до разговора.",
            CallStatus.Failed => string.IsNullOrWhiteSpace(call.Error)
                ? "Звонок не удалось выполнить."
                : $"Звонок не удалось выполнить: {call.Error}",
            _ => ""
        };
        if (string.IsNullOrWhiteSpace(text) ||
            call.Transcript.Any(entry => entry.Speaker == TranscriptSpeaker.System && entry.Text == text))
        {
            return;
        }

        call.Transcript.Add(new TranscriptEntry
        {
            Speaker = TranscriptSpeaker.System,
            Text = text,
            Source = "twilio-status",
            Timestamp = timestamp
        });
    }

    internal static string CreateDisplayName(string? displayName, string prompt)
    {
        if (!string.IsNullOrWhiteSpace(displayName))
        {
            return displayName.Trim();
        }

        var lower = prompt.ToLowerInvariant();
        if (lower.Contains("врач") || lower.Contains("клиник") || lower.Contains("doctor") || lower.Contains("clinic"))
        {
            return "Клиника";
        }

        if (lower.Contains("банк") || lower.Contains("bank"))
        {
            return "Банк";
        }

        if (lower.Contains("достав") || lower.Contains("delivery") || lower.Contains("courier"))
        {
            return "Доставка";
        }

        if (lower.Contains("документ") || lower.Contains("карта") || lower.Contains("urząd") || lower.Contains("office"))
        {
            return "Документы";
        }

        if (lower.Contains("поддерж") || lower.Contains("support") || lower.Contains("сервис"))
        {
            return "Сервис";
        }

        var words = prompt.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(word => word.Length > 1)
            .Take(4)
            .ToArray();
        return words.Length == 0 ? "Звонок" : string.Join(' ', words);
    }

    internal static string SetupReason(TwilioOptions twilio, AiOptions ai)
    {
        if (!ai.IsConfigured && !twilio.IsConfigured)
        {
            return "Нужно настроить OpenAI и Twilio.";
        }

        if (!ai.IsConfigured)
        {
            return "Нужно настроить OpenAI key.";
        }

        if (!twilio.IsConfigured)
        {
            return "Нужно заполнить Twilio параметры.";
        }

        if (twilio.CredentialsValid is false)
        {
            return "Twilio Account SID/Auth Token не прошли проверку.";
        }

        if (twilio.CredentialsValid is null)
        {
            return "Twilio поля заполнены. Нажмите «Проверить Twilio».";
        }

        return "Готово к реальным звонкам.";
    }
}
