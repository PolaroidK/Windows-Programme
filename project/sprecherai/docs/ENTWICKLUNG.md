# Entwicklung, Prüfungen und lokale Releases

## Voraussetzungen

Windows x64, Git, PowerShell 7 und das SDK aus `project/sprecherai/global.json`: .NET SDK
10.0.401 mit `rollForward: latestPatch` (lokal 10.0.403). Einzelne `dotnet`-Befehle
aus `project/sprecherai/` ausführen, damit diese SDK-Auswahl gilt. Die Artefaktprüfungen benötigen
Node.js mit `node --test` (lokal Node.js 24).

```powershell
cd Windows-Programme
```

Das private GitHub-Repository erfordert eine Zugriffsberechtigung. NuGet und die
in den Vorbereitungsskripten festgelegten Werkzeugdownloads müssen erreichbar sein.
Es gibt keine Submodule, LFS-Dateien oder unversionierten eigenen Produktressourcen.
Restore, Tests und Paketierung brauchen keine ElevenLabs-Schlüssel oder Maintainer-Secrets.

## Einrichtung

Das Repository klonen und die Befehle aus dem jeweils genannten Arbeitsverzeichnis ausführen.

## Aufbau

### Komponenten und Ausgaben

Unter `project/sprecherai/src/` liegen WPF-App, Application, Domain, ElevenLabs-Engine und
Infrastructure. Application definiert Abläufe und Schnittstellen, Domain die
Datenmodelle, die Engine die HTTP-Verträge. Infrastructure implementiert Speicherung,
Anmeldeinformationen, Audioexport und Montage. Tests liegen in `project/sprecherai/tests/`,
Offscreen-Prüfungen und Werkzeuge in `project/sprecherai/tools/`.

`Directory.Build.props` lenkt .NET-Artefakte nach `build/sprecherai/`. Der Installer-Build
trennt Läufe unter `build/sprecherai/artifacts/`, `build/sprecherai/publish/` und `build/sprecherai/installer/`.
Der fertige Installer heißt `build/sprecherai/delivery/SprecherAI-1.0-Setup.exe`.

## Bauen

### Vollständiger lokaler Release-Build

```powershell
pwsh -NoProfile -File project/sprecherai/tools/prepare-inno.ps1
pwsh -NoProfile -File project/sprecherai/tools/build.ps1 -SkipDesktopExport -InnoCompiler "$PWD/build/sprecherai/tools/InnoCompiler-7.1.0/ISCC.exe"
```

`prepare-inno.ps1` beschafft Inno Setup 7.1.0 aus dem festgelegten NuGet-Paket,
prüft Archiv-Hash und Compiler-Signatur und entpackt nur unter `build/sprecherai/tools/`.
Es installiert kein Programm. Ein vorhandener Compiler ab 6.7.1 kann über
`-InnoCompiler` angegeben werden; der vorhandene Prüfweg muss ihn akzeptieren.

Das Infrastrukturprojekt beschafft automatisch mp3rgain 3.16.1 über
`prepare-mp3rgain.ps1`. Archiv und EXE werden per SHA-256 geprüft; die unveränderte
EXE wird als `tools/mp3rgain.exe` mitgeliefert. Weitere Läufe verwenden das geprüfte
lokale Werkzeug. Rust, Python, CUDA und lokale Sprachmodelle sind nicht erforderlich.

Das Buildskript führt Restore, Release-Build und Self-contained-Publish aus und
prüft Laufzeitdateien, ausgeschlossene private/alte Engine-Dateien sowie Setup-Version.
Die oben genannten xUnit-, UI- und Artefaktprüfungen sind eigene lokale und CI-Schritte.
Produktversion ist 1.0, Windows-Dateiversion 1.0.0.0. Der gegenwärtige Build besitzt
keine Authenticode-Signierung und braucht keine privaten Signierschlüssel oder
Entschlüsselungspasswörter. Er installiert und veröffentlicht nichts.

Der normale Build legt den Installer unter `build/sprecherai/delivery/` ab. Nur mit `-ExportRelease` kopiert das Skript zusätzlich in den eigenen Dokumente-Ordner unter
`Releases/Windows/SprecherAI`; `-DesktopReleaseDirectory` konfiguriert dieses Ziel.
Ein fremder Klon benötigt keinen persönlichen Maintainer-Pfad. Bei einer beauftragten
fertigen Auslieferung gelten der bestätigte Releases-Ordner und der Asset-Abgleich.

## Prüfen

### Lokale Prüfungen

Vom Repository-Stamm:

```powershell
Push-Location project/sprecherai
try {
    dotnet test tests/SprecherAI.Tests/SprecherAI.Tests.csproj -c Release
    if ($LASTEXITCODE -ne 0) { throw 'Die Tests sind fehlgeschlagen.' }
} finally { Pop-Location }
node --test project/tools/cleanup-artifacts.test.cjs
pwsh -NoProfile -File project/sprecherai/tools/Capture-Screenshot.ps1 -OutputPath build/sprecherai/sprecherai-pruefung.png
pwsh -NoProfile -File project/sprecherai/tools/Capture-Screenshot.ps1 -Workspace Contribution -Width 1080 -Height 820 -OutputPath build/sprecherai/sprecherai-beitrag-pruefung.png
```

Die Tests prüfen Katalog, Favoriten, simulierte API-Fehler, Modellgrenzen,
Credits-Bestätigung, Pause/Fortsetzen, Audiodauer, Bibliothek, Beitrags-Rundlauf,
Schnitte, Überblendungen und sicheren Export bei Abbruch oder Dateifehlern.
Es werden keine privaten API-Schlüssel gelesen, Live-Erzeugungen gestartet oder
Credits verbraucht.

