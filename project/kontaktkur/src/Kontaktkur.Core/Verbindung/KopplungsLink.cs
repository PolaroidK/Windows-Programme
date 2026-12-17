using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Kontaktkur.Core.Protokoll;

namespace Kontaktkur.Core.Verbindung;

/// <summary>Inhalt des QR-Codes nach x-kopplung.qr_inhalt.</summary>
public static class KopplungsLink
{
    public static string Erzeugen(IReadOnlyList<string> hosts, int port, string fingerabdruck, string code, string rechnername)
    {
        if (hosts.Count == 0) throw new InvalidOperationException("Keine Netzwerkadresse für die Kopplung gefunden.");
        return $"kontaktkur://koppeln?v={ProtokollJson.Version}&h={string.Join(',', hosts.Select(Uri.EscapeDataString))}" +
               $"&p={port}&fp={fingerabdruck}&c={code}&n={Uri.EscapeDataString(rechnername)}";
    }

    /// <summary>
    /// IPv4-Adressen aktiver Netzwerkschnittstellen in privaten Adressbereichen, Ethernet und WLAN zuerst.
    /// Öffentliche Adressen, Loopback und Tunnel bleiben außen vor, weil die Verbindung nur im lokalen Netz gedacht ist.
    /// </summary>
    public static IReadOnlyList<string> LokaleAdressen()
    {
        var adressen = new List<(int Rang, string Adresse)>();
        foreach (var schnittstelle in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (schnittstelle.OperationalStatus != OperationalStatus.Up) continue;
            var rang = schnittstelle.NetworkInterfaceType switch
            {
                NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet => 0,
                NetworkInterfaceType.Wireless80211 => 1,
                NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel => -1,
                _ => 2,
            };
            if (rang < 0) continue;
            foreach (var eintrag in schnittstelle.GetIPProperties().UnicastAddresses)
            {
                if (eintrag.Address.AddressFamily == AddressFamily.InterNetwork && IstPrivat(eintrag.Address))
                    adressen.Add((rang, eintrag.Address.ToString()));
            }
        }
        return [.. adressen.OrderBy(a => a.Rang).Select(a => a.Adresse).Distinct()];
    }

    internal static bool IstPrivat(IPAddress adresse)
    {
        var b = adresse.GetAddressBytes();
        return b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168);
    }
}
