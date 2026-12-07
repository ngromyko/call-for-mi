using System.Buffers.Binary;

namespace CallForMe.Api.Services.GeminiLive;

/// <summary>G.711 μ-law, the 8 kHz phone codec Twilio Media Streams speaks.</summary>
public static class MuLaw
{
    private const int Bias = 0x84;
    private const int Clip = 32635;
    private static readonly short[] DecodeTable = BuildDecodeTable();

    public static short Decode(byte value) => DecodeTable[value];

    public static byte Encode(short sample)
    {
        int pcm = sample;
        var sign = (pcm >> 8) & 0x80;
        if (sign != 0)
        {
            pcm = -pcm;
        }

        if (pcm > Clip)
        {
            pcm = Clip;
        }

        pcm += Bias;
        var exponent = 7;
        for (var mask = 0x4000; (pcm & mask) == 0 && exponent > 0; mask >>= 1)
        {
            exponent--;
        }

        var mantissa = (pcm >> (exponent + 3)) & 0x0F;
        return (byte)~(sign | (exponent << 4) | mantissa);
    }

    public static short[] Decode(ReadOnlySpan<byte> encoded)
    {
        var samples = new short[encoded.Length];
        for (var index = 0; index < encoded.Length; index++)
        {
            samples[index] = DecodeTable[encoded[index]];
        }

        return samples;
    }

    public static byte[] Encode(ReadOnlySpan<short> samples)
    {
        var encoded = new byte[samples.Length];
        for (var index = 0; index < samples.Length; index++)
        {
            encoded[index] = Encode(samples[index]);
        }

        return encoded;
    }

    private static short[] BuildDecodeTable()
    {
        var table = new short[256];
        for (var index = 0; index < 256; index++)
        {
            var value = ~index & 0xFF;
            var sign = value & 0x80;
            var exponent = (value >> 4) & 0x07;
            var mantissa = value & 0x0F;
            var magnitude = (((mantissa << 3) + Bias) << exponent) - Bias;
            table[index] = (short)(sign != 0 ? -magnitude : magnitude);
        }

        return table;
    }
}

/// <summary>Little-endian 16-bit PCM, the format Gemini Live takes in and gives out.</summary>
public static class Pcm16
{
    public static byte[] ToBytes(ReadOnlySpan<short> samples)
    {
        var bytes = new byte[samples.Length * 2];
        for (var index = 0; index < samples.Length; index++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(index * 2), samples[index]);
        }

        return bytes;
    }

    public static short[] FromBytes(ReadOnlySpan<byte> bytes)
    {
        var samples = new short[bytes.Length / 2];
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = BinaryPrimitives.ReadInt16LittleEndian(bytes[(index * 2)..]);
        }

        return samples;
    }
}

/// <summary>
/// Phone audio to Gemini: 8 kHz → 16 kHz by linear interpolation. Stateful across chunks, so the 20 ms
/// frames Twilio sends join without clicks. One instance per call direction.
/// </summary>
public sealed class Upsampler8To16
{
    private short _previous;
    private bool _started;

    public short[] Process(ReadOnlySpan<short> input)
    {
        var output = new short[input.Length * 2];
        for (var index = 0; index < input.Length; index++)
        {
            var current = input[index];
            var previous = _started ? _previous : current;
            output[index * 2] = (short)((previous + current) / 2);
            output[index * 2 + 1] = current;
            _previous = current;
            _started = true;
        }

        return output;
    }
}

/// <summary>
/// Gemini's 24 kHz voice to the phone's 8 kHz: a low-pass filter below the phone band's 4 kHz edge, then
/// every third sample. Stateful across chunks; also carries an odd trailing byte to the next chunk.
/// </summary>
public sealed class Downsampler24To8
{
    private const int Factor = 3;
    private static readonly double[] Taps = BuildTaps(31, 3400.0 / 24000.0);

    private readonly short[] _history = new short[Taps.Length - 1];
    private int _phase;
    private byte? _oddByte;

