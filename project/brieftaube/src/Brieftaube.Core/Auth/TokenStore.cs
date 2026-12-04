using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Brieftaube.Core.Auth;

/// <summary>Gespeicherte Anmeldung: Zugriffstoken, bei Geräteanmeldung über eine GitHub-App auch Erneuerungstoken.</summary>
public sealed record StoredCredential(
    [property: JsonPropertyName("methode")] string Method,
    [property: JsonPropertyName("zugriff")] string AccessToken,
    [property: JsonPropertyName("ablauf")] DateTimeOffset? ExpiresAt = null,
    [property: JsonPropertyName("erneuerung")] string? RefreshToken = null,
    [property: JsonPropertyName("erneuerungAblauf")] DateTimeOffset? RefreshExpiresAt = null)
{
    public const string DeviceFlow = "geraetecode";
    public const string PersonalToken = "token";

    // Zugangsdaten erscheinen nie in Protokollen oder Ausnahmen.
    public override string ToString() => $"StoredCredential({Method})";
}

public interface ITokenStore
{
    StoredCredential? Read();
    void Save(StoredCredential credential);
    void Delete();
}

public sealed class MemoryTokenStore(StoredCredential? initial = null) : ITokenStore
{
    private StoredCredential? _credential = initial;
    public StoredCredential? Read() => _credential;
    public void Save(StoredCredential credential) => _credential = credential;
    public void Delete() => _credential = null;
}

/// <summary>
/// Windows-Anmeldeinformationsverwaltung des angemeldeten Benutzers (durch Windows geschützt, nie im Klartext
/// auf der Platte, nie im Repository). Ziel „de.solvex.brieftaube“ (<see cref="Platform.AppIdentity.Id"/>).
/// </summary>
public sealed class CredentialManagerTokenStore(string targetName = Platform.AppIdentity.Id) : ITokenStore
{
    private const uint GenericCredential = 1;
    private const uint PersistLocalMachine = 2;
    private const int ErrorNotFound = 1168;
    private const int MaxBlobBytes = 5 * 512;

    public StoredCredential? Read()
    {
        if (!CredRead(targetName, GenericCredential, 0, out var pointer))
        {
            var error = Marshal.GetLastWin32Error();
            if (error == ErrorNotFound) return null;
            throw new Win32Exception(error, "Die gespeicherte GitHub-Anmeldung konnte nicht gelesen werden.");
        }
        try
        {
            var credential = Marshal.PtrToStructure<NativeCredential>(pointer);
            if (credential.CredentialBlob == IntPtr.Zero || credential.CredentialBlobSize == 0) return null;
            var bytes = new byte[credential.CredentialBlobSize];
            Marshal.Copy(credential.CredentialBlob, bytes, 0, bytes.Length);
            try
            {
                return JsonSerializer.Deserialize<StoredCredential>(bytes);
            }
            catch (JsonException)
            {
                return null;
            }
            finally
            {
                Array.Clear(bytes);
            }
        }
        finally
        {
            CredFree(pointer);
        }
    }

    public void Save(StoredCredential credential)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(credential);
        if (bytes.Length > MaxBlobBytes) throw new InvalidOperationException("Die Anmeldung ist zu groß für die Windows-Anmeldeinformationsverwaltung.");
        var blob = Marshal.AllocCoTaskMem(bytes.Length);
        try
        {
            Marshal.Copy(bytes, 0, blob, bytes.Length);
            var native = new NativeCredential
            {
                Type = GenericCredential,
                TargetName = targetName,
                CredentialBlobSize = (uint)bytes.Length,
                CredentialBlob = blob,
                Persist = PersistLocalMachine,
                UserName = "GitHub",
            };
            if (!CredWrite(ref native, 0)) throw new Win32Exception(Marshal.GetLastWin32Error(), "Die GitHub-Anmeldung konnte nicht gespeichert werden.");
        }
        finally
        {
            for (var index = 0; index < bytes.Length; index++) Marshal.WriteByte(blob, index, 0);
            Marshal.FreeCoTaskMem(blob);
            Array.Clear(bytes);
        }
    }

    public void Delete()
    {
        if (!CredDelete(targetName, GenericCredential, 0))
        {
            var error = Marshal.GetLastWin32Error();
            if (error != ErrorNotFound) throw new Win32Exception(error, "Die GitHub-Anmeldung konnte nicht entfernt werden.");
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NativeCredential
    {
        public uint Flags;
        public uint Type;
        public string TargetName;
        public string? Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public uint CredentialBlobSize;
        public IntPtr CredentialBlob;
        public uint Persist;
        public uint AttributeCount;
        public IntPtr Attributes;
        public string? TargetAlias;
        public string UserName;
    }

    [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredRead(string target, uint type, uint flags, out IntPtr credential);

    [DllImport("advapi32.dll", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredWrite(ref NativeCredential credential, uint flags);

    [DllImport("advapi32.dll", EntryPoint = "CredDeleteW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredDelete(string target, uint type, uint flags);

    [DllImport("advapi32.dll", SetLastError = false)]
    private static extern void CredFree(IntPtr buffer);
}
