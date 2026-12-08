namespace CallForMe.Api.Services.GeminiLive;

/// <summary>
/// The sound of the sample call every visitor sees (ClientApp/src/data/demoCall.js): a Polish clinic's menu, the
/// assistant pressing 1, a little hold music, then the assistant and the receptionist, each line read by a Gemini
/// voice. Made once on the server and kept on disk; the texts must stay in step with the sample's transcript.
/// </summary>
public sealed class DemoCallRecording(GeminiVoicePreview voices, ILogger<DemoCallRecording> logger)
{
    private const int Version = 1;
    private const int Rate = 24000;
    private const string Language = "pl-PL";
    private const string Assistant = "Kore";
    private const string Clinic = "Sulafat";

    private static readonly (string Voice, string Text)[] Lines =
    [
        (Clinic, "Witamy w przychodni. Aby umówić wizytę, wybierz jeden."),
        (Assistant, "Dzień dobry. Jestem asystentem AI i dzwonię w imieniu klienta, aby zapytać o wolny termin."),
        (Clinic, "Mamy wolne miejsce jutro o 10:30 albo w piątek po południu."),
        (Assistant, "Proszę potwierdzić piątek po południu i wysłać SMS z adresem.")
    ];

    private static readonly SemaphoreSlim Gate = new(1, 1);

    public static string PathOnDisk { get; } =
        Path.GetFullPath(Path.Combine("data", "voice-previews", $"demo-call-{Language}-v{Version}.wav"));

    public bool Enabled => voices.Enabled;

    /// <summary>The path of the WAV, made first if needed; null when Gemini could not read a line.</summary>
    public async Task<string?> GetAsync(CancellationToken cancellationToken)
    {
        if (File.Exists(PathOnDisk))
        {
            return PathOnDisk;
        }

        await Gate.WaitAsync(cancellationToken);
        try
        {
            if (File.Exists(PathOnDisk))
            {
                return PathOnDisk;
            }

            var spoken = new List<short[]>();
            foreach (var (voice, text) in Lines)
            {
                if (await voices.ReadLineAsync(voice, Language, text, cancellationToken) is not { } pcm)
                {
                    logger.LogWarning("The sample call recording could not be made: {Voice} did not read a line.", voice);
                    return null;
                }

                spoken.Add(Samples(pcm));
            }

            var timeline = new List<short>();
            timeline.AddRange(Quiet(0.4));
            timeline.AddRange(spoken[0]);
            timeline.AddRange(Quiet(0.5));
            timeline.AddRange(Upsample(DtmfTones.Generate("1")));
            timeline.AddRange(Quiet(0.4));
            timeline.AddRange(HoldMusic(5.5));
            timeline.AddRange(Quiet(0.6));
            timeline.AddRange(spoken[1]);
            timeline.AddRange(Quiet(0.7));
            timeline.AddRange(spoken[2]);
            timeline.AddRange(Quiet(0.6));
            timeline.AddRange(spoken[3]);
            timeline.AddRange(Quiet(0.6));

            Directory.CreateDirectory(Path.GetDirectoryName(PathOnDisk)!);
            await File.WriteAllBytesAsync(PathOnDisk, Wav(timeline), cancellationToken);
            return PathOnDisk;
        }
        finally
        {
            Gate.Release();
        }
    }

    private static short[] Samples(byte[] pcm)
    {
        var samples = new short[pcm.Length / 2];
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = (short)(pcm[index * 2] | (pcm[index * 2 + 1] << 8));
        }

        return samples;
    }

    private static short[] Quiet(double seconds) => new short[(int)(seconds * Rate)];

    /// <summary>The keypad tones are made at 8 kHz for the phone line.</summary>
    private static IEnumerable<short> Upsample(short[] samples) => samples.SelectMany(sample => new[] { sample, sample, sample });

    /// <summary>A soft, slow arpeggio with a fade at both ends, the way a clinic's hold line sounds.</summary>
    private static short[] HoldMusic(double seconds)
    {
        double[] notes = [261.63, 329.63, 392.00, 523.25, 392.00, 329.63];
        var length = (int)(seconds * Rate);
        var noteLength = Rate * 0.46;
        var music = new short[length];
        for (var index = 0; index < length; index++)
        {
            var note = notes[(int)(index / noteLength) % notes.Length];
            var inNote = index % noteLength / noteLength;
            var envelope = Math.Exp(-3.2 * inNote) * Math.Min(1, inNote * 40);
            var fade = Math.Min(1, Math.Min(index / (Rate * 0.6), (length - index) / (Rate * 0.8)));
            var t = (double)index / Rate;
            var value = (Math.Sin(2 * Math.PI * note * t) + 0.3 * Math.Sin(2 * Math.PI * note * 2 * t)) * envelope * fade;
            music[index] = (short)(value * 3600);
        }

        return music;
    }

    private static byte[] Wav(List<short> samples)
    {
        var wav = new byte[44 + samples.Count * 2];
        void Text(int offset, string value)
        {
            for (var index = 0; index < value.Length; index++)
            {
                wav[offset + index] = (byte)value[index];
            }
        }

        Text(0, "RIFF");
        BitConverter.TryWriteBytes(wav.AsSpan(4), 36 + samples.Count * 2);
        Text(8, "WAVEfmt ");
        BitConverter.TryWriteBytes(wav.AsSpan(16), 16);
        BitConverter.TryWriteBytes(wav.AsSpan(20), (short)1);
        BitConverter.TryWriteBytes(wav.AsSpan(22), (short)1);
        BitConverter.TryWriteBytes(wav.AsSpan(24), Rate);
        BitConverter.TryWriteBytes(wav.AsSpan(28), Rate * 2);
        BitConverter.TryWriteBytes(wav.AsSpan(32), (short)2);
        BitConverter.TryWriteBytes(wav.AsSpan(34), (short)16);
        Text(36, "data");
        BitConverter.TryWriteBytes(wav.AsSpan(40), samples.Count * 2);
        for (var index = 0; index < samples.Count; index++)
        {
            BitConverter.TryWriteBytes(wav.AsSpan(44 + index * 2), samples[index]);
        }

        return wav;
    }
}
