<p align="center"><img src="UpdateChecker/Assets/updatechecker-mark.svg" width="112" alt="UpdateChecker-Logo"></p>

# UpdateChecker

![Version 1.0](https://img.shields.io/badge/Version-1.0-512BD4)

[Zurück zur Übersicht aller Windows-Programme](../../README.md)

![Windows](https://img.shields.io/badge/Platform-Windows-0078D6?logo=windows&logoColor=white) ![C# / .NET 10](https://img.shields.io/badge/C%23%20%2F%20.NET%2010-512BD4?logo=dotnet&logoColor=white) ![WPF](https://img.shields.io/badge/UI-WPF-512BD4?logo=windows&logoColor=white)


UpdateChecker vergleicht installierte Windows-Programme mit dem Windows-Katalog in Solvex und lokale Android-Pakete mit dem Solvex Appstore. So erkennst du neuere Versionen und fehlende Dateien in einer gemeinsamen Übersicht.

## Vorschau

![UpdateChecker mit synthetischen Windows- und Android-Beispieldaten](docs/screenshots/update-checker.png)

## Installation

Voraussetzung ist **Windows 10 ab 22H2 oder Windows 11, jeweils x64**. Die .NET-Laufzeit ist enthalten. Für den Windows- und Android-Abgleich brauchst du Internet und ein Solvex-Konto; Android benötigt zusätzlich den Ordner mit deinen lokalen APK- und AAB-Dateien.

1. **UpdateChecker-Setup-1.0.exe** starten.
2. Das Setup installiert fest nach `%LOCALAPPDATA%\Programs\UpdateChecker` und erstellt einen Startmenüeintrag. Administratorrechte sind nicht nötig.
3. **UpdateChecker** aus dem Startmenü öffnen. Die Deinstallation erfolgt über **Windows-Einstellungen → Apps → Installierte Apps → UpdateChecker**; persönliche Einstellungen bleiben erhalten.

Version 1.0 lässt sich lokal bauen. Für das neue Monorepository ist noch kein Release veröffentlicht; die [bisherigen GitHub-Releases des Einzelrepositories](https://github.com/PolaroidK/Windows-UpdateChecker/releases) sind getrennt davon zu betrachten. Die persönliche Releaseablage wurde für neue Veröffentlichungen bereinigt.

## Erste Schritte

1. Unter **Ordner & Konto** den Ordner mit deinen Android-Paketen auswählen. Bei einer neuen Einrichtung ist `Dokumente\Releases\Android` im Dokumente-Verzeichnis vorbelegt. Windows-Apps werden aus dem Solvex-Webkatalog geladen.
2. Beim Solvex Appstore anmelden. **Anmeldung speichern** ist optional. Für den Windows-Katalog ist ein Solvex-Administratorkonto erforderlich.
3. **Zur Übersicht → Jetzt abgleichen** wählen.
4. Die Ergebnisse nach Plattform und Status filtern oder nach Appnamen und Hinweisen suchen.

## Funktionen

- **Windows:** Windows-Apps aus der Solvex-Webapp bilden den Katalog. UpdateChecker gleicht nur diese Einträge mit den installierten Programmen aus der Windows-Registrierung ab; andere Programme auf dem PC werden ausgeblendet. Für jede Katalog-App wird angezeigt, ob sie installiert ist und ob die Store-Version neuer ist.
- **Android:** Paketname, Version und Build aus APK-Manifesten lesen. App und Watch werden getrennt anhand ihrer Solvex-Paketnamen und Versionen abgeglichen. Für AAB-Dateien und unlesbare Manifeste dienen Dateiname und Ordnerstruktur als Rückfall, etwa `Demo_1.2_APP.apk` oder `Demo\Watch\Demo_1.2_WATCH.apk`.
- **Ergebnisse:** Updates, aktuelle oder lokal neuere Versionen, nicht installierte Windows-Apps, fehlende Android-Dateien und unbekannte Versionen erkennen. Android zeigt die Version der lokalen Paketdatei, nicht die Installation auf einem angeschlossenen Smartphone. UpdateChecker installiert keine Updates automatisch.
- **Automatik:** Beim Start und danach alle sechs Stunden prüfen, solange UpdateChecker geöffnet ist. In den Einstellungen abschaltbar.
- **Darstellung:** Durchgängiges dunkles Navy-, Violett- und Golddesign mit Bahnschrift, einschließlich Tabellen, Eingaben, Titelleiste und Meldungsdialogen.

## Einstellungen und Anmeldung

Android-Ordner, E-Mail-Adresse, Publisher-ID und Prüfoptionen liegen unter `%LOCALAPPDATA%\UpdateChecker\settings.json`. Die Publisher-ID grenzt den Windows- und Android-Abgleich ein; voreingestellt ist `Solvex`.

Das Passwort wird nicht gespeichert. Eine gemerkte Anmeldung liegt separat als mit Windows DPAPI verschlüsseltes Refresh-Token vor und ist an das aktuelle Windows-Konto gebunden. Ohne Speichern bleiben Tokens nur für die Sitzung im Arbeitsspeicher. **Abmelden und Login entfernen** entfernt die gespeicherte Anmeldung. Ungültige Ordner oder fehlende Storeberechtigungen werden als unvollständiger Abgleich angezeigt.

## Hilfe und Mitwirkung

Bei Problemen zuerst Ordner, Versionsinformationen und Solvex-Anmeldung prüfen. Weitere Hinweise stehen in der [Bedienungs- und Entwicklungsanleitung](docs/DEVELOPMENT.md). Fehler und Änderungsvorschläge mit dem Maintainer abstimmen; die [bisherigen Issues](https://github.com/PolaroidK/Windows-UpdateChecker/issues) gehören zum Einzelrepository. Bitte Reproduktionsschritte angeben und keine Passwörter oder Tokens beilegen.

Beiträge vorab mit dem Maintainer abstimmen und passende Funktionstests mitliefern.

## Entwicklung und Projektaufbau

`project/update-checker/` enthält Quellen, Logo, Tests, Installerdefinition und Buildskripte. `build/update-checker/` enthält interne Ausgaben und Prüfnachweise; `build/update-checker/delivery/` ausschließlich die fertige Setup-EXE. Mit Windows x64, PowerShell 7, dem SDK aus `global.json` und Inno Setup 6.7+ erzeugt `pwsh -File project/update-checker/scripts/publish.ps1` den lokalen Installer ohne persönliche Zugangsdaten. Der vollständige Weg für frische Klone, Funktionstests und die Vorschau steht in der [Entwicklungsanleitung](docs/DEVELOPMENT.md), Arbeitsregeln in [AGENTS.md](../../AGENTS.md).

## Verantwortlich und Lizenz

Maintainer: [PolaroidK](https://github.com/PolaroidK). Für den eigenen Quellcode ist keine Lizenzfreigabe hinterlegt. Die Lizenz und Drittanbieterhinweise der mitgelieferten .NET-Laufzeit liegen unter [project/update-checker/licenses](licenses/) und werden im Programmordner unter `Lizenzen/` mitinstalliert.
