using CallForMe.Api.Models;
using CallForMe.Api.Options;

namespace CallForMe.Api.Services;

/// <summary>
/// Limits the caller set for one call ("no more than 5 minutes", "no more than 3 minutes on hold", what to do on
/// voicemail). A per-call limit can only tighten the global one; a call without them (older calls too) uses the global limits.
/// </summary>
public sealed record CallLimits(int CallMinutes, int HoldMinutes, bool CallMinutesByUser, bool HoldMinutesByUser, string Voicemail)
{
    public const string VoicemailAuto = "auto";
    public const string VoicemailLeaveMessage = "leave_message";
    public const string VoicemailHangUp = "hang_up";
    public static readonly string[] VoicemailModes = [VoicemailAuto, VoicemailLeaveMessage, VoicemailHangUp];

    /// <summary>Transcript source of the end line when the caller's own minute limit ended the call.</summary>
    public const string CallLimitSource = "call-limit";
    /// <summary>Transcript source of the end line when the caller's own hold limit ended the call.</summary>
    public const string HoldLimitSource = "hold-limit";

    public static CallLimits Global(CallAgentOptions options) =>
        new(options.MaxCallMinutes, options.MaxHoldMinutes, false, false, VoicemailAuto);

    public static CallLimits Effective(CallAgentOptions options, CallSession call) =>
        Effective(options.MaxCallMinutes, options.MaxHoldMinutes, call.MaxMinutes, call.MaxHoldMinutes, call.Voicemail);

    public static CallLimits Effective(int globalCallMinutes, int globalHoldMinutes, int? maxMinutes, int? maxHoldMinutes, string? voicemail)
    {
        var callByUser = maxMinutes is > 0 && maxMinutes.Value <= globalCallMinutes;
        var holdByUser = maxHoldMinutes is >= 0 && maxHoldMinutes.Value <= globalHoldMinutes;
        return new CallLimits(
            callByUser ? maxMinutes!.Value : globalCallMinutes,
            holdByUser ? maxHoldMinutes!.Value : globalHoldMinutes,
            callByUser,
            holdByUser,
            NormalizeVoicemail(voicemail) ?? VoicemailAuto);
    }

    /// <summary>"auto", "leave_message" or "hang_up" (any case); null for anything else. Empty means "auto".</summary>
    public static string? NormalizeVoicemail(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return VoicemailAuto;
        }

        var cleaned = value.Trim().ToLowerInvariant().Replace('-', '_');
        return VoicemailModes.Contains(cleaned) ? cleaned : null;
    }

    public TimeSpan CallTime => TimeSpan.FromMinutes(CallMinutes);
    public TimeSpan HoldTime => TimeSpan.FromMinutes(HoldMinutes);

    /// <summary>The transcript source for a call ended by the time limit: the caller's own code when their limit was the one reached.</summary>
    public string CallEndSource => CallMinutesByUser ? CallLimitSource : AgentSources.CallTooLong;
    public string HoldEndSource => HoldMinutesByUser ? HoldLimitSource : AgentSources.HoldTimeout;

    /// <summary>The system line written when a call ends for one of the caller's own limits.</summary>
    public string? EndText(string source) => source switch
    {
        CallLimitSource => $"Достигнут лимит длительности звонка ({CallMinutes} мин), заданный при создании. Ассистент завершил звонок.",
        HoldLimitSource => HoldMinutes == 0
            ? "Звонок поставили на удержание, а ждать на линии было запрещено при создании звонка. Ассистент завершил звонок."
            : $"Достигнут лимит ожидания на линии ({HoldMinutes} мин), заданный при создании. Ассистент завершил звонок.",
        _ => null
    };

    public bool HangUpOnVoicemail => Voicemail == VoicemailHangUp;
}
