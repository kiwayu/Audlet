namespace Audlet.Audio;

// The audio engine: one open file at a time, plus the list of output devices. The app's is BassPlayer.
public interface IAudioPlayer : IDisposable
{
    event Action? Ended;
    bool Mono { get; set; }
    bool LevelLoudness { get; set; }   // evens out quiet and loud passages, learning the level across files until ResetLevelling
    bool IsOpen { get; }
    double PositionSec { get; set; }
    double DurationSec { get; }   // of the open file, as the engine measured it on opening
    double Speed { get; set; }
    int PitchSemitones { get; set; }
    double BoostDb { get; set; }
    double Balance { get; set; }
    double Volume { get; set; }
    bool Open(string path);
    void Close();
    void Play();
    void Pause();
    void SetEq(double[] gainsDb);
    void ResetLevelling();   // a new book
    int Level();
    HashSet<string> OutputDevices();
}
