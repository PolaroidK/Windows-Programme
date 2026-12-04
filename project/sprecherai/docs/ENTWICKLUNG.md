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

`Directory.Build.props` lenkt .NET-Artefakte und die Zwischenstände des WiX-Projekts
nach `build/sprecherai/`. Die fertige MSI heißt `build/sprecherai/delivery/SprecherAI-1.1.msi`.

## Bauen

### Vollständiger lokaler Release-Build

```powershell
dotnet build project/sprecherai/installer/SprecherAI.Installer.wixproj -c Release -o build/sprecherai/delivery
```

Das WiX-Projekt nutzt das NuGet-Paket `WixToolset.Sdk`; eine lokale WiX-Installation
ist nicht nötig. Es veröffentlicht die App eigenständig für win-x64 und erzeugt die
unsignierte MSI `SprecherAI-<Version>.msi`.

Das Infrastrukturprojekt beschafft automatisch mp3rgain 3.16.1 über
`prepare-mp3rgain.ps1`. Archiv und EXE werden per SHA-256 geprüft; die unveränderte
EXE wird als `tools/mp3rgain.exe` mitgeliefert. Weitere Läufe verwenden das geprüfte
lokale Werkzeug. Rust, Python, CUDA und lokale Sprachmodelle sind nicht erforderlich.

Die xUnit-, UI- und Installerprüfungen sind eigene lokale und CI-Schritte.
Die Produktversion steht in `Directory.Build.props`. Der gegenwärtige Build besitzt
keine Authenticode-Signierung und braucht keine privaten Signierschlüssel oder
Entschlüsselungspasswörter. Er installiert und veröffentlicht nichts.

