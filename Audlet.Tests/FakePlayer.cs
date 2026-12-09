using Audlet.Audio;

namespace Audlet.Tests;

// An audio engine that plays nothing. A test sets where it is and how long the open file is, and raises the file's end,
// as the real engine does at the end and, it is thought, when it can no longer read the file.
internal sealed class FakePlayer : IAudioPlayer
{
    public event Action? Ended;
    public bool Mono { get; set; }
    public bool LevelLoudness { get; set; }
    public int LevellingResets { get; private set; }
    public bool IsOpen { get; private set; }
    public double PositionSec { get; set; }
    public double DurationSec { get; set; }
    public double Speed { get; set; } = 1;
    public int PitchSemitones { get; set; }
    public double BoostDb { get; set; }
    public double Balance { get; set; }
    public double Volume { get; set; } = 1;

    public bool Open(string path) { IsOpen = File.Exists(path); return IsOpen; }
    public void Close() => IsOpen = false;
    public void Play() { }
    public void Pause() { }
    public void SetEq(double[] gainsDb) { }
    public void ResetLevelling() => LevellingResets++;
    public int Level() => 0;
    public HashSet<string> OutputDevices() => [];
    public void Dispose() { }

    public void End() => Ended?.Invoke();
}
