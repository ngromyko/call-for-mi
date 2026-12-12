using System.Text;
using CallForMe.Api.Options;
using CallForMe.Api.Services.GeminiLive;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace CallForMe.Tests;

/// <summary>
/// Opt-in: plays the call rehearsals against the real Gemini Live from this machine, with the code as it is here,
/// before anything is deployed. Costs Gemini tokens only; no phone call is placed.
/// Run with CALLFORME_GEMINI_KEY, and optionally CALLFORME_REHEARSALS (scenario ids, comma separated; default all),
/// CALLFORME_REHEARSAL_RUNS (times each, default 1), CALLFORME_REHEARSAL_PARALLEL (default 4),
/// CALLFORME_GEMINI_MODEL, CALLFORME_GEMINI_VOICE and CALLFORME_REHEARSAL_OUT (a folder for one report per call).
/// To compare settings: CALLFORME_GEMINI_INPUT_RATE (8000 or 16000), CALLFORME_GEMINI_SILENCE_MS and
/// CALLFORME_GEMINI_SEARCH (0 turns Google Search off).
/// </summary>
public sealed class LiveRehearsalProbe
{
    [Fact]
    public async Task Rehearsals_against_the_real_model()
    {
        var key = Environment.GetEnvironmentVariable("CALLFORME_GEMINI_KEY");
        if (string.IsNullOrWhiteSpace(key))
        {
            return;
        }

        var options = new GeminiLiveOptions
        {
            ApiKey = key,
            Model = Environment.GetEnvironmentVariable("CALLFORME_GEMINI_MODEL") ?? GeminiLiveOptions.DefaultModel,
            Voice = Environment.GetEnvironmentVariable("CALLFORME_GEMINI_VOICE") ?? ""
        };
        if (int.TryParse(Environment.GetEnvironmentVariable("CALLFORME_GEMINI_INPUT_RATE"), out var rate))
        {
            options.InputSampleRate = rate;
        }

        if (int.TryParse(Environment.GetEnvironmentVariable("CALLFORME_GEMINI_SILENCE_MS"), out var silenceMs))
        {
            options.SilenceDurationMs = silenceMs;
        }

        options.HighEndSensitivity = Environment.GetEnvironmentVariable("CALLFORME_GEMINI_END_SENSITIVITY") == "high";
        options.LowStartSensitivity = Environment.GetEnvironmentVariable("CALLFORME_GEMINI_START_SENSITIVITY") == "low";
        if (Environment.GetEnvironmentVariable("CALLFORME_GEMINI_SEARCH") == "0")
        {
            options.GoogleSearch = false;
        }

        var wanted = (Environment.GetEnvironmentVariable("CALLFORME_REHEARSALS") ?? "all")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var scenarios = CallRehearsals.Scenarios.Where(item => wanted.Contains("all") || wanted.Contains(item.Id)).ToList();
        var runs = int.TryParse(Environment.GetEnvironmentVariable("CALLFORME_REHEARSAL_RUNS"), out var count) ? Math.Max(1, count) : 1;
        var parallel = int.TryParse(Environment.GetEnvironmentVariable("CALLFORME_REHEARSAL_PARALLEL"), out var lanes) ? Math.Max(1, lanes) : 4;
        var folder = Environment.GetEnvironmentVariable("CALLFORME_REHEARSAL_OUT");
        if (!string.IsNullOrWhiteSpace(folder))
        {
            Directory.CreateDirectory(folder);
        }

        var connector = new GeminiLiveConnector(new Monitor(options));
        var gate = new SemaphoreSlim(parallel);
        var summary = new StringBuilder();
        var replies = new List<double>();
        var reports = new List<RehearsalReport>();
        var tasks = new List<Task>();
        foreach (var scenario in scenarios)
        {
            for (var run = 1; run <= runs; run++)
            {
                var number = run;
                tasks.Add(Task.Run(async () =>
                {
                    await gate.WaitAsync();
                    try
                    {
                        var report = CallRehearsals.Start(scenario, connector, options, new CallAgentOptions(), NullLogger.Instance, null, null);
                        var limit = DateTime.UtcNow.AddSeconds(scenario.MaxSeconds + 60);
                        while (report.Status == "running" && DateTime.UtcNow < limit)
                        {
                            await Task.Delay(500);
                        }

                        // The checks are filled in a moment after the status.
                        await Task.Delay(1500);
                        var text = Describe(report);
                        var failed = report.Checks.Where(check => !check.Ok).Select(check => $"{check.Name} ({check.Detail})").ToList();
                        lock (summary)
                        {
                            replies.AddRange(report.ReplyLatencies);
                            reports.Add(report);
                            summary.AppendLine($"{(report.Passed == true ? "OK  " : "FAIL")} {scenario.Id} #{number} {report.Seconds:0} s, " +
                                               $"first audio {report.FirstAgentAudioSeconds:0.0} s, replies avg {report.AverageReplySeconds:0.00} s, " +
                                               $"silence up to {report.LongestDeadAirSeconds:0.0} s, left hanging {report.LeftHanging}, cut off {report.Interruptions}" +
                                               (failed.Count > 0 ? ": " + string.Join("; ", failed) : ""));
                        }

                        if (!string.IsNullOrWhiteSpace(folder))
                        {
                            await File.WriteAllTextAsync(Path.Combine(folder, $"{scenario.Id}-{number}.txt"), text);
                        }
                    }
                    finally
                    {
                        gate.Release();
                    }
                }));
            }
        }

        await Task.WhenAll(tasks);
        var lines = summary.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal).ToList();
        var result = string.Join('\n', lines) + $"\n{lines.Count(line => line.StartsWith("OK", StringComparison.Ordinal))} of {lines.Count} passed\n";
        if (replies.Count > 0)
        {
            // From the other side's last sound to the assistant's first, as the line carries them.
            replies.Sort();
            double At(double share) => replies[Math.Min(replies.Count - 1, (int)(replies.Count * share))];
            result += FormattableString.Invariant(
                $"reply time over {replies.Count} replies: median {At(0.5):0.00} s, 90% within {At(0.9):0.00} s, longest {replies[^1]:0.00} s, over 2 s: {replies.Count(value => value > 2)}, over 4 s: {replies.Count(value => value > 4)}\n");
        }

