# Drittanbieterhinweise

UpdateChecker liefert die folgenden fremden Bestandteile mit. Sie behalten ihre jeweiligen Lizenzen; die vollständigen, unveränderten Lizenztexte liegen unter `licenses/` und werden mit der MSI in den Programmordner unter `Lizenzen/` installiert.

| Bestandteil | Version | Lizenz | Lizenztext |
| --- | --- | --- | --- |
| .NET Runtime (microsoft.netcore.app.runtime.win-x64) | 10.0.14 | MIT mit Drittanbieterhinweisen | `licenses/dotnet-LICENSE.txt`, `licenses/dotnet-ThirdPartyNotices.txt` |
| .NET Windows Desktop Runtime (microsoft.windowsdesktop.app.runtime.win-x64) | 10.0.14 | MIT | `licenses/windowsdesktop-LICENSE.txt` |

Quellen der Lizenztexte: die gleichnamigen Dateien der NuGet-Laufzeitpakete in der angegebenen Version (`LICENSE.TXT` und `THIRD-PARTY-NOTICES.TXT` beziehungsweise `LICENSE`). Die Anwendung wird als eigenständige Einzeldatei mit dieser Laufzeit veröffentlicht und bindet keine weiteren NuGet-Pakete ein; die Testabhängigkeiten werden nicht ausgeliefert und stehen mit Inhaltshashes in `tests/UpdateChecker.Tests/packages.lock.json`.
