namespace CallForMe.Api.Services;

/// <param name="Website">The business's own site (not a directory page), for its icon; empty when unknown.</param>
public sealed record AiPlace(string Name, string Phone, string Address, string Note, string Source, string Website = "");
/// <param name="Hint">When nothing was found: what the user could add or change, in their language.</param>
public sealed record AiPlaceSearch(string Goal, IReadOnlyList<AiPlace> Places, string Hint = "");

public sealed record AiCallSummary(
    string Outcome,
    string KeyPoint,
    string NextStep,
    string Tone,
    string Result = "",
    string Title = "");
