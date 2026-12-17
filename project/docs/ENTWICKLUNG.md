# Gemeinsame Entwicklung

Diese Anleitung beschreibt, was alle Bereiche gemeinsam nutzen: Werkzeuge, Stammprüfung, Teststufen,
Workflows, Secrets und den Release-Ablauf. Bauen und Prüfen der einzelnen Programme stehen in
`project/<bereich>/docs/ENTWICKLUNG.md`.

## Voraussetzungen

- Windows x64 mit dem .NET-SDK nach der `global.json` des jeweiligen Bereichs (.NET 10)
- PowerShell 7 für die Teststufen und die Installer-Abnahme (Bausteine `dotnet-tests` und `windows-release`)
- Python 3.11 oder neuer für Stammprüfung, Testauswahl und Release-Werkzeuge
- Node.js 24 für die Artefaktbereinigung und das Kopfbild

Das WiX-Toolset kommt als NuGet-Paket `WixToolset.Sdk`; eine lokale WiX-Installation ist nicht nötig. Weitere
Werkzeuge nennt die Anleitung des jeweiligen Bereichs.

## Einrichtung

Jeder Bereich unter `project/<bereich>/` ist eigenständig: Projektmappe `<Produkt>.slnx`, `global.json`,
`Directory.Build.props` mit `<Version>`, `<Product>`, `<Company>` (Solvex) und `<ReleaseAsset>` sowie genau ein
WiX-Projekt `installer/<Produkt>.Installer.wixproj`. Gebaut wird im Bereichsordner, damit dessen `global.json`
das SDK festlegt. Alle Ausgaben landen unter `build/<bereich>/`; lokale Konfiguration liegt ignoriert unter
`.local/<bereich>/`.

## Aufbau

| Ort | Inhalt |
| --- | --- |
| `project/<bereich>/` | Bereichswurzel eines Programms mit Quellen, Tests, Installer, Dokumentation und `testplan.json` |
| `project/tools/` | Gemeinsame Werkzeuge und Bausteine mit ihren Tests; `bausteine.json` führt ihre Stände |
| `project/docs/` | Diese Anleitung |
| `project/assets/` | Kopfbild der README (`header.png`) mit seiner Quelle `header.html` |
| `.github/workflows/` | Prüf- und Release-Workflows je Bereich sowie die gemeinsamen Workflows |

## Bauen

```powershell
# Jeweils im Bereichsordner bauen, damit dessen global.json das SDK festlegt.
Push-Location project/ablage-lotse; dotnet build installer/AblageLotse.Installer.wixproj -c Release -o ../../build/ablage-lotse/delivery; Pop-Location
Push-Location project/md-readedit; dotnet build installer/MDReadEdit.Installer.wixproj -c Release -o ../../build/md-readedit/delivery; Pop-Location
Push-Location project/sprecherai; dotnet build installer/SprecherAI.Installer.wixproj -c Release -o ../../build/sprecherai/delivery; Pop-Location
Push-Location project/update-checker; dotnet build installer/UpdateChecker.Installer.wixproj -c Release -o ../../build/update-checker/delivery; Pop-Location
Push-Location project/brieftaube; dotnet build installer/Brieftaube.Installer.wixproj -c Release -o ../../build/brieftaube/delivery; Pop-Location
Push-Location project/kontaktkur; dotnet build installer/Kontaktkur.Installer.wixproj -c Release -o ../../build/kontaktkur/delivery; Pop-Location
```

Jedes WiX-Projekt veröffentlicht die Anwendung eigenständig für win-x64 und erzeugt die unsignierte MSI
`<ReleaseAsset>`; installiert wird für alle Benutzer nach `C:\Program Files\Solvex\<Produkt>`.

## Prüfen

### Stammprüfung

```powershell
python -B project/tools/check_repository.py
python -B -m unittest discover -s project/tools -p "test_*.py"
node --test project/tools/*.test.cjs
```

Die gemeinsame Stammprüfung (Baustein `stammpruefung`) prüft Regeldatei, Standardversion und Abschnittsaufbau,
den Dateikatalog, Pflichtdokumente, Dokumentnamen und Abschnittsfolgen, Release-Notes, Tags, Markdown-Links, den
Workflowkatalog samt Pfadfiltern und Action-Pins sowie die Stände aller Bausteine in `project/tools/bausteine.json`.
Eine benannte Abweichung nimmt genau den Befund aus, dessen Schlüsselpfad sie nennt und dessen Pfad sie aufführt.

