namespace CallForMe.Api.Services;

public sealed record AiPlace(string Name, string Phone, string Address, string Note, string Source);
public sealed record AiPlaceSearch(string Goal, IReadOnlyList<AiPlace> Places);

public sealed record AiCallSummary(
    string Outcome,
    string KeyPoint,
    string NextStep,
    string Tone,
    string Result = "",
    string Title = "");
