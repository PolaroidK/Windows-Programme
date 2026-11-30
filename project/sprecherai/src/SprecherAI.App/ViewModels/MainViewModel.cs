using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using SprecherAI.Application;
using SprecherAI.Domain;

namespace SprecherAI.App.ViewModels;

public sealed record DirectionTag(string Name, string Tag, string? Hint = null);

public sealed record DirectionTagGroup(string Name, IReadOnlyList<DirectionTag> Tags);

public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly IPathProvider paths;
    private readonly IApiKeyStore apiKeyStore;
    private readonly IElevenLabsApi elevenLabs;
    private readonly IAudioExporter exporter;
    private readonly IVoiceCatalogStore voiceCatalogStore;
    private readonly IAudioDurationReader audioDurationReader;
    private TimeSpan? audioDuration;
    private readonly SemaphoreSlim preferencesWriteLock = new(1, 1);
    private readonly IVoiceFavoritesStore voiceFavoritesStore;
    private Dictionary<string, VoiceFavorite> favorites = new(StringComparer.Ordinal);
    private bool favoritesAvailable = true;
    private bool savingFavorites;
    private bool onlyFavorites;
    private DirectionTagGroup? selectedDirectionGroup;
    private int directionPage;
    private int directionPageSize = 8;
    private int directionColumns = 2;
    private bool catalogIsComplete;
    private bool cacheWriteFailed;
    private string voiceCacheWarning = string.Empty;
    private readonly VoiceCatalog voiceCatalog = new();
    private string selectedVoicePurpose = VoiceCatalog.AllPurposes;
    private CancellationTokenSource? voiceLoadingCancellation;
    private Task? voiceLoadingTask;
    private string voiceLoadingResult = string.Empty;
    private bool refreshingVoices;
    private string generationText = string.Empty;
    private string voiceSearchText = string.Empty;
    private string voiceSearchStatus = "Lade deutsche Stimmen …";
    private string status = string.Empty;
    private string apiKeyStatus = "Kein API-Schlüssel hinterlegt.";
    private string? selectedModelId = "eleven_v4";
    private VoiceOption? selectedVoice;
    private string selectedExportFormat = "MP3";
    private string? outputFile;
    private string? previewFile;
    private string? exportDirectory;
    private double progressValue;
    private double stability = 0.5;
    private double similarityBoost = 0.75;
    private bool apiKeyConfigured;
    private bool isProcessing;
    private bool isGenerating;
    private bool isSearchingVoices;
    private string? nextVoicePageToken;
    private int? voiceCount;
    private string? preferredVoiceId;

    public MainViewModel(IPathProvider paths, IApiKeyStore apiKeyStore, IElevenLabsApi elevenLabs, IAudioExporter exporter, IVoiceCatalogStore voiceCatalogStore, IAudioDurationReader audioDurationReader, IVoiceFavoritesStore voiceFavoritesStore)
    {
        this.paths = paths;
        this.apiKeyStore = apiKeyStore;
        this.elevenLabs = elevenLabs;
        this.exporter = exporter;
        this.voiceCatalogStore = voiceCatalogStore;
        this.audioDurationReader = audioDurationReader;
        this.voiceFavoritesStore = voiceFavoritesStore;
        SearchVoicesCommand = new AsyncCommand(() => SearchVoicesAsync(false));
        LoadMoreVoicesCommand = new AsyncCommand(() => SearchVoicesAsync(true));
        CancelVoiceLoadingCommand = new RelayCommand(CancelVoiceLoading);
        PreviousDirectionPageCommand = new RelayCommand(() => { if (CanPreviousDirectionPage) { directionPage--; NotifyDirectionPage(); } });
        NextDirectionPageCommand = new RelayCommand(() => { if (CanNextDirectionPage) { directionPage++; NotifyDirectionPage(); } });
        GenerateCommand = new AsyncCommand(GenerateAsync);
        ExportCommand = new AsyncCommand(ExportAsync);
        Models = new(SpeechModel.Available);
        DirectionGroups = CreateDirectionGroups();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public IReadOnlyList<VoiceOption> Voices { get; private set; } = [];
    public IReadOnlyList<VoiceOption> ContributionVoices => voiceCatalog.Filter(null, VoiceCatalog.AllPurposes);
    public SpeechRecipe? SpeechDraft => SelectedVoice is { } voice && SelectedModelId is { } model
        ? new(GenerationText, voice.VoiceId, voice.Name, model, new(Stability, SimilarityBoost)) : null;
    public SpeechRecipe? LastGeneratedSpeech { get; private set; }

    public IReadOnlyList<string> VoicePurposes { get; } =
        [VoiceCatalog.AllPurposes, .. VoiceCatalog.Purposes.Select(purpose => purpose.Name), VoiceCatalog.UnassignedPurpose];

    public ObservableCollection<SpeechModel> Models { get; }

    public IReadOnlyList<DirectionTagGroup> DirectionGroups { get; }

    public DirectionTagGroup SelectedDirectionGroup
    {
        get => selectedDirectionGroup ?? DirectionGroups[0];
        set { if (selectedDirectionGroup == value || value is null) return; selectedDirectionGroup = value; directionPage = 0; OnPropertyChanged(); NotifyDirectionPage(); }
    }
    public IReadOnlyList<DirectionTag> VisibleDirectionTags => SelectedDirectionGroup.Tags.Skip(directionPage * directionPageSize).Take(directionPageSize).ToArray();
    public int DirectionColumns => directionColumns;
    public string DirectionPageText => $"{directionPage + 1} / {Math.Max(1, (SelectedDirectionGroup.Tags.Count + directionPageSize - 1) / directionPageSize)}";
    public bool CanPreviousDirectionPage => directionPage > 0;
    public bool CanNextDirectionPage => (directionPage + 1) * directionPageSize < SelectedDirectionGroup.Tags.Count;
    public ICommand PreviousDirectionPageCommand { get; }
    public ICommand NextDirectionPageCommand { get; }

    public void SetDirectionLayout(int pageSize, int columns)
    {
        if (directionPageSize == pageSize && directionColumns == columns) return;
        var firstIndex = directionPage * directionPageSize;
        directionPageSize = Math.Max(1, pageSize);
        directionColumns = Math.Max(1, columns);
        directionPage = firstIndex / directionPageSize;
        OnPropertyChanged(nameof(DirectionColumns));
        NotifyDirectionPage();
    }

    private void NotifyDirectionPage()
    {
        OnPropertyChanged(nameof(VisibleDirectionTags));
        OnPropertyChanged(nameof(DirectionPageText));
        OnPropertyChanged(nameof(CanPreviousDirectionPage));
        OnPropertyChanged(nameof(CanNextDirectionPage));
    }

    public DirectionTagGroup SpeakingStyleTags => DirectionGroups[0];

    public DirectionTagGroup EmotionTags => DirectionGroups[1];

    public DirectionTagGroup ReactionTags => DirectionGroups[2];

    public ObservableCollection<string> ExportFormats { get; } = ["MP3", "WAV", "FLAC"];

    public ICommand SearchVoicesCommand { get; }

    public ICommand LoadMoreVoicesCommand { get; }

    public ICommand CancelVoiceLoadingCommand { get; }

    public ICommand GenerateCommand { get; }

    public ICommand ExportCommand { get; }


    public string GenerationText
    {
        get => generationText;
        set
        {
            if (generationText == value) return;
            generationText = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(GenerationTextLengthLabel));
            OnPropertyChanged(nameof(CanGenerate));
        }
    }

    public int GenerationTextLimit => SelectedModel?.MaximumCharacters ?? 0;

    public string GenerationTextLengthLabel => $"{GenerationText.Length:N0} / {GenerationTextLimit:N0}" +
        (GenerationText.Length > GenerationTextLimit ? " · Text zu lang für dieses Modell" : string.Empty);

    public string VoiceSearchText
    {
        get => voiceSearchText;
        set { if (voiceSearchText == value) return; voiceSearchText = value; OnPropertyChanged(); RefreshVoices(); }
    }

    public string SelectedVoicePurpose
    {
        get => selectedVoicePurpose;
        set
        {
            if (selectedVoicePurpose == value || !VoicePurposes.Contains(value)) return;
            selectedVoicePurpose = value;
            OnPropertyChanged();
            RefreshVoices();
        }
    }

    public bool OnlyFavorites { get => onlyFavorites; set { onlyFavorites = value; OnPropertyChanged(); RefreshVoices(); } }

    public bool CanEditFavorite => SelectedVoice is not null && favoritesAvailable && !savingFavorites;
    public bool CanEditFavoriteComment => CanEditFavorite && SelectedVoice!.IsFavorite;
    public string FavoriteButtonText => SelectedVoice?.IsFavorite == true ? "★" : "☆";
    public string FavoriteButtonName => SelectedVoice?.IsFavorite == true ? "Aus Favoriten entfernen" : "Zu Favoriten hinzufügen";

    public async Task<bool> ToggleFavoriteAsync()
    {
        if (!CanEditFavorite || SelectedVoice is null) return false;
        var changed = new Dictionary<string, VoiceFavorite>(favorites, StringComparer.Ordinal);
        if (!changed.Remove(SelectedVoice.VoiceId)) changed.Add(SelectedVoice.VoiceId, new VoiceFavorite(SelectedVoice.VoiceId, ""));
        return await SaveFavoritesAsync(changed);
    }

    public Task<bool> SetFavoriteCommentAsync(string voiceId, string comment)
    {
        if (!favoritesAvailable || savingFavorites || !favorites.ContainsKey(voiceId) || comment.Length > 240) return Task.FromResult(false);
        var changed = new Dictionary<string, VoiceFavorite>(favorites, StringComparer.Ordinal) { [voiceId] = new VoiceFavorite(voiceId, comment.Trim()) };
        return SaveFavoritesAsync(changed);
    }

    private async Task<bool> SaveFavoritesAsync(Dictionary<string, VoiceFavorite> changed)
    {
        savingFavorites = true;
        NotifyFavoriteSelection();
        try
        {
            await voiceFavoritesStore.SaveAsync(changed.Values.OrderBy(favorite => favorite.VoiceId, StringComparer.Ordinal).ToArray(), CancellationToken.None);
            favorites = changed;
            RefreshVoices();
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        { Status = "Favoriten konnten nicht gespeichert werden."; return false; }
        finally { savingFavorites = false; NotifyFavoriteSelection(); }
    }

    private void NotifyFavoriteSelection()
    {
        OnPropertyChanged(nameof(CanEditFavorite));
        OnPropertyChanged(nameof(CanEditFavoriteComment));
        OnPropertyChanged(nameof(FavoriteButtonText));
        OnPropertyChanged(nameof(FavoriteButtonName));
    }

    public string VoiceSearchStatus { get => voiceSearchStatus; private set { voiceSearchStatus = value; OnPropertyChanged(); } }

    public string Status { get => status; private set { status = value; OnPropertyChanged(); } }

    public void ReportStatus(string message) => Status = message;

    public string ExportDirectory => string.IsNullOrWhiteSpace(exportDirectory) ? paths.Output : exportDirectory;

    public async Task SetExportDirectoryAsync(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory)) return;
        var fullPath = Path.GetFullPath(directory);
        Directory.CreateDirectory(fullPath);
        exportDirectory = fullPath;
        OnPropertyChanged(nameof(ExportDirectory));
        await SavePreferencesAsync();
    }

    public string ApiKeyStatus { get => apiKeyStatus; private set { apiKeyStatus = value; OnPropertyChanged(); } }

    public bool ApiKeyConfigured { get => apiKeyConfigured; private set { apiKeyConfigured = value; OnPropertyChanged(); OnPropertyChanged(nameof(CanGenerate)); } }

    public bool IsSearchingVoices { get => isSearchingVoices; private set { isSearchingVoices = value; OnPropertyChanged(); OnPropertyChanged(nameof(CanLoadMoreVoices)); OnPropertyChanged(nameof(CanSearchVoices)); } }

    public bool CanSearchVoices => !IsSearchingVoices && !IsProcessing;

    public bool CanLoadMoreVoices => ApiKeyConfigured && !IsSearchingVoices && !IsProcessing && !string.IsNullOrWhiteSpace(nextVoicePageToken);

    public bool CanPreviewVoice => !string.IsNullOrWhiteSpace(SelectedVoice?.PreviewUrl);

    public int? VoiceCount { get => voiceCount; private set { voiceCount = value; OnPropertyChanged(); } }

    public VoiceOption? SelectedVoice
    {
        get => selectedVoice;
        set
        {
            if (refreshingVoices) return;
            if (ReferenceEquals(selectedVoice, value)) return;
            var selectionChanged = selectedVoice?.VoiceId != value?.VoiceId;
            selectedVoice = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanGenerate));
            OnPropertyChanged(nameof(CanPreviewVoice));
            NotifyFavoriteSelection();
            if (value is not null && selectionChanged)
            {
                preferredVoiceId = value.VoiceId;
                _ = SavePreferencesAsync();
            }
        }
    }

    public string? SelectedModelId
    {
        get => selectedModelId;
        set
        {
            if (selectedModelId == value) return;
            selectedModelId = value;
            OnPropertyChanged();
            NotifyModelChanged();
            _ = SavePreferencesAsync();
        }
    }

    public SpeechModel? SelectedModel
    {
        get => Models.FirstOrDefault(model => model.Id == selectedModelId);
        set
        {
            if (selectedModelId == value?.Id) return;
            selectedModelId = value?.Id;
            OnPropertyChanged(nameof(SelectedModelId));
            NotifyModelChanged();
            _ = SavePreferencesAsync();
        }
    }

    private void NotifyModelChanged()
    {
        OnPropertyChanged(nameof(SelectedModel));
        OnPropertyChanged(nameof(GenerationTextLimit));
        OnPropertyChanged(nameof(GenerationTextLengthLabel));
        OnPropertyChanged(nameof(CanGenerate));
    }

    public double Stability { get => stability; set { stability = Math.Clamp(value, 0, 1); OnPropertyChanged(); } }

    public double SimilarityBoost { get => similarityBoost; set { similarityBoost = Math.Clamp(value, 0, 1); OnPropertyChanged(); } }

    public string SelectedExportFormat { get => selectedExportFormat; set { selectedExportFormat = value; OnPropertyChanged(); OnPropertyChanged(nameof(ExportButtonText)); } }

    public string ExportButtonText => $"Als {SelectedExportFormat} exportieren";

    public string? OutputFile { get => outputFile; private set { outputFile = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasOutput)); } }

    public bool HasOutput => !string.IsNullOrWhiteSpace(OutputFile) && File.Exists(OutputFile);

    public string? PreviewFile { get => previewFile; private set { previewFile = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasPreview)); OnPropertyChanged(nameof(CanExport)); OnPropertyChanged(nameof(GenerateButtonText)); } }

    public bool HasPreview => !string.IsNullOrWhiteSpace(PreviewFile) && File.Exists(PreviewFile);

    public Func<bool>? ConfirmRegeneration { private get; set; }

    public string GenerateButtonText => HasPreview ? "Neu erzeugen" : "Sprache erzeugen";

    public bool CanExport => HasPreview && !IsProcessing;

    public TimeSpan? AudioDuration
    {
        get => audioDuration;
        private set { audioDuration = value; OnPropertyChanged(); OnPropertyChanged(nameof(AudioDurationText)); }
    }

    public string AudioDurationText => AudioDuration is TimeSpan duration
        ? duration.TotalHours >= 1
            ? $"Dauer: {(int)duration.TotalHours:00}:{duration.Minutes:00}:{duration.Seconds:00}"
            : $"Dauer: {(int)duration.TotalMinutes:00}:{duration.Seconds:00}"
        : string.Empty;

    public double ProgressValue { get => progressValue; private set { progressValue = Math.Clamp(value, 0, 100); OnPropertyChanged(); OnPropertyChanged(nameof(ProgressPercentText)); } }

    public string ProgressPercentText => $"ca. {Math.Round(ProgressValue):0} %";

    public bool IsProcessing { get => isProcessing; private set { isProcessing = value; OnPropertyChanged(); OnPropertyChanged(nameof(CanGenerate)); OnPropertyChanged(nameof(CanExport)); OnPropertyChanged(nameof(CanLoadMoreVoices)); OnPropertyChanged(nameof(CanSearchVoices)); } }

    public bool IsGenerating { get => isGenerating; private set { isGenerating = value; OnPropertyChanged(); } }

    public bool CanGenerate => ApiKeyConfigured && SelectedVoice is not null && !string.IsNullOrWhiteSpace(SelectedModelId) &&
        !string.IsNullOrWhiteSpace(GenerationText) && GenerationText.Length <= GenerationTextLimit && !IsProcessing;

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(paths.Root);
        Directory.CreateDirectory(paths.Projects);
        Directory.CreateDirectory(paths.Logs);
        Directory.CreateDirectory(paths.Output);
        await LoadPreferencesAsync(cancellationToken);
        try { favorites = (await voiceFavoritesStore.ReadAsync(cancellationToken)).ToDictionary(favorite => favorite.VoiceId, StringComparer.Ordinal); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        { favoritesAvailable = false; Status = "Favoriten konnten nicht geladen werden. Die Datei bleibt erhalten."; }
        ApiKeyConfigured = !string.IsNullOrWhiteSpace(await apiKeyStore.ReadAsync(cancellationToken));
        ApiKeyStatus = ApiKeyConfigured ? "Schlüssel gespeichert." : "Kein Schlüssel hinterlegt.";
        OnPropertyChanged(nameof(CanGenerate));
        await LoadSavedOrRemoteVoicesAsync(cancellationToken);
    }

    public async Task SaveApiKeyAsync(string apiKey)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            Status = "Füge zuerst deinen ElevenLabs-API-Schlüssel ein.";
            return;
        }

        var saved = false;
        IsProcessing = true;
        try
        {
            await StopVoiceLoadingAsync();
            await apiKeyStore.SaveAsync(apiKey, CancellationToken.None);
            ApiKeyConfigured = true;
            ApiKeyStatus = "Schlüssel gespeichert.";
            Status = "Schlüssel gespeichert. Lade Stimmen …";
            saved = true;
        }
        catch (Exception exception)
        {
            ApiKeyStatus = "Der Schlüssel konnte nicht gespeichert werden.";
            Status = exception.Message;
        }
        finally { IsProcessing = false; }
        if (saved) await LoadSavedOrRemoteVoicesAsync(CancellationToken.None);
    }

    public async Task RemoveApiKeyAsync()
    {
        var removed = false;
        IsProcessing = true;
        try
        {
            await StopVoiceLoadingAsync();
            await apiKeyStore.DeleteAsync(CancellationToken.None);
            ApiKeyConfigured = false;
            voiceCatalog.Clear();
            catalogIsComplete = false;
            SelectedVoice = null;
            nextVoicePageToken = null;
            VoiceCount = null;
            ApiKeyStatus = "Schlüssel entfernt.";
            Status = "Schlüssel entfernt.";
            removed = true;
        }
        catch (Exception exception) { Status = exception.Message; }
        finally { IsProcessing = false; }
        if (removed) await SearchVoicesAsync(false, CancellationToken.None);
    }

    private async Task SearchVoicesAsync(bool append, CancellationToken cancellationToken = default)
    {
        if (voiceLoadingTask is { IsCompleted: false }) return;
        voiceLoadingTask = LoadVoiceCatalogAsync(append, cancellationToken);
        await voiceLoadingTask;
    }

    private async Task LoadSavedOrRemoteVoicesAsync(CancellationToken cancellationToken)
    {
        if (ApiKeyConfigured)
        {
            try
            {
                var saved = await voiceCatalogStore.ReadAsync(cancellationToken);
                if (saved is not null)
                {
                    voiceCatalog.Clear();
                    voiceCatalog.AddPage(saved.Voices);
                    nextVoicePageToken = saved.NextPageToken;
                    VoiceCount = saved.TotalCount;
                    catalogIsComplete = saved.IsComplete;
                    voiceLoadingResult = "Katalog lokal geladen.";
                    RefreshVoices();
                    OnPropertyChanged(nameof(CanLoadMoreVoices));
                    if (!saved.IsComplete) await SearchVoicesAsync(true, cancellationToken);
                    return;
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
            { voiceCacheWarning = "Gespeicherter Katalog nicht lesbar; wird neu geladen."; }
        }
        await SearchVoicesAsync(false, cancellationToken);
    }

    private async Task SaveVoiceCatalogAsync(VoiceCatalog catalog, bool complete, CancellationToken cancellationToken)
    {
        if (!ApiKeyConfigured || cacheWriteFailed) return;
        try
        {
            await voiceCatalogStore.SaveAsync(new VoiceCatalogSnapshot(1, catalog.AllVoices, complete ? null : nextVoicePageToken,
                VoiceCount, complete, DateTimeOffset.UtcNow), cancellationToken);
            voiceCacheWarning = string.Empty;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            cacheWriteFailed = true;
            voiceCacheWarning = "Katalog konnte nicht lokal gespeichert werden.";
        }
    }

    public void CancelVoiceLoading() => voiceLoadingCancellation?.Cancel();

    private async Task StopVoiceLoadingAsync()
    {
        CancelVoiceLoading();
        if (voiceLoadingTask is not null) await voiceLoadingTask;
    }

    private async Task LoadVoiceCatalogAsync(bool append, CancellationToken cancellationToken)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        voiceLoadingCancellation = cancellation;
        cacheWriteFailed = false;
        var keepPreviousCatalog = !append && catalogIsComplete && voiceCatalog.Count > 0;
        var previousTotal = VoiceCount;
        var previousToken = nextVoicePageToken;
        var pendingCatalog = new VoiceCatalog();
        if (append) pendingCatalog.AddPage(voiceCatalog.AllVoices);
        var completed = false;
        IsSearchingVoices = true;
        voiceLoadingResult = "Stimmen werden geladen …";
        if (!append)
        {
            preferredVoiceId = SelectedVoice?.VoiceId ?? preferredVoiceId;
            if (!keepPreviousCatalog) voiceCatalog.Clear();
            nextVoicePageToken = null;
            VoiceCount = null;
        }
        RefreshVoices();
        try
        {
            var key = await apiKeyStore.ReadAsync(cancellation.Token);
            var requestedTokens = new HashSet<string>(StringComparer.Ordinal);
            do
            {
                cancellation.Token.ThrowIfCancellationRequested();
                var token = nextVoicePageToken;
                if (!requestedTokens.Add(token ?? string.Empty))
                    throw new InvalidDataException("ElevenLabs hat dieselbe Katalogseite erneut geliefert.");
                // Der vollständige Katalog wird unabhängig von lokalen Such- und Filterwerten geladen.
                var page = await elevenLabs.SearchVoicesAsync(key ?? string.Empty, string.Empty, token, cancellation.Token);
                cancellation.Token.ThrowIfCancellationRequested();
                pendingCatalog.AddPage(page.Voices);
                nextVoicePageToken = page.NextPageToken;
                VoiceCount = page.TotalCount;
                if (!keepPreviousCatalog)
                {
                    voiceCatalog.AddPage(page.Voices);
                    RefreshVoices();
                    await SaveVoiceCatalogAsync(pendingCatalog, string.IsNullOrWhiteSpace(nextVoicePageToken), cancellation.Token);
                }
                else
                {
                    voiceLoadingResult = $"Aktualisierung: {pendingCatalog.Count:N0} Stimmen geladen …";
                    RefreshVoiceStatus();
                }
            } while (!string.IsNullOrWhiteSpace(nextVoicePageToken));
            if (keepPreviousCatalog)
            {
                await SaveVoiceCatalogAsync(pendingCatalog, true, cancellation.Token);
                voiceCatalog.Clear();
                voiceCatalog.AddPage(pendingCatalog.AllVoices);
                RefreshVoices();
            }
            catalogIsComplete = ApiKeyConfigured;
            completed = true;
            voiceLoadingResult = ApiKeyConfigured ? "Katalog vollständig geladen." : "Vorschau. Mit API-Schlüssel den gesamten Katalog laden.";
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        { voiceLoadingResult = "Laden abgebrochen. Bereits geladene Stimmen bleiben verfügbar."; }
        catch (Exception exception)
        { voiceLoadingResult = $"Laden fehlgeschlagen: {exception.Message} Bereits geladene Stimmen bleiben verfügbar."; }
        finally
        {
            if (!completed && keepPreviousCatalog)
            {
                VoiceCount = previousTotal;
                nextVoicePageToken = previousToken;
            }
            voiceLoadingCancellation = null;
            IsSearchingVoices = false;
            RefreshVoiceStatus();
        }
    }

    private void RefreshVoices()
    {
        var selectedId = SelectedVoice?.VoiceId ?? preferredVoiceId;
        Voices = voiceCatalog.Filter(VoiceSearchText, SelectedVoicePurpose)
            .Where(voice => !OnlyFavorites || favorites.ContainsKey(voice.VoiceId))
            .Select(voice => favorites.TryGetValue(voice.VoiceId, out var favorite)
                ? voice with { IsFavorite = true, FavoriteComment = favorite.Comment } : voice)
            .ToArray();
        // ItemsSource-Wechsel kann die WPF-Auswahl zurücksetzen; deshalb danach wiederherstellen.
        refreshingVoices = true;
        try { OnPropertyChanged(nameof(Voices)); }
        finally { refreshingVoices = false; }
        SelectedVoice = Voices.FirstOrDefault(voice => voice.VoiceId == selectedId);
        OnPropertyChanged(nameof(SelectedVoice));
        RefreshVoiceStatus();
    }

    private void RefreshVoiceStatus()
    {
        var loaded = VoiceCount is int total
            ? $"{voiceCatalog.Count:N0} von {total:N0} deutschen Stimmen geladen"
            : $"{voiceCatalog.Count:N0} deutsche Stimmen geladen";
        var matches = Voices.Count == 0 ? "Keine passende Stimme. Suche oder Filter ändern." : $"{Voices.Count:N0} Treffer · A–Z.";
        VoiceSearchStatus = $"{loaded}. {matches} {voiceLoadingResult} {voiceCacheWarning}".TrimEnd();
    }

    private async Task GenerateAsync()
    {
        if (!CanGenerate || SelectedVoice is null || SelectedModelId is null) return;
        if (HasPreview && ConfirmRegeneration?.Invoke() != true) return;
        var recipe = SpeechDraft!;
        IsProcessing = true;
        IsGenerating = true;
        ProgressValue = 0;
        // Die bisherige Aufnahme bleibt bis zum bestätigten Erfolg vollständig erhalten.
        var outputPath = string.Empty;
        try
        {
            var sections = TextSectioner.Split(GenerationText, GenerationTextLimit);
            if (sections.Count > 1)
            {
                Status = $"Der Text umfasst {sections.Count} Abschnitte. Bitte kürze ihn auf höchstens {GenerationTextLimit:N0} Zeichen pro Erzeugung.";
                return;
            }

            var apiKey = await apiKeyStore.ReadAsync(CancellationToken.None);
            if (string.IsNullOrWhiteSpace(apiKey)) throw new InvalidOperationException("Der API-Schlüssel fehlt. Hinterlege ihn links in SprecherAI.");
            var masterDirectory = Path.Combine(paths.Projects, "audio-masters");
            Directory.CreateDirectory(masterDirectory);
            outputPath = Path.Combine(masterDirectory, $"SprecherAI-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.mp3");
            Status = $"Erzeuge Sprache über ElevenLabs · {recipe.VoiceName} …";
            var result = await elevenLabs.GenerateAsync(apiKey, recipe.VoiceId, recipe.ModelId, sections[0].Text,
                recipe.Settings, outputPath,
                new Progress<double>(value => ProgressValue = value * 100), CancellationToken.None);
            var outputInfo = new FileInfo(result.FilePath);
            if (!outputInfo.Exists || outputInfo.Length < 100) throw new InvalidDataException("Die erzeugte Aufnahme ist unvollständig.");
            TimeSpan? duration = null;
            try { duration = await audioDurationReader.ReadAsync(result.FilePath, CancellationToken.None); }
            catch (Exception)
            { /* Die fertige Aufnahme bleibt auch bei fehlenden Zeitangaben exportierbar. */ }
            PreviewFile = result.FilePath;
            LastGeneratedSpeech = recipe;
            OutputFile = null;
            AudioDuration = duration;
            ProgressValue = 100;
            Status = $"Vorschau bereit · {outputInfo.Length / 1024d:0} KB." + (duration is null ? " Audiodauer nicht verfügbar." : string.Empty);
            await SavePreferencesAsync();
        }
        catch (Exception exception)
        {
            if (!string.IsNullOrWhiteSpace(outputPath) && File.Exists(outputPath)) File.Delete(outputPath);
            Status = $"Erzeugung fehlgeschlagen: {exception.Message}";
        }
        finally { IsGenerating = false; IsProcessing = false; }
    }

    private async Task ExportAsync()
    {
        if (!CanExport) return;
        IsProcessing = true;
        ProgressValue = 0;
        try
        {
            var extension = SelectedExportFormat.ToLowerInvariant();
            var destination = Path.Combine(ExportDirectory, Path.GetFileNameWithoutExtension(PreviewFile) + "." + extension);
            Directory.CreateDirectory(ExportDirectory);
            Status = $"Exportiere als {SelectedExportFormat} …";
            switch (extension)
            {
                case "mp3": await exporter.ExportMp3Async(PreviewFile!, destination, CancellationToken.None); break;
                case "flac": await exporter.ExportFlacAsync(PreviewFile!, destination, CancellationToken.None); break;
                default: await exporter.ExportWavAsync(PreviewFile!, destination, CancellationToken.None); break;
            }
            OutputFile = destination;
            Status = $"{SelectedExportFormat} exportiert · {Path.GetFileName(destination)}";
            ProgressValue = 100;
        }
        catch (Exception exception) { Status = $"Export fehlgeschlagen: {exception.Message}"; }
        finally { IsProcessing = false; }
    }

    private async Task LoadPreferencesAsync(CancellationToken cancellationToken)
    {
        var file = Path.Combine(paths.Root, "app-settings.json");
        if (!File.Exists(file)) return;
        try
        {
            await using var stream = File.OpenRead(file);
            var preferences = await JsonSerializer.DeserializeAsync<AppPreferences>(stream, cancellationToken: cancellationToken);
            if (preferences is null) return;
            preferredVoiceId = preferences.VoiceId;
            if (Models.Any(model => model.Id == preferences.ModelId)) selectedModelId = preferences.ModelId;
            stability = Math.Clamp(preferences.Stability, 0, 1);
            similarityBoost = Math.Clamp(preferences.SimilarityBoost, 0, 1);
            if (!string.IsNullOrWhiteSpace(preferences.ExportDirectory)) exportDirectory = Path.GetFullPath(preferences.ExportDirectory);
            OnPropertyChanged(nameof(SelectedModelId));
            NotifyModelChanged();
            OnPropertyChanged(nameof(Stability));
            OnPropertyChanged(nameof(SimilarityBoost));
            OnPropertyChanged(nameof(ExportDirectory));
        }
        catch (JsonException) { Status = "Gespeicherte Einstellungen konnten nicht gelesen werden; Standardwerte werden verwendet."; }
        catch (IOException) { Status = "Gespeicherte Einstellungen sind vorübergehend nicht erreichbar."; }
    }

    public async Task FlushPreferencesAsync()
    {
        // Alle zuvor angestoßenen Schreibvorgänge abschließen, bevor das Profil freigegeben wird.
        await preferencesWriteLock.WaitAsync();
        preferencesWriteLock.Release();
    }

    private async Task SavePreferencesAsync()
    {
        await preferencesWriteLock.WaitAsync();
        try
        {
            var file = Path.Combine(paths.Root, "app-settings.json");
            var temporary = file + ".tmp";
            var preferences = new AppPreferences(SelectedVoice?.VoiceId ?? preferredVoiceId, SelectedModelId, Stability, SimilarityBoost, exportDirectory);
            await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(preferences, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temporary, file, true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        { Status = "Einstellungen konnten nicht gespeichert werden."; }
        finally { preferencesWriteLock.Release(); }
    }

    private static IReadOnlyList<DirectionTagGroup> CreateDirectionGroups() =>
    [
        new("Sprechweise", [
            new("Flüstern", "[whispering]"),
            new("Rufen", "[shouting]"),
            new("Leise sprechen", "[speaking softly]"),
            new("Murmeln", "[muttering]"),
            new("Singen (experimentell)", "[sings]", "Stimme und Kontext beeinflussen den Gesang; eine feste Melodie ist nicht garantiert."),
            new("Tief und ruhig", "[low, steady voice]"),
            new("Rau und tief", "[low, gravelly voice]"),
            new("Heiser", "[hoarse voice]"),
            new("Hauchig", "[breathy voice]"),
            new("Hell und klar", "[bright, clear voice]"),
            new("Autoritär", "[authoritative voice]"),
            new("Roboterhaft", "[robotic voice]"),
            new("Verführerisch", "[seductive voice]"),
            new("Dringlich", "[restrained urgency]"),
            new("Entschlossen", "[voice rising into firm resolve]"),
            new("Warm und gesprächig", "[warm, conversational tone]"),
            new("Nachdenklich, leise", "[softening, reflective]"),
            new("Sanft", "[gentle, calm delivery]")
        ]),
        new("Gefühle", [
            new("Neugierig", "[curious]"),
            new("Fröhlich", "[happy]"),
            new("Begeistert", "[excited]"),
            new("Selbstbewusst", "[confident]"),
            new("Zuversichtlich", "[hopeful]"),
            new("Stolz", "[proud]"),
            new("Beruhigend", "[reassuring]"),
            new("Einfühlsam", "[empathetic]"),
            new("Freundlich", "[friendly]"),
            new("Sarkastisch", "[sarcastic]"),
            new("Ernst", "[serious]"),
            new("Gelangweilt", "[bored]"),
            new("Traurig", "[sad]"),
            new("Weinend", "[crying]"),
            new("Ängstlich", "[afraid]"),
            new("Nervös", "[nervous]"),
            new("Besorgt", "[worried]"),
            new("Verärgert", "[angry]"),
            new("Genervt", "[annoyed]"),
            new("Angewidert", "[disgusted]"),
            new("Bestürzt", "[appalled]"),
            new("Überrascht", "[surprised]"),
            new("Verspielt", "[mischievously]"),
            new("Zögerlich", "[hesitant]")
        ]),
        new("Pausen und Reaktionen", [
            new("Pause", "[pause]"),
            new("Kurze Pause", "[short pause]"),
            new("Lange Pause", "[long pause]"),
            new("Langsam", "[slowly]"),
            new("Eilig", "[rushed]"),
            new("Gezogen", "[drawn out]"),
            new("Knapp und prägnant", "[snappy]"),
            new("Schnell", "[speedy]"),
            new("Lachen", "[laughs]"),
            new("Kichern", "[chuckles]"),
            new("Seufzen", "[sighs]"),
            new("Keuchen", "[gasps]"),
            new("Atmen", "[breathes]"),
            new("Ausatmen", "[exhales]"),
            new("Husten", "[coughs]"),
            new("Räuspern", "[clears throat]"),
            new("Scharf ausatmen", "[exhales sharply]"),
            new("Tief einatmen", "[inhales deeply]"),
            new("Leicht lachend", "[laughing]"),
            new("Glucksen", "[giggles]"),
            new("Weinen", "[sobbing]"),
            new("Schluchzen", "[sobs]"),
            new("Schreien", "[screams]"),
            new("Seufzer der Erleichterung", "[sigh of relief]"),
            new("Schlucken", "[swallows]"),
            new("Zähneklappern", "[teeth chattering]"),
            new("Zunge schnalzen", "[tongue click]")
        ])
    ];

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    private sealed record AppPreferences(string? VoiceId, string? ModelId, double Stability, double SimilarityBoost, string? ExportDirectory = null);

    private sealed class AsyncCommand(Func<Task> execute) : ICommand
    {
        private bool isRunning;
        public event EventHandler? CanExecuteChanged;
        public bool CanExecute(object? parameter) => !isRunning;
        public async void Execute(object? parameter)
        {
            if (isRunning) return;
            isRunning = true;
            CanExecuteChanged?.Invoke(this, EventArgs.Empty);
            try { await execute(); }
            finally { isRunning = false; CanExecuteChanged?.Invoke(this, EventArgs.Empty); }
        }
    }

    private sealed class RelayCommand(Action execute) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => execute();
    }
}