### Teststufen

```powershell
pwsh project/tools/dotnet-tests/Test-Stufen.ps1 -Bereich <bereich> -Stufe <1-4> [-Alle]
```

| Stufe | xUnit-Kategorie | Lauf |
| --- | --- | --- |
| 1 – Grundlagen | `Grundlagen` | jeder Prüflauf |
| 2 – Grundtest | `Grundtest` | jeder Prüflauf |
| 3 – Funktionstests | `Funktion:<einheit>` | bei Änderung der Einheit laut `testplan.json`, mit `-Alle` alle |
| 4 – Abnahme | `Abnahme` und Installer-Abnahme der MSI | Release-Weg |

Testprojekte sind `tests/*/*.csproj`; jeder Test trägt genau eine Kategorie als `[Trait("Category", …)]`.
Stufe 3 wählt die Einheiten mit `select_tests.py` gegen den Stand aus `TEST_BASIS` (ohne diese Variable gegen
`origin/main`); ein nicht auflösbarer Stand wählt alle Einheiten.
Stufe 4 baut eine ältere und die aktuelle MSI; Installation, Update und Deinstallation laufen nur auf einem
wegwerfbaren GitHub-Runner, lokal endet die Stufe nach dem Bau.

### Gemeinsame Bausteine

Apps-Normal ist das führende Repository aller gemeinsamen Bausteine; dieses Repository hält bytegleiche Kopien.
`project/tools/bausteine.json` führt je Baustein das führende Repository und jede Datei mit dem SHA-256 ihres
Stands. Die Stammprüfung schlägt fehl, sobald eine Datei davon abweicht.

- `check_repository.py` (Baustein `stammpruefung`): Stammprüfung.
- `dotnet-tests/Test-Stufen.ps1` mit `Test-DotnetStufen.ps1` (Baustein `dotnet-tests`): Teststufen der
  .NET-Programme; `Test-DotnetStufen.ps1` prüft ihn an einem synthetischen xUnit-Projekt.
- `windows-release/Test-WindowsInstaller.ps1` mit `Test-WindowsInstallerProbe.ps1` (Baustein `windows-release`):
  Installer-Abnahme der MSI; die Probe prüft sie an einem synthetischen MSI-Produkt.
- `select_tests.py` (Baustein `testauswahl`): pfadbezogene Auswahl der Funktionstests über `testplan.json`.
- `release_state.py` (Baustein `release-stand`): prüft Bereichstag, Versionsstelle und erste Zeile von
  `docs/RELEASE_NOTES.md`.
- `release_assets.py` (Baustein `release-abgleich`): gleicht nach dem Veröffentlichen die Assets des
  GitHub-Release per Größe, SHA-256 und GitHub-Digest mit der gebauten MSI ab.
- `cleanup-artifacts.cjs` (Baustein `artefaktbereinigung`): entfernt die kurzlebigen Actions-Artefakte der
  Release-Läufe.
