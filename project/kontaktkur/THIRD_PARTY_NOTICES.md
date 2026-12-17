# Drittanbieterhinweise

Kontaktkur liefert die folgenden fremden Bestandteile mit. Sie behalten ihre jeweiligen Lizenzen; die vollständigen, unveränderten Lizenztexte liegen unter `licenses/` und werden mit der MSI in den Programmordner unter `Lizenzen/` installiert.

| Bestandteil | Version | Lizenz | Lizenztext |
| --- | --- | --- | --- |
| .NET Runtime (microsoft.netcore.app.runtime.win-x64) | 10.0.14 | MIT mit Drittanbieterhinweisen | `licenses/dotnet-LICENSE.txt`, `licenses/dotnet-ThirdPartyNotices.txt` |
| .NET Windows Desktop Runtime (microsoft.windowsdesktop.app.runtime.win-x64) | 10.0.14 | MIT | `licenses/windowsdesktop-LICENSE.txt` |
| System.Security.Cryptography.ProtectedData | 10.0.14 | MIT (.NET) | `licenses/dotnet-LICENSE.txt`, `licenses/dotnet-ThirdPartyNotices.txt` |
| QRCoder | 1.9.0 | MIT | `licenses/qrcoder-LICENSE.txt` |
| libphonenumber-csharp (mit den Nummerndaten von Googles libphonenumber) | 9.0.45 | Apache-2.0 | `licenses/libphonenumber-csharp-LICENSE.txt` |

Quellen der Lizenztexte: die gleichnamigen Dateien der NuGet-Laufzeitpakete in der angegebenen Version (`LICENSE.TXT` und `THIRD-PARTY-NOTICES.TXT` beziehungsweise `LICENSE`); ProtectedData bringt dieselben Drittanbieterhinweise wie die Laufzeit mit. QRCoder: `LICENSE.txt` aus dem NuGet-Paket. libphonenumber-csharp: `LICENSE` des Quellrepositorys twcclegg/libphonenumber-csharp am Stand 50acea34117218550e28fdd3c288e97ec8c59070, aus dem das Paket gebaut ist; das Repository hat keine NOTICE-Datei. Die Anwendung wird als eigenständige Einzeldatei veröffentlicht; die Testabhängigkeiten werden nicht ausgeliefert und stehen mit Inhaltshashes in `tests/Kontaktkur.Tests/packages.lock.json`.
