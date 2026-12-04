<p align="center"><img src="project/assets/header.png" alt="Windows-Programme: AblageLotse, MD ReadEdit, SprecherAI, UpdateChecker und Brieftaube" width="100%"></p>

# Windows-Programme

Fünf unabhängig versionierte Windows-Werkzeuge für Menschen, die Dateien organisieren, Markdown und JSON bearbeiten, Sprache erzeugen, Softwareversionen vergleichen oder veröffentlichte Releases automatisch sammeln möchten. Alle Programme erscheinen unter dem Hersteller Solvex. Die Bereiche enthalten jeweils Quellcode, Anleitung und lokale Build- und Prüfwege.

![Windows x64](https://img.shields.io/badge/Plattform-Windows%20x64-0078D6) ![AblageLotse 1.3](https://img.shields.io/badge/AblageLotse-1.3-996B45) ![MD ReadEdit 1.1](https://img.shields.io/badge/MD%20ReadEdit-1.1-512BD4) ![SprecherAI 1.1](https://img.shields.io/badge/SprecherAI-1.1-7B68EE) ![UpdateChecker 1.1](https://img.shields.io/badge/UpdateChecker-1.1-512BD4) ![Brieftaube 1.1](https://img.shields.io/badge/Brieftaube-1.1-2F6F9F)

Das Monorepository liegt auf GitHub vor. Alle fünf Programme sind veröffentlicht; Brieftaube holt die Installer aus den GitHub-Releases in die persönliche Releases-Ablage.

## Programme auf einen Blick

| Programm | Zweck und Zielgruppe | Aktueller Download | Ausführlicher Überblick |
| --- | --- | --- | --- |
| AblageLotse | Eigene Dokumente ordnen, wiederfinden und mit einem privaten Git-Archiv abgleichen | [Release 1.3](https://github.com/PolaroidK/Windows-Programme/releases/tag/ablage-lotse/v1.3) | [AblageLotse](project/ablage-lotse/UEBERBLICK.md) |
| MD ReadEdit | Markdown und JSON lesen und bearbeiten; JSON-Funktionen noch nicht vollständig ausgereift | [Release 1.1](https://github.com/PolaroidK/Windows-Programme/releases/tag/md-readedit/v1.1) | [MD ReadEdit](project/md-readedit/UEBERBLICK.md) |
| SprecherAI | Sprache mit ElevenLabs erzeugen und Beiträge zusammenstellen | [Release 1.1](https://github.com/PolaroidK/Windows-Programme/releases/tag/sprecherai/v1.1) | [SprecherAI](project/sprecherai/UEBERBLICK.md) |
| UpdateChecker | Installierte Windows-Programme und lokale Android-Pakete mit Solvex vergleichen | [Release 1.1](https://github.com/PolaroidK/Windows-Programme/releases/tag/update-checker/v1.1) | [UpdateChecker](project/update-checker/UEBERBLICK.md) |
| Brieftaube | Veröffentlichte Releases aller eigenen GitHub-Repositories geprüft in der Releases-Ablage sammeln und Knuddels-UserApps freigeben | [Release 1.1](https://github.com/PolaroidK/Windows-Programme/releases/tag/brieftaube/v1.1) | [Brieftaube](project/brieftaube/UEBERBLICK.md) |

Vorschauen und die einzelnen Installationsschritte stehen im jeweiligen Bereichsüberblick.

## Zusammenhänge

Die Programme werden unabhängig gebaut und versioniert. UpdateChecker greift zum Versionsvergleich auf den Solvex-Katalog und den Solvex Appstore zu; Solvex liegt in einem anderen Monorepository. AblageLotse verwendet ein eigenständiges Datenarchiv und keinen Programmordner als Datenablage. MD ReadEdit und SprecherAI benötigen keine der anderen Anwendungen. Brieftaube liest die Releases aller Repositories des angemeldeten GitHub-Kontos und legt sie als einziges Programm in der Releases-Ablage unter `Dokumente/Releases/` ab.

## Entwickeln und prüfen

Die gemeinsame Stammprüfung läuft mit `python -B project/tools/check_repository.py`; die Tests der gemeinsamen Werkzeuge mit `python -B -m unittest discover -s project/tools -p "test_*.py"`. Alle Befehle laufen unter Windows im Repository-Stamm. Die genauen SDK-Versionen und zusätzlichen Voraussetzungen stehen in den jeweiligen Übersichten und Fachanleitungen. Alle Programme liefern eine unsignierte MSI aus dem WiX-NuGet-Paket `WixToolset.Sdk`; eine lokale WiX-Installation ist nicht nötig. MD ReadEdit verwendet für seine Prüfungen zusätzlich Python.

```powershell
# Jeweils im Bereichsordner bauen, damit dessen global.json das SDK festlegt.
Push-Location project/ablage-lotse; dotnet build installer/AblageLotse.Installer.wixproj -c Release -o ../../build/ablage-lotse/delivery; Pop-Location
Push-Location project/md-readedit; dotnet build installer/MDReadEdit.Installer.wixproj -c Release -o ../../build/md-readedit/delivery; Pop-Location
Push-Location project/sprecherai; dotnet build installer/SprecherAI.Installer.wixproj -c Release -o ../../build/sprecherai/delivery; Pop-Location
Push-Location project/update-checker; dotnet build installer/UpdateChecker.Installer.wixproj -c Release -o ../../build/update-checker/delivery; Pop-Location
Push-Location project/brieftaube; dotnet build installer/Brieftaube.Installer.wixproj -c Release -o ../../build/brieftaube/delivery; Pop-Location
```

Die Ausgaben liegen unter `build/<bereich>/`. Die veröffentlichten Versionen wurden auf GitHub gebaut und geprüft; lokale Änderungen nach einem Versions-Tag sind davon getrennt zu beurteilen. Weiterführend: [AblageLotse](project/ablage-lotse/docs/ENTWICKLUNG.md), [SprecherAI](project/sprecherai/docs/ENTWICKLUNG.md), [UpdateChecker](project/update-checker/docs/ENTWICKLUNG.md), [Brieftaube](project/brieftaube/docs/ENTWICKLUNG.md) und [MD ReadEdit](project/md-readedit/docs/ENTWICKLUNG.md).

Releases werden nur auf GitHub gebaut und veröffentlicht. Releases-Ablage: Brieftaube ruft den veröffentlichten GitHub-Release nach `<Dokumente>\Releases\Windows\<Product>\` ab; lokale Builds bleiben unter `build/<bereich>/`. Die [gemeinsame Entwicklungsanleitung](project/docs/ENTWICKLUNG.md) beschreibt Stammprüfung, Teststufen, gemeinsame Bausteine, Workflows und den Release-Ablauf.

## Hilfe, Mitwirken und Lizenz

Die jeweiligen Bereichsübersichten verlinken Bedienung und Fehlerhilfe. Fehler mit Bereich, Version und nachvollziehbaren Schritten melden; keine Zugangsdaten oder persönlichen Dokumente beilegen. Änderungen mit dem Maintainer abstimmen und die relevanten lokalen Prüfungen ausführen. Sicherheitslücken bitte nach der [Sicherheitsrichtlinie](SECURITY.md) privat melden. Der Agenteneinstieg und die Regeln stehen in [AGENTS.md](AGENTS.md) und [agent-rules.json](agent-rules.json).

Für den eigenen Quellcode der fünf Programme ist derzeit keine allgemeine Lizenzfreigabe festgelegt. Enthaltene Drittanbieter behalten ihre jeweiligen Lizenzen; die Hinweise stehen in den Produktbereichen. Verantwortlich ist Solvex ([PolaroidK](https://github.com/PolaroidK)).
