using System.Windows;
using WpfApplication = System.Windows.Application;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SprecherAI.Application;
using SprecherAI.Infrastructure;
using SprecherAI.App.ViewModels;
using SprecherAI.Engine.ElevenLabs;

namespace SprecherAI.App;

public partial class App : WpfApplication
{
    private IHost? host;
    private static IHost CreateHost() => Host.CreateDefaultBuilder()
        .ConfigureServices(services =>
        {
            services.AddSingleton<IPathProvider, ProgramDataPathProvider>();
            services.AddSingleton<IApiKeyStore, WindowsCredentialManagerApiKeyStore>();
            services.AddSingleton<IElevenLabsApi, ElevenLabsApi>();
            services.AddSingleton<IAudioExporter, WindowsAudioExporter>();
            services.AddSingleton<IVoiceCatalogStore, JsonVoiceCatalogStore>();
            services.AddSingleton<IAudioDurationReader, WindowsAudioDurationReader>();
            services.AddSingleton<IVoiceFavoritesStore, JsonVoiceFavoritesStore>();
            services.AddSingleton<IMediaLibrary, JsonMediaLibrary>();
            services.AddSingleton<IContributionStore, JsonContributionStore>();
            services.AddSingleton<IAudioCompositionService, WindowsAudioCompositionService>();
            services.AddSingleton<IContributionSpeechService, ContributionSpeechService>();
            services.AddSingleton<MainViewModel>();
        }).Build();

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        host = CreateHost();
        await host.StartAsync();
        if (host.Services.GetRequiredService<IPathProvider>() is ProgramDataPathProvider paths) paths.EnsureDirectories();
        var viewModel = host.Services.GetRequiredService<MainViewModel>();
        var window = new MainWindow(viewModel, host.Services.GetRequiredService<IPathProvider>())
        {
            ContributionFactory = () => new ContributionViewModel(
                host.Services.GetRequiredService<IMediaLibrary>(), host.Services.GetRequiredService<IContributionStore>(),
                host.Services.GetRequiredService<IAudioCompositionService>(), host.Services.GetRequiredService<IContributionSpeechService>(),
                viewModel.ContributionVoices, viewModel.SpeechDraft)
        };
        MainWindow = window;
        window.Show();
        try { await viewModel.InitializeAsync(CancellationToken.None); }
        catch (Exception exception) { MessageBox.Show($"SprecherAI konnte die Einstellungen nicht laden: {exception.Message}", "SprecherAI", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        if (host is not null)
        {
            await host.StopAsync(TimeSpan.FromSeconds(3));
            host.Dispose();
        }
        base.OnExit(e);
    }
}