    public short[] ProcessBytes(ReadOnlySpan<byte> pcmBytes)
    {
        byte[] joined;
        if (_oddByte is { } carried)
        {
            joined = new byte[pcmBytes.Length + 1];
            joined[0] = carried;
            pcmBytes.CopyTo(joined.AsSpan(1));
            _oddByte = null;
        }
        else
        {
            joined = pcmBytes.ToArray();
        }

        if (joined.Length % 2 == 1)
        {
            _oddByte = joined[^1];
            joined = joined[..^1];
        }

        return Process(Pcm16.FromBytes(joined));
    }

    public short[] Process(ReadOnlySpan<short> input)
    {
        var output = new List<short>(input.Length / Factor + 1);
        var historyLength = _history.Length;
        // Samples seen so far: the tail of the previous chunk, then this chunk.
        var window = new short[historyLength + input.Length];
        _history.CopyTo(window, 0);
        input.CopyTo(window.AsSpan(historyLength));

        for (var index = 0; index < input.Length; index++)
        {
            if (_phase == 0)
            {
                double sum = 0;
                var newest = historyLength + index;
                for (var tap = 0; tap < Taps.Length; tap++)
                {
                    sum += Taps[tap] * window[newest - tap];
                }

                output.Add((short)Math.Clamp(Math.Round(sum), short.MinValue, short.MaxValue));
            }

            _phase = (_phase + 1) % Factor;
        }

        window.AsSpan(window.Length - historyLength).CopyTo(_history);
        return output.ToArray();
    }

    // Windowed-sinc low-pass (Hamming), normalised to unity gain at 0 Hz.
    private static double[] BuildTaps(int count, double cutoff)
    {
        var taps = new double[count];
        var middle = (count - 1) / 2.0;
        double sum = 0;
        for (var index = 0; index < count; index++)
        {
            var x = index - middle;
            var sinc = x == 0 ? 2 * cutoff : Math.Sin(2 * Math.PI * cutoff * x) / (Math.PI * x);
            var window = 0.54 - 0.46 * Math.Cos(2 * Math.PI * index / (count - 1));
            taps[index] = sinc * window;
            sum += taps[index];
        }

        for (var index = 0; index < count; index++)
        {
            taps[index] /= sum;
        }

        return taps;
    }
}

/// <summary>
/// Keypad tones played into the call as audio. Media Streams has no "send digits" message, and replacing the
/// call's instructions with &lt;Play digits&gt; would end the stream and the Gemini session with it, so the
/// standard DTMF tone pairs are mixed in-band, which every phone menu listens for.
/// </summary>
public static class DtmfTones
{
    public const int SampleRate = 8000;
    private const int ToneMs = 160;
    private const int GapMs = 90;
    private const int PauseMs = 500;
    // About -9 dBFS per tone: loud enough for detectors, below clipping when the two are added.
    private const double Amplitude = 0.35 * short.MaxValue / 2;

    private static readonly Dictionary<char, (int Low, int High)> Frequencies = new()
    {
        ['1'] = (697, 1209), ['2'] = (697, 1336), ['3'] = (697, 1477),
        ['4'] = (770, 1209), ['5'] = (770, 1336), ['6'] = (770, 1477),
        ['7'] = (852, 1209), ['8'] = (852, 1336), ['9'] = (852, 1477),
        ['*'] = (941, 1209), ['0'] = (941, 1336), ['#'] = (941, 1477)
    };

    public static bool IsValid(string digits) =>
        digits.Length > 0 && digits.All(ch => Frequencies.ContainsKey(ch) || ch is 'w' or 'W');

    /// <summary>8 kHz PCM for the digits: 0-9, *, #, and "w" for a half-second pause. Unknown characters are skipped.</summary>
    public static short[] Generate(string digits)
    {
        var samples = new List<short>();
        foreach (var ch in digits)
        {
            if (ch is 'w' or 'W')
            {
                samples.AddRange(new short[SampleRate * PauseMs / 1000]);
                continue;
            }

            if (!Frequencies.TryGetValue(ch, out var pair))
            {
                continue;
            }

            var count = SampleRate * ToneMs / 1000;
            for (var index = 0; index < count; index++)
            {
                var t = (double)index / SampleRate;
                var value = Amplitude * (Math.Sin(2 * Math.PI * pair.Low * t) + Math.Sin(2 * Math.PI * pair.High * t));
                samples.Add((short)Math.Round(value));
            }

            samples.AddRange(new short[SampleRate * GapMs / 1000]);
        }

        return samples.ToArray();
    }
}
