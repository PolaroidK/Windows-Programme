using System.Security.Cryptography;

namespace Kontaktkur.Core.Verbindung;

/// <summary>base64url ohne Auffüllung für Codes, Tokens und Fingerabdrücke.</summary>
public static class Base64Url
{
    public static string Kodieren(ReadOnlySpan<byte> daten) =>
        Convert.ToBase64String(daten).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static string Zufall(int bytes) => Kodieren(RandomNumberGenerator.GetBytes(bytes));
}
