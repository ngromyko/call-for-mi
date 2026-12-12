using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using CallForMe.Api.Options;
using Microsoft.Extensions.Options;

namespace CallForMe.Api.Services;

/// <summary>Twilio's price per minute for one destination prefix, from the caller number we would call it from.</summary>
public sealed record PrefixRate(string Country, decimal TwilioRatePerMinute);

/// <summary>Twilio's prices for every destination prefix, as read on one day. Lookups take the longest matching prefix.</summary>
public sealed class TwilioPriceSnapshot(IReadOnlyDictionary<string, PrefixRate> rates, string fromSetting, DateTimeOffset fetchedAt)
{
    private IReadOnlyList<CallPriceGroup>? _groups;

    public IReadOnlyDictionary<string, PrefixRate> Rates { get; } = rates;
    /// <summary>The caller numbers the table was built for: a change of them needs a new table.</summary>
    public string FromSetting { get; } = fromSetting;
    public DateTimeOffset FetchedAt { get; } = fetchedAt;

    public PrefixRate? For(string? phoneNumber)
    {
        var digits = new string((phoneNumber ?? "").Where(char.IsDigit).ToArray());
        for (var length = Math.Min(digits.Length, 12); length > 0; length--)
        {
            if (Rates.TryGetValue(digits[..length], out var rate))
            {
                return rate;
            }
        }

        return null;
    }

    /// <summary>
    /// The prefixes whose price per minute differs from that of the prefix they belong to (or from the base price),
    /// grouped by price: what the app needs to show the price of a typed number, with the longest prefix winning.
    /// </summary>
    public IReadOnlyList<CallPriceGroup> Groups => _groups ??= BuildGroups();

    private IReadOnlyList<CallPriceGroup> BuildGroups()
    {
        decimal Parent(string prefix)
        {
            for (var length = prefix.Length - 1; length > 0; length--)
            {
                if (Rates.TryGetValue(prefix[..length], out var rate))
                {
                    return CallPricing.FromTwilioRate(rate.TwilioRatePerMinute);
                }
            }

            return CallPricing.CreditsPerMinuteUsd;
        }

        return Rates
            .Select(item => (Prefix: item.Key, PerMinute: CallPricing.FromTwilioRate(item.Value.TwilioRatePerMinute)))
            .Where(item => item.PerMinute != Parent(item.Prefix))
            .GroupBy(item => item.PerMinute)
            .OrderBy(group => group.Key)
            .Select(group => new CallPriceGroup(group.Key, group.Select(item => "+" + item.Prefix).Order(StringComparer.Ordinal).ToArray()))
            .ToList();
    }
}

public sealed record CallPriceGroup(decimal PerMinute, string[] Prefixes);

