using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using SprecherAI.Application;

namespace SprecherAI.Infrastructure;

/// <summary>
/// API-Schlüssel im Windows-Anmeldeinformationsspeicher unter der Kennung <c>de.solvex.sprecherai</c>. Ein bis
/// Version 1.0 unter <c>SprecherAI:ElevenLabs</c> gespeicherter Schlüssel wird beim ersten Lesen übernommen und der
/// alte Eintrag danach entfernt.
/// </summary>
public sealed class WindowsCredentialManagerApiKeyStore : IApiKeyStore
{
    public const string DefaultTargetName = "de.solvex.sprecherai";
    public const string LegacyTargetName = "SprecherAI:ElevenLabs";
    private const uint GenericCredential = 1;
    private const uint PersistLocalMachine = 2;
    private const int ErrorNotFound = 1168;
    private readonly string targetName;
    private readonly string? legacyTargetName;

    public WindowsCredentialManagerApiKeyStore() : this(DefaultTargetName, LegacyTargetName) { }

    public WindowsCredentialManagerApiKeyStore(string targetName, string? legacyTargetName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(targetName);
        this.targetName = targetName;
        this.legacyTargetName = legacyTargetName;
    }

    public Task SaveAsync(string apiKey, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        Write(targetName, apiKey.Trim());
        return Task.CompletedTask;
    }

    public Task<string?> ReadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var key = Read(targetName);
        if (key is not null || legacyTargetName is null) return Task.FromResult(key);
        var legacyKey = Read(legacyTargetName);
        if (legacyKey is null) return Task.FromResult<string?>(null);
        // Übernahme: erst unter der Kennung speichern, dann den bisherigen Eintrag entfernen.
        Write(targetName, legacyKey);
        Delete(legacyTargetName);
        return Task.FromResult<string?>(legacyKey);
    }

    public Task DeleteAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Delete(targetName);
        if (legacyTargetName is not null) Delete(legacyTargetName);
        return Task.CompletedTask;
    }

    private static void Write(string target, string key)
    {
        var blob = Marshal.StringToCoTaskMemUni(key);
        try
        {
            var credential = new NativeCredential
            {
                Type = GenericCredential,
                TargetName = target,
                CredentialBlobSize = checked((uint)(Encoding.Unicode.GetByteCount(key))),
                CredentialBlob = blob,
                Persist = PersistLocalMachine,
                UserName = "ElevenLabs API"
            };
            if (!CredWrite(ref credential, 0)) throw new Win32Exception(Marshal.GetLastWin32Error(), "Der API-Schlüssel konnte nicht im Windows-Anmeldeinformationsspeicher abgelegt werden.");
        }
        finally
        {
            Marshal.ZeroFreeCoTaskMemUnicode(blob);
        }
    }

    private static string? Read(string target)
    {
        if (!CredRead(target, GenericCredential, 0, out var credentialPointer))
        {
            var error = Marshal.GetLastWin32Error();
            if (error == ErrorNotFound) return null;
            throw new Win32Exception(error, "Der gespeicherte API-Schlüssel konnte nicht gelesen werden.");
        }

        try
        {
            var credential = Marshal.PtrToStructure<NativeCredential>(credentialPointer);
            if (credential.CredentialBlob == IntPtr.Zero || credential.CredentialBlobSize == 0) return null;
            var characterCount = checked((int)credential.CredentialBlobSize / sizeof(char));
            return Marshal.PtrToStringUni(credential.CredentialBlob, characterCount);
        }
        finally
        {
            CredFree(credentialPointer);
        }
    }

    private static void Delete(string target)
    {
        if (!CredDelete(target, GenericCredential, 0))
        {
            var error = Marshal.GetLastWin32Error();
            if (error != ErrorNotFound) throw new Win32Exception(error, "Der gespeicherte API-Schlüssel konnte nicht gelöscht werden.");
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NativeCredential
    {
        public uint Flags;
        public uint Type;
        public string TargetName;
        public string? Comment;
        public long LastWritten;
        public uint CredentialBlobSize;
        public IntPtr CredentialBlob;
        public uint Persist;
        public uint AttributeCount;
        public IntPtr Attributes;
        public string? TargetAlias;
        public string UserName;
    }

    [DllImport("Advapi32.dll", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CredWrite(ref NativeCredential credential, uint flags);

    [DllImport("Advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CredRead(string targetName, uint type, uint flags, out IntPtr credential);

    [DllImport("Advapi32.dll", EntryPoint = "CredDeleteW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CredDelete(string targetName, uint type, uint flags);

    [DllImport("Advapi32.dll", EntryPoint = "CredFree", SetLastError = false)]
    private static extern void CredFree(IntPtr credential);
}
