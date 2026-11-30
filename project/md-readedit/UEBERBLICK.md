<p align="center"><img src="MDReadEdit/Assets/md-readedit.png" width="120" alt="MD ReadEdit-Symbol"></p>

# MD ReadEdit

[Zurück zur Übersicht aller Windows-Programme](../../README.md)

![Windows](https://img.shields.io/badge/Platform-Windows-0078D6?logo=windows&logoColor=white) ![C# / .NET 10](https://img.shields.io/badge/C%23%20%2F%20.NET%2010-512BD4?logo=dotnet&logoColor=white) ![WPF](https://img.shields.io/badge/UI-WPF-512BD4?logo=windows&logoColor=white)


**MD ReadEdit** ist eine Windows-App zum Lesen und Bearbeiten von Markdown-Dateien. Sie startet in einer formatierten Leseansicht; mit **Strg+E** wechselst du direkt in den Editor.

## Vorschau

![Die MD-ReadEdit-Leseansicht zeigt eine synthetische Markdown-Beispielnotiz mit Aufgabenliste und Tabelle.](docs/screenshots/md-readedit-leseansicht.png)

**Version 1.0**

## Funktionen

- Markdown-Dateien öffnen, neu erstellen, speichern und unter einem neuen Namen speichern
- JSON-Dateien zusätzlich als aufklappbare, strukturierte Datenansicht lesen und im Quelltext bearbeiten
- Dateien per Drag-and-drop öffnen; `.md`-, `.markdown`- und `.json`-Dateien lassen sich über „Öffnen mit“ starten
- Mehrere Dokumente in Tabs öffnen und per Ziehen neu sortieren; lokale Markdown-, JSON- und Textverweise wechseln zum passenden Tab oder öffnen einen neuen
- Diskettensymbol im Tab: rot bei ungespeicherten Änderungen, blau nach dem Speichern
- Geöffnete Datei mit **Neu laden** oder **Strg+R** vom Datenträger aktualisieren
- Helles und dunkles Design umschalten; **Strg+T** wechselt das Design
- Formatierte Leseansicht mit Überschriften, Listen, Aufgabenlisten, Tabellen, Links und Codeblöcken
- Zwischen Lesen und Bearbeiten mit **Strg+E** wechseln
- Formatierungsleiste für Überschriften, Textauszeichnung, Links, Bilder, Listen, Zitate, Tabellen, Inline-Code und Codeblöcke; Tabellen lassen sich mit frei gewählter Spalten- und Datenzeilenanzahl einfügen
- Zeilennummern im Editor; sie erscheinen nicht in der Reader-Ansicht
- Fortsetzung von Aufzählungen, Aufgabenlisten, Nummerierungen und Zitaten mit **Eingabe**
- Text suchen und ersetzen
- Ungespeicherte Änderungen werden markiert und vor dem Verwerfen abgefragt
- Startmenü-Verknüpfung und Installation unter `C:\Program Files\MD ReadEdit`

## Installation

Die Setup-Datei wird mit Inno Setup aus dem veröffentlichten Programm erstellt. Der Installer richtet MD ReadEdit fest unter `C:\Program Files\MD ReadEdit` ein und benötigt dafür Administratorrechte.

Für das neue Monorepository ist noch kein Release veröffentlicht. Ein [früherer Release im Einzelrepository](https://github.com/PolaroidK/Windows-MD-ReadEdit/releases) ist getrennt zu betrachten; alternativ lässt sich der Installer mit dem dokumentierten lokalen Befehl bauen. Starte `MDReadEdit-1.0-Setup.exe` und bestätige die Administratorabfrage. Der Installer ergänzt „Öffnen mit“ für Markdown und JSON; die bestehende Standard-App bleibt erhalten. Bei erneuter Installation und Deinstallation bleiben deine Dokumente und Einstellungen erhalten.

Die Leseansicht nutzt die **Microsoft Edge WebView2 Runtime**. Der Setup-Installer richtet sie bei Bedarf automatisch ein. Dafür benötigt der Computer während der Installation eine Internetverbindung; bereits vorhandene Installationen werden weiterverwendet.

## Schnellstart

- **Strg+O**: Markdown-Datei öffnen
- **Strg+N**: neues Dokument
- **Strg+E**: zwischen Leseansicht und Editor wechseln
- **Strg+S**: speichern
- **Strg+R**: aktive Datei vom Datenträger neu laden
- **Strg+T**: helles und dunkles Design umschalten
- **Strg+Umschalt+S**: speichern unter
- **Strg+F**: Suche und Ersetzen öffnen
- **Strg+B**: ausgewählten Text fett markieren
- **Strg+I**: ausgewählten Text kursiv markieren
- **Strg+K**: Link einfügen
- **Strg+Umschalt+X**: Text durchstreichen
- **Strg+Umschalt+C**: Codeblock einfügen
- Dateien können auf das Programmfenster gezogen werden
- **Strg+1**: Leseansicht
- **Strg+2**: Editor
- JSON-Dateien werden im Reader strukturiert dargestellt; den formatierten JSON-Quelltext kannst du dort zusätzlich aufklappen.
- Ein Klick auf einen lokalen JSON-Link öffnet die Datei direkt in MD ReadEdit. Beispielsweise verweist `[Daten öffnen](Daten.json)` auf die JSON-Datei im selben Ordner wie das Markdown-Dokument.

## Entwicklung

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

Das Monorepository ist derzeit lokal vorhanden; der GitHub-Zugang wird später eingerichtet. Nach dem Klonen benötigen die lokalen Prüf- und Release-Befehle keine privaten Schlüssel oder GitHub-Secrets. NuGet-Abhängigkeiten werden über die versionierten Lockdateien wiederhergestellt. Der Installer ist nicht mit einem eigenen Herausgeberzertifikat signiert.

Zum Entwickeln starten:

```powershell
dotnet run --project project/md-readedit/MDReadEdit/MDReadEdit.csproj -c Release
```

`check` prüft Dateispeicherung, Kodierungen, Fehlerfälle, Tabs, Markdown, JSON, Links und Designs mit synthetischen Dateien und einem eigenen Profil. Die echte WPF-/WebView2-Vorschau entsteht unter `build/md-readedit/preview.png`. Mit `python -B project/md-readedit/tools/build.py check --update-preview` wird die README-Aufnahme erneuert. Dein normales Profil wird dabei nicht verwendet.

`release` führt die App-Prüfungen aus und baut den Installer in den isolierten Ordner `build/md-readedit/delivery/`. Der normale Build verändert die persönliche Releases-Ablage nicht:

```powershell
python -B project/md-readedit/tools/build.py release
```

Bei einer beauftragten fertigen Veröffentlichung lädt das gemeinsame Werkzeug den veröffentlichten Installer, prüft dessen GitHub-SHA-256-Digest und legt die bytegleiche Datei unter `<Dokumente>/Releases/Windows/MD ReadEdit/` ab:

```powershell
pwsh -NoProfile -File project/tools/Publish-WindowsRelease.ps1 -Area md-readedit
```

`<Dokumente>` wird über die Windows-Known-Folder-Zuordnung ermittelt. Die Option `--test-output-dir build/md-readedit/ci-release` ist ein getrenntes Prüfziel und verändert weder die Standardausgabe noch die persönliche Releases-Ablage. Der lokale Build installiert und veröffentlicht nichts.

Die vorbereitete GitHub-CI nutzt denselben Release-Befehl mit `--test-output-dir build/md-readedit/ci-release` und übergibt den erzeugten Installer ausdrücklich an die Installationsprüfung. Sie prüft die Releaseablage und Artefaktbereinigung separat sowie auf einem wegwerfbaren Windows-Runner Erstinstallation, Start, erneute Installation und Deinstallation. Nur Versionstag-Läufe laden den geprüften Installer als Actions-Artefakt hoch. Die Artefakte verfallen nach einem Tag; die Bereinigung hält höchstens den neuesten vollständig erfolgreichen Build vor. Diese Artefakte sind kein dauerhafter Release-Kanal. Veröffentlichung bleibt ein eigener Auftrag. Die normale CI benötigt keine zusätzlichen Secrets. Die Workflows sind im neuen Repository noch nicht auf GitHub ausgeführt worden.

## Projektstruktur

- `project/md-readedit/MDReadEdit/`: WPF-App, Icon und Logo.
- `project/md-readedit/checks/` und `project/md-readedit/tools/`: isolierte Prüfungen, Paketierung und Bereinigung.
- `project/md-readedit/installer/`: Inno-Konfiguration, Microsoft-Bootstrapper und Lizenzbeilagen.
- `project/md-readedit/docs/`: echte Vorschau und [Fremdkomponenten](docs/third-party.md).
- `build/md-readedit/` enthält temporäre Build-Ausgaben.
- `<Dokumente>\Releases\Windows\MD ReadEdit\` enthält die fertige Auslieferung außerhalb des Repositories.

## Daten und sichere Vorschau

Dokumente bleiben an ihrem gewählten Speicherort. Einstellungen und WebView2-Profildaten liegen unter `%LOCALAPPDATA%\MD ReadEdit`; das Design wird lokal gespeichert. Die App verwendet keinen eigenen Cloud-Dienst. Externe Markdown-Bilder, beispielsweise Badges, werden über HTTP/HTTPS geladen und kontaktieren damit deren Anbieter. Lokale relative Bilder werden aus dem Dokumentverzeichnis aufgelöst; automatische Zugriffe auf Netzwerkfreigaben sind gesperrt.

Skripte, Frames, automatische Downloads und Browserberechtigungen sind deaktiviert. Web-/Mail-Links sowie ausgewählte passive Dateitypen öffnen sich nur nach einer Nutzeraktion extern. Ausführbare Dateien und unbekannte lokale Linktypen bleiben gesperrt. Lokale Markdown-, JSON- und Textlinks öffnen sich in Tabs. Das ist keine Zusicherung, dass jedes fremde Dokument ungefährlich ist.

Beim Speichern wird zuerst eine vollständige Transaktionsdatei im selben Verzeichnis geschrieben. UTF-8-/UTF-16-Kodierungen und vorhandene BOMs bleiben erhalten. Erkannte externe Änderungen verhindern das Überschreiben; verwende dann **Neu laden** oder **Speichern unter**. Die Prüfung ersetzt keine gemeinsame Dateisperre gegenüber parallel schreibenden Programmen. Große Dokumente und lokale Bilder werden derzeit synchron verarbeitet; die Oberfläche kann dabei kurz warten.

## Hilfe und Beiträge

Stimme Fehler und Verbesserungsvorschläge mit dem Verantwortlichen ab; der [bisherige Issue-Tracker](https://github.com/PolaroidK/Windows-MD-ReadEdit/issues) gehört zum Einzelrepository. Beschreibe Reproduktion, erwartetes Verhalten und Umgebung mit synthetischen Beispieldaten. Führe vor Beiträgen die lokalen Prüfungen aus.

## Verantwortliche und Lizenz

Die Verantwortlichkeit für den neuen Bereich wird mit dem Maintainer des Monorepositories abgestimmt. Die eigene Projektlizenz ist noch nicht festgelegt. Die [Fremdkomponenten und ihre Lizenztexte](docs/third-party.md) werden getrennt davon gepflegt und mit dem Programm ausgeliefert.
