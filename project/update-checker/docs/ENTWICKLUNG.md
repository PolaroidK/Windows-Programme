# Entwicklung und Prüfung

UpdateChecker ist eine WPF-Anwendung für Windows x64. Die Produktversion ist 1.0; die technische Assembly-Version bleibt 1.0.0.0. Die feste Installation enthält die .NET-Laufzeit selbst.

## Voraussetzungen

### Voraussetzungen und frischer Arbeitsstand

Benötigt werden Windows 10 ab 22H2 oder Windows 11, PowerShell 7, das SDK aus `global.json` (10.0.403 mit kompatiblen Patchständen) und Inno Setup 6.7 oder neuer innerhalb Version 6. Öffentliche Bezugswege: [Microsoft .NET SDK](https://dotnet.microsoft.com/download/dotnet/10.0), [PowerShell](https://learn.microsoft.com/powershell/scripting/install/installing-powershell-on-windows) und [Inno Setup](https://jrsoftware.org/isdl.php). `NuGet.Config` verwendet ausschließlich den öffentlichen NuGet-Feed. Die gepackte Laufzeit ist auf 10.0.14 festgelegt.

```powershell
cd Windows-Programme
pwsh -File project/update-checker/scripts/test.ps1
pwsh -File project/update-checker/scripts/publish.ps1
pwsh -File project/update-checker/scripts/test-installer.ps1
```

Alle weiteren Befehle beziehen sich auf den Repository-Stamm. Build und Tests benötigen keine persönlichen Einstellungen, produktiven Konten, GitHub-Secrets oder vorherigen Ausgaben. Der lokale Installer ist unsigniert; ein privater Signierschlüsselvertrag besteht nicht. `dotnet test` ersetzt das Konsolen-Prüfprogramm nicht.

## Einrichtung

Das Repository klonen und die folgenden Befehle im Repository-Stamm ausführen.

## Aufbau

| Pfad | Inhalt |
| --- | --- |
| `project/update-checker/UpdateChecker` | WPF-Oberfläche, Modelle, Versionsvergleich, Solvex-Anbindung und lokale Einstellungen |
| `project/update-checker/UpdateChecker/Assets` | Unveränderte Logoquellen für Anwendung, README und Setup |
| `project/update-checker/UpdateChecker/Styles/Theme.xaml` | Gemeinsames Design mit Bahnschrift |
| `project/update-checker/tests` | Konsolen-Prüfprogramm, synthetische Pakete, simuliertes HTTP und echte WPF-Prüfungen |
| `project/update-checker/scripts` | Strukturprüfung, Tests, Build, Installationstest und zusätzliche Releaseablage |
| `project/update-checker/installer` | Inno-Setup-Definition |
| `project/update-checker/licenses` | Unveränderte Microsoft-Texte aus den offiziellen Laufzeitpaketen 10.0.14 |
| `project/update-checker/docs/screenshots` | Echte Vorschau mit synthetischen Beispieldaten |
| `build` | Ausschließlich temporäre Compiler-, Publish- und Prüfausgaben |
| `build/update-checker/delivery` | Der lokal gebaute Installer |

`publish.ps1` packt die Anwendung unter `build/update-checker/installer-input`, baut das Setup zunächst unter `build/update-checker/installer-output` und übernimmt es nach erfolgreicher Erstellung mit SHA-256-Abgleich nach `build/update-checker/delivery/`. Der Build überschreibt keine persönliche Releasekopie. `-NoDesktopCopy` bleibt als kompatibles Argument ohne zusätzliche Wirkung erhalten. Es entstehen keine portablen, ZIP-, PDB-, Manifest- oder Prüfsummenbeilagen.

## Bauen

`pwsh -File project/update-checker/scripts/publish.ps1 -NoDesktopCopy` erzeugt den Installer unter `build/update-checker/delivery/`.

## Prüfen

### Prüfungen und Isolation

Die Tests prüfen Versionssortierung, Windows-Solvex-Katalog und Installationsabgleich, APK-Manifeste, App-/Watch-Trennung, fehlende Dateien, Filter, Einstellungen, DPAPI, Anmeldung, Tokenrotation, Paginierung sowie Fehler- und Abbruchpfade. Zusätzlich betätigen sie den echten WPF-Abgleich, die Plattformnavigation und die Suche. Der HTTP-Transport ist vollständig simuliert; installierte Programme werden durch synthetische Einträge ersetzt.

Der Installationstest verwendet dieselbe Setup-Datei aus `build/update-checker/delivery/`, eine pro Lauf zufällige Test-App-ID und getrennte Installations- und Profilordner. Er prüft Produktmetadaten, den eigenen Windows-Eintrag, Laufzeitlizenzen, Wiederinstallation, echten Erststart, reguläres Beenden und Deinstallation. Synthetische Einstellungen und ein benutzergebunden mit DPAPI verschlüsseltes Testtoken müssen unverändert erhalten bleiben. Die produktive App-ID, bestehende Installationen und persönliche Profile bleiben erhalten. Testinstallationen erzeugen keine Verknüpfungen und schließen keine laufende produktive Anwendung.

Automatisierte Prüfungen erzeugen nur eigene neue Ordner. Vorhandene Ordner werden für schreibende Tests abgewiesen. Abgeschlossene synthetische Profile und Ergebnisse werden lokal in den Papierkorb verschoben; auf wegwerfbaren GitHub-Runnern direkt entfernt. Diagnoseausgaben fehlgeschlagener Installationen bleiben bis zur gezielten Prüfung unter `build`. Der Workflow prüft Branches, Pull Requests und Versionstags mit denselben Skripten.

## Vorschau

### Vorschau und manuelle Oberfläche

```powershell
dotnet run --project project/update-checker/tests/UpdateChecker.Tests.csproj -c Release -- --capture build/update-checker/preview-candidate.png
```

Der Zielname muss neu sein. Das Werkzeug erzeugt synthetische App-/Watch-APKs, verwendet ein eigenes Profil und simuliertes Solvex-HTTP. Es führt den echten Abgleich aus und rendert das echte WPF-Fenster außerhalb der Arbeitsfläche, ohne Fokus, Taskleisteneintrag oder Desktopaufnahme. Die PNG-Datei auf Lesbarkeit, vollständige Oberfläche und ausschließlich synthetische Angaben prüfen. Erst danach das bisherige Bild `project/update-checker/docs/screenshots/update-checker.png` in den Papierkorb verschieben und durch die geprüfte Aufnahme ersetzen. Die README verweist genau darauf.

Für eine bewusst sichtbare manuelle Prüfung derselben Oberfläche mit synthetischen Daten:

```powershell
dotnet run --project project/update-checker/tests/UpdateChecker.Tests.csproj -c Release -- --ui
```

Der Datenbereich wird beim Beenden bereinigt. Simuliertes HTTP ersetzt keine Anmeldung mit einem echten Solvex-Konto. Ausdrücklich gewählte vorhandene APKs können separat rein lesend geprüft werden; dieser Modus erstellt und bereinigt keinen Eingabeordner:

```powershell
dotnet run --project project/update-checker/tests/UpdateChecker.Tests.csproj -c Release -- --inspect-apks 'C:\Prüfpakete'
```

## Version und Release

### Veröffentlichung und zusätzliche Releaseablage

Commit, Push, Tag, GitHub-Release und Sichtbarkeitsänderungen benötigen einen entsprechenden Nutzerauftrag. Historische abgeschlossene Starter-Aufträge sind keine neue Freigabe. Die lokale Vorbereitung verändert keine GitHub-Auslieferung.

Nach einer beauftragten Veröffentlichung an einem sauberen Quellstand mit genau einem passenden Versionstag:

```powershell
pwsh -File project/update-checker/scripts/Publish-LocalRelease.ps1
```

Dafür werden GitHub CLI `gh`, eigene Anmeldung und Repository-Leserechte benötigt. Das Skript verwendet den gemeinsamen Exporter. Es prüft den GitHub-Tag gegen den lokalen Bereichstag, lädt die Setup-EXE und vergleicht sie mit dem bestätigten SHA-256-Digest des GitHub-Assets. Änderungen an anderen Produktbereichen blockieren den Export nicht. Erst danach ersetzt es die zusätzliche persönliche Kopie im bekannten Windows-Ordner Dokumente unter `Releases/Windows/UpdateChecker`. Eigene Ziele können über `-Repository <Owner/Repo>` und `-DestinationDirectory <Ordner>` gesetzt werden. Der normale lokale Build benötigt diese GitHub-Anmeldung nicht.

Die Dateien `dotnet-LICENSE.txt`, `dotnet-ThirdPartyNotices.txt` und `windowsdesktop-LICENSE.txt` stammen unverändert aus `Microsoft.NETCore.App.Runtime.win-x64` und `Microsoft.WindowsDesktop.App.Runtime.win-x64` 10.0.14 und werden unter `Lizenzen` mitinstalliert. Für den eigenen Quellcode ist keine Lizenzfreigabe hinterlegt.

## CI

Der Bereichsworkflow `update-checker-windows.yml` prüft, baut und testet den Installer auf einem Windows-Runner.

## Weitere Hinweise

### Vergleichsgrenzen und Konfiguration

Windows lädt den Katalog aus der separaten Solvex-Collection `windowsApps` und vergleicht ihn mit den 32-/64-Bit-Deinstallationseinträgen von HKLM und HKCU. Installierte Apps werden über `Publisher` exakt der Publisher-ID zugeordnet. Der Windows-Katalog erfordert ein Solvex-Administratorkonto. Store-Apps ohne Deinstallationseintrag werden nicht erkannt. Versionsmetadaten stammen aus Solvex, nicht aus lokalen Installerdateien. Android filtert anhand von `publisherId` und trennt App und Watch.

Der APK-Leser unterstützt binäres Android-XML. Bei AAB-Protobuf erfolgt der Rückfall auf Dateiname und Ordnerstruktur; die Version wird nicht aus beliebigen Bytes geraten. Mehrdeutige Namen werden nicht willkürlich einer App zugeordnet.

Solvex verwendet die vorhandene öffentliche Firebase-Clientkonfiguration. Anmeldung und Storeberechtigungen sind weiterhin erforderlich. Echte Passwörter und Zugriffstokens bleiben im Arbeitsspeicher; nur ausdrücklich gemerkte Refresh-Tokens werden benutzergebunden mit Windows DPAPI verschlüsselt abgelegt. Persönliche Einstellungen und Token-Dateien unter `%LOCALAPPDATA%\UpdateChecker` gehören nicht ins Repository. `UPDATECHECKER_DATA_ROOT` erlaubt ein ausdrücklich isoliertes Profil; vor dem Teststart dort `AutoCheck=false` und einen leeren Android-Ordner setzen, um den automatischen produktiven Abgleich zu verhindern.
