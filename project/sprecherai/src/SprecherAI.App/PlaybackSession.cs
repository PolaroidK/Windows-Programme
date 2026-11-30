using System.ComponentModel;

namespace SprecherAI.App;

public interface IPlaybackDevice
{
    Uri? Source { get; set; }
    TimeSpan Position { get; set; }
    void Play();
    void Pause();
    void Stop();
}

public sealed class PlaybackSession(IPlaybackDevice device) : INotifyPropertyChanged
{
    private string? currentFile;
    private bool loading;
    private bool playing;
    private bool paused;
    public event PropertyChangedEventHandler? PropertyChanged;
    public bool CanPause => playing;
    public bool IsPaused => paused;
    public string PlayButtonText => paused ? "Fortsetzen" : "Wiedergabe";

    public void Play(string path)
    {
        if (currentFile == path && device.Source is not null && !loading)
        {
            if (playing) return;
            if (!paused) device.Position = TimeSpan.Zero;
            device.Play();
            paused = false;
            playing = true;
            Notify();
            return;
        }
        device.Stop();
        device.Source = null;
        currentFile = path;
        loading = true;
        playing = paused = false;
        device.Source = new Uri(path, UriKind.Absolute);
        Notify();
    }

    public void Opened()
    {
        if (!loading) return;
        loading = false;
        device.Position = TimeSpan.Zero;
        device.Play();
        playing = true;
        Notify();
    }

    public void Pause()
    {
        if (!playing) return;
        device.Pause();
        playing = false;
        paused = true;
        Notify();
    }

    public void Resume() { if (paused && currentFile is not null) Play(currentFile); }

    public void Ended() { playing = paused = loading = false; Notify(); }

    public void Stop()
    {
        device.Stop();
        device.Source = null;
        currentFile = null;
        Ended();
    }

    private void Notify()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanPause)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PlayButtonText)));
    }
}
