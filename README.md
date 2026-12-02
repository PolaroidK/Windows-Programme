<p align="center"><img src="project/docs/header.png" alt="Windows-Programme: AblageLotse, MD ReadEdit, SprecherAI und UpdateChecker" width="100%"></p>

# Windows-Programme

Vier unabhängig versionierte Windows-Werkzeuge für Menschen, die Dateien organisieren, Markdown und JSON bearbeiten, Sprache erzeugen oder Softwareversionen vergleichen möchten. Die Bereiche enthalten jeweils Quellcode, Anleitung und lokale Build- und Prüfwege.

![Windows x64](https://img.shields.io/badge/Plattform-Windows%20x64-0078D6) ![AblageLotse 1.1](https://img.shields.io/badge/AblageLotse-1.1-996B45) ![MD ReadEdit 1.0](https://img.shields.io/badge/MD%20ReadEdit-1.0-512BD4) ![SprecherAI 1.0](https://img.shields.io/badge/SprecherAI-1.0-7B68EE) ![UpdateChecker 1.0](https://img.shields.io/badge/UpdateChecker-1.0-512BD4)

Das Monorepository liegt lokal und privat auf GitHub vor. Für alle vier Programme sind Releases veröffentlicht und die Installer in der persönlichen Releaseablage hinterlegt. Downloads aus dem privaten Repository erfordern eine GitHub-Anmeldung mit entsprechender Berechtigung.

## Programme auf einen Blick

| Programm | Zweck und Zielgruppe | Aktueller Download | Ausführlicher Überblick |
| --- | --- | --- | --- |
| AblageLotse | Eigene Dokumente ordnen, wiederfinden und mit einem privaten Git-Archiv abgleichen | [Version 1.1](https://github.com/PolaroidK/Windows-Programme/releases/download/ablage-lotse/v1.1/AblageLotse-Setup-1.1-win-x64.exe) | [AblageLotse](project/ablage-lotse/UEBERBLICK.md) |
| MD ReadEdit | Markdown und JSON lesen und bearbeiten; JSON-Funktionen noch nicht vollständig ausgereift | [Version 1.0](https://github.com/PolaroidK/Windows-Programme/releases/download/md-readedit/v1.0/MDReadEdit-1.0-Setup.exe) | [MD ReadEdit](project/md-readedit/UEBERBLICK.md) |
| SprecherAI | Sprache mit ElevenLabs erzeugen und Beiträge zusammenstellen | [Version 1.0](https://github.com/PolaroidK/Windows-Programme/releases/download/sprecherai/v1.0/SprecherAI-1.0-Setup.exe) | [SprecherAI](project/sprecherai/UEBERBLICK.md) |
| UpdateChecker | Installierte Windows-Programme und lokale Android-Pakete mit Solvex vergleichen | [Version 1.0](https://github.com/PolaroidK/Windows-Programme/releases/download/update-checker/v1.0/UpdateChecker-Setup-1.0.exe) | [UpdateChecker](project/update-checker/UEBERBLICK.md) |

Vorschauen und die einzelnen Installationsschritte stehen im jeweiligen Bereichsüberblick.

## Zusammenhänge

Die Programme werden unabhängig gebaut und versioniert. UpdateChecker greift zum Versionsvergleich auf den Solvex-Katalog und den Solvex Appstore zu; Solvex liegt in einem anderen Monorepository. AblageLotse verwendet ein eigenständiges Datenarchiv und keinen Programmordner als Datenablage. MD ReadEdit und SprecherAI benötigen keine der anderen drei Anwendungen.

## Entwickeln und prüfen

Die gemeinsame Stammprüfung läuft mit `python -B project/tools/check-repository.py`; ihre Fehlerfälle prüft `python -B -m unittest discover -s project/tools -p "test_check_repository.py" -v`. Alle Befehle laufen unter Windows im Repository-Stamm. Die genauen SDK-Versionen und zusätzlichen Voraussetzungen stehen in den jeweiligen Übersichten und Fachanleitungen. Für Installer wird Inno Setup benötigt; MD ReadEdit verwendet zusätzlich Python.

```powershell
pwsh -NoProfile -File project/ablage-lotse/tools/build.ps1 -Package
python -B project/md-readedit/tools/build.py release
pwsh -NoProfile -File project/sprecherai/tools/build.ps1 -SkipDesktopExport
pwsh -NoProfile -File project/update-checker/scripts/publish.ps1 -NoDesktopCopy
```

Die Ausgaben liegen unter `build/<bereich>/`. Die veröffentlichten Versionen wurden auf GitHub gebaut und geprüft; lokale Änderungen nach einem Versions-Tag sind davon getrennt zu beurteilen. Weiterführend: [AblageLotse](project/ablage-lotse/docs/ENTWICKLUNG.md), [SprecherAI](project/sprecherai/docs/ENTWICKLUNG.md) und [UpdateChecker](project/update-checker/docs/ENTWICKLUNG.md); [MD ReadEdit](project/md-readedit/docs/ENTWICKLUNG.md).

Fertige beauftragte Veröffentlichungen können nach GitHub-Abgleich über `project/tools/Publish-WindowsRelease.ps1` im jeweiligen Ordner unter `Dokumente/Releases/Windows/` abgelegt werden. Der Export prüft den passenden Bereichstag, den sauberen Arbeitsstand und den SHA-256-Digest des tatsächlich veröffentlichten GitHub-Assets; die veröffentlichten Installer wurden auf diesem Weg abgeglichen. Änderungen im Produktbereich blockieren den Export, ausgenommen einige ausdrücklich benannte Dokumente ohne Einfluss auf Build und Installer. Die [GitHub-Anleitung](project/docs/GITHUB.md) erklärt die bereichsbezogenen Abläufe und Ausnahmen.

## Hilfe, Mitwirken und Lizenz

Die jeweiligen Bereichsübersichten verlinken Bedienung und Fehlerhilfe. Fehler mit Bereich, Version und nachvollziehbaren Schritten melden; keine Zugangsdaten oder persönlichen Dokumente beilegen. Änderungen mit dem Maintainer abstimmen und die relevanten lokalen Prüfungen ausführen. Der Agenteneinstieg und die Regeln stehen in [AGENTS.md](AGENTS.md) und [agent-rules.json](agent-rules.json).

Für den eigenen Quellcode der vier Programme ist derzeit keine allgemeine Lizenzfreigabe festgelegt. Enthaltene Drittanbieter behalten ihre jeweiligen Lizenzen; die Hinweise stehen in den Produktbereichen. Als Verantwortlicher ist in den bestehenden Produktangaben Alex beziehungsweise [PolaroidK](https://github.com/PolaroidK) genannt.
