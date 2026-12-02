# Entwicklung und Prüfung

## Voraussetzungen

Alle Befehle laufen im Repository-Stamm unter Windows x64. Voraussetzungen:

- [.NET SDK 10.0.403](https://dotnet.microsoft.com/download/dotnet/10.0), festgelegt in `global.json`.
- [Python 3.14](https://www.python.org/downloads/windows/), ohne zusätzliche Python-Pakete.
- Microsoft Edge WebView2 Runtime für die echte Reader-Prüfung.
- [Inno Setup 6](https://jrsoftware.org/isinfo.php) für den Installer. `ISCC.exe` wird im PATH und an den üblichen Installationsorten gesucht; alternativ `--iscc <Pfad>` übergeben.

```powershell
cd Windows-Programme
python -B -m unittest discover -s project/md-readedit/tools -p "test_*.py" -v
python -B project/md-readedit/tools/build.py check
python -B project/md-readedit/tools/build.py release --test-output-dir build/md-readedit/ci-release
```

Das Monorepository liegt auch privat auf GitHub vor. Nach dem Klonen benötigen die lokalen Prüf- und Release-Befehle keine privaten Schlüssel oder GitHub-Secrets. NuGet-Abhängigkeiten werden über die versionierten Lockdateien wiederhergestellt. Der Installer ist nicht mit einem eigenen Herausgeberzertifikat signiert.

## Einrichtung

Zum Entwickeln starten:

```powershell
dotnet run --project project/md-readedit/MDReadEdit/MDReadEdit.csproj -c Release
```

## Aufbau

- `project/md-readedit/MDReadEdit/`: WPF-App, Icon und Logo.
- `project/md-readedit/checks/` und `project/md-readedit/tools/`: isolierte Prüfungen, Paketierung und Bereinigung.
- `project/md-readedit/installer/`: Inno-Konfiguration, Microsoft-Bootstrapper und Lizenzbeilagen.
- `project/md-readedit/docs/`: echte Vorschau und [Fremdkomponenten](../THIRD_PARTY_NOTICES.md).
- `build/md-readedit/` enthält temporäre Build-Ausgaben.
- `<Dokumente>\Releases\Windows\MD ReadEdit\` enthält die fertige Auslieferung außerhalb des Repositories.

## Bauen

Den Installer mit `python -B project/md-readedit/tools/build.py release` lokal erzeugen.

## Prüfen

`check` prüft Dateispeicherung, Kodierungen, Fehlerfälle, Tabs, Markdown, JSON, Links und Designs mit synthetischen Dateien und einem eigenen Profil. Die echte WPF-/WebView2-Vorschau entsteht unter `build/md-readedit/preview.png`. Mit `python -B project/md-readedit/tools/build.py check --update-preview` wird die README-Aufnahme erneuert. Dein normales Profil wird dabei nicht verwendet.

## Vorschau

Der [Aufnahmeweg](VORSCHAU.md) beschreibt die isolierten Markdown- und JSON-Vorschauen.

## Version und Release

`release` führt die App-Prüfungen aus und baut den Installer in den isolierten Ordner `build/md-readedit/delivery/`. Der normale Build verändert die persönliche Releases-Ablage nicht:

```powershell
python -B project/md-readedit/tools/build.py release
```

Bei einer beauftragten fertigen Veröffentlichung lädt das gemeinsame Werkzeug den veröffentlichten Installer, prüft dessen GitHub-SHA-256-Digest und legt die bytegleiche Datei unter `<Dokumente>/Releases/Windows/MD ReadEdit/` ab:

```powershell
pwsh -NoProfile -File project/tools/Publish-WindowsRelease.ps1 -Area md-readedit
```

`<Dokumente>` wird über die Windows-Known-Folder-Zuordnung ermittelt. Die Option `--test-output-dir build/md-readedit/ci-release` ist ein getrenntes Prüfziel und verändert weder die Standardausgabe noch die persönliche Releases-Ablage. Der lokale Build installiert und veröffentlicht nichts.

## CI

Die GitHub-CI nutzt denselben Release-Befehl mit `--test-output-dir build/md-readedit/ci-release` und übergibt den erzeugten Installer ausdrücklich an die Installationsprüfung. Sie prüft die Releaseablage separat sowie auf einem wegwerfbaren Windows-Runner Erstinstallation, Start, erneute Installation und Deinstallation. Nur Versionstag-Läufe laden den geprüften Installer als Actions-Artefakt hoch. Die Artefakte verfallen nach einem Tag; die Bereinigung hält höchstens den neuesten vollständig erfolgreichen Build vor. Diese Artefakte sind kein dauerhafter Release-Kanal. Veröffentlichung bleibt ein eigener Auftrag. Die normale CI benötigt keine zusätzlichen Secrets. Der Releaseworkflow wurde für Version 1.0 erfolgreich ausgeführt.
