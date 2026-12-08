using System.Collections.Concurrent;
using CallForMe.Api.Options;
using Microsoft.Extensions.Options;

namespace CallForMe.Api.Services.GeminiLive;

/// <summary>
/// Samples of the Gemini Live voices for the account voice picker: Gemini Live itself reads the sample line once per
/// voice and site language, and the WAV is kept on disk, so a preview costs a few seconds of tokens only the first time.
/// </summary>
public sealed class GeminiVoicePreview(IGeminiLiveConnector connector, IOptionsMonitor<GeminiLiveOptions> options, ILogger<GeminiVoicePreview> logger)
{
    private const int SampleVersion = 2;
    private const int SampleRate = 24000;
    private static readonly string CacheDirectory = Path.GetFullPath(Path.Combine("data", "voice-previews"));
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Locks = new();

    public bool Enabled => options.CurrentValue.IsConfigured;

    /// <summary>The WAV of a voice ("" is the voice calls use by default) saying the sample in the site locale; null when it failed.</summary>
    public async Task<byte[]?> GetAsync(string? voice, string? locale, CancellationToken cancellationToken)
    {
        var current = options.CurrentValue;
        var sample = VoicePreviewService.Samples.TryGetValue(locale ?? "", out var found) ? found : VoicePreviewService.Samples["en"];
        var chosen = string.IsNullOrWhiteSpace(voice) ? GeminiVoices.For(sample.Language, current) : voice.Trim();
        if (!GeminiVoices.Prebuilt.Contains(chosen))
        {
            return null;
        }

        var path = Path.Combine(CacheDirectory, $"gemini-{chosen}-{sample.Language}-v{SampleVersion}.wav");
        if (File.Exists(path))
        {
            return await File.ReadAllBytesAsync(path, cancellationToken);
        }

        var gate = Locks.GetOrAdd(path, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (File.Exists(path))
            {
                return await File.ReadAllBytesAsync(path, cancellationToken);
            }

            // The model now and then answers the line instead of reading it: a few tries.
            byte[]? pcm = null;
            for (var attempt = 0; attempt < 3 && pcm is null; attempt++)
            {
                pcm = await SpeakAsync(current, chosen, sample.Language, sample.Text, cancellationToken);
            }

            if (pcm is null || pcm.Length < SampleRate)
            {
                return null;
            }

            var wav = Wav(pcm);
            Directory.CreateDirectory(CacheDirectory);
            await File.WriteAllBytesAsync(path, wav, cancellationToken);
            return wav;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>One line read by a voice as 24 kHz PCM16 (a few tries, since a Live model may answer instead of reading).</summary>
    public async Task<byte[]?> ReadLineAsync(string voice, string language, string text, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (await SpeakAsync(options.CurrentValue, voice, language, text, cancellationToken) is { Length: > SampleRate / 2 } pcm)
            {
                return pcm;
            }
        }

        return null;
    }

    private async Task<byte[]?> SpeakAsync(GeminiLiveOptions current, string voice, string language, string text, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            await using var session = await connector.ConnectAsync(new GeminiSessionSetup(
                current.ModelOrDefault,
                "You are a voice actor recording a sample. You never take part in a conversation and never reply to what a line says. " +
                "Each message gives you a script between << and >>: read the script aloud word for word, warmly and naturally, " +
                "like a friendly person on the phone, and say nothing else before or after it.",
                voice,
                language,
                []), timeout.Token);
            using var audio = new MemoryStream();
            var spoken = new System.Text.StringBuilder();
            var asked = false;
            while (await session.ReceiveAsync(timeout.Token) is { } message)
            {
                if (message.Error is { Length: > 0 } error)
                {
                    logger.LogWarning("Gemini voice sample for {Voice} failed: {Error}", voice, error);
                    return null;
                }

                if (message.SetupComplete && !asked)
                {
                    asked = true;
                    await session.SendAsync(GeminiLiveProtocol.Text($"Read this script aloud, word for word: <<{text}>>"), timeout.Token);
                }

                spoken.Append(message.OutputTranscription);
                foreach (var chunk in message.Audio)
                {
                    audio.Write(chunk);
                }

                if (message.TurnComplete && audio.Length > 0)
                {
                    break;
                }
            }

            // A Live model may answer the line instead of reading it: keep the sample only when it said the line.
            if (!SaidTheLine(text, spoken.ToString()))
            {
                logger.LogWarning("Gemini voice sample for {Voice} did not read the line: {Spoken}", voice, spoken.ToString());
                return null;
            }

            return audio.Length > 0 ? audio.ToArray() : null;
        }
        catch (Exception exception) when (exception is GeminiLiveException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Gemini voice sample for {Voice} failed: {Error}", voice, exception.Message);
            return null;
        }
    }

    internal static bool SaidTheLine(string line, string spoken)
    {
        static HashSet<string> Words(string text) => text.ToLowerInvariant()
            .Split(text.Where(ch => !char.IsLetterOrDigit(ch)).Distinct().Append(' ').ToArray(), StringSplitOptions.RemoveEmptyEntries)
            .ToHashSet();
        var expected = Words(line);
        var heard = Words(spoken);
        return expected.Count > 0 && expected.Count(heard.Contains) >= expected.Count * 0.6;
    }

    private static byte[] Wav(byte[] pcm)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(36 + pcm.Length);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(SampleRate);
        writer.Write(SampleRate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(pcm.Length);
        writer.Write(pcm);
        writer.Flush();
        return stream.ToArray();
    }
}
