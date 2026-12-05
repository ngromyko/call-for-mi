namespace CallForMe.Api.Services;

public enum AgentSignalKind { Partial, Final, Interrupt, Digit, SecretDigits, OperatorSpoke, UserTurn, Tick, Decided, DecisionFailed, Stop }

public sealed record AgentSignal(AgentSignalKind Kind, string? Text = null, AgentDecision? Decision = null, int Turn = 0)
{
    public static readonly AgentSignal Stop = new(AgentSignalKind.Stop);
    public static readonly AgentSignal Tick = new(AgentSignalKind.Tick);
    public static AgentSignal Partial(string text) => new(AgentSignalKind.Partial, text);
    public static AgentSignal Final(string text) => new(AgentSignalKind.Final, text);
    public static AgentSignal Digit(string digit) => new(AgentSignalKind.Digit, digit);
    /// <summary>A secret code typed by the user: sent to the line as keypad tones, never written anywhere.</summary>
    public static AgentSignal SecretDigits(string digits) => new(AgentSignalKind.SecretDigits, digits);
    public static AgentSignal OperatorSpoke(string text) => new(AgentSignalKind.OperatorSpoke, text);
    public static AgentSignal Interrupted(string? heardText) => new(AgentSignalKind.Interrupt, heardText);
    public static readonly AgentSignal UserTurn = new(AgentSignalKind.UserTurn);
}
