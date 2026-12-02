<p align="center"><img src="assets/branding/SprecherAI.png" alt="SprecherAI-Logo" width="160"></p>

# SprecherAI

[Zurück zur Übersicht aller Windows-Programme](../../README.md)

![Windows](https://img.shields.io/badge/Platform-Windows-0078D6?logo=windows&logoColor=white) ![C%23 / .NET 10](https://img.shields.io/badge/C%23%20%2F%20.NET%2010-512BD4?logo=dotnet&logoColor=white) ![Speech](https://img.shields.io/badge/Speech-ElevenLabs-7B68EE)

**Version 1.0 · Sprachstudio mit ElevenLabs**

SprecherAI ist ein Windows-Sprachstudio für die ElevenLabs-API. Stimmen werden aus der ElevenLabs-Stimmenbibliothek geladen und lokal behalten. Deutsche Regie-Schaltflächen ergänzen Audio-Tags für Stimme, Gefühl, Tempo, Pausen und Reaktionen. Die Ausgabe lässt sich anhören und als MP3, WAV oder FLAC exportieren.

[![CI](https://github.com/PolaroidK/Windows-Programme/actions/workflows/sprecherai-checks.yml/badge.svg)](https://github.com/PolaroidK/Windows-Programme/actions/workflows/sprecherai-checks.yml)

## Vorschau

[Aufnahmeweg](docs/VORSCHAU.md)

![SprecherAI mit Stimmenfilter, Namenssuche, synthetischer Aufnahme und Audiodauer](docs/screenshots/sprecherai-beispielprofil.png)

*Die Ansicht nutzt ausschließlich synthetische Beispieldaten. Es wird keine echte ElevenLabs-Anfrage gesendet.*

## Funktionen

- API-Schlüssel im Windows-Anmeldeinformationsspeicher; nicht in Anwendung oder Installer eingebettet.
- Deutschen Stimmenkatalog automatisch vollständig laden und alphabetisch durchstöbern; Dropdown für Einsatzbereiche und Namenssuche kombinieren.
- Katalog nach dem Laden lokal behalten; beim nächsten Start sofort nutzen und nur über **Aktualisieren** neu laden. Unvollständige Downloads werden fortgesetzt.
- Erkannte Einsatzbereiche wie Geschichten, Podcasts oder Nachrichten automatisch am Stimmennamen anzeigen, auch bei nachgeladenen und gespeicherten Stimmen.
- Stimmen mit einem Stern favorisieren; kurze private Kommentare beim Darüberfahren anzeigen und über **Nur Favoriten** filtern.
- Fensterfläche flexibel nutzen: große Ansicht mit direkter Regieauswahl, kompakte Ansichten mit Bereichen und Regieseiten; keine Scrollflächen im Hauptfenster.
- Audiodauer nach der Erzeugung anzeigen; Wiedergabe pausieren und an derselben Stelle fortsetzen.
- Vor einer erneuten Erzeugung Credits-Verbrauch bestätigen; bisherige Aufnahmen bleiben gespeichert und bei Fehlern weiter nutzbar.
- MP3-Exporte automatisch auf 89 dB nach dem MP3Gain-/ReplayGain-Verfahren ausrichten, mit Schutz vor Übersteuerung. Das Pegelwerkzeug wird mitgeliefert.
- Eleven v4, Eleven v4 Turbo und Eleven v3 auswählen.
- Bis zu 10.000 Zeichen mit **Ausdrucksvoll** (v4), 5.000 mit **Kreativ** (v3) und derzeit 3.000 mit **Schnell** verarbeiten. Ein Modellwechsel erhält den vollständigen Text.
- **Beitrag zusammenstellen** öffnet einen eigenen Bereich innerhalb von SprecherAI: Intro, Nachrichten, Wetter, Verkehr und Outro frei anordnen, einzeln bearbeiten und gemeinsam exportieren.
- Jingles als MP3, WAV oder FLAC einmal importieren und dauerhaft aus der lokalen Bibliothek wiederverwenden. Die Originaldateien bleiben unverändert; Export und Wiederverwendung verbrauchen keine ElevenLabs-Credits.
- Schnittgrenzen, Pegel und Übergänge je Teil einstellen; Lautstärke automatisch angleichen und den gesamten Beitrag vorhören.
- Deutsche Regie-Buttons fügen englische Tags direkt an der Cursorposition ein.
- Stimmeinstellungen lokal speichern; Exporte nach `C:\ProgramData\SprecherAI\output`.
- Keine lokalen Sprachmodelle, Engine-Worker, Python- oder CUDA-Laufzeiten.

*Das Starter-Release 1.0 enthält auch das Beitragsfenster, die Jingle-Bibliothek und die erweiterten Textgrenzen.*

![Separates Beitragsfenster mit Intro, Nachrichten und Outro](docs/screenshots/sprecherai-beitrag.png)

## Voraussetzungen und Installation

Voraussetzungen sind Windows x64 sowie für Spracherzeugung ein ElevenLabs-Konto
mit API-Schlüssel, Internetzugriff und ausreichendem Nutzungskontingent.
Die .NET-Laufzeit und das MP3-Pegelwerkzeug sind enthalten; ein SDK ist zur Nutzung
nicht nötig. Das Setup benötigt Administratorrechte.

1. Den [Installer für Version 1.0 herunterladen](https://github.com/PolaroidK/Windows-Programme/releases/download/sprecherai/v1.0/SprecherAI-1.0-Setup.exe). Das private Repository erfordert eine GitHub-Anmeldung mit Zugriffsberechtigung. Alternativ lässt sich der Installer lokal nach der Entwicklungsanleitung bauen.
2. Setup ausführen. Es installiert nach `%ProgramFiles%\SprecherAI` und legt einen Startmenü-Eintrag an.
3. SprecherAI über das Startmenü öffnen und einen persönlichen ElevenLabs-API-Schlüssel hinterlegen.

Versionshinweise stehen im [Änderungsprotokoll](CHANGELOG.md).

## Erste Schritte

1. API-Schlüssel einfügen und **Schlüssel speichern** wählen. Windows schützt ihn im Anmeldeinformationsspeicher.
2. Links einen Einsatzbereich im Dropdown wählen und daneben nach dem Namen suchen. Die Stimmen sind alphabetisch sortiert. Eine Stimme auswählen; vorhandene Stimmproben lassen sich ohne Erzeugung und ohne Credits anhören.
3. Modell und Stimmsteuerung festlegen. Für Audio-Tags Eleven v4, v4 Turbo oder v3 wählen.
4. Text eingeben. Eine deutsche Regie-Schaltfläche setzt das englische Audio-Tag an der Cursor- oder Auswahlposition ein.
5. **Sprache erzeugen** wählen, anhören und exportieren.

Audio-Tags werden mit dem Text an ElevenLabs übertragen. Die Erzeugung benötigt Internetzugriff und wird gemäß dem Konto abgerechnet. Verfügbare Stimmen und Modelle richten sich nach Konto und Angebot des Dienstes.

Für einen zusammengesetzten Beitrag oben **Beitrag zusammenstellen** öffnen. Unter **Jingle-Bibliothek** Dateien importieren und zum Ablauf hinzufügen. **Sprachbeitrag hinzufügen** legt einen Teil mit eigenem Text, eigener Stimme und Modell an; **Aktuelle Aufnahme** übernimmt die Aufnahme des Hauptfensters. Nach dem Anordnen Übergänge einstellen, den Beitrag vorhören und exportieren. **Speichern** erhält den Ablauf für spätere Sendungen. Die ausführliche Bedienung steht in der [Kurzanleitung](docs/ANLEITUNG.txt).

**Singen (experimentell)** fügt `[sings]` ein. Das Ergebnis hängt von Stimme und Kontext ab; feste Melodien oder musikalische Begleitung werden nicht garantiert. Fertige Jingles können unabhängig davon importiert werden.

## Konfiguration und Daten

Anwendungsdaten und Exporte liegen unter `C:\ProgramData\SprecherAI`. Die öffentlichen Stimmenmetadaten liegen lokal in `cache\voices-de-v1.json`; der Katalog enthält keinen API-Schlüssel. Der API-Schlüssel liegt geschützt im Windows-Anmeldeinformationsspeicher und wird nicht in Projekt- oder Installerdateien geschrieben. Text, Stimme und Regie-Tags werden nur für ausdrücklich gestartete Erzeugungen an ElevenLabs gesendet. Projekte und Exporte bleiben lokal.

Favoriten und Kommentare liegen getrennt in `C:\ProgramData\SprecherAI\voice-favorites.json`. Die Kommentare bleiben lokal und werden weder an ElevenLabs übertragen noch veröffentlicht.

Die Jingle-Bibliothek liegt unter `C:\ProgramData\SprecherAI\media-library`, Beitragsprojekte unter `projects\contributions`. Beim Import legt SprecherAI eine eigene Kopie an; auch nach dem Verschieben des Originals bleibt sie verwendbar. Projektdateien speichern Text, Stimme, Modelleinstellungen, Medienkennungen, Schnitte und Übergänge. Das Entfernen eines Beitragsteils löscht keine Aufnahme. Temporäre Mischungen liegen unter `cache\contributions` und werden nach der Verwendung bereinigt; verwaiste Renderdateien werden beim nächsten Rendern nach einem Tag entfernt.

Das Setup entfernt beim Produktwechsel frühere lokale Modellgewichte aus `C:\ProgramData\SprecherAI\models` sowie alte Engine-Dateien. Projekte und Exporte bleiben erhalten.

## Entwicklung

Voraussetzungen sind Windows x64, Git, PowerShell 7 und das in
`project/sprecherai/global.json` festgelegte .NET-10-SDK. NuGet und die dokumentierten
Werkzeugdownloads müssen erreichbar sein. Das Monorepository liegt privat auf GitHub vor.

```powershell
cd Windows-Programme
pwsh -NoProfile -File project/sprecherai/tools/prepare-inno.ps1
pwsh -NoProfile -File project/sprecherai/tools/build.ps1 -SkipDesktopExport -InnoCompiler "$PWD/build/sprecherai/tools/InnoCompiler-7.1.0/ISCC.exe"
```

Der lokale Release-Build erzeugt `build/sprecherai/delivery/SprecherAI-1.0-Setup.exe` ohne Installation
oder Veröffentlichung. Er benötigt keine privaten Signierschlüssel, API-Schlüssel
oder Maintainer-Secrets; der gegenwärtige Installer ist nicht Authenticode-signiert.
Temporäre Ausgaben liegen unter `build/sprecherai/`. Restore, Tests, Entwicklungsstart,
isolierte UI-Prüfungen, Paketinhalt und Fork-Konfiguration stehen in der
[Build- und Entwicklungsanleitung](docs/ENTWICKLUNG.md).

## Hilfe und Mitwirken

- [Bedienungsanleitung, Daten und Fehlerhilfe](docs/ANLEITUNG.txt)
- [Dienst- und Modellübersicht](docs/MODELLE.md)
- [Änderungen](CHANGELOG.md)
- Fehler und Beiträge mit dem Verantwortlichen abstimmen: Version, reproduzierbare Schritte und bereinigte Diagnoseinformationen nennen; keine API-Schlüssel oder persönlichen Texte veröffentlichen.

Codebeiträge beachten den [Agenteneinstieg](../../AGENTS.md) und führen die passenden
lokalen Prüfungen aus. ElevenLabs-Live-Aufrufe sind kein Bestandteil der Routineprüfungen.

## Lizenz und Verantwortliche

Das Repository wird unter [PolaroidK](https://github.com/PolaroidK) verwaltet;
das Setup nennt `BerlinAlexK93` als Herausgeber. Eine allgemeine Quellcode-Lizenz
ist im Repository nicht festgelegt. Vorhandene [Installationshinweise](docs/INSTALL-LICENSE.txt)
und [Drittanbieterhinweise](THIRD_PARTY_NOTICES.md) bleiben erhalten.
Für ElevenLabs gelten die Bedingungen und Tarife des eigenen Kontos.
