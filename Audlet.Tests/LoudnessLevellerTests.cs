using Audlet.Audio;

namespace Audlet.Tests;

// Loudness levelling as a listener hears it: a quiet reader comes up and a loud one comes down to one level, at speeds
// that do not pump, a pause stays as quiet as it was, and no peak goes past the ceiling the boost leaves.
public class LoudnessLevellerTests
{
    private const double Target = -23;

    // Speech as the leveller sees it: a 440 Hz tone for 250 ms in every 400 ms, at the given level while it sounds, over a
    // steady hiss that also fills the gaps. Every channel carries the same sound.
    private static float[] Sound(double seconds, double speechDb, double hissDb = -75, int rate = 44100, int channels = 1, int seed = 1)
    {
        var rnd = new Random(seed);
        var frames = (int)(seconds * rate);
        var x = new float[frames * channels];
        var tone = Math.Sqrt(2) * Math.Pow(10, speechDb / 20);
        var hiss = Math.Sqrt(3) * Math.Pow(10, hissDb / 20);   // uniform noise of that power
        for (var f = 0; f < frames; f++)
        {
            var t = (double)f / rate;
            var v = (float)((t % 0.4 < 0.25 ? tone * Math.Sin(2 * Math.PI * 440 * t) : 0) + hiss * (rnd.NextDouble() * 2 - 1));
            for (var c = 0; c < channels; c++) x[f * channels + c] = v;
        }
        return x;
    }

    private static float[] Join(params float[][] parts) => parts.SelectMany(p => p).ToArray();

    // Levels a copy in 50 ms buffers, as the player hands them over.
    private static float[] Run(LoudnessLeveller leveller, float[] x, int channels = 1, int rate = 44100, double boostDb = 0, bool on = true)
    {
        var y = (float[])x.Clone();
        var step = rate / 20 * channels;
        for (var i = 0; i < y.Length; i += step) leveller.Process(y.AsSpan(i, Math.Min(step, y.Length - i)), channels, rate, boostDb, on);
        return y;
    }

    // The gain over a stretch, from the power out over the power in.
    private static double GainDb(float[] x, float[] y, double fromSec, double toSec, int channels = 1, int rate = 44100)
    {
        double sx = 0, sy = 0;
        for (var i = (int)(fromSec * rate) * channels; i < (int)(toSec * rate) * channels; i++) { sx += (double)x[i] * x[i]; sy += (double)y[i] * y[i]; }
        return 10 * Math.Log10(sy / sx);
    }

    // The gain at the end of every 10 ms, read from one sample; the hiss keeps every sample from being zero.
    private static double[] GainCurve(float[] x, float[] y, int channels = 1, int rate = 44100)
    {
        var block = rate / 100;
        var curve = new double[x.Length / channels / block];
        for (var b = 0; b < curve.Length; b++)
        {
            var i = ((b + 1) * block - 1) * channels;
            curve[b] = 20 * Math.Log10(Math.Abs((double)y[i] / x[i]));
        }
        return curve;
    }

    private static (double Rise, double Fall) Steepest(double[] curve, int from = 0, int to = int.MaxValue)
    {
        double rise = 0, fall = 0;
        for (var b = from + 1; b < Math.Min(to, curve.Length); b++) { rise = Math.Max(rise, curve[b] - curve[b - 1]); fall = Math.Max(fall, curve[b - 1] - curve[b]); }
        return (rise, fall);
    }

    [Theory]
    [InlineData(1, 44100)]
    [InlineData(2, 44100)]
    [InlineData(1, 48000)]
    [InlineData(2, 48000)]
    public void AQuietReaderIsRaisedToTheTargetNoFasterThanSixDbASecond(int channels, int rate)
    {
        var x = Sound(25, -45, rate: rate, channels: channels);
        var y = Run(new LoudnessLeveller(), x, channels, rate);

        Assert.InRange(-45 + GainDb(x, y, 23, 25, channels, rate), Target - 1.5, Target + 1.5);
        Assert.True(Steepest(GainCurve(x, y, channels, rate)).Rise <= 0.061);   // 6 dB a second is 0.06 dB in 10 ms
    }

    [Fact]
    public void ALoudReaderIsLoweredToTheTargetNoFasterThanTwelveDbASecond()
    {
        var x = Sound(15, -12);
        var y = Run(new LoudnessLeveller(), x);

        Assert.InRange(-12 + GainDb(x, y, 13, 15), Target - 1.5, Target + 1.5);
        Assert.InRange(Steepest(GainCurve(x, y)).Fall, 0.1, 0.121);
    }