/// <summary>
/// Reads Twilio's outbound prices for every country once a day, keeps them in data/twilio-prices.json across restarts
/// and publishes them to <see cref="CallPricing"/>: a call to a number that costs Twilio more than the base price
/// allows is priced from Twilio's own rate for it. Destinations sent over the BYOC trunk are left out (Twilio's rate
/// is not what they cost). Until the first table is read, the built-in list of dearer countries is used.
/// </summary>
public sealed class TwilioPriceTable(
    IOptionsMonitor<TwilioOptions> twilio,
    IHttpClientFactory httpClientFactory,
    ILogger<TwilioPriceTable> logger) : BackgroundService
{
    private static readonly string FilePath = Path.GetFullPath(Path.Combine("data", "twilio-prices.json"));
    private static readonly TimeSpan MaxAge = TimeSpan.FromHours(24);
    // Raised when the way the table is built changes, so a saved table from before is read again from Twilio.
    private const int FormatVersion = 2;
    private static TwilioPriceSnapshot? _current;

    /// <summary>The table in use, or null before the first one is read.</summary>
    public static TwilioPriceSnapshot? Current => Volatile.Read(ref _current);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var options = twilio.CurrentValue;
        if (Load(FilePath) is { } saved && saved.FromSetting == options.FromNumber)
        {
            Volatile.Write(ref _current, saved);
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            options = twilio.CurrentValue;
            var current = Current;
            var stale = current is null || current.FromSetting != options.FromNumber || DateTimeOffset.UtcNow - current.FetchedAt >= MaxAge;
            if (stale && options.IsConfigured)
            {
                try
                {
                    var table = await FetchAsync(options, stoppingToken);
                    if (table.Rates.Count > 0)
                    {
                        Volatile.Write(ref _current, table);
                        await SaveAsync(table, stoppingToken);
                        logger.LogInformation("Twilio prices read: {Prefixes} prefixes, {Dearer} priced above the base.",
                            table.Rates.Count, table.Groups.Where(group => group.PerMinute > CallPricing.CreditsPerMinuteUsd).Sum(group => group.Prefixes.Length));
                    }
                }
                catch (Exception exception) when (exception is HttpRequestException or JsonException or TaskCanceledException && !stoppingToken.IsCancellationRequested)
                {
                    logger.LogWarning(exception, "Twilio prices could not be read; the last table stays in use.");
                }
            }

            await Task.Delay(TimeSpan.FromHours(1), stoppingToken);
        }
    }

    private async Task<TwilioPriceSnapshot> FetchAsync(TwilioOptions options, CancellationToken cancellationToken)
    {
        var client = httpClientFactory.CreateClient(nameof(TwilioPriceTable));
        client.Timeout = TimeSpan.FromSeconds(30);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{options.AccountSid.Trim()}:{options.AuthToken.Trim()}")));

        var countries = new List<string>();
        string? next = "https://pricing.twilio.com/v2/Voice/Countries?PageSize=1000";
        while (next is not null)
        {
            using var page = JsonDocument.Parse(await client.GetStringAsync(next, cancellationToken));
            countries.AddRange(page.RootElement.GetProperty("countries").EnumerateArray()
                .Select(country => country.GetProperty("iso_country").GetString() ?? "").Where(code => code.Length > 0));
            next = page.RootElement.TryGetProperty("meta", out var meta) && meta.TryGetProperty("next_page_url", out var url) && url.ValueKind == JsonValueKind.String
                ? url.GetString()
                : null;
        }

        var documents = new List<JsonDocument>();
        try
        {
            foreach (var code in countries)
            {
                try
                {
                    documents.Add(JsonDocument.Parse(await client.GetStringAsync($"https://pricing.twilio.com/v2/Voice/Countries/{code}", cancellationToken)));
                }
                catch (HttpRequestException exception)
                {
                    logger.LogWarning("Twilio prices for {Country} could not be read: {Error}", code, exception.Message);
                }
            }

            return new TwilioPriceSnapshot(Build(documents.Select(document => document.RootElement), options), options.FromNumber, DateTimeOffset.UtcNow);
        }
        finally
        {
            documents.ForEach(document => document.Dispose());
        }
    }

    /// <summary>
    /// From Twilio's country price lists: for each destination prefix, the price from the caller number that
    /// <see cref="CallerNumbers.PickFor"/> would choose for it. A price list for that caller's own origination
    /// prefixes wins over the "ALL" one; prefixes that go over the BYOC trunk are left out.
    /// </summary>
    public static IReadOnlyDictionary<string, PrefixRate> Build(IEnumerable<JsonElement> countries, TwilioOptions options)
    {
        var rates = new Dictionary<string, PrefixRate>(StringComparer.Ordinal);
        foreach (var country in countries)
        {
            var name = country.TryGetProperty("country", out var countryName) ? countryName.GetString() ?? "" : "";
            if (!country.TryGetProperty("outbound_prefix_prices", out var prices) || prices.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            // Territories that share a calling code (Jersey, Christmas Island, Svalbard) repeat the main country's list;
            // its rows are named after the main country ("Programmable Outbound Minute - United Kingdom - Mobile").
            var byPrefix = new Dictionary<string, List<(string[] Origins, decimal Price, string Country)>>(StringComparer.Ordinal);
            foreach (var row in prices.EnumerateArray())
            {
                if (!decimal.TryParse(row.TryGetProperty("current_price", out var price) ? price.GetString() : null,
                        System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var perMinute))
                {
                    continue;
                }

                var origins = row.TryGetProperty("origination_prefixes", out var originList) && originList.ValueKind == JsonValueKind.Array
                    ? originList.EnumerateArray().Select(item => item.GetString() ?? "").Where(item => item.Length > 0).ToArray()
                    : [];
                if (origins.Length == 0)
                {
                    origins = ["ALL"];
                }

                if (!row.TryGetProperty("destination_prefixes", out var destinations) || destinations.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (var destination in destinations.EnumerateArray())
                {
                    var prefix = destination.GetString() ?? "";
                    if (prefix.Length == 0)
                    {
                        continue;
                    }

                    if (!byPrefix.TryGetValue(prefix, out var list))
                    {
                        byPrefix[prefix] = list = [];
                    }

                    list.Add((origins, perMinute, RowCountry(row)));
                }
            }

            foreach (var (prefix, rows) in byPrefix)
            {
                // A sample number in this prefix, long enough for the caller-number and trunk rules to see its country.
                var sample = "+" + prefix.PadRight(11, '0');
                if (ByocRoute.For(options, sample) is not null)
                {
                    continue;
                }

                var from = CallerNumbers.PickFor(options.FromNumber, sample).TrimStart('+');
                (int Match, decimal Price, string Country)? best = null;
                foreach (var (origins, price, rowCountry) in rows)
                {
                    var match = origins.Where(origin => origin != "ALL" && from.StartsWith(origin, StringComparison.Ordinal))
                        .Select(origin => origin.Length).DefaultIfEmpty(origins.Contains("ALL") ? 0 : -1).Max();
                    if (match >= 0 && (best is null || match > best.Value.Match || (match == best.Value.Match && price > best.Value.Price)))
                    {
                        best = (match, price, rowCountry);
                    }
                }

                if (best is { } chosen)
                {
                    rates[prefix] = new PrefixRate(chosen.Country.Length > 0 ? chosen.Country : name, chosen.Price);
                }
            }
        }

        return rates;
    }

    /// <summary>"Programmable Outbound Minute - United Kingdom - Mobile - From Eea" gives "United Kingdom".</summary>
    private static string RowCountry(JsonElement row)
    {
        const string Lead = "Programmable Outbound Minute - ";
        var text = row.TryGetProperty("friendly_name", out var name) ? name.GetString() ?? "" : "";
        return text.StartsWith(Lead, StringComparison.Ordinal) ? text[Lead.Length..].Split(" - ")[0].Trim() : "";
    }

    private static TwilioPriceSnapshot? Load(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            var saved = JsonSerializer.Deserialize<SavedTable>(File.ReadAllText(path));
            return saved?.Rates is { Count: > 0 } && saved.Version == FormatVersion
                ? new TwilioPriceSnapshot(saved.Rates, saved.From ?? "", saved.FetchedAt)
                : null;
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static async Task SaveAsync(TwilioPriceSnapshot table, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var temporary = FilePath + ".tmp";
        await File.WriteAllTextAsync(temporary,
            JsonSerializer.Serialize(new SavedTable(FormatVersion, table.FetchedAt, table.FromSetting, table.Rates.ToDictionary(item => item.Key, item => item.Value))),
            cancellationToken);
        File.Move(temporary, FilePath, overwrite: true);
    }

    private sealed record SavedTable(int Version, DateTimeOffset FetchedAt, string? From, Dictionary<string, PrefixRate>? Rates);
}
