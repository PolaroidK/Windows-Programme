<p align="center"><img src="project/docs/header.svg" alt="Windows-Programme – Werkzeuge für Dateien, Sprache und Aktualisierungen"></p>

# Windows-Programme

Werkzeuge für Dateien, Sprache und Aktualisierungen. Die Produkte werden unabhängig voneinander versioniert und ausgeliefert.

> **Arbeitsstand:** Die vier Programme wurden lokal gebaut und geprüft. GitHub-Workflows und veröffentlichte Releases sind für das neue Repository noch nicht geprüft.

## Vorschau

![UpdateChecker mit synthetischen Windows- und Android-Beispieldaten](project/update-checker/docs/screenshots/update-checker.png)

## Bereiche auf einen Blick

| Bereich | Zweck | Version und Download |
| --- | --- | --- |
| [AblageLotse](project/ablage-lotse/PRODUKTUEBERBLICK.md) | Dateien ablegen und wiederfinden | 1.1 · [Bisheriger Release](https://github.com/PolaroidK/Windows-AblageLotse/releases/tag/v1.1) |
| [MD ReadEdit](project/md-readedit/PRODUKTUEBERBLICK.md) | Markdown und JSON lesen und bearbeiten | 1.0 |
| [SprecherAI](project/sprecherai/PRODUKTUEBERBLICK.md) | Sprachstudio für die ElevenLabs-API | 1.0 · [Bisheriger Release](https://github.com/PolaroidK/Windows-SprecherAI/releases/tag/v1.0) |
| [UpdateChecker](project/update-checker/PRODUKTUEBERBLICK.md) | Windows- und Android-Versionen mit Solvex vergleichen | 1.0 |

## Lokal bauen und prüfen

Die Befehle werden im Repository-Stamm ausgeführt. Sie benötigen das jeweils im Bereich angegebene .NET SDK; für Installer zusätzlich Inno Setup 6.

```powershell
pwsh -NoProfile -File project/ablage-lotse/tools/build.ps1 -Package
python -B project/md-readedit/tools/build.py release
pwsh -NoProfile -File project/sprecherai/tools/build.ps1 -SkipDesktopExport
pwsh -NoProfile -File project/update-checker/scripts/publish.ps1 -NoDesktopCopy
```

Die Build-Ausgaben liegen unter `build/<bereich>/`. Der Lebenszyklus der Installer von MD ReadEdit und SprecherAI ist lokal nicht vollständig geprüft.

## Fertige Releases lokal ablegen

Nach einer beauftragten Veröffentlichung vergleicht das gemeinsame Werkzeug den
passenden Bereichstag, den GitHub-Release und den geprüften lokalen Installer.
Erst danach legt es das bytegleiche Setup im jeweiligen Ordner unter
`<Dokumente>/Releases/Windows/` ab. Ein normaler Build verändert diese Ablage
nicht. Zur Auswahl stehen `ablage-lotse`, `md-readedit`, `sprecherai` und
`update-checker`:

```powershell
pwsh -NoProfile -File project/tools/Publish-WindowsRelease.ps1 -Area update-checker
```

Der Export benötigt einen sauberen Git-Arbeitsstand, den passenden Bereichstag,
GitHub CLI mit Leserechten und ein tatsächlich veröffentlichtes Release. Der
Workflow und dieser Export wurden noch nicht gegen ein neues GitHub-Repository
geprüft.
