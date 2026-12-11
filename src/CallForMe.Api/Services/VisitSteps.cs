using System.Globalization;
using System.Text.RegularExpressions;

namespace CallForMe.Api.Services;

public sealed record VisitStepTotal(string Day, string Step, string Source, long Count);

// How far new visitors get: one number per day, step and ad source. Nothing about the visitor is stored
// (no address, no cookie, no account), so the numbers cannot be traced back to a person.
public sealed partial class VisitSteps(SqliteDatabase database)
{
    // In the order a new visitor meets them.
    public static readonly string[] Steps =
        ["landing_open", "landing_start", "landing_send", "landing_find", "app_open", "sign_in_open", "signed_up"];

    public static readonly string[] Sources = ["", "meta", "google", "tiktok", "telegram", "other"];

    [GeneratedRegex("bot|crawl|spider|slurp|headless|lighthouse|facebookexternalhit|preview", RegexOptions.IgnoreCase)]
    private static partial Regex Robot();

    public static bool IsRobot(string? userAgent) => string.IsNullOrWhiteSpace(userAgent) || Robot().IsMatch(userAgent);

    public async Task<bool> CountAsync(string? step, string? source, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!Steps.Contains(step)) return false;
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO visit_steps (day, step, source, count) VALUES ($day, $step, $source, 1)
            ON CONFLICT (day, step, source) DO UPDATE SET count = count + 1
            """;
        command.Parameters.AddWithValue("$day", Day(now));
        command.Parameters.AddWithValue("$step", step);
        command.Parameters.AddWithValue("$source", Sources.Contains(source) ? source! : "other");
        await command.ExecuteNonQueryAsync(cancellationToken);
        return true;
    }

    public async Task<IReadOnlyList<VisitStepTotal>> ListAsync(int days, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var connection = database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT day, step, source, count FROM visit_steps WHERE day >= $from ORDER BY day DESC, step, source";
        command.Parameters.AddWithValue("$from", Day(now.AddDays(1 - Math.Clamp(days, 1, 365))));
        var totals = new List<VisitStepTotal>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            totals.Add(new VisitStepTotal(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetInt64(3)));
        }
        return totals;
    }

    private static string Day(DateTimeOffset time) => time.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
