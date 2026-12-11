<p align="center"><img src="assets/Brieftaube.png" width="112" alt="Brieftaube-Logo"></p>

# Brieftaube

![Version 1.4](https://img.shields.io/badge/Version-1.4-2F6F9F) ![Windows](https://img.shields.io/badge/Plattform-Windows%20x64-0078D6) ![C# / .NET 10](https://img.shields.io/badge/C%23%20%2F%20.NET%2010-512BD4)
[![CI](https://github.com/PolaroidK/Windows-Programme/actions/workflows/brieftaube-check.yml/badge.svg)](https://github.com/PolaroidK/Windows-Programme/actions/workflows/brieftaube-check.yml)

[Zurück zur Übersicht aller Windows-Programme](../../README.md)

Brieftaube läuft im Infobereich und legt die veröffentlichten Releases aller Repositories deines GitHub-Kontos geprüft in deiner Releases-Ablage ab. Neue Repositories und Bereiche werden ohne Änderung am Programm erkannt; Knuddels-UserApps stellt Brieftaube zur Freigabe bereit.

## Vorschau

<p align="center"><img src="docs/screenshots/brieftaube-hauptfenster.png" alt="Brieftaube-Hauptfenster mit erfundenen Produkten: aktuell, neu abgelegt, Release ohne Dateien und eine wartende UserApp-Freigabe" width="640"></p>

## Funktionen

- Prüft beim Start und danach alle 30 Minuten (einstellbar von 5 bis 1440 Minuten) alle Repositories des angemeldeten Kontos. Einzelne Repositories lassen sich abwählen; neue sind automatisch eingeschlossen.
- Berücksichtigt veröffentlichte Releases mit Tags `<bereich>/vX.Y[.Z]` beziehungsweise `vX.Y`; Entwürfe und Vorabversionen bleiben unberücksichtigt.
- Lädt alle Dateien eines Releases, prüft jede gegen den SHA-256-Digest von GitHub und legt sie atomar unter `<Ablage>\<Art>\<Produkt>\` ab, etwa `Windows\SprecherAI` oder `Android\Radio\App`. Eine vorhandene abweichende Datei wird nie überschrieben, sondern gemeldet. Was Brieftaube selbst abgelegt hat, steht mit Prüfsumme im Ablagebuch (`abgelegt.json` bei den Programmdaten): Erscheint eine neue Version, ersetzt beziehungsweise entfernt Brieftaube diese eigenen älteren Dateien, sofern sie seit dem Ablegen unverändert sind – auch wenn das ältere Release auf GitHub schon gelöscht ist.
- Android-Pakete landen im Unterordner aus `apks[].art` in `signing/release.json` am Tag. Fehlen Angaben, nutzt Brieftaube einen Ersatz und zeigt ihn als Hinweis (ⓘ) an.
- Knuddels-UserApps (`<bereich>-userapp.zip` und `<bereich>-freigabe.json`): Beide Dateien werden geprüft, entpackt und exakt gegen das Manifest verglichen. Danach liegen sie bereit; ein Klick auf **Freigeben** veröffentlicht sie wie `userapp-publish.cjs`. Je Produkt lässt sich „automatisch freigeben“ einschalten. Releases ohne Dateien zeigen „Release ohne Dateien – lokal bereitstellen“.
- Windows-Benachrichtigungen für neue Releases, wartende Freigaben, Fehler, erforderliche Anmeldung und eine neue Version von Brieftaube selbst.
- Robuster Abgleich: Ratenlimit, abgelaufene Anmeldung und fehlendes Netz brechen nur den aktuellen Lauf ab und erhalten den bisherigen Stand; halbe Downloads werden verworfen, unveränderte Releases dank ETag nicht erneut abgerufen.

## Voraussetzungen und Installation

Voraussetzung ist **Windows 10 oder 11, jeweils x64**. Die .NET-Laufzeit ist enthalten. Für den Abgleich brauchst du Internet und ein GitHub-Konto mit Lesezugriff auf die gewünschten Repositories.

1. `Brieftaube-1.4.msi` aus dem [Release 1.4](https://github.com/PolaroidK/Windows-Programme/releases/tag/brieftaube/v1.4) starten und die Administratorabfrage bestätigen. Die MSI installiert nach `C:\Program Files\Solvex\Brieftaube` und legt einen Startmenüeintrag an.
2. Spätere Versionen werden über die neue MSI installiert; sie ersetzen die vorhandene Version, Einstellungen und Ablage bleiben erhalten.
3. Die Deinstallation erfolgt über **Windows-Einstellungen → Apps → Installierte Apps → Brieftaube**. Sie entfernt auch den Autostart; Ablage und Einstellungen bleiben erhalten.

## Erste Schritte

1. Brieftaube aus dem Startmenü öffnen. Beim ersten Start erscheint die Einrichtung.
2. **Mit GitHub anmelden** wählen: Der Code wird in die Zwischenablage kopiert und die GitHub-Seite im Browser geöffnet; dort den Code eingeben und bestätigen. Alternativ ein Fine-grained Token mit Lesezugriff auf Inhalte und Metadaten einfügen.
3. Mit **Liste laden** die Repositories anzeigen und unerwünschte abwählen. Ablageort und Prüfabstand prüfen.
4. **Fertig – jetzt abgleichen** startet den ersten Abgleich. Danach läuft Brieftaube im Infobereich weiter; das Fenster schließt sich nur.
5. Über das Symbol im Infobereich: **Öffnen**, **Jetzt prüfen**, **Ablage öffnen**, **Einstellungen** und **Beenden**.

## Konfiguration und Daten

- Ablageort: standardmäßig `Releases` im Dokumente-Ordner (auch bei umgeleitetem Dokumente-Ordner), in den Einstellungen änderbar.
- Einstellungen, Abgleichstand, Zwischenspeicher und Protokoll liegen je Benutzer unter `%LOCALAPPDATA%\de.solvex.brieftaube`. Das Protokoll enthält nie Anmeldedaten.
- Die Anmeldung liegt verschlüsselt in der Windows-Anmeldeinformationsverwaltung des Benutzers unter `de.solvex.brieftaube`; **Abmelden** entfernt sie.
- Autostart: Wert `de.solvex.brieftaube` unter `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, nach der Einrichtung eingeschaltet und in den Einstellungen abschaltbar.
- Kennung `de.solvex.brieftaube` für Einzelinstanz, Benachrichtigungen (AppUserModelID), Autostart, Anmeldung, Datenordner und User-Agent; Hersteller Solvex.

## Entwicklung

Aufbau, Anmeldung per Gerätecode, Build, Teststufen und Release beschreibt die [Entwicklungsanleitung](docs/ENTWICKLUNG.md). Der Kern `src/Brieftaube.Core` ist von der Oberfläche getrennt und wird vollständig gegen eine simulierte GitHub-API geprüft.

## Hilfe und Mitwirken

Hinweise ⓘ in der Produktliste erklären Ersatzannahmen und übersprungene Dateien. Fehler mit Version, Ausschnitt aus `%LOCALAPPDATA%\de.solvex.brieftaube\protokoll.log` und nachvollziehbaren Schritten melden; keine Tokens beilegen. Codebeiträge beachten den [Agenteneinstieg](../../AGENTS.md).

## Lizenz und Verantwortliche

Das Repository wird unter [PolaroidK](https://github.com/PolaroidK) verwaltet; Hersteller im Installer ist Solvex. Eine allgemeine Quellcode-Lizenz ist nicht festgelegt. Mitgelieferte Laufzeitkomponenten stehen in den [Drittanbieterhinweisen](THIRD_PARTY_NOTICES.md).
