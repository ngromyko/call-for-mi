namespace CallForMe.Api.Services.GeminiLive;

/// <summary>
/// Tells the assistant's own voice coming back on the phone line from the other side speaking.
///
/// Twilio's media stream carries only the other side's sound, but a speakerphone or a poor line returns what we play,
/// a fraction of a second later and quieter. Neither Twilio nor Gemini removes it: the server takes it for the other
/// side, cuts the assistant off after half a second and writes its own words down as theirs.
///
/// The guard keeps how loud each 20 ms we played was, and looks for the same rise and fall in what comes back, at
/// every delay from 40 ms to 1.2 s. When one delay fits well, an incoming frame that is no louder than the echo
/// expected at that moment is the echo. A person who speaks up over it is louder, and passes. On a line without
/// echo nothing fits and nothing is ever held back.
/// </summary>
public sealed class EchoGuard
{
    private const int FrameSamples = 160;
    private static readonly long FrameTicks = TimeSpan.FromMilliseconds(20).Ticks;
    /// <summary>20 ms slots kept of what was played: 82 seconds.</summary>
    private const int History = 4096;
    private const int MinDelay = 2;
    private const int MaxDelay = 60;
    /// <summary>A played frame this loud has a voice in it; only such frames are compared.</summary>
    private const int VoiceLevel = 300;
    /// <summary>Each compared frame weighs this much less than the next: about four seconds of speech count.</summary>
    private const double Forget = 0.995;
    /// <summary>Weight of frames needed before a fit is believed: about a second and a half of the assistant's speech.</summary>
    private const double EnoughFrames = 60;
    private const double FitOn = 0.65;
    /// <summary>
    /// The echo is taken for gone when most of the assistant's recent frames came back far quieter than expected.
    /// Someone talking over the echo makes frames louder, never quieter, so a long interruption does not undo it.
    /// </summary>
    private const double GoneShare = 0.6;
    private const double FarQuieter = 0.4;
    // An echo too weak to count as sound on the line does no harm, and holding back everything up to 2.5 times it
    // would hide quiet speech: background talk once fitted at 3 %. From about a tenth of the level it matters.
    private const double LeastGain = 0.08;
    /// <summary>How much louder than the expected echo a frame must be to count as someone speaking over it.</summary>
    private const double Margin = 2.5;
    private const int Floor = 150;

    private readonly object _lock = new();
    private readonly long[] _playedSum = new long[History];
    private readonly long[] _playedSlot = new long[History];
    private readonly Fit[] _fits = new Fit[MaxDelay + 1];
    private long _lastPlayedSlot = long.MinValue;
    private int _delay;
    private double _gain;
    private double _missing;
    private int _heldBack;

    public EchoGuard()
    {
        Array.Fill(_playedSlot, long.MinValue);
    }

    /// <summary>The line returns the assistant's voice.</summary>
    public bool On { get; private set; }

    public int DelayMs => _delay * 20;

    /// <summary>The echo's level as a share of what was played.</summary>
    public double Gain => _gain;

    /// <summary>Seconds of incoming sound taken for echo so far.</summary>
    public double HeldBackSeconds => Volatile.Read(ref _heldBack) / 50.0;

    /// <summary>Sound sent to the line, with the moment the line starts playing it.</summary>
    public void Played(DateTimeOffset from, ReadOnlySpan<short> samples)
    {
        lock (_lock)
        {
            var ticksPerSample = TimeSpan.TicksPerSecond / 8000;
            for (var index = 0; index < samples.Length; index++)
            {
                var slot = (from.UtcTicks + index * ticksPerSample) / FrameTicks;
                var at = (int)(slot % History);
                if (_playedSlot[at] != slot)
                {
                    _playedSlot[at] = slot;
                    _playedSum[at] = 0;
                }

                _playedSum[at] += Math.Abs((int)samples[index]);
                _lastPlayedSlot = Math.Max(_lastPlayedSlot, slot);
            }
        }
    }

    /// <summary>What was queued on the line after this moment was dropped and will not be played.</summary>
    public void Dropped(DateTimeOffset at)
    {
        lock (_lock)
        {
            for (var slot = at.UtcTicks / FrameTicks + 1; slot <= _lastPlayedSlot; slot++)
            {
                var index = (int)(slot % History);
                if (_playedSlot[index] == slot)
                {
                    _playedSum[index] = 0;
                }
            }

            _lastPlayedSlot = Math.Min(_lastPlayedSlot, at.UtcTicks / FrameTicks);
        }
    }

