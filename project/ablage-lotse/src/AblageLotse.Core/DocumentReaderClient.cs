using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace AblageLotse.Core;

/// <summary>
/// Verwendet einen einzigen fensterlosen Leseprozess für viele Dokumente. Absturz oder Zeitüberschreitung
/// betreffen nur das aktuelle Dokument; für das nächste wird der Prozess neu gestartet.
/// </summary>
public sealed class DocumentReaderClient : IDisposable
{
    private readonly string executable;
    private readonly TimeSpan timeout;
    private readonly TimeSpan idle;
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly Timer idleTimer;
    private Process? process;
    private volatile bool disposed;
    public int Starts { get; private set; }

    public DocumentReaderClient(string executable, TimeSpan? timeout = null, TimeSpan? idle = null)
    {
        this.executable = executable;
        this.timeout = timeout ?? TimeSpan.FromSeconds(12);
        this.idle = idle ?? TimeSpan.FromSeconds(30);
        idleTimer = new Timer(_ => StopWhenIdle());
    }

    public async Task<ContentPreview> ReadAsync(string path, CancellationToken cancellation = default)
    {
        await gate.WaitAsync(cancellation);
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            idleTimer.Change(Timeout.Infinite, Timeout.Infinite);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            limit.CancelAfter(timeout);
            try
            {
                var reader = process is { HasExited: false } running ? running : Start();
                await reader.StandardInput.WriteLineAsync(JsonSerializer.Serialize(path).AsMemory(), limit.Token);
                await reader.StandardInput.FlushAsync(limit.Token);
                var line = await reader.StandardOutput.ReadLineAsync(limit.Token);
                if (line != null && JsonSerializer.Deserialize<ContentPreview>(line) is { } preview) return preview;
                Stop();
                return Unavailable;
            }
            catch (OperationCanceledException)
            {
                // Eine verspätete Antwort dürfte nicht dem nächsten Dokument zugeordnet werden.
                Stop();
                cancellation.ThrowIfCancellationRequested();
                return new("Vorschau konnte nicht geladen werden. Bitte extern öffnen.", "Keine Vorschau", true, false);
            }
            catch (Exception ex) when (ex is IOException or JsonException or InvalidOperationException or Win32Exception)
            {
                Stop();
                return Unavailable;
            }
        }
        finally
        {
            if (!disposed) idleTimer.Change(idle, Timeout.InfiniteTimeSpan);
            else Stop();
            gate.Release();
        }
    }

    private static ContentPreview Unavailable => new("Inhalt konnte nicht gelesen werden.", "Keine Vorschau", Searchable: false);

    private Process Start()
    {
        Stop();
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = new UTF8Encoding(false)
        };
        process = Process.Start(start) ?? throw new IOException("Der Dokumentleser konnte nicht gestartet werden.");
        Starts++;
        return process;
    }

    private void Stop()
    {
        var current = process; process = null;
        if (current == null) return;
        try { if (!current.HasExited) current.Kill(true); }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { /* Prozess ist bereits beendet. */ }
        current.Dispose();
    }

    private void StopWhenIdle()
    {
        if (!gate.Wait(0)) return;
        try { Stop(); }
        finally { gate.Release(); }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        idleTimer.Dispose();
        // Ein laufender Lesevorgang beendet den Prozess selbst, sobald er den Abbruch bemerkt.
        if (gate.Wait(0)) { try { Stop(); } finally { gate.Release(); } }
    }
}
