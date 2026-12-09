namespace Audlet.Audio;

// Evens out quiet and loud passages of speech: a gain that moves only while someone speaks, so pauses are not pumped up,
// then a peak limiter. The player hands it each buffer on the audio thread, and one instance serves every file of a
// book, so the gain carries over from file to file.
public sealed class LoudnessLeveller
{
    private const double TargetDb = -23, MinGainDb = -12, MaxGainDb = 30;
    private const double UpDbPerSec = 6, DownDbPerSec = 12, SnapDownDbPerSec = 200, SnapOverTargetDb = 12;
    private const double SpeechOverNoiseDb = 15, SpeechFloorDb = -70, NoiseStartDb = -60, NoiseFloorDb = -90, NoiseRiseDbPerSec = 2;
    private const double BlockSec = 0.01, FastSec = 0.02, LevelSec = 1.5, ReleaseSec = 0.06, CeilingDb = -1;
    private static readonly double LevelCoef = 1 - Math.Exp(-BlockSec / LevelSec);

    private int _rate, _block, _n;
    private double _fastCoef, _releaseCoef;
    private double _fast, _sum, _level, _noiseDb, _gainDb, _gain, _step, _limit;

    public LoudnessLeveller() => Reset();

    // A new book: nothing learnt from the last one carries over.
    public void Reset()
    {
        _n = 0; _fast = 0; _sum = 0; _step = 0;
        _level = Math.Pow(10, TargetDb / 10); _noiseDb = NoiseStartDb;
        _gainDb = 0; _gain = 1; _limit = 1;
    }

    // Interleaved samples, levelled in place. Switched off, the gain glides back to none at the speed it moves, and then
    // the samples pass untouched.
    public void Process(Span<float> samples, int channels, int sampleRate, double boostDb, bool on)
    {
        if (!on && _gainDb == 0 && Math.Abs(_gain - 1) < 1e-6 && _limit > 0.9999) return;   // back within 0.001 dB of none
        if (sampleRate != _rate)
        {
            _rate = sampleRate;
            _block = Math.Max(1, sampleRate / 100);
            _fastCoef = 1 - Math.Exp(-1 / (FastSec * sampleRate));
            _releaseCoef = 1 - Math.Exp(-1 / (ReleaseSec * sampleRate));
        }
        var ceiling = Math.Pow(10, (CeilingDb - boostDb) / 20);   // the boost comes after, so its peaks stay at -1 dBFS
        for (var i = 0; i + channels <= samples.Length; i += channels)
        {
            var frame = samples.Slice(i, channels);
            double power = 0, peak = 0;
            foreach (ref var v in frame)
            {
                if (!float.IsFinite(v)) v = 0;   // a broken sample would stick in every average after it
                power += (double)v * v;
            }
            power /= channels;
            _fast += _fastCoef * (power - _fast);
            _sum += power;
            if (++_n >= _block) Control(on);
            _gain += _step;
            foreach (var v in frame) peak = Math.Max(peak, Math.Abs(v * _gain));
            _limit += _releaseCoef * (1 - _limit);
            if (peak * _limit > ceiling) _limit = ceiling / peak;   // after the release, so no sample passes the ceiling
            var g = _gain * _limit;
            foreach (ref var v in frame) v = (float)(v * g);
        }
    }

    // Every 10 ms: is someone speaking, how loud, and where the gain heads over the next 10 ms.
    private void Control(bool on)
    {
        var blockPower = _sum / _n;
        _sum = 0; _n = 0;
        var fastDb = 10 * Math.Log10(_fast + 1e-20);
        _noiseDb = fastDb < _noiseDb ? Math.Max(fastDb, NoiseFloorDb) : _noiseDb + NoiseRiseDbPerSec * BlockSec;
        var speech = fastDb > _noiseDb + SpeechOverNoiseDb && fastDb > SpeechFloorDb;
        if (speech) _level += LevelCoef * (blockPower - _level);
        if (!on) Slew(0, fastDb);
        else if (speech) Slew(Math.Clamp(TargetDb - 10 * Math.Log10(_level + 1e-20), MinGainDb, MaxGainDb), fastDb);
        _step = (Math.Pow(10, _gainDb / 20) - _gain) / _block;   // a ramp, not a step, so the gain makes no click
    }

    private void Slew(double wantDb, double fastDb)
    {
        if (wantDb > _gainDb) _gainDb = Math.Min(wantDb, _gainDb + UpDbPerSec * BlockSec);
        else _gainDb = Math.Max(wantDb, _gainDb - (fastDb + _gainDb > TargetDb + SnapOverTargetDb ? SnapDownDbPerSec : DownDbPerSec) * BlockSec);
    }
}