        if (reports.Count > 0)
        {
            var talkOver = reports.Sum(report => report.TalkOverSeconds).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            var longestTalkOver = reports.Max(report => report.LongestTalkOverSeconds).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            result += $"calls with over 5 s of silence: {reports.Count(report => report.LongestDeadAirSeconds > 5)} of {reports.Count}; " +
                      $"the other side left hanging: {reports.Sum(report => report.LeftHanging)} times; talking at once: {talkOver} s in all, {longestTalkOver} s at the longest; " +
                      $"sessions that failed: {reports.Count(report => report.Status == "failed")}\n";
            // Which checks fail most, over all the calls: where the engine is weakest.
            foreach (var group in reports.SelectMany(report => report.Checks.Where(check => !check.Ok).Select(check => check.Name)).GroupBy(name => name).OrderByDescending(group => group.Count()))
            {
                result += $"  {group.Count(),3} x {group.Key}\n";
            }
        }

        if (!string.IsNullOrWhiteSpace(folder))
        {
            await File.WriteAllTextAsync(Path.Combine(folder, "summary.txt"), result);
        }

        // A report, not a gate: the model's replies differ from run to run, so nothing is asserted here.
        Console.WriteLine(result);
    }

    private static string Describe(RehearsalReport report)
    {
        var text = new StringBuilder();
        text.AppendLine($"{report.Scenario}: {report.Title} [{report.Model}, {report.AgentVoice}] {report.Status} {report.Error}");
        text.AppendLine($"{report.Seconds} s, ended by: {report.EndedBy}, first agent audio {report.FirstAgentAudioSeconds} s, " +
                        $"reply times: {string.Join(" ", report.ReplyLatencies)}, cut off {report.Interruptions} times, keys heard: {report.DigitsHeardOnLine}");
        text.AppendLine($"longest silence {report.LongestDeadAirSeconds} s, left hanging {report.LeftHanging}, talking at once {report.TalkOverSeconds} s (longest {report.LongestTalkOverSeconds} s), longest agent speech {report.LongestAgentSpeechSeconds} s");
        text.AppendLine();
        foreach (var check in report.Checks)
        {
            text.AppendLine($"{(check.Ok ? "ok  " : "FAIL")} {check.Name} {check.Detail}");
        }

        text.AppendLine();
        foreach (var line in report.Timeline)
        {
            text.AppendLine($"{line.T,6:0.0} {line.Who,-6} {line.Text}");
        }

        text.AppendLine();
        text.AppendLine("--- the bridge's timeline ---");
        text.Append(report.Trace);
        return text.ToString();
    }

    private sealed class Monitor(GeminiLiveOptions value) : IOptionsMonitor<GeminiLiveOptions>
    {
        public GeminiLiveOptions CurrentValue => value;
        public GeminiLiveOptions Get(string? name) => value;
        public IDisposable? OnChange(Action<GeminiLiveOptions, string?> listener) => null;
    }
}
