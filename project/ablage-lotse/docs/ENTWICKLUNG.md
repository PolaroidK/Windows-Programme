# Entwicklung und Prüfung

## Voraussetzungen

Windows x64, das SDK aus `project/ablage-lotse/global.json`, PowerShell 7 und Git für Windows. Für die MSI genügt das NuGet-Paket `WixToolset.Sdk`; eine lokale WiX-Installation ist nicht nötig.

## Einrichtung

Das Repository mit Zugriffsberechtigung klonen und Befehle im Repository-Stamm ausführen.

## Aufbau

Quellen und Tests liegen unter `project/ablage-lotse/src/` und `project/ablage-lotse/tests/`, Werkzeuge unter `project/ablage-lotse/tools/`.

## Bauen

### Bauen und prüfen

Alle Befehle im Repository-Stamm:

```powershell
./project/ablage-lotse/tools/build.ps1
dotnet build project/ablage-lotse/installer/AblageLotse.Installer.wixproj -c Release -o build/ablage-lotse/delivery
```

`build.ps1` stellt die Pakete gesperrt wieder her und baut die Anwendung. Der zweite Befehl veröffentlicht die Anwendung mit Laufzeit und erzeugt die unsignierte MSI `build/ablage-lotse/delivery/AblageLotse-<Version>.msi`. Sie installiert für alle Benutzer nach `C:\Program Files\Solvex\AblageLotse`.

Die Fachtests sind eine ausführbare Konsolenprüfung; `dotnet test` ersetzt sie nicht. Die Oberflächenprüfungen liegen getrennt in `project/ablage-lotse/tests/AblageLotse.UiTests` und werden von `capture.ps1` gestartet. Einzelaufruf der Fachtests:

```powershell
dotnet run --project project/ablage-lotse/tests/AblageLotse.Tests/AblageLotse.Tests.csproj -- build/ablage-lotse/test-data build/ablage-lotse/bin/AblageLotse.Reader/Release/net10.0-windows/win-x64/AblageLotse.Reader.exe
```

## Prüfen

Der gemeinsame Aufruf aus dem Repository-Stamm ist der Baustein dotnet-tests:

```powershell
pwsh -NoProfile -File project/tools/dotnet-tests/Test-Stufen.ps1 -Bereich ablage-lotse -Stufe 1
pwsh -NoProfile -File project/tools/dotnet-tests/Test-Stufen.ps1 -Bereich ablage-lotse -Stufe 2
pwsh -NoProfile -File project/tools/dotnet-tests/Test-Stufen.ps1 -Bereich ablage-lotse -Stufe 3
```

Stufe 3 wählt die Funktionseinheiten aus `testplan.json` gegen `TEST_BASIS` (sonst `origin/main`); `-Alle` führt alle aus. Stufe 4 baut mit dem Baustein windows-release (`project/tools/windows-release/Test-WindowsInstaller.ps1`) die MSI einer älteren und der aktuellen Version. Installiert, aktualisiert und deinstalliert wird nur auf einem gehosteten GitHub-Runner; lokal endet die Stufe nach dem Bau mit einem Hinweis.

Stufe 2 führt Build, Fachtests und isolierte WPF-Prüfungen aus; die weiteren Prüfgrenzen stehen unten. Die Funktionseinheit `zugaenge` benötigt GnuPG aus Git für Windows (wie auf den GitHub-Runnern vorhanden) und arbeitet nur mit synthetischen Archiven und einem Testpasswort.

### Abnahme

- [ ] MSI über eine installierte Vorversion installieren: Profil unter `%LOCALAPPDATA%\de.solvex.ablagelotse` (bei Altinstallationen aus `%LOCALAPPDATA%\AblageLotse` übernommen) und gewähltes Archiv bleiben erhalten.
- [ ] Erststart nach Neuinstallation: Fenster erscheint, Versionsangabe stimmt mit `Directory.Build.props` überein.
- [ ] Ein echtes Archiv öffnen, eine Datei importieren und in der Vorschau ansehen.
- [ ] Sicherung zu GitHub mit einem eigenen Testarchiv: Lokal- und GitHub-Stand in der Seitenleiste stimmen danach überein.
- [ ] Zugänge mit einem eigenen Testarchiv auf zwei Geräten: Passwort wird je Sitzung einmal abgefragt, Änderung wird verschlüsselt übertragen und auf dem anderen Gerät entpackt.
- [ ] Ohne Netz bleiben Suche, Import und Bearbeiten nutzbar; die Sicherung meldet den Ausfall verständlich.
- [ ] Deinstallation entfernt Programm und Startmenüeintrag; Profil und Archiv bleiben erhalten.

## Vorschau

### Screenshots

Aufnahmen nach einem Release-Build:

```powershell
./project/ablage-lotse/tools/capture.ps1
```

Die Bilder entstehen aus dem echten WPF-Oberflächenbaum mit synthetischen Daten, ohne den aktiven Desktop zu verwenden. Prüfdaten und Aufnahmen liegen unter `build/ablage-lotse/`. Frische Bilder erst nach erfolgreicher Prüfung aus `build/ablage-lotse/screenshots/` nach `project/ablage-lotse/docs/` übernehmen und nur, wenn README oder Fachdokumentation sie verwenden.

## Version und Release

Die Produktversion und der Name der Auslieferungsdatei (`<ReleaseAsset>`) stehen in `project/ablage-lotse/Directory.Build.props`. Ein lokaler MSI-Build veröffentlicht nichts. Veröffentlicht wird über `ablage-lotse-release.yml` mit dem Tag `ablage-lotse/v<Version>`.

Die MSI hat einen festen UpgradeCode und ersetzt ältere MSI-Versionen. Eine noch vorhandene frühere Installation bis Version 1.1 (Windows-Deinstallationseintrag `AblageLotse.F5215B9F-D5DD-4B16-9238-070ADDC3AB95_is1`) wird bei der Installation mit ihrem eigenen Deinstallationsprogramm still entfernt; Archiv und Profil bleiben erhalten.

## CI

`ablage-lotse-check.yml` führt bei Änderungen am Bereich die Stufen 2 und 3 aus. `ablage-lotse-release.yml` ruft diese Prüfung auf, führt Stufe 4 auf einem gehosteten Runner aus, baut die MSI und veröffentlicht sie.

## Weitere Hinweise

### Prüfgrenzen

- Fensterverschiebung, Snap und mehrere Monitore werden nicht automatisch geprüft. Die WPF-Prüfung erfasst Steuerungen und Layout am unsichtbaren Fensterbaum.
- Der native Drag-and-drop-Einstieg, Windows-Dateidialoge, physische Maustasten und das Öffnen über persönliche Dateizuordnungen benötigen einen manuellen Durchlauf.
- Git-Funktionen werden gegen isolierte lokale Gegenstellen geprüft. Eine frische interaktive GitHub-Anmeldung bleibt ein manueller Kontodurchlauf.
- Die automatische Installationsprüfung (Stufe 4) läuft nur auf einem gehosteten GitHub-Runner. Der Übergang von einer früheren Installation bis Version 1.1 benötigt einen manuellen Durchlauf.
- Windows-Codecs und externe Programme können sich je System unterscheiden.

Prüfergebnisse werden nicht versioniert; sie stehen im Abschlussbericht und in den CI-Läufen.

Drittanbieterhinweise stehen in `THIRD_PARTY_NOTICES.md`, die unveränderten Lizenztexte unter `licenses/`; das WiX-Projekt übernimmt beides in die MSI.
