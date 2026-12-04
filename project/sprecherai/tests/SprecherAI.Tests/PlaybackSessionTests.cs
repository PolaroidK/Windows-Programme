using SprecherAI.App;

namespace SprecherAI.Tests;

public sealed class PlaybackSessionTests
{
    [Fact(DisplayName = "Pause und Fortsetzen behalten Quelle und Position, ohne neu zu laden")]
    [Trait("Category", "Funktion:wiedergabe")]
    public void PauseAndResume_PreserveSourceAndExactPositionWithoutReloading()
    {
        var device = new FakeDevice();
        var playback = new PlaybackSession(device);
        playback.Play(Path.Combine(Path.GetTempPath(), "synthetic.mp3"));
        playback.Opened();
        device.Position = TimeSpan.FromSeconds(42.5);
        var source = device.Source;
        var assignments = device.SourceAssignments;
        var stops = device.Stops;
        playback.Pause();
        Assert.True(playback.IsPaused);
        Assert.False(playback.CanPause);
        Assert.Equal("Fortsetzen", playback.PlayButtonText);
        playback.Resume();
        Assert.Equal(TimeSpan.FromSeconds(42.5), device.Position);
        Assert.Equal(source, device.Source);
        Assert.Equal(assignments, device.SourceAssignments);
        Assert.Equal(stops, device.Stops);
        Assert.Equal(1, device.Pauses);
        Assert.Equal(2, device.Plays);
        Assert.True(playback.CanPause);
    }

    [Fact(DisplayName = "Erneutes Abspielen nach dem Ende beginnt von vorn, ohne die Quelle neu zu laden")]
    [Trait("Category", "Funktion:wiedergabe")]
    public void ReplayAfterEnd_RestartsExistingSourceWithoutReloading()
    {
        var device = new FakeDevice();
        var playback = new PlaybackSession(device);
        var path = Path.Combine(Path.GetTempPath(), "synthetic.mp3");
        playback.Play(path);
        playback.Opened();
        device.Position = TimeSpan.FromSeconds(100);
        playback.Ended();
        var assignments = device.SourceAssignments;
        playback.Play(path);
        Assert.Equal(TimeSpan.Zero, device.Position);
        Assert.Equal(assignments, device.SourceAssignments);
        playback.Stop();
        Assert.False(playback.CanPause);
        Assert.Null(device.Source);
    }

    private sealed class FakeDevice : IPlaybackDevice
    {
        private Uri? source;
        public int SourceAssignments { get; private set; }
        public int Plays { get; private set; }
        public int Pauses { get; private set; }
        public int Stops { get; private set; }
        public Uri? Source { get => source; set { source = value; SourceAssignments++; } }
        public TimeSpan Position { get; set; }
        public void Play() => Plays++;
        public void Pause() => Pauses++;
        public void Stop() { Stops++; Position = TimeSpan.Zero; }
    }
}
