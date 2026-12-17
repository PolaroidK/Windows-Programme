using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Kontaktkur.Core.Verbindung;

/// <summary>
/// Selbst ausgestelltes TLS-Zertifikat dieser Installation. Es wird einmal erzeugt und als PKCS#12 mit Windows-DPAPI
/// (an das Windows-Konto gebunden) gespeichert. Die App vertraut nur seinem SHA-256-Fingerabdruck.
/// </summary>
public static class ServerZertifikat
{
    public static X509Certificate2 LadenOderErzeugen(Datenordner ordner)
    {
        if (File.Exists(ordner.Zertifikat))
        {
            try
            {
                var pfx = ProtectedData.Unprotect(File.ReadAllBytes(ordner.Zertifikat), null, DataProtectionScope.CurrentUser);
                var geladen = X509CertificateLoader.LoadPkcs12(pfx, null);
                if (geladen.NotAfter > DateTime.Now.AddDays(30)) return geladen;
                geladen.Dispose();
            }
            catch (CryptographicException)
            {
                // Unlesbar, etwa nach Umzug in ein anderes Windows-Konto: neu erzeugen. Bestehende Kopplungen werden
                // dann von der App wegen des neuen Fingerabdrucks abgelehnt und müssen neu gekoppelt werden.
            }
        }
        var neu = Erzeugen();
        Datenordner.AtomarSchreiben(ordner.Zertifikat, ProtectedData.Protect(neu, null, DataProtectionScope.CurrentUser));
        return X509CertificateLoader.LoadPkcs12(neu, null);
    }

    /// <summary>SHA-256 des Zertifikats (DER), base64url ohne Auffüllung, wie im QR-Code.</summary>
    public static string Fingerabdruck(X509Certificate2 zertifikat) => Base64Url.Kodieren(SHA256.HashData(zertifikat.RawData));

    private static byte[] Erzeugen()
    {
        using var schluessel = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var anfrage = new CertificateRequest("CN=Kontaktkur", schluessel, HashAlgorithmName.SHA256);
        anfrage.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        anfrage.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        anfrage.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        var jetzt = DateTimeOffset.UtcNow;
        using var zertifikat = anfrage.CreateSelfSigned(jetzt.AddDays(-1), jetzt.AddYears(10));
        return zertifikat.Export(X509ContentType.Pkcs12);
    }
}