Releases-Ablage: Brieftaube ruft den veröffentlichten GitHub-Release nach
`<Dokumente>\Releases\Windows\SprecherAI\` ab; lokale Builds bleiben unter `build/sprecherai/`.
Ein fremder Klon benötigt keinen persönlichen Maintainer-Pfad.

## Prüfen

Die Teststufen laufen über den Baustein dotnet-tests im Repository-Stamm:

```powershell
pwsh project/tools/dotnet-tests/Test-Stufen.ps1 -Bereich sprecherai -Stufe 1
pwsh project/tools/dotnet-tests/Test-Stufen.ps1 -Bereich sprecherai -Stufe 2
pwsh project/tools/dotnet-tests/Test-Stufen.ps1 -Bereich sprecherai -Stufe 3
pwsh project/tools/dotnet-tests/Test-Stufen.ps1 -Bereich sprecherai -Stufe 3 -Alle
pwsh project/tools/dotnet-tests/Test-Stufen.ps1 -Bereich sprecherai -Stufe 4
```

Einziges Testprojekt ist `tests/SprecherAI.Tests/` (xUnit); jeder Test trägt genau eine Kategorie
`[Trait("Category", …)]`.

- Stufe 1 (`Grundlagen`): Übernahme von Datenordner und API-Schlüssel aus Version 1.0 in die
  Kennung `de.solvex.sprecherai` (mit eigenen Testeinträgen im Anmeldeinformationsspeicher) und
  der User-Agent.
- Stufe 2 (`Grundtest`): Stimmen laden, Sprache erzeugen und Vorschau prüfen; nach einem
  Neustart bleiben Stimme, Modell, Aufnahme und Stimmenkatalog ohne erneute Netzabfrage erhalten.
- Stufe 3 (`Funktion:<einheit>`): Die Einheiten `stimmen`, `erzeugung`, `api`, `audio`,
  `beitraege` und `wiedergabe` ordnet [testplan.json](../testplan.json) ihren Pfaden zu. Ohne
  `-Alle` wählt die Testauswahl (`project/tools/select_tests.py`) die Einheiten, deren Pfade sich
  gegenüber `TEST_BASIS` beziehungsweise `origin/main` geändert haben; ein fehlender oder leerer
  Vergleichsstand wählt alle.
- Stufe 4: baut mit dem Baustein windows-release (`project/tools/windows-release/Test-WindowsInstaller.ps1`)
  die MSI der Version 0.0.1 und der aktuellen Version. Installiert, aktualisiert und deinstalliert
  wird nur auf einem gehosteten GitHub-Runner; lokal endet die Stufe nach dem Bau mit einem Hinweis.

Alle Tests laufen gegen eine simulierte ElevenLabs-Gegenstelle mit synthetischen Daten. Es werden
keine privaten API-Schlüssel gelesen, keine Live-Erzeugungen gestartet und keine Credits verbraucht.
Temporäre Dateien liegen unter `build/sprecherai/test-temp/` und werden von den Tests entfernt.

### Abnahme

- [ ] MSI über eine installierte Vorversion installieren: Update ohne Verlust von Projekten, Exporten, Favoriten und gespeichertem API-Schlüssel.
- [ ] Erststart: Hauptfenster erscheint, Versionsangabe stimmt, ohne Schlüssel erscheint der Hinweis zur Eingabe.
- [ ] Mit eigenem Schlüssel eine kurze Erzeugung starten, Vorschau anhören und als MP3 exportieren.
- [ ] Ohne Netz startet die App mit dem lokal gespeicherten Stimmenkatalog und meldet fehlgeschlagene Erzeugungen verständlich.
- [ ] Hauptfenster und Beitragsfenster bei kleiner und großer Fenstergröße bedienbar.
- [ ] Deinstallation entfernt Programm und Startmenüeintrag; `C:\ProgramData\de.solvex.sprecherai` bleibt erhalten.

### Lokale Sichtprüfungen

Vom Repository-Stamm:

```powershell
pwsh -NoProfile -File project/sprecherai/tools/Capture-Screenshot.ps1 -OutputPath build/sprecherai/sprecherai-pruefung.png
pwsh -NoProfile -File project/sprecherai/tools/Capture-Screenshot.ps1 -Workspace Contribution -Width 1080 -Height 820 -OutputPath build/sprecherai/sprecherai-beitrag-pruefung.png
```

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

Die Produktversion und der Name der Auslieferungsdatei (`<ReleaseAsset>`) stehen in `project/sprecherai/Directory.Build.props`. Der oben beschriebene lokale Build veröffentlicht nichts. Veröffentlicht wird über `sprecherai-release.yml` mit dem Tag `sprecherai/v<Version>`.

Die MSI hat einen festen UpgradeCode und ersetzt ältere MSI-Versionen. Eine noch vorhandene frühere Installation bis Version 1.0 (Windows-Deinstallationseintrag `{D72BC85D-8440-43B2-985A-642CC1A12B8C}_is1`) wird bei der Installation mit ihrem eigenen Deinstallationsprogramm still entfernt; Projekte und Exporte bleiben erhalten.

## CI

`sprecherai-check.yml` führt bei Änderungen am Bereich die Stufen 2 und 3 aus. `sprecherai-release.yml` ruft diese Prüfung auf, führt Stufe 4 auf einem gehosteten Runner aus, baut die MSI und veröffentlicht sie.

### GitHub, Forks und Veröffentlichungen

GitHub Actions aktivieren. CI verwendet das SDK aus `project/sprecherai/global.json` und
dieselben Werkzeuge. Prüfungen brauchen `contents: read`, der Release-Job
`contents: write`, die Bereinigung `actions: write`. Zusätzliche Maintainer-Secrets
oder Environments sind nicht erforderlich. Token und Repository kommen aus dem
Kontext des eigenen Forks.

Pushes, Pull Requests und `workflow_dispatch` prüfen den Quellstand.
Der Releaseworkflow für Version 1.0 wurde auf GitHub erfolgreich ausgeführt. Tag
und Produktversion müssen übereinstimmen. Für 1.0 gilt `sprecherai/v1.0`;
die vorhandene Zuordnung wird ohne passenden Auftrag nicht geändert. Historische
Starter-Freigaben erlauben keine weiteren Commits, Pushes, Releases oder Sichtbarkeitswechsel.

Actions-Artefakte bleiben höchstens einen Tag erhalten. Die Bereinigung schützt
laufende Builds und Übergaben, berücksichtigt erneute Laufversuche und behält nur
den neuesten vollständigen erfolgreichen Build. Ein stündlicher Metadatenlauf erfasst
auch neue oder umbenannte Workflows. Release-Dateien bleiben erhalten. Lokale Tests
und Konfiguration ersetzen keinen neuen Remote-Nachweis.

Stufe 4 installiert ausschließlich auf einem frischen gehosteten GitHub-Runner.
Sie prüft Installation, Start, Update und Deinstallation der MSI. Echte ElevenLabs-Erzeugung, Hörabnahme,
vollständige Bildschirmleserbedienung und sämtliche physischen DPI-/Mehrmonitor-Konfigurationen
werden dadurch nicht bestätigt.

## Weitere Hinweise

### Entwicklungsstart und Datenverträge

Aus `project/sprecherai/` startet `dotnet run --project src/SprecherAI.App` die Entwicklungsfassung.
Dieser reguläre Start nutzt das echte `ProgramData\de.solvex.sprecherai` und den
Anmeldeinformationsspeicher. Er setzt passende Schreibrechte voraus; die MSI richtet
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

Die MSI enthält App, Laufzeit, Pegelwerkzeug, Anleitung, Symbol und Fremdlizenzen.
Sie legt `C:\ProgramData\de.solvex.sprecherai` mit `projects`, `logs` und `output` an
und gibt Benutzern dort Änderungsrechte. Update und Deinstallation erhalten ProgramData;
Projekte und Exporte werden nie vom Installer gelöscht.
