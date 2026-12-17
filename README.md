<p align="center"><img src="project/assets/header.png" alt="Windows-Programme: AblageLotse, MD ReadEdit, SprecherAI, UpdateChecker, Brieftaube und Kontaktkur" width="100%"></p>

# Windows-Programme

Sechs unabhängig versionierte Windows-Werkzeuge für Menschen, die Dateien organisieren, Markdown und JSON bearbeiten, Sprache erzeugen, Softwareversionen vergleichen, veröffentlichte Releases automatisch sammeln oder die Kontakte ihres Handys aufräumen möchten. Alle Programme erscheinen unter dem Hersteller Solvex. Die Bereiche enthalten jeweils Quellcode, Anleitung und lokale Build- und Prüfwege.

![Windows x64](https://img.shields.io/badge/Plattform-Windows_x64-0078D6?logo=windows&logoColor=white) ![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white) ![C#](https://img.shields.io/badge/Sprache-C%23-512BD4) ![MSI](https://img.shields.io/badge/Installer-MSI_(WiX)-0078D6)

## Produkte

| Produkt | Zweck | Version und Download |
| --- | --- | --- |
| [AblageLotse](project/ablage-lotse/UEBERBLICK.md) | Eigene Dokumente ordnen, wiederfinden und mit einem privaten Git-Archiv abgleichen | [1.3](https://github.com/PolaroidK/Windows-Programme/releases/tag/ablage-lotse/v1.3) |
| [MD ReadEdit](project/md-readedit/UEBERBLICK.md) | Markdown und JSON lesen und bearbeiten; JSON-Funktionen noch nicht vollständig ausgereift | [1.2](https://github.com/PolaroidK/Windows-Programme/releases/tag/md-readedit/v1.2) |
| [SprecherAI](project/sprecherai/UEBERBLICK.md) | Sprache mit ElevenLabs erzeugen und Beiträge zusammenstellen | [1.1](https://github.com/PolaroidK/Windows-Programme/releases/tag/sprecherai/v1.1) |
| [UpdateChecker](project/update-checker/UEBERBLICK.md) | Installierte Windows-Programme und lokale Android-Pakete mit Solvex vergleichen | [1.1](https://github.com/PolaroidK/Windows-Programme/releases/tag/update-checker/v1.1) |
| [Brieftaube](project/brieftaube/UEBERBLICK.md) | Veröffentlichte Releases aller eigenen GitHub-Repositories geprüft in der Releases-Ablage sammeln und Knuddels-UserApps freigeben | [1.4](https://github.com/PolaroidK/Windows-Programme/releases/tag/brieftaube/v1.4) |
| [Kontaktkur](project/kontaktkur/UEBERBLICK.md) | Die Wäsche für dein Adressbuch: Handykontakte über die Begleit-App im WLAN prüfen, zusammenführen, in ein Konto umziehen und gesichert zurückschreiben | [1.0](https://github.com/PolaroidK/Windows-Programme/releases/tag/kontaktkur/v1.0) |

Alle Programme werden als MSI installiert. Die MSI sind nicht signiert; Windows kann deshalb vor dem Start warnen. Die Releases liegen im privaten Repository und sind nur mit berechtigter GitHub-Anmeldung erreichbar; Brieftaube holt sie automatisch in die Releases-Ablage. Alle Bilder zeigen echte Oberflächen mit synthetischen Beispieldaten.

### AblageLotse

<p align="center"><img src="project/ablage-lotse/docs/screenshots/ablagelotse-overview.png" alt="AblageLotse: Themenübersicht mit synthetischen Beispieldaten" width="640"></p>

AblageLotse ordnet eigene Dokumente in Themen, findet sie wieder und gleicht sie mit einem privaten Git-Archiv ab. Installation und Bedienung stehen im [Überblick](project/ablage-lotse/UEBERBLICK.md).

### MD ReadEdit

<p align="center"><img src="project/md-readedit/docs/screenshots/md-readedit-leseansicht.png" alt="MD ReadEdit: Leseansicht einer synthetischen Markdown-Notiz" width="640"></p>

MD ReadEdit zeigt Markdown- und JSON-Dateien lesbar an und bearbeitet sie; die JSON-Funktionen sind noch nicht vollständig ausgereift. Mehr im [Überblick](project/md-readedit/UEBERBLICK.md).

### SprecherAI

<p align="center"><img src="project/sprecherai/docs/screenshots/sprecherai-beispielprofil.png" alt="SprecherAI mit Stimmenfilter und synthetischer Aufnahme" width="640"></p>

SprecherAI erzeugt Sprache mit ElevenLabs und stellt daraus Beiträge mit Intro, Nachrichten und Outro zusammen; dafür wird ein eigener ElevenLabs-Schlüssel benötigt. Mehr im [Überblick](project/sprecherai/UEBERBLICK.md).

### UpdateChecker

<p align="center"><img src="project/update-checker/docs/screenshots/update-checker.png" alt="UpdateChecker mit synthetischen Windows- und Android-Beispieldaten" width="640"></p>

UpdateChecker vergleicht installierte Windows-Programme und lokale Android-Pakete mit den Versionen im Solvex-Katalog. Mehr im [Überblick](project/update-checker/UEBERBLICK.md).

### Brieftaube

<p align="center"><img src="project/brieftaube/docs/screenshots/brieftaube-hauptfenster.png" alt="Brieftaube-Hauptfenster mit erfundenen Produkten und einer wartenden Freigabe" width="640"></p>

Brieftaube sammelt die veröffentlichten Releases aller eigenen GitHub-Repositories geprüft in der Releases-Ablage und gibt Knuddels-UserApps frei. Mehr im [Überblick](project/brieftaube/UEBERBLICK.md).

### Kontaktkur

<p align="center"><img src="project/kontaktkur/docs/screenshots/kontaktkur.png" alt="Kontaktkur mit synthetischen Beispielkontakten" width="640"></p>

Kontaktkur holt die Kontakte eines Android-Handys über die Kontaktkur-App im WLAN auf den PC, führt Dubletten zusammen, zieht alles in ein Konto wie Google um und schreibt die Änderungen nach einer Sicherung zurück. Mehr im [Überblick](project/kontaktkur/UEBERBLICK.md).

## Zusammenspiel

Die Programme werden unabhängig gebaut und versioniert. UpdateChecker greift zum Versionsvergleich auf den Solvex-Katalog und den Solvex Appstore zu; Solvex liegt in einem anderen Monorepository. AblageLotse verwendet ein eigenständiges Datenarchiv und keinen Programmordner als Datenablage. MD ReadEdit und SprecherAI benötigen keine der anderen Anwendungen. Brieftaube liest die Releases aller Repositories des angemeldeten GitHub-Kontos und legt sie als einziges Programm in der Releases-Ablage unter `Dokumente/Releases/` ab. Kontaktkur arbeitet mit der Kontaktkur-App für Android aus dem Repository Apps-Normal zusammen; beide sprechen das gemeinsame Protokoll aus `project/kontaktkur/contracts/protokoll.json`.

## Entwickeln und prüfen

Jeder Bereich liegt unter `project/<bereich>/` mit eigener Version, eigenem WiX-Projekt für sein MSI und eigenen Prüf- und Release-Wegen. Benötigt werden Windows x64, das .NET-10-SDK des Bereichs (`global.json`) und PowerShell 7; WiX kommt über NuGet. Aus dem Repository-Stamm:

```powershell
python -B project/tools/check_repository.py
pwsh project/tools/dotnet-tests/Test-Stufen.ps1 -Bereich brieftaube -Stufe 3 -Alle
```

Releases baut und veröffentlicht ausschließlich GitHub: Der Release-Weg `<bereich>-release.yml` wird manuell auf dem Bereichstag `<bereich>/v<Version>` gestartet; ein Tag-Push allein veröffentlicht nichts. Veröffentlichte Releases legt Brieftaube unter `<Dokumente>\Releases` ab, lokale Builds bleiben unter `build/<bereich>/`. Teststufen, gemeinsame Werkzeuge, Workflows und Secrets beschreibt die [gemeinsame Entwicklungsanleitung](project/docs/ENTWICKLUNG.md), Voraussetzungen und Prüfungen je Produkt dessen Entwicklungsanleitung; die Projektregeln stehen in [agent-rules.json](agent-rules.json). Das Kopfbild entsteht mit `npm ci --prefix project/tools/kopfbild` und `node project/tools/kopfbild/render-header.mjs`.

## Hilfe, Mitwirken und Lizenz

Bedienung und Fehlerhilfe stehen im Überblick des jeweiligen Produkts. Fehler bitte als [Issue](https://github.com/PolaroidK/Windows-Programme/issues) mit Produkt, Version und nachvollziehbaren Schritten melden, ohne Zugangsdaten oder persönliche Inhalte. Sicherheitslücken nach [SECURITY.md](SECURITY.md) privat melden. Änderungen und Beiträge mit [PolaroidK](https://github.com/PolaroidK) abstimmen.

Für den eigenen Code ist keine öffentliche Lizenz festgelegt. Fremdbestandteile behalten ihre Lizenzen; die Bereiche nennen sie in ihrer THIRD_PARTY_NOTICES.md. Verantwortlich ist Solvex ([PolaroidK](https://github.com/PolaroidK)).
