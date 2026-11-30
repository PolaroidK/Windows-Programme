<p align="center"><img src="project/docs/header.svg" alt="Windows-Programme – Werkzeuge für Dateien, Sprache und Aktualisierungen" width="100%"></p>

# Windows-Programme

Vier unabhängig versionierte Windows-Werkzeuge für Menschen, die Dateien organisieren, Markdown und JSON bearbeiten, Sprache erzeugen oder Softwareversionen vergleichen möchten. Die Bereiche enthalten jeweils Quellcode, Anleitung und lokale Build- und Prüfwege.

![Windows x64](https://img.shields.io/badge/Plattform-Windows%20x64-0078D6) ![AblageLotse 1.1](https://img.shields.io/badge/AblageLotse-1.1-996B45) ![MD ReadEdit 1.0](https://img.shields.io/badge/MD%20ReadEdit-1.0-512BD4) ![SprecherAI 1.0](https://img.shields.io/badge/SprecherAI-1.0-7B68EE) ![UpdateChecker 1.0](https://img.shields.io/badge/UpdateChecker-1.0-512BD4)

Das Monorepository liegt derzeit lokal vor. Neue GitHub-Releases und Downloads sind noch nicht veröffentlicht oder geprüft. Die persönliche Releaseablage wurde für künftige Auslieferungen bereinigt; bisherige Releases in den früheren Einzelrepositories sind getrennte Stände.

## Programme auf einen Blick

| Programm | Zweck und Zielgruppe | Version | Ausführlicher Überblick |
| --- | --- | --- | --- |
| AblageLotse | Eigene Dokumente ordnen, wiederfinden und mit einem privaten Git-Archiv abgleichen | 1.1 | [AblageLotse](project/ablage-lotse/UEBERBLICK.md) |
| MD ReadEdit | Markdown und JSON lesen und bearbeiten | 1.0 | [MD ReadEdit](project/md-readedit/UEBERBLICK.md) |
| SprecherAI | Sprache mit ElevenLabs erzeugen und Beiträge zusammenstellen | 1.0 | [SprecherAI](project/sprecherai/UEBERBLICK.md) |
| UpdateChecker | Installierte Windows-Programme und lokale Android-Pakete mit Solvex vergleichen | 1.0 | [UpdateChecker](project/update-checker/UEBERBLICK.md) |

Die folgenden Vorschauen zeigen echte Programmoberflächen mit synthetischen Beispieldaten.

## AblageLotse

![AblageLotse mit einer Themenübersicht aus synthetischen Beispieldaten](project/ablage-lotse/docs/ablagelotse-overview.png)

AblageLotse ordnet importierte Dateien in einem privaten Archiv, durchsucht Dateinamen und lesbare Inhalte und merkt bestätigte Zuordnungen. Favoriten, frühere Fassungen und ein GitHub-Abgleich unterstützen die Arbeit mit dem eigenen Archiv.

**Voraussetzungen:** Windows 10 oder 11 x64; für den GitHub-Abgleich Git für Windows und ein eigener zugänglicher Archivklon. **Installation und Start:** Den lokal gebauten Installer ausführen, das Programm öffnen und über **Ordner verbinden** den vorhandenen Archivklon auswählen. Das Setup benötigt Administratorrechte; die App läuft mit normalen Benutzerrechten. Der [Bereichsüberblick](project/ablage-lotse/UEBERBLICK.md) beschreibt Bedienung, Datenschutz und den [bisherigen Release](https://github.com/PolaroidK/Windows-AblageLotse/releases/tag/v1.1) des Einzelrepositories.

## MD ReadEdit

![MD ReadEdit mit synthetischer Markdown-Beispielnotiz](project/md-readedit/docs/screenshots/md-readedit-leseansicht.png)

MD ReadEdit öffnet Markdown in einer formatierten Leseansicht und bearbeitet Markdown und JSON in Tabs. Suche, Formatierungswerkzeuge und die strukturierte JSON-Ansicht helfen beim täglichen Bearbeiten.

**Voraussetzungen:** Windows x64 und Microsoft Edge WebView2 Runtime; das Setup richtet die Runtime bei Bedarf über das Internet ein. **Installation und Start:** Lokal gebautes Setup mit Administratorrechten ausführen, eine Datei öffnen und mit **Strg+E** zwischen Lesen und Bearbeiten wechseln. Einzelheiten und der getrennte frühere Release stehen im [Bereichsüberblick](project/md-readedit/UEBERBLICK.md).

## SprecherAI

![SprecherAI mit synthetischer Aufnahme und Beispielprofil](project/sprecherai/docs/screenshots/sprecherai-beispielprofil.png)

SprecherAI lädt Stimmen aus ElevenLabs, erzeugt Sprache und exportiert Audio. Für zusammengesetzte Beiträge können Sprachabschnitte und lokale Jingles angeordnet und gemeinsam bearbeitet werden.

**Voraussetzungen:** Windows x64; für die Erzeugung Internet, ein ElevenLabs-Konto mit API-Schlüssel und ausreichendes Kontingent. **Installation und Start:** Lokal gebautes Setup mit Administratorrechten ausführen, SprecherAI öffnen und den eigenen API-Schlüssel speichern. Danach Stimme, Modell und Text wählen. Der [Bereichsüberblick](project/sprecherai/UEBERBLICK.md) erklärt Datenhaltung, Kostenhinweise und den früheren Release.

## UpdateChecker

![UpdateChecker mit synthetischen Windows- und Android-Beispieldaten](project/update-checker/docs/screenshots/update-checker.png)

UpdateChecker vergleicht die im Solvex-Windowskatalog geführten Programme mit lokalen Installationen und Android-Pakete mit dem Solvex Appstore. Er zeigt verfügbare oder fehlende Versionen; Updates installiert er nicht selbst.

**Voraussetzungen:** Windows 10 ab 22H2 oder Windows 11 x64, Internet und ein Solvex-Konto; für den Windowskatalog ein Administratorkonto. **Installation und Start:** Lokal gebautes Setup ausführen, UpdateChecker starten, Android-Ordner und Konto wählen und **Jetzt abgleichen** anklicken. Administratorrechte sind für die Installation nicht erforderlich. Details stehen im [Bereichsüberblick](project/update-checker/UEBERBLICK.md).

## Zusammenhänge

Die Programme werden unabhängig gebaut und versioniert. UpdateChecker greift zum Versionsvergleich auf den Solvex-Katalog und den Solvex Appstore zu; Solvex liegt in einem anderen Monorepository. AblageLotse verwendet ein eigenständiges Datenarchiv und keinen Programmordner als Datenablage. MD ReadEdit und SprecherAI benötigen keine der anderen drei Anwendungen.

## Entwickeln und prüfen

Alle Befehle laufen unter Windows im Repository-Stamm. Die genauen SDK-Versionen und zusätzlichen Voraussetzungen stehen in den jeweiligen Übersichten und Fachanleitungen. Für Installer wird Inno Setup benötigt; MD ReadEdit verwendet zusätzlich Python.

```powershell
pwsh -NoProfile -File project/ablage-lotse/tools/build.ps1 -Package
python -B project/md-readedit/tools/build.py release
pwsh -NoProfile -File project/sprecherai/tools/build.ps1 -SkipDesktopExport
pwsh -NoProfile -File project/update-checker/scripts/publish.ps1 -NoDesktopCopy
```

Die Ausgaben liegen unter `build/<bereich>/`. Die lokalen Builds und wesentlichen Tests wurden ausgeführt. Der Installationslebenszyklus von MD ReadEdit und SprecherAI sowie die GitHub-Workflows wurden im neuen Repository noch nicht vollständig geprüft. Weiterführend: [AblageLotse](project/ablage-lotse/docs/ENTWICKLUNG.md), [SprecherAI](project/sprecherai/docs/BUILD.md) und [UpdateChecker](project/update-checker/docs/DEVELOPMENT.md); MD ReadEdit dokumentiert seinen Prüfweg in seinem [Überblick](project/md-readedit/UEBERBLICK.md).

Fertige beauftragte Veröffentlichungen können nach GitHub-Abgleich über `project/tools/Publish-WindowsRelease.ps1` im jeweiligen Ordner unter `Dokumente/Releases/Windows/` abgelegt werden. Der Export prüft den passenden Bereichstag, den sauberen Arbeitsstand und den SHA-256-Digest des tatsächlich veröffentlichten GitHub-Assets; der neue Veröffentlichungsweg ist noch nicht erprobt. Die [GitHub-Anleitung](project/docs/GITHUB.md) erklärt die Einrichtung und die bereichsbezogenen Abläufe.

## Hilfe, Mitwirken und Lizenz

Die jeweiligen Bereichsübersichten verlinken Bedienung und Fehlerhilfe. Fehler mit Bereich, Version und nachvollziehbaren Schritten melden; keine Zugangsdaten oder persönlichen Dokumente beilegen. Änderungen mit dem Maintainer abstimmen und die relevanten lokalen Prüfungen ausführen. Der Agenteneinstieg und die Regeln stehen in [AGENTS.md](AGENTS.md) und [agent-rules.json](agent-rules.json).

Für den eigenen Quellcode der vier Programme ist derzeit keine allgemeine Lizenzfreigabe festgelegt. Enthaltene Drittanbieter behalten ihre jeweiligen Lizenzen; die Hinweise stehen in den Produktbereichen. Als Verantwortlicher ist in den bestehenden Produktangaben Alex beziehungsweise [PolaroidK](https://github.com/PolaroidK) genannt.
