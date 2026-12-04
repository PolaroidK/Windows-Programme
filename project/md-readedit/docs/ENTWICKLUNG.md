# Entwicklung und Prüfung

## Voraussetzungen

Alle Befehle laufen im Repository-Stamm unter Windows x64. Voraussetzungen:

- [.NET SDK 10.0.403](https://dotnet.microsoft.com/download/dotnet/10.0), festgelegt in `global.json`.
- [PowerShell 7](https://learn.microsoft.com/powershell/scripting/install/installing-powershell-on-windows) für die Teststufen.
- [Python 3.14](https://www.python.org/downloads/windows/), ohne zusätzliche Python-Pakete, für die Testauswahl der Stufe 3.
- Microsoft Edge WebView2 Runtime für die Leseansicht beim Entwickeln.
- Für die MSI genügt das NuGet-Paket `WixToolset.Sdk`; eine lokale WiX-Installation ist nicht nötig.

```powershell
cd Windows-Programme
pwsh -NoProfile -File project/tools/dotnet-tests/Test-Stufen.ps1 -Bereich md-readedit -Stufe 2
dotnet build project/md-readedit/installer/MDReadEdit.Installer.wixproj -c Release -o build/md-readedit/delivery
```

Das Monorepository liegt auch privat auf GitHub vor. Nach dem Klonen benötigen die lokalen Prüf- und Build-Befehle keine privaten Schlüssel oder GitHub-Secrets. NuGet-Abhängigkeiten werden über die versionierten Lockdateien wiederhergestellt. Die MSI ist nicht mit einem eigenen Herausgeberzertifikat signiert.

## Einrichtung

Zum Entwickeln starten:

```powershell
dotnet run --project project/md-readedit/src/MDReadEdit/MDReadEdit.csproj -c Release
```

## Aufbau

- `project/md-readedit/src/MDReadEdit/`: WPF-App, Icon und Logo.
- `project/md-readedit/tests/MDReadEdit.UnitTests/`: xUnit-Tests der Stufen 2 und 3; `project/md-readedit/testplan.json` ordnet die Funktionseinheiten ihren Pfaden zu.
- `project/md-readedit/installer/`: WiX-Projekt der MSI, Microsoft-WebView2-Bootstrapper (SHA-256-geprüft) und Lizenzbeilagen.
- `project/md-readedit/docs/`: echte Vorschau und [Fremdkomponenten](../THIRD_PARTY_NOTICES.md).
- `build/md-readedit/` enthält temporäre Build-Ausgaben.
- `<Dokumente>\Releases\Windows\MD ReadEdit\` enthält die fertige Auslieferung außerhalb des Repositories; Brieftaube legt sie dort aus dem veröffentlichten GitHub-Release ab.

## Bauen

Die MSI mit `dotnet build project/md-readedit/installer/MDReadEdit.Installer.wixproj -c Release -o build/md-readedit/delivery` lokal erzeugen. Sie heißt `MDReadEdit-<Version>.msi`, installiert für alle Benutzer nach `C:\Program Files\Solvex\MD ReadEdit`, registriert „Öffnen mit“ für `.md`, `.markdown` und `.json` (ProgIDs `de.solvex.mdreadedit.markdown` und `de.solvex.mdreadedit.json`) und richtet bei Bedarf die WebView2 Runtime ein.

### Dateizuordnungen

Die ProgIDs folgen der Kennung `de.solvex.mdreadedit` mit dem Dateityp als Zusatz in Kleinbuchstaben. Bis Version 1.1 hießen sie `MDReadEdit.Markdown` und `MDReadEdit.Json`. Windows speichert eine gewählte Standard-App je Konto als `UserChoice` mit Prüfwert; ein Installer darf und kann diese Wahl nicht still auf eine neue ProgID übertragen. Die MSI behält die alten ProgIDs deshalb als Verweis:

- Die neuen ProgIDs tragen Symbol und Öffnen-Befehl und stehen unter `OpenWithProgids` von `.md`, `.markdown` und `.json`.
- Die alten ProgIDs öffnen weiterhin dieselbe EXE, zeigen per `CurVer` auf die neue ProgID und sind mit `NoOpenWith` aus „Öffnen mit“ ausgeblendet; unter `OpenWithProgids` stehen sie nicht mehr. Wer MD ReadEdit bisher als Standard-App gewählt hatte, öffnet seine Dateien damit unverändert weiter.
- Grenze: Windows kann nach dem Update einmalig fragen, mit welcher App ein Dateityp geöffnet werden soll, weil eine neue ProgID hinzugekommen ist. Erst eine erneute Auswahl von MD ReadEdit stellt die Standard-App auf die neue ProgID um; bis dahin bleibt die alte ProgID in Gebrauch und darf nicht entfallen.
- Deinstallation entfernt alte und neue ProgIDs samt `OpenWithProgids`-Einträgen.

Die Unit-Tests der Einheit `dateitypen` prüfen diese Registrierung in `installer/Package.wxs`; die Registry-Tabelle der gebauten MSI lässt sich ohne Installation über die COM-Schnittstelle `WindowsInstaller.Installer` (`OpenDatabase`, Abfrage der Tabelle `Registry`) einsehen.

## Prüfen

Alle Stufen laufen über den Baustein dotnet-tests aus dem Repository-Stamm:

```powershell
pwsh -NoProfile -File project/tools/dotnet-tests/Test-Stufen.ps1 -Bereich md-readedit -Stufe 1
pwsh -NoProfile -File project/tools/dotnet-tests/Test-Stufen.ps1 -Bereich md-readedit -Stufe 2
pwsh -NoProfile -File project/tools/dotnet-tests/Test-Stufen.ps1 -Bereich md-readedit -Stufe 3
pwsh -NoProfile -File project/tools/dotnet-tests/Test-Stufen.ps1 -Bereich md-readedit -Stufe 3 -Alle
pwsh -NoProfile -File project/tools/dotnet-tests/Test-Stufen.ps1 -Bereich md-readedit -Stufe 4
```

Die Tests liegen als xUnit-Tests in `tests/MDReadEdit.UnitTests/` und tragen je eine Kategorie (`[Trait("Category", …)]`). Temporäre Testdateien entstehen nur unter `build/md-readedit/` und werden wieder entfernt.

- **Stufe 1 – Grundlagen:** Der Bereich hat keine eigenen gemeinsamen Bausteine; die Stufe ist leer.
- **Stufe 2 – Grundtest:** Eine Markdown-Datei wird geöffnet, geändert, gespeichert und dargestellt; nach erneutem Laden sind Inhalt, Kodierung samt BOM und Prüfsumme erhalten.
- **Stufe 3 – Funktionstests:** `testplan.json` ordnet die Einheiten `dateien` (Kodierung, Schutz vor fremden Änderungen und Schreibfehlern), `links` (Linkfreigabe und HTML-Bereinigung), `json` (Leseansicht und Formatierung), `editor` (Fortsetzen von Listen und Zitaten), `profil` (Übernahme des bisherigen Einstellungsordners) und `dateitypen` (Dateizuordnungen der MSI in `installer/Package.wxs`) ihren Pfaden zu. Ohne `-Alle` laufen nur die gegenüber `TEST_BASIS` (sonst `origin/main`) geänderten Einheiten.
- **Stufe 4 – Abnahme:** Der Baustein windows-release (`project/tools/windows-release/Test-WindowsInstaller.ps1`) baut die MSI der Version 0.0.1 und der aktuellen Version. Installiert, aktualisiert und deinstalliert wird nur auf einem gehosteten GitHub-Runner; lokal endet die Stufe nach dem Bau mit einem Hinweis.

### Abnahme

Am Release-Build auf einem Windows-Rechner prüfen:

- [ ] Installation der MSI und Aktualisierung einer älteren Version ohne Verlust von Einstellungen und Dokumenten; war MD ReadEdit zuvor Standard-App für `.md`, öffnet ein Doppelklick die Datei weiterhin darin.
- [ ] Erststart mit Willkommensdokument; die Versionsangabe stimmt mit dem Release überein.
- [ ] Eine Markdown- und eine JSON-Datei über „Öffnen mit“ öffnen, mit **Strg+E** bearbeiten und speichern.
- [ ] Hell- und Dunkelmodus mit **Strg+T** umschalten; die Auswahl bleibt nach einem Neustart erhalten.
- [ ] Ein Dokumentlink öffnet sich erst nach einem Klick in einem Tab; Weblinks öffnen den Browser.
- [ ] Ohne Internetverbindung startet die installierte App und zeigt lokale Dateien samt relativer Bilder an.
- [ ] Deinstallation entfernt die App samt alten und neuen Dateitypkennungen und lässt Dokumente unverändert.

## Vorschau

Der [Aufnahmeweg](VORSCHAU.md) beschreibt, wie die Markdown- und JSON-Vorschauen aufgenommen werden.

## Version und Release

Die Produktversion und der Name der Auslieferungsdatei (`<ReleaseAsset>`) stehen in `project/md-readedit/Directory.Build.props`. Der MSI-Build schreibt nach `build/md-readedit/delivery/`. Veröffentlicht wird über `md-readedit-release.yml` mit dem Tag `md-readedit/v<Version>`.

Die MSI hat einen festen UpgradeCode und ersetzt ältere MSI-Versionen. Eine noch vorhandene frühere Installation bis Version 1.0 (Windows-Deinstallationseintrag `{92336C9A-E40E-4E81-AB47-5A20AA845EB8}_is1`) wird bei der Installation mit ihrem eigenen Deinstallationsprogramm still entfernt; Dokumente und Einstellungen bleiben erhalten.

Releases-Ablage: Brieftaube ruft den veröffentlichten GitHub-Release nach `<Dokumente>\Releases\Windows\MD ReadEdit\` ab; lokale Builds bleiben unter `build/md-readedit/`. Der lokale Build installiert und veröffentlicht nichts.

## CI

`md-readedit-check.yml` führt bei Änderungen am Bereich die Stufen 1 bis 3 über den Baustein dotnet-tests aus. `md-readedit-release.yml` ruft diese Prüfung auf, führt Stufe 4 auf einem wegwerfbaren Windows-Runner aus (Installation, Aktualisierung, Deinstallation), baut die MSI, lädt sie als Actions-Artefakt hoch und veröffentlicht sie. Die Artefakte verfallen nach einem Tag; die Bereinigung hält höchstens den neuesten vollständig erfolgreichen Build vor. Die normale CI benötigt keine zusätzlichen Secrets.