    /// <summary>A frame from the line. True when it holds nothing but the assistant's own voice coming back.</summary>
    public bool Heard(DateTimeOffset at, ReadOnlySpan<short> samples)
    {
        var level = Level(samples);
        lock (_lock)
        {
            var slot = at.UtcTicks / FrameTicks;
            var echo = IsEcho(slot, level);
            if (On && PlayedLevel(slot - _delay) is >= VoiceLevel and var expected)
            {
                _missing = _missing * 0.98 + (level < FarQuieter * _gain * expected ? 0.02 : 0);
                On = _missing < GoneShare;
            }

            for (var delay = MinDelay; delay <= MaxDelay; delay++)
            {
                var played = PlayedLevel(slot - delay);
                // Someone clearly speaking over the echo is not what the echo sounds like: left out of the fit.
                if (played >= VoiceLevel && !(On && delay == _delay && !echo))
                {
                    _fits[delay].Add(played, level);
                }
            }

            Judge();
            // Quiet frames while the assistant speaks pass as "no louder than the echo" too; only real sound is counted.
            if (echo && level > Floor)
            {
                Interlocked.Increment(ref _heldBack);
            }

            return echo;
        }
    }

    /// <summary>The same question for a frame kept from earlier, asked with what is known by now.</summary>
    public bool IsEcho(DateTimeOffset at, int level)
    {
        lock (_lock)
        {
            return IsEcho(at.UtcTicks / FrameTicks, level);
        }
    }

    public static int Level(ReadOnlySpan<short> samples)
    {
        if (samples.Length == 0)
        {
            return 0;
        }

        long sum = 0;
        foreach (var sample in samples)
        {
            sum += Math.Abs((int)sample);
        }

        return (int)(sum / samples.Length);
    }

    private bool IsEcho(long slot, int level)
    {
        if (!On)
        {
            return false;
        }

        // The echo of one frame is spread over the next few (a room rings on), and frames arrive a little early or late.
        var loudest = 0;
        for (var offset = -2; offset <= 5; offset++)
        {
            loudest = Math.Max(loudest, PlayedLevel(slot - _delay - offset));
        }

        return loudest >= VoiceLevel && level <= Margin * _gain * loudest + Floor;
    }

    private int PlayedLevel(long slot)
    {
        var index = (int)(((slot % History) + History) % History);
        return _playedSlot[index] == slot ? (int)(_playedSum[index] / FrameSamples) : 0;
    }

    private void Judge()
    {
        var best = 0;
        var bestFit = 0.0;
        for (var delay = MinDelay; delay <= MaxDelay; delay++)
        {
            var fit = _fits[delay].Weight >= EnoughFrames ? _fits[delay].Correlation : 0;
            if (fit > bestFit)
            {
                bestFit = fit;
                best = delay;
            }
        }

        if (best > 0 && bestFit >= FitOn && _fits[best].Slope >= LeastGain)
        {
            if (!On)
            {
                _missing = 0;
            }

            On = true;
            _delay = best;
            _gain = Math.Min(_fits[best].Slope, 1.5);
        }
    }

    /// <summary>How well the level that came back follows the level played, for one delay.</summary>
    private struct Fit
    {
        private double _x;
        private double _y;
        private double _xx;
        private double _yy;
        private double _xy;

        public double Weight { get; private set; }

        public void Add(double played, double heard)
        {
            Weight = Weight * Forget + 1;
            _x = _x * Forget + played;
            _y = _y * Forget + heard;
            _xx = _xx * Forget + played * played;
            _yy = _yy * Forget + heard * heard;
            _xy = _xy * Forget + played * heard;
        }

        private double Covariance => _xy / Weight - _x / Weight * (_y / Weight);
        private double VariancePlayed => _xx / Weight - _x / Weight * (_x / Weight);
        private double VarianceHeard => _yy / Weight - _y / Weight * (_y / Weight);

        public double Correlation => Weight > 0 && VariancePlayed > 1 && VarianceHeard > 1 ? Covariance / Math.Sqrt(VariancePlayed * VarianceHeard) : 0;

        public double Slope => Weight > 0 && VariancePlayed > 1 ? Covariance / VariancePlayed : 0;
    }
}
