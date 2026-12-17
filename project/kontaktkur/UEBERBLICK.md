<p align="center"><img src="src/Kontaktkur/Assets/kontaktkur.svg" width="112" alt="Kontaktkur-Logo"></p>

# Kontaktkur

![Version 1.0](https://img.shields.io/badge/Version-1.0-512BD4)

[Zurück zur Übersicht aller Windows-Programme](../../README.md)

![Windows](https://img.shields.io/badge/Platform-Windows-0078D6?logo=windows&logoColor=white) ![C# / .NET 10](https://img.shields.io/badge/C%23%20%2F%20.NET%2010-512BD4?logo=dotnet&logoColor=white) ![WPF](https://img.shields.io/badge/UI-WPF-512BD4?logo=windows&logoColor=white)

**Die Wäsche für dein Adressbuch.** Kontaktkur holt die Kontakte deines Android-Handys auf den PC. Dort prüfst und bearbeitest du sie in Ruhe, führst doppelte Einträge zusammen und ziehst alles in ein Konto um, etwa Google. Danach schreibt Kontaktkur die Änderungen gesichert zurück aufs Handy. Die Verbindung läuft über die Kontaktkur-App im selben WLAN, ohne Kabel, Cloud oder Entwickleroptionen.

[![CI](https://github.com/PolaroidK/Windows-Programme/actions/workflows/kontaktkur-check.yml/badge.svg)](https://github.com/PolaroidK/Windows-Programme/actions/workflows/kontaktkur-check.yml)

## Vorschau

[Aufnahmeweg](docs/VORSCHAU.md)

<p align="center"><img src="docs/screenshots/kontaktkur.png" alt="Kontaktkur mit synthetischen Beispielkontakten" width="640"></p>

## Funktionen

- **Ansehen und bearbeiten:** Alle Personen mit ihren Einträgen je Konto in einer Liste, mit Suche und Kontofilter. Namen, Nummern, Mailadressen, Notizen und weitere Angaben lassen sich ändern, ergänzen oder entfernen. Einträge, die eine andere App verwaltet, etwa WhatsApp, bleiben schreibgeschützt.
- **Dubletten zusammenführen:** Kontaktkur erkennt dieselbe Person an gleicher Nummer, auch wenn sie anders geschrieben ist, an gleicher Mailadresse oder gleichem vollständigem Namen. Zusammenführen sammelt alle Angaben in einem Eintrag. Foto und Favorit bleiben erhalten.
- **Umzug in ein Konto:** Jede Person bekommt genau einen Eintrag im gewählten Zielkonto. Kopien im Gerät, im Samsung-Konto oder in anderen beschreibbaren Konten werden entfernt.
- **Nummern vereinheitlichen:** Schreibt Telefonnummern international, etwa `0170 1234567` als `+49 170 1234567`.
- **Sicher übertragen:** Vor der Übertragung zeigt Kontaktkur jede einzelne Änderung. Danach sichert es alle Kontakte als vCard und im eigenen Format und überträgt in Paketen, die jeweils ganz oder gar nicht gelingen. Hat sich ein Kontakt inzwischen auf dem Handy geändert, bricht Kontaktkur ab, statt ihn zu überschreiben.
- **Löschen wirkt auch online:** Gelöschte Einträge in synchronisierten Konten wie Google oder dem Samsung-Konto entfernt die nächste Synchronisierung des Handys auch dort. Einträge nur im Gerät verschwinden nur vom Handy.
- **Wiederherstellen:** Aus jeder Sicherung lassen sich auf dem Handy fehlende Kontakte wieder anlegen.

## Voraussetzungen und Installation

Voraussetzung ist **Windows 10 ab 22H2 oder Windows 11, jeweils x64**. Die .NET-Laufzeit ist enthalten. Auf dem Handy brauchst du die **Kontaktkur-App** (Android 15 oder neuer) aus dem Solvex Appstore. PC und Handy müssen im selben WLAN sein.

1. **Kontaktkur-1.0.msi** starten und die Administratorabfrage bestätigen.
2. Die MSI installiert nach `%ProgramFiles%\Solvex\Kontaktkur`, erstellt einen Startmenüeintrag und gibt Kontaktkur in der Windows-Firewall frei, und zwar nur in privaten Netzen, nur für das lokale Netz und nur auf TCP-Port 48623.
3. **Kontaktkur** aus dem Startmenü öffnen. Die Deinstallation erfolgt über **Windows-Einstellungen → Apps → Installierte Apps → Kontaktkur**; Kopplungen und Sicherungen bleiben erhalten.

Ist dein WLAN in Windows als **öffentliches Netz** eingestuft, erreicht die App den PC nicht. Stelle es dann unter **Einstellungen → Netzwerk und Internet → WLAN → (dein Netz)** auf **Privates Netzwerk**.

Das private Repository erfordert für den Download eine GitHub-Anmeldung mit Zugriffsberechtigung. Der Installer lässt sich auch lokal bauen.

## Erste Schritte

1. In Kontaktkur auf **Handy koppeln** klicken. Ein QR-Code erscheint.
2. In der Kontaktkur-App **Mit PC koppeln** wählen, den Zugriff auf die Kontakte erlauben und den QR-Code scannen. Kontaktkur liest danach alle Kontakte.
3. Unter **Kontakte**, **Dubletten** und **Umzug** aufräumen. Alles bleibt zunächst eine Vormerkung auf dem PC.
4. **Prüfen und übertragen** zeigt alle Änderungen. **Sichern und übertragen** schreibt sie aufs Handy.

Später verbindet sich die App ohne neuen Code, sobald du sie öffnest und Kontaktkur auf dem PC läuft.

## Konfiguration und Daten

Kontaktkur legt alles unter `%LOCALAPPDATA%\de.solvex.kontaktkur` ab:

- `Sicherungen\`: je Übertragung eine vCard-Datei (`.vcf`, lässt sich auch in Google Kontakte importieren) und eine vollständige Sicherung im eigenen Format (`.json`). Beide enthalten deine Kontakte im Klartext; behandle den Ordner wie dein Adressbuch.
- `kopplungen.json`: gekoppelte Handys mit Namen und einem Hash ihres Zugangsschlüssels, nicht dem Schlüssel selbst.
- `server.pfx.dpapi`: das Zertifikat, an dem die App den PC erkennt, mit Windows DPAPI an dein Windows-Konto gebunden.

Die Verbindung ist mit TLS 1.3 verschlüsselt. Die App vertraut nur dem Zertifikat, dessen Fingerabdruck sie beim Koppeln aus dem QR-Code erhalten hat. Ein Kopplungscode gilt fünf Minuten und nur einmal. Kontaktkur sendet nichts ins Internet.

## Entwicklung

`project/kontaktkur/` enthält Quellen, Protokollvertrag, Logo, Tests, Installerdefinition und Buildskripte. `build/kontaktkur/` enthält interne Ausgaben und Prüfnachweise, `build/kontaktkur/delivery/` ausschließlich die fertige MSI. Mit Windows x64, PowerShell 7 und dem SDK aus `global.json` erzeugt `dotnet build project/kontaktkur/installer/Kontaktkur.Installer.wixproj -c Release -o build/kontaktkur/delivery` den lokalen Installer. Der vollständige Weg für frische Klone, Teststufen, Vorschau und das Zusammenspiel mit der App steht in der [Entwicklungsanleitung](docs/ENTWICKLUNG.md), Arbeitsregeln in [AGENTS.md](../../AGENTS.md).

## Hilfe und Mitwirken

Findet die App den PC nicht, zuerst prüfen: Läuft Kontaktkur? Sind beide Geräte im selben WLAN? Ist das Netz in Windows als privat eingestuft? Kontakte, die nur in WhatsApp gespeichert sind (ohne Speichern im Telefon), liegen nicht im Adressbuch des Handys und erscheinen deshalb nicht in Kontaktkur; in WhatsApp beim Kontakt das Speichern im Telefon einschalten, am besten im Google-Konto. Weitere Hinweise stehen in der [Entwicklungsanleitung](docs/ENTWICKLUNG.md). Fehler und Änderungsvorschläge mit dem Maintainer abstimmen. Bitte Reproduktionsschritte angeben und **keine echten Kontaktdaten, Sicherungen oder Kopplungsdateien** beilegen.

Beiträge vorab mit dem Maintainer abstimmen und passende Funktionstests mitliefern.

## Lizenz und Verantwortliche

Maintainer: [PolaroidK](https://github.com/PolaroidK). Für den eigenen Quellcode ist keine Lizenzfreigabe hinterlegt. Die [Drittanbieterhinweise](THIRD_PARTY_NOTICES.md) nennen die mitgelieferte .NET-Laufzeit, QRCoder und libphonenumber-csharp; ihre Lizenztexte liegen unter [licenses](licenses/) und werden im Programmordner unter `Lizenzen/` mitinstalliert.
