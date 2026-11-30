# Fremdkomponenten

Die eigene Projektlizenz ist noch offen. Fremdkomponenten behalten ihre jeweiligen Lizenzen.

| Bestandteil | Version | Herkunft / Lizenz |
| --- | --- | --- |
| AvalonEdit | 6.3.1.120 | https://github.com/icsharpcode/AvalonEdit — MIT |
| HtmlSanitizer | 10.0.1120 | https://github.com/mganss/HtmlSanitizer — MIT |
| Markdig | 1.6.0 | https://github.com/xoofx/markdig — BSD-2-Clause |
| Microsoft.Web.WebView2 | 1.0.4314.35 | https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.4314.35 — Microsoft-Lizenz im SDK-Paket |
| .NET Desktop Runtime | 10.0 | https://github.com/dotnet/windowsdesktop — mitgelieferte LICENSE-/ThirdPartyNotices-Dateien |

Die transitiven NuGet-Abhängigkeiten stehen mit Inhaltshashes in den packages.lock.json-Dateien. Die beim Paketieren erzeugten Lizenzbeilagen gehören zum Installer-Payload.

Der mitgelieferte WebView2-Evergreen-Bootstrapper stammt von Microsoft (https://developer.microsoft.com/microsoft-edge/webview2/). SHA-256: `cf2f2445fef0c5c14e372045f84998771eeb8bb01d59be4afd00692fa160082e`. Seine gültige Microsoft-Authenticode-Signatur wird vor dem Paketieren geprüft. Die Runtime wird bei Bedarf online installiert; es wird kein Offline-Runtime-Paket eingebettet. Verteilung: https://learn.microsoft.com/microsoft-edge/webview2/concepts/distribution.

## Eingebundene Lizenztexte

- icsharpcode/AvalonEdit: https://github.com/icsharpcode/AvalonEdit/blob/master/LICENSE (Git-Blob eb15a3c84aaad43e25ce7a1a5525192b5724dd49)
- mganss/HtmlSanitizer: https://github.com/mganss/HtmlSanitizer/blob/master/LICENSE.md (Git-Blob 425bd9caac7dbf33c471e5afd2beaa10a58a154f)
- xoofx/markdig: https://github.com/xoofx/markdig/blob/main/license.txt (Git-Blob f508d41113231f34cdf1c60276c3ffc5455de0c7)
- AngleSharp/AngleSharp: https://github.com/AngleSharp/AngleSharp/blob/devel/LICENSE (Git-Blob eae958a8a227d1054019defa2bdecee308d1532d)
- AngleSharp/AngleSharp.Css: https://github.com/AngleSharp/AngleSharp.Css/blob/devel/LICENSE (Git-Blob eae958a8a227d1054019defa2bdecee308d1532d)