    // After a long quiet stretch has been raised a long way, a loud one would come out far over the target, so the gain
    // drops at 200 dB a second until it no longer would, and the limiter holds the peaks meanwhile. The last few dB follow
    // the speech level, which takes seconds to learn.
    [Fact]
    public void ASuddenlyLoudPassageIsPulledDownWithinATenthOfASecond()
    {
        var x = Join(Sound(25, -45), Sound(8, -21, hissDb: -51, seed: 2));
        var y = Run(new LoudnessLeveller(), x);

        Assert.True(GainDb(x, y, 23, 25) > 20);
        Assert.True(-21 + GainDb(x, y, 25.1, 25.5) < Target + 12);
        Assert.InRange(-21 + GainDb(x, y, 31, 33), Target - 2, Target + 2);
        Assert.True(y.Max(Math.Abs) <= Math.Pow(10, -1 / 20.0) + 1e-6);
    }

    // The gain moves only while someone speaks: through a pause, the hiss stays as loud as it was under the speech.
    [Fact]
    public void TheGainHoldsThroughAPauseSoTheHissIsNotPumpedUp()
    {
        var x = Join(Sound(25, -45), Sound(10, double.NegativeInfinity, seed: 2), Sound(2, -45, seed: 3));
        var y = Run(new LoudnessLeveller(), x);

        var before = GainDb(x, y, 24.6, 25);
        Assert.True(before > 20);
        Assert.InRange(GainDb(x, y, 25.5, 26), before - 0.2, before + 0.2);
        Assert.InRange(GainDb(x, y, 34.5, 35), before - 0.2, before + 0.2);
        Assert.InRange(GainDb(x, y, 35, 35.4), before - 0.3, before + 0.3);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    [InlineData(12)]
    public void NoPeakPassesTheCeilingTheBoostLeaves(double boostDb)
    {
        var x = Join(Sound(20, -45, channels: 2), Sound(3, -3, channels: 2, seed: 2), Sound(5, -45, channels: 2, seed: 3));
        for (var i = 2 * 44100; i < x.Length; i += 44100 / 2 * 2) x[i] = 1;   // a click in the left channel every half second
        var y = Run(new LoudnessLeveller(), x, channels: 2, boostDb: boostDb);

        var ceiling = Math.Pow(10, (-1 - boostDb) / 20);
        Assert.True(y.Max(Math.Abs) <= ceiling + 1e-6);
        Assert.True(y.Max(Math.Abs) > ceiling - 0.01);   // and it is a ceiling, not a cut in level
    }

    // A click turns the sound around it down for a moment instead of being cut off flat, which would distort it.
    [Fact]
    public void TheLimiterLetsGoOverTensOfMilliseconds()
    {
        var x = Sound(2, -30);
        x[44100] = 1;
        var y = Run(new LoudnessLeveller(), x, boostDb: 12);

        var before = GainDb(x, y, 0.99, 0.9999);
        Assert.InRange(GainDb(x, y, 1.0001, 1.005) - before, -16, -6);
        Assert.InRange(GainDb(x, y, 1.3, 1.35) - before, -1, 1);
    }

    [Fact]
    public void StereoWithTheSameSoundInBothChannelsIsLevelledExactlyAsMono()
    {
        var mono = Run(new LoudnessLeveller(), Join(Sound(10, -45), Sound(3, -10, seed: 2)));
        var stereo = Run(new LoudnessLeveller(), Join(Sound(10, -45, channels: 2), Sound(3, -10, channels: 2, seed: 2)), channels: 2);

        Assert.Equal(mono, stereo.Where((_, i) => i % 2 == 0).ToArray());
        Assert.Equal(mono, stereo.Where((_, i) => i % 2 == 1).ToArray());
    }

    [Fact]
    public void HowTheSoundIsCutIntoBuffersChangesNothing()
    {
        var x = Join(Sound(10, -45, rate: 48000, channels: 2), Sound(3, -5, rate: 48000, channels: 2, seed: 2));
        var whole = (float[])x.Clone();
        new LoudnessLeveller().Process(whole, 2, 48000, 6, on: true);

        var cut = (float[])x.Clone();
        var leveller = new LoudnessLeveller();
        int[] frames = [1, 3, 480, 17, 4096, 1, 100_000, 2];
        for (int i = 0, k = 0; i < cut.Length; k++)
        {
            var n = Math.Min(frames[k % frames.Length] * 2, cut.Length - i);
            leveller.Process(cut.AsSpan(i, n), 2, 48000, 6, on: true);
            i += n;
        }
        Assert.Equal(whole, cut);
    }

    [Fact]
    public void SilenceStaysSilentAndBrokenSamplesDoNoHarm()
    {
        var silence = new float[44100 * 5];
        Assert.All(Run(new LoudnessLeveller(), silence), v => Assert.Equal(0f, v));

        var clean = Sound(20, -45);
        var broken = (float[])clean.Clone();
        broken[44100] = float.NaN; broken[44100 * 3] = float.PositiveInfinity; broken[44100 * 5] = float.NegativeInfinity;
        Array.Fill(broken, float.NaN, 44100 * 7, 2000);
        var y = Run(new LoudnessLeveller(), broken);

        Assert.All(y, v => Assert.True(float.IsFinite(v) && Math.Abs(v) <= Math.Pow(10, -1 / 20.0) + 1e-6));
        var expected = GainDb(clean, Run(new LoudnessLeveller(), clean), 18, 20);
        Assert.InRange(GainDb(clean, y, 18, 20), expected - 0.5, expected + 0.5);   // still levelling afterwards
    }

    // One leveller serves a whole book, so the next file starts at the gain the last one ended with, whatever its format;
    // a new book starts again from no gain.
    [Fact]
    public void TheNextFileOfABookKeepsTheGainAndANewBookStartsFromNone()
    {
        var leveller = new LoudnessLeveller();
        var first = Sound(25, -45);
        var reached = GainDb(first, Run(leveller, first), 24, 25);
        Assert.True(reached > 20);

        var next = Sound(1, -45, rate: 48000, channels: 2, seed: 2);
        Assert.InRange(GainDb(next, Run(leveller, next, channels: 2, rate: 48000), 0, 0.2, 2, 48000), reached - 0.5, reached + 0.5);

        leveller.Reset();
        var other = Sound(1, -45, seed: 3);
        Assert.InRange(GainDb(other, Run(leveller, other), 0, 0.2), -0.1, 0.1);
    }

    [Fact]
    public void OffLeavesEverySampleAsItWas()
    {
        var x = Join(Sound(5, -45), Sound(2, -3, seed: 2));
        Assert.Equal(x, Run(new LoudnessLeveller(), x, boostDb: 12, on: false));
    }

    // Switched off while it holds a large gain, the gain glides back to none at the speed it falls, with no step on the
    // way, and the sound then passes untouched.
    [Fact]
    public void SwitchingOffGlidesBackWithoutAJump()
    {
        var leveller = new LoudnessLeveller();
        var x = Join(Sound(25, -45), Sound(5, -45, seed: 2));
        var y = Join(Run(leveller, x[..(25 * 44100)]), Run(leveller, x[(25 * 44100)..], on: false));

        Assert.True(GainDb(x, y, 24.5, 25) > 20);
        var (rise, fall) = Steepest(GainCurve(x, y), from: 2400);
        Assert.True(rise <= 0.061 && fall <= 0.121);
        Assert.Equal(x[(28 * 44100)..], y[(28 * 44100)..]);
    }

    // Switched on again, it starts from no gain and climbs at 6 dB a second back to the level it learnt for the book,
    // and a pause on the way holds the gain wherever it has got to.
    [Fact]
    public void SwitchingBackOnClimbsFromNoGainWithoutAJump()
    {
        var leveller = new LoudnessLeveller();
        Run(leveller, Sound(25, -45));
        var x = Join(Sound(5, -45, seed: 2), Sound(1, -45, seed: 3), Sound(3, double.NegativeInfinity, seed: 4), Sound(8, -45, seed: 5));
        var y = Join(Run(leveller, x[..(5 * 44100)], on: false), Run(leveller, x[(5 * 44100)..]));

        Assert.InRange(GainDb(x, y, 5, 5.1), 0, 0.7);
        Assert.InRange(Steepest(GainCurve(x, y)).Rise, 0.059, 0.061);
        Assert.InRange(GainDb(x, y, 8.5, 9) - GainDb(x, y, 6.2, 6.7), -0.2, 0.2);
        Assert.InRange(-45 + GainDb(x, y, 15, 17), Target - 1.5, Target + 1.5);
    }

    // The player calls it on the audio thread, where a collection would stall the sound.
    [Fact]
    public void LevellingABufferAllocatesNothing()
    {
        var leveller = new LoudnessLeveller();
        var x = Sound(2, -45, rate: 48000, channels: 2);
        leveller.Process(x.AsSpan(0, 960), 2, 48000, 6, on: true);   // compiles it
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 960; i + 960 <= x.Length; i += 960) leveller.Process(x.AsSpan(i, 960), 2, 48000, 6, on: true);
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }
}
