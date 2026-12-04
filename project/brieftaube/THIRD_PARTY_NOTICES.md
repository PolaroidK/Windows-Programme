# Drittanbieterhinweise

Brieftaube liefert die folgenden fremden Bestandteile mit. Sie behalten ihre jeweiligen Lizenzen; die vollständigen, unveränderten Lizenztexte liegen unter `licenses/` und werden in den Installer übernommen.

| Bestandteil | Version | Lizenz | Lizenztext |
| --- | --- | --- | --- |
| .NET Runtime (microsoft.netcore.app.runtime.win-x64) | 10.0.14 | MIT mit Drittanbieterhinweisen | `licenses/dotnet-LICENSE.txt`, `licenses/dotnet-ThirdPartyNotices.txt` |
| .NET Windows Desktop Runtime (microsoft.windowsdesktop.app.runtime.win-x64) | 10.0.14 | MIT | `licenses/windowsdesktop-LICENSE.txt` |

Quellen der Lizenztexte: die gleichnamigen Dateien der NuGet-Laufzeitpakete in der angegebenen Version. Das Programm selbst bindet keine weiteren NuGet-Pakete ein; die Testabhängigkeiten werden nicht ausgeliefert und stehen mit Inhaltshashes in `tests/Brieftaube.Tests/packages.lock.json`.
