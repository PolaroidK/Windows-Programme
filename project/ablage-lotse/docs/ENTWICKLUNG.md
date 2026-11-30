# Entwicklung und Prüfung

## Bauen und prüfen

Voraussetzungen: .NET SDK 10, PowerShell 7, Git für Windows und zur Paketierung Inno Setup 6. Alle Befehle im Repository-Stamm:

```powershell
./project/ablage-lotse/tools/build.ps1
./project/ablage-lotse/tools/build.ps1 -Package
./project/ablage-lotse/tools/install-smoke.ps1
```

`build.ps1` führt Build, Fachtests, unsichtbare WPF-Prüfungen und Dokumentationsprüfungen aus. `-Package` erzeugt zusätzlich den Installer unter `build/ablage-lotse/setup/`. `install-smoke.ps1` prüft nach einer Paketierung Installation, erneute Installation, Start und Deinstallation mit eigener Testkennung in einem begrenzten Testordner.

Die Fachtests sind eine ausführbare Konsolenprüfung; `dotnet test` ersetzt sie nicht. Die Oberflächenprüfungen liegen getrennt in `project/ablage-lotse/tests/AblageLotse.UiTests` und werden von `capture.ps1` gestartet. Einzelaufruf der Fachtests:

```powershell
dotnet run --project project/ablage-lotse/tests/AblageLotse.Tests/AblageLotse.Tests.csproj -- build/ablage-lotse/test-data build/ablage-lotse/bin/AblageLotse.Reader/Release/net10.0-windows/win-x64/AblageLotse.Reader.exe
```

## Screenshots

Aufnahmen nach einem Release-Build:

```powershell
./project/ablage-lotse/tools/capture.ps1
```

Die Bilder entstehen aus dem echten WPF-Oberflächenbaum mit synthetischen Daten, ohne den aktiven Desktop zu verwenden. Prüfdaten und Aufnahmen liegen unter `build/ablage-lotse/`. Frische Bilder erst nach erfolgreicher Prüfung aus `build/ablage-lotse/screenshots/` nach `project/ablage-lotse/docs/` übernehmen und nur, wenn README oder Fachdokumentation sie verwenden.

## Prüfgrenzen

- Fensterverschiebung, Snap und mehrere Monitore werden nicht automatisch geprüft. Die WPF-Prüfung erfasst Steuerungen und Layout am unsichtbaren Fensterbaum.
- Der native Drag-and-drop-Einstieg, Windows-Dateidialoge, physische Maustasten und das Öffnen über persönliche Dateizuordnungen benötigen einen manuellen Durchlauf.
- Git-Funktionen werden gegen isolierte lokale Gegenstellen geprüft. Eine frische interaktive GitHub-Anmeldung bleibt ein manueller Kontodurchlauf.
- Die automatische Installationsprüfung läuft ohne erhöhte Rechte. Der ausgelieferte Installer verlangt Administratorrechte; dieser Weg benötigt einen manuellen Durchlauf.
- Windows-Codecs und externe Programme können sich je System unterscheiden.

Prüfergebnisse werden nicht versioniert; sie stehen im Abschlussbericht und in den CI-Läufen.