- `kopfbild/render-header.mjs` (Baustein `kopfbild`, Playwright über `npm ci --prefix project/tools/kopfbild`): erzeugt das Kopfbild, siehe [Vorschau](#vorschau).

## Vorschau

Das Kopfbild der README `project/assets/header.png` entsteht aus `project/assets/header.html`; die Produktlogos
bindet die Quelle direkt aus den Bereichen ein. Aufruf aus dem Repository-Stamm:

```powershell
npm ci --prefix project/tools/kopfbild
node project/tools/kopfbild/render-header.mjs
```

Der Baustein rendert mit Microsoft Edge headless über Playwright aus dem ersten versionierten `package.json` mit
Playwright-Abhängigkeit, dessen Pakete installiert sind. Dieses Repository führt kein solches npm-Paket; ohne
installiertes Playwright bricht der Aufruf mit einem Hinweis ab.

## Version und Release

Version, Produktname und Name der Auslieferungsdatei stehen je Bereich in `Directory.Build.props` (`<Version>`,
`<Product>`, `<ReleaseAsset>`). Öffentliche Versionen haben das Format X.Y. Der Bereichstag lautet
`<bereich>/v<Version>` und muss auf den geprüften Versionscommit zeigen. Ein Tag-Push veröffentlicht nichts.

Der Release-Weg `<bereich>-release.yml` wird manuell auf dem Bereichstag gestartet („Use workflow from“: Tag
`<bereich>/v<Version>`, Eingabe `tag` mit demselben Wert). Er

1. prüft mit `release_state.py --release`, dass Tag, Versionsstelle und die erste Zeile von
   `docs/RELEASE_NOTES.md` („<Produktname> <Version>“) zusammenpassen,
2. führt danach parallel den Prüfweg des Bereichs per `workflow_call` vollständig aus,
3. führt ebenfalls parallel Stufe 4 mit der Installer-Abnahme aus und baut die MSI aus dem Stand des Tags.

Ohne `publish=true` endet er dort als Abnahmelauf. Nur mit `publish=true` und erst, wenn alle Jobs grün sind,
erstellt ein eigener Job mit `contents: write` den GitHub-Release mit dem Titel „<Produktname> <Version>“,
`docs/RELEASE_NOTES.md` als unverändertem Text und der MSI; vorhandene Releases werden nicht überschrieben.
Danach gleicht derselbe Job die Assets mit `release_assets.py` ab. Ältere Fassungen der Release-Notes stehen in
`CHANGELOG.md`.

Releases werden nur auf GitHub gebaut und veröffentlicht. Releases-Ablage: Brieftaube ruft den veröffentlichten
GitHub-Release nach `<Dokumente>\Releases\Windows\<Product>\` ab; lokale Builds bleiben unter `build/<bereich>/`.
Kein Skript und kein Workflow dieses Repositorys legt dort etwas ab.

## CI

| Bereich | Prüfung | Release | Installer |
| --- | --- | --- | --- |
| AblageLotse | `ablage-lotse-check.yml` | `ablage-lotse-release.yml` | `AblageLotse-<Version>.msi` |
| MD ReadEdit | `md-readedit-check.yml` | `md-readedit-release.yml` | `MDReadEdit-<Version>.msi` |
| SprecherAI | `sprecherai-check.yml` | `sprecherai-release.yml` | `SprecherAI-<Version>.msi` |
| UpdateChecker | `update-checker-check.yml` | `update-checker-release.yml` | `UpdateChecker-<Version>.msi` |
| Brieftaube | `brieftaube-check.yml` | `brieftaube-release.yml` | `Brieftaube-<Version>.msi` |
| Kontaktkur | `kontaktkur-check.yml` | `kontaktkur-release.yml` | `Kontaktkur-<Version>.msi` |

Die Prüfwege laufen bei jedem Push auf einen Branch und bei Pull Requests mit den Pfaden ihres Bereichs, außerdem
manuell und per `workflow_call`, und führen die Stufen 1 bis 3 aus. Für das ganze Repository:

- `repository-check.yml`: Stammprüfung und Tests der gemeinsamen Werkzeuge einschließlich der Windows-Bausteine,
  bei jedem Push und Pull Request.
- `repository-artifact-cleanup.yml`: räumt nach jedem Release-Lauf dessen Artefakte auf.

Prüfwege verwenden `contents: read`.

### Secrets und Variablen

Die Windows-Builds benötigen keine Repository-Secrets; Releases nutzen nur das automatische `GITHUB_TOKEN`. Der
Release-Weg von Brieftaube liest die öffentliche Client-ID der GitHub-App „Brieftaube (Solvex)“ aus der
Repository-Variablen `BRIEFTAUBE_GITHUB_CLIENT_ID` (kein Secret); ohne sie bietet der Build nur die Anmeldung mit
Fine-grained Token.

### Hinweise

Das Repository `PolaroidK/Windows-Programme` ist privat. Der Standardbranch `main` ist nicht geschützt: Die
Abfragen für Branch-Schutz und Regelsätze werden für das private Repository mit HTTP 403 und einem Hinweis auf
GitHub Pro abgewiesen, und der Nutzer hat entschieden, darauf zu verzichten. Die CI läuft weiterhin; ihre
Ergebnisse werden nach einem Push geprüft. Die Programme werden ohne eigenes Authenticode-Zertifikat gebaut.
Die Regeln und produktbezogenen Auslieferungsverträge stehen in [agent-rules.json](../../agent-rules.json).
