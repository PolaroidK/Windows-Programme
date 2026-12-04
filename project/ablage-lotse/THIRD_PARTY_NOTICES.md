# Drittanbieterhinweise

AblageLotse liefert die folgenden fremden Bestandteile mit. Sie behalten ihre jeweiligen Lizenzen; die vollständigen, unveränderten Lizenztexte liegen unter `licenses/` und werden in den Installer übernommen.

| Bestandteil | Version | Lizenz | Lizenztext |
| --- | --- | --- | --- |
| [PdfPig](https://github.com/UglyToad/PdfPig) | 0.1.16 | Apache-2.0 | `licenses/PdfPig-LICENSE.txt`, Hinweise in `licenses/PdfPig-NOTICES.txt` |
| [SharpCompress](https://github.com/adamhathcock/sharpcompress) | 1.0.0 | MIT; enthaltener UnRAR-Code unter eigener Lizenz | `licenses/SharpCompress-LICENSE.txt`, `licenses/SharpCompress-UnRAR-LICENSE.txt` |
| .NET Runtime (microsoft.netcore.app.runtime.win-x64) | 10.0.14 | MIT mit Drittanbieterhinweisen | `licenses/dotnet-runtime-LICENSE.txt`, `licenses/dotnet-runtime-THIRD-PARTY-NOTICES.txt` |
| .NET Windows Desktop Runtime (microsoft.windowsdesktop.app.runtime.win-x64) | 10.0.14 | MIT | `licenses/windowsdesktop-runtime-LICENSE.txt` |

Quellen der Lizenztexte:

- PdfPig: https://raw.githubusercontent.com/UglyToad/PdfPig/a7bb35662bbbf405efddad50aedc9bcdcf515afc/LICENSE und …/NOTICES.txt
- SharpCompress: https://raw.githubusercontent.com/adamhathcock/sharpcompress/b6cc95af73950c914e0c6ce7ea3511528ede1121/LICENSE.txt und …/reference/unrar/license.txt
- .NET-Laufzeiten: die gleichnamigen Dateien der NuGet-Laufzeitpakete in der angegebenen Version.

Die transitiven NuGet-Abhängigkeiten stehen mit Inhaltshashes in den packages.lock.json-Dateien.
