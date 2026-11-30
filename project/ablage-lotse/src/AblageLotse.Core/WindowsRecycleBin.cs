using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace AblageLotse.Core;

/// <summary>Windows-Papierkorb ohne Rückfall auf endgültiges Löschen.</summary>
[SupportedOSPlatform("windows")]
public static class WindowsRecycleBin
{
    private const uint Silent = 0x0004, NoConfirmation = 0x0010, NoErrorUi = 0x0400;
    private const uint RecycleOnDelete = 0x00080000, EarlyFailure = 0x00100000, AddUndoRecord = 0x20000000;
    private const uint RecycleTransfer = 0x80;
    public sealed record Receipt(string OriginalPath, string RecycledPath);
    public sealed record DeletedArea(string Name, DateTime? DeletedAt, Receipt Receipt)
    {
        public string DeletedLabel => DeletedAt?.ToString("G") ?? "Zeitpunkt unbekannt";
    }

    /// <summary>Liest nur Metadaten unmittelbarer Hauptablagen dieses Archivs aus dem Windows-Papierkorb.</summary>
    public static Task<IReadOnlyList<DeletedArea>> ListAreasAsync(string archiveRoot, CancellationToken cancellation = default) => OnSta<IReadOnlyList<DeletedArea>>(() =>
    {
        archiveRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(archiveRoot));
        ArchiveRepository.AssertNoLinks(archiveRoot);
        object shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", true)!)!;
        object? folder = null, items = null;
        var result = new List<DeletedArea>();
        try
        {
            folder = ((dynamic)shell).NameSpace(10); // ssfBITBUCKET, unabhängig von Sprache und Laufwerk.
            if (folder == null) throw new IOException("Der Windows-Papierkorb ist nicht verfügbar.");
            items = ((dynamic)folder).Items();
            int count = ((dynamic)items).Count;
            for (int i = 0; i < count; i++)
            {
                cancellation.ThrowIfCancellationRequested();
                object? item = ((dynamic)items).Item(i);
                if (item == null) continue;
                try
                {
                    string? parent = ((dynamic)item).ExtendedProperty("System.Recycle.DeletedFrom") as string;
                    if (string.IsNullOrWhiteSpace(parent) || !Path.IsPathFullyQualified(parent) ||
                        !Path.TrimEndingDirectorySeparator(Path.GetFullPath(parent)).Equals(archiveRoot, StringComparison.OrdinalIgnoreCase)) continue;
                    string name = ((dynamic)item).Name;
                    if (!ArchiveRepository.CanDeleteArea(name)) continue;
                    string recycledPath = ((dynamic)item).Path;
                    if (!Directory.Exists(recycledPath) || (File.GetAttributes(recycledPath) & FileAttributes.ReparsePoint) != 0) continue;
                    object? date = ((dynamic)item).ExtendedProperty("System.Recycle.DateDeleted");
                    result.Add(new(name, date is DateTime time ? time : null, new(Path.Combine(archiveRoot, name), recycledPath)));
                }
                catch (COMException) { /* Ein parallel entfernter Papierkorbeintrag ist kein verfügbares Ziel. */ }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
                finally { Marshal.ReleaseComObject(item); }
            }
            return result.OrderByDescending(item => item.DeletedAt).ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
        }
        finally
        {
            if (items != null) Marshal.ReleaseComObject(items);
            if (folder != null) Marshal.ReleaseComObject(folder);
            Marshal.ReleaseComObject(shell);
        }
    });

    public static Task<Receipt> RecycleAsync(string path, CancellationToken cancellation = default) => OnSta(() =>
    {
        cancellation.ThrowIfCancellationRequested();
        ArchiveRepository.AssertNoLinks(path);
        var item = Item(path);
        var operation = Operation();
        var sink = new RecycleSink(cancellation);
        try
        {
            // RECYCLEONDELETE + EARLYFAILURE + ADDUNDORECORD; keine endgültige Ersatzaktion.
            operation.SetOperationFlags(AddUndoRecord | RecycleOnDelete | EarlyFailure | Silent | NoConfirmation | NoErrorUi);
            operation.DeleteItem(item, sink);
            operation.PerformOperations();
            operation.GetAnyOperationsAborted(out var aborted);
            if (sink.RecycledPath != null && !Directory.Exists(path) && !File.Exists(path))
                return new Receipt(path, sink.RecycledPath);
            cancellation.ThrowIfCancellationRequested();
            throw new IOException(aborted
                ? "Windows hat die Papierkorb-Aktion abgebrochen. Bitte die Ablage und den Papierkorb prüfen."
                : "Windows hat die Übergabe an den Papierkorb nicht bestätigt. Bitte die Ablage und den Papierkorb prüfen.");
        }
        finally { Marshal.ReleaseComObject(operation); Marshal.ReleaseComObject(item); }
    });

    /// <summary>Stellt genau die quittierte Ablage wieder her, ohne vorhandene Inhalte zu ersetzen.</summary>
    public static Task<string> RestoreAsync(Receipt receipt, CancellationToken cancellation = default) => OnSta(() =>
    {
        cancellation.ThrowIfCancellationRequested();
        if (Directory.Exists(receipt.OriginalPath) || File.Exists(receipt.OriginalPath))
            throw new IOException("Am ursprünglichen Ort ist bereits ein Eintrag vorhanden.");
        ArchiveRepository.AssertNoLinks(receipt.OriginalPath);
        var item = Item(receipt.RecycledPath);
        var parent = Item(Path.GetDirectoryName(receipt.OriginalPath)!);
        var operation = Operation();
        var sink = new RecycleSink(cancellation, receipt.OriginalPath);
        try
        {
            // Auch eine unmittelbar neu entstandene Kollision darf niemals vorhandene Daten ersetzen.
            operation.SetOperationFlags(EarlyFailure | Silent | NoErrorUi | NoConfirmation | 0x0008); // FOF_RENAMEONCOLLISION
            operation.MoveItem(item, parent, Path.GetFileName(receipt.OriginalPath), sink);
            operation.PerformOperations(); operation.GetAnyOperationsAborted(out var aborted);
            if (sink.MovedPath is { } moved && (Directory.Exists(moved) || File.Exists(moved))) return moved;
            cancellation.ThrowIfCancellationRequested();
            if (aborted || sink.MovedPath == null)
                throw new IOException("Die Wiederherstellung wurde nicht bestätigt.");
            throw new IOException("Die wiederhergestellte Ablage ist nicht mehr am bestätigten Ort. Bitte die Ansicht aktualisieren.");
        }
        finally { Marshal.ReleaseComObject(operation); Marshal.ReleaseComObject(parent); Marshal.ReleaseComObject(item); }
    });

    private static Task<T> OnSta<T>(Func<T> action)
    {
        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() => { try { result.SetResult(action()); } catch (Exception ex) { result.SetException(ex); } }) { IsBackground = true, Name = "AblageLotse Papierkorb" };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); return result.Task;
    }
    private static IFileOperation Operation() => (IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(new("3ad05575-8857-4850-9277-11b85bdb8e09"), true)!)!;
    private static IShellItem Item(string path)
    {
        var iid = typeof(IShellItem).GUID;
        Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out var item)); return item;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int SHCreateItemFromParsingName(string path, IntPtr bindContext, ref Guid iid, out IShellItem item);

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    private sealed class RecycleSink(CancellationToken cancellation, string? restoreTarget = null) : IProgressSink
    {
        public string? RecycledPath { get; private set; }
        public string? MovedPath { get; private set; }
        public int PreDeleteItem(uint flags, IShellItem item) => !cancellation.IsCancellationRequested && (flags & RecycleTransfer) != 0 ? 0 : unchecked((int)0x80004004);
        public int PostDeleteItem(uint flags, IShellItem item, int result, IShellItem? recycled)
        {
            if (result >= 0 && recycled != null)
            {
                try { recycled.GetDisplayName(0x80028000, out var pointer); try { RecycledPath = Marshal.PtrToStringUni(pointer); } finally { Marshal.FreeCoTaskMem(pointer); } }
                catch { return unchecked((int)0x80004005); }
            }
            return 0;
        }
        public int StartOperations() => 0;
        public int FinishOperations(int result) => 0;
        public int PreRenameItem(uint f, IShellItem i, string n) => 0;
        public int PostRenameItem(uint f, IShellItem i, string n, int r, IShellItem? c) => 0;
        public int PreMoveItem(uint f, IShellItem i, IShellItem d, string? n) => restoreTarget != null &&
            (cancellation.IsCancellationRequested || File.Exists(restoreTarget) || Directory.Exists(restoreTarget)) ? unchecked((int)0x80004004) : 0;
        public int PostMoveItem(uint f, IShellItem i, IShellItem d, string? n, int r, IShellItem? c)
        {
            if (r >= 0 && c != null)
            {
                try { c.GetDisplayName(0x80058000, out var pointer); try { MovedPath = Marshal.PtrToStringUni(pointer); } finally { Marshal.FreeCoTaskMem(pointer); } }
                catch { return unchecked((int)0x80004005); }
            }
            return 0;
        }
        public int PreCopyItem(uint f, IShellItem i, IShellItem d, string? n) => 0;
        public int PostCopyItem(uint f, IShellItem i, IShellItem d, string? n, int r, IShellItem? c) => 0;
        public int PreNewItem(uint f, IShellItem d, string? n) => 0;
        public int PostNewItem(uint f, IShellItem d, string? n, string? t, uint a, int r, IShellItem? c) => 0;
        public int UpdateProgress(uint total, uint done) => 0;
        public int ResetTimer() => 0;
        public int PauseTimer() => 0;
        public int ResumeTimer() => 0;
    }

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler(IntPtr context, ref Guid handler, ref Guid iid, out IntPtr result);
        void GetParent(out IShellItem parent);
        void GetDisplayName(uint type, out IntPtr name);
        void GetAttributes(uint mask, out uint attributes);
        void Compare(IShellItem other, uint hint, out int order);
    }
    [ComVisible(true), Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IProgressSink
    {
        [PreserveSig] int StartOperations();
        [PreserveSig] int FinishOperations(int result);
        [PreserveSig] int PreRenameItem(uint flags, IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string name);
        [PreserveSig] int PostRenameItem(uint flags, IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string name, int result, IShellItem? created);
        [PreserveSig] int PreMoveItem(uint flags, IShellItem item, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string? name);
        [PreserveSig] int PostMoveItem(uint flags, IShellItem item, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string? name, int result, IShellItem? created);
        [PreserveSig] int PreCopyItem(uint flags, IShellItem item, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string? name);
        [PreserveSig] int PostCopyItem(uint flags, IShellItem item, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string? name, int result, IShellItem? created);
        [PreserveSig] int PreDeleteItem(uint flags, IShellItem item);
        [PreserveSig] int PostDeleteItem(uint flags, IShellItem item, int result, IShellItem? created);
        [PreserveSig] int PreNewItem(uint flags, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string? name);
        [PreserveSig] int PostNewItem(uint flags, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string? name, [MarshalAs(UnmanagedType.LPWStr)] string? template, uint attributes, int result, IShellItem? created);
        [PreserveSig] int UpdateProgress(uint total, uint done);
        [PreserveSig] int ResetTimer();
        [PreserveSig] int PauseTimer();
        [PreserveSig] int ResumeTimer();
    }
    [ComImport, Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOperation
    {
        void Advise(IProgressSink sink, out uint cookie);
        void Unadvise(uint cookie);
        void SetOperationFlags(uint flags);
        void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string message);
        void SetProgressDialog(IntPtr dialog);
        void SetProperties(IntPtr properties);
        void SetOwnerWindow(IntPtr owner);
        void ApplyPropertiesToItem(IShellItem item);
        void ApplyPropertiesToItems(IntPtr items);
        void RenameItem(IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string name, IProgressSink? sink);
        void RenameItems(IntPtr items, [MarshalAs(UnmanagedType.LPWStr)] string name);
        void MoveItem(IShellItem item, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string? name, IProgressSink? sink);
        void MoveItems(IntPtr items, IShellItem destination);
        void CopyItem(IShellItem item, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string? name, IProgressSink? sink);
        void CopyItems(IntPtr items, IShellItem destination);
        void DeleteItem(IShellItem item, IProgressSink sink);
        void DeleteItems(IntPtr items);
        void NewItem(IShellItem destination, uint attributes, [MarshalAs(UnmanagedType.LPWStr)] string name, [MarshalAs(UnmanagedType.LPWStr)] string? template, IProgressSink? sink);
        void PerformOperations();
        void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
    }
}