Die Offscreen-WPF-Ansicht verwendet fiktive Stimmen, Kommentare und lokal erzeugte
Medien. Sie liest weder Anmeldeinformationsspeicher noch echtes ProgramData-Profil,
spielt kein Audio ab und übernimmt den aktiven Desktop nicht. Sie prüft Bindungen,
Auswahl, Textgrenzen und Layout. Die CI prüft Fensterflächen von 512 × 384 bis
1920 × 1080 sowie Beitrag und Bibliothek in großen und kompakten Ansichten.
Weitere Bereiche: `-Workspace Text`, `Klang`, `Output`, `ContributionText` oder
`Library`; Größen werden mit `-Width` und `-Height` übergeben.

Nach erfolgreicher Aufnahme und Sichtprüfung die zwei README-Bilder gezielt erneuern:
`-OutputPath project/sprecherai/docs/screenshots/sprecherai-beispielprofil.png` beziehungsweise
`-Workspace Contribution -Width 1080 -Height 820 -OutputPath project/sprecherai/docs/screenshots/sprecherai-beitrag.png`.
Erst nach erfolgreicher Neuerzeugung wird ein vorhandenes Bild ersetzt. Lokal
ersetzte oder fehlgeschlagene Aufnahme-Dateien kommen in den Papierkorb.

## Vorschau

Der [Aufnahmeweg](VORSCHAU.md) beschreibt die isolierten WPF-Aufnahmen.

## Version und Release

Die Produktversion steht in `project/sprecherai/Directory.Build.props`. Der oben beschriebene lokale Build veröffentlicht nichts.

## CI

### GitHub, Forks und Veröffentlichungen

GitHub Actions aktivieren. CI verwendet das SDK aus `project/sprecherai/global.json` und
dieselben Werkzeuge. Prüfungen brauchen `contents: read`, der Release-Job
`contents: write`, die Bereinigung `actions: write`. Zusätzliche Maintainer-Secrets
oder Environments sind nicht erforderlich. Token und Repository kommen aus dem
Kontext des eigenen Forks.

Pushes auf `main`, Pull Requests und `workflow_dispatch` prüfen den Quellstand.
Der Releaseworkflow für Version 1.0 wurde auf GitHub erfolgreich ausgeführt. Tag,
Produktversion und Setup-Version müssen übereinstimmen. Für 1.0 gilt `sprecherai/v1.0`;
die vorhandene Zuordnung wird ohne passenden Auftrag nicht geändert. Historische
Starter-Freigaben erlauben keine weiteren Commits, Pushes, Releases oder Sichtbarkeitswechsel.

Actions-Artefakte bleiben höchstens einen Tag erhalten. Die Bereinigung schützt
laufende Builds und Übergaben, berücksichtigt erneute Laufversuche und behält nur
den neuesten vollständigen erfolgreichen Build. Ein stündlicher Metadatenlauf erfasst
auch neue oder umbenannte Workflows. Release-Dateien bleiben erhalten. Lokale Tests
und Konfiguration ersetzen keinen neuen Remote-Nachweis.

`verify-installer.ps1` läuft ausschließlich auf einem frischen gehosteten GitHub-Runner.
Es prüft Installation, Offline-Start mit nur für den Kindprozess gesetztem nicht
erreichbarem Proxy, Update, Deinstallation und bytegleichen Erhalt synthetischer
Projekte, Exporte, Jingles und Beiträge. Echte ElevenLabs-Erzeugung, Hörabnahme,
vollständige Bildschirmleserbedienung und sämtliche physischen DPI-/Mehrmonitor-Konfigurationen
werden dadurch nicht bestätigt.

## Weitere Hinweise

### Entwicklungsstart und Datenverträge

Aus `project/sprecherai/` startet `dotnet run --project src/SprecherAI.App` die Entwicklungsfassung.
Dieser reguläre Start nutzt das echte `ProgramData\SprecherAI` und den
Anmeldeinformationsspeicher. Er setzt passende Schreibrechte voraus; das Setup richtet
sie für die installierte App ein. Für isolierte Prüfungen den Aufnahmeweg verwenden.
Echte Erzeugung braucht eigene ElevenLabs-Zugangsdaten, Internet und Guthaben.

Katalog und Ladefortschritt liegen unter `cache/voices-de-v1.json`; vollständige
Kataloge brauchen beim Neustart keine Netzabfrage. Filter und Einsatzbereiche werden
gemeinsam angewendet. Favoriten und Kommentare liegen getrennt in `voice-favorites.json`;
Katalogaktualisierungen bewahren sie. Beschädigte Favoriten werden nicht still überschrieben.

Erneute Erzeugung bei vorhandener Aufnahme braucht eine standardmäßig verneinte
Credits-Bestätigung. Ergebnisse erhalten eindeutige Namen; vorherige Aufnahmen bleiben
bei Fehlern erhalten. Pause/Fortsetzen lädt keine Quelle neu und erzeugt nichts.
Einzelaufnahme-MP3s erhalten ReplayGain 1.0 mit 89 dB und Übersteuerungsschutz;
WAV und FLAC bleiben dabei unverändert. Montagen nutzen 44,1 kHz, Stereo, blockweise
Float-PCM, Lautheitsausgleich und Spitzenpegel-Schutz. Die Vorschau entspricht dem
Exportformat; Export kopiert das fertige Ergebnis atomar.

Das Setup enthält App, Laufzeit, Pegelwerkzeug, Anleitung, Symbol und Fremdlizenzen.
Es entfernt die vereinbarten alten Modell-/Engine-Dateien und bewahrt Projekte und
Exporte beim Update. Stille Deinstallation erhält ProgramData; interaktive Datenlöschung
braucht die ausdrückliche Bestätigung im Uninstaller.
