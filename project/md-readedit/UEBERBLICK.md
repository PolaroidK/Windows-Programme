<p align="center"><img src="src/MDReadEdit/Assets/md-readedit.png" width="120" alt="MD ReadEdit-Symbol"></p>

# MD ReadEdit

[Zurück zur Übersicht aller Windows-Programme](../../README.md)

![Windows](https://img.shields.io/badge/Platform-Windows-0078D6?logo=windows&logoColor=white) ![C# / .NET 10](https://img.shields.io/badge/C%23%20%2F%20.NET%2010-512BD4?logo=dotnet&logoColor=white) ![WPF](https://img.shields.io/badge/UI-WPF-512BD4?logo=windows&logoColor=white)


**MD ReadEdit** ist eine Windows-App zum Lesen und Bearbeiten von Markdown-Dateien. Sie startet in einer formatierten Leseansicht; mit **Strg+E** wechselst du direkt in den Editor.

[![CI](https://github.com/PolaroidK/Windows-Programme/actions/workflows/md-readedit-check.yml/badge.svg)](https://github.com/PolaroidK/Windows-Programme/actions/workflows/md-readedit-check.yml)

Die folgenden JSON-Verbesserungen und die JSON-Vorschau zeigen den noch nicht veröffentlichten Entwicklungsstand. Der herunterladbare Installer 1.0 enthält diese Änderungen noch nicht.

## Vorschau

[Aufnahmeweg](docs/VORSCHAU.md)

<p align="center"><img src="docs/screenshots/md-readedit-leseansicht.png" alt="Die MD-ReadEdit-Leseansicht zeigt eine synthetische Markdown-Beispielnotiz mit Aufgabenliste und Tabelle." width="640"></p>

<p align="center"><img src="docs/screenshots/md-readedit-json.png" alt="JSON-Leseansicht mit synthetischem Titel, Feldern und einer geöffneten Liste" width="640"></p>

**Version 1.1**

## Funktionen

MD ReadEdit ist noch nicht vollständig ausgereift. Insbesondere die JSON-Ansicht und -Bearbeitung sowie weitere Funktionen können Einschränkungen oder Fehler enthalten; die vorhandenen automatisierten Prüfungen decken nur ausgewählte Fälle ab. Wichtige Dateien vor der Bearbeitung sichern.

- Markdown-Dateien öffnen, neu erstellen, speichern und unter einem neuen Namen speichern
- JSON-Dateien als gegliederte Leseansicht mit lesbaren Überschriften, auf- und zuklappbaren Abschnitten und Listen lesen; tiefere Abschnitte starten geschlossen und Markdown-Links im Text öffnen sich erst nach einem Klick. Bekannte Feldnamen erscheinen auf Deutsch mit Umlauten; ursprüngliche Schlüssel sind beim Darüberfahren sichtbar. Nicht erkannte Schlüssel werden nicht geraten. Der Editor hebt JSON farblich hervor
- JSON auf ausdrücklichen Klick formatieren und die Formatierung mit **Strg+Z** rückgängig machen; ungültiger Quelltext bleibt erhalten
- Dateien per Drag-and-drop öffnen; `.md`-, `.markdown`- und `.json`-Dateien lassen sich über „Öffnen mit“ starten
- Mehrere Dokumente in Tabs öffnen und per Ziehen neu sortieren; lokale Markdown-, JSON- und Textverweise wechseln zum passenden Tab oder öffnen einen neuen
- Diskettensymbol im Tab: rot bei ungespeicherten Änderungen, blau nach dem Speichern
- Geöffnete Datei mit **Neu laden** oder **Strg+R** vom Datenträger aktualisieren
- Helles und dunkles Design umschalten; **Strg+T** wechselt das Design
- Formatierte Leseansicht mit Überschriften, Listen, Aufgabenlisten, Tabellen, Links und Codeblöcken
- Zwischen Lesen und Bearbeiten mit **Strg+E** wechseln
- Formatierungsleiste für Überschriften, Textauszeichnung, Links, Bilder, Listen, Zitate, Tabellen, Inline-Code und Codeblöcke; Tabellen lassen sich mit frei gewählter Spalten- und Datenzeilenanzahl einfügen
- Zeilennummern im Editor; sie erscheinen nicht in der Reader-Ansicht
- Fortsetzung von Aufzählungen, Aufgabenlisten, Nummerierungen und Zitaten mit **Eingabe**
- Text suchen und ersetzen
- Ungespeicherte Änderungen werden markiert und vor dem Verwerfen abgefragt
- Startmenü-Verknüpfung und Installation unter `C:\Program Files\Solvex\MD ReadEdit`

## Voraussetzungen und Installation

Ab Version 1.1 ist der Installer eine MSI (`MDReadEdit-<Version>.msi`). Sie richtet MD ReadEdit fest unter `C:\Program Files\Solvex\MD ReadEdit` ein und benötigt dafür Administratorrechte. Hersteller ist Solvex; eine Installation unter dem bis Version 1.0 verwendeten Ordner `C:\Program Files\MD ReadEdit` entfernt die MSI dabei selbst.

[Installer für Version 1.0 herunterladen](https://github.com/PolaroidK/Windows-Programme/releases/download/md-readedit/v1.0/MDReadEdit-1.0-Setup.exe); das private Repository erfordert eine GitHub-Anmeldung mit Zugriffsberechtigung. Der Installer lässt sich auch lokal bauen. Starte die heruntergeladene Datei und bestätige die Administratorabfrage. Der Installer ergänzt „Öffnen mit“ für Markdown und JSON; die bestehende Standard-App bleibt erhalten. Ab der nächsten Version heißen die Dateitypkennungen `de.solvex.mdreadedit.markdown` und `de.solvex.mdreadedit.json`; war MD ReadEdit bereits als Standard-App gewählt, funktioniert diese Wahl weiter. Windows kann nach dem Update einmalig nachfragen, mit welcher App Markdown- oder JSON-Dateien geöffnet werden sollen. Bei erneuter Installation und Deinstallation bleiben deine Dokumente und Einstellungen erhalten.

Die Leseansicht nutzt die **Microsoft Edge WebView2 Runtime**. Der Installer richtet sie bei Bedarf automatisch ein. Dafür benötigt der Computer während der Installation eine Internetverbindung; bereits vorhandene Installationen werden weiterverwendet.

## Erste Schritte

- **Strg+O**: Markdown-Datei öffnen
- **Strg+N**: neues Dokument
- **Strg+E**: zwischen Leseansicht und Editor wechseln
- **Strg+S**: speichern
- **Strg+R**: aktive Datei vom Datenträger neu laden
- **Strg+T**: helles und dunkles Design umschalten
- **Strg+Umschalt+S**: speichern unter
- **Strg+F**: Suche und Ersetzen öffnen
- **Strg+B**: ausgewählten Text fett markieren
- **Strg+I**: ausgewählten Text kursiv markieren
- **Strg+K**: Link einfügen
- **Strg+Umschalt+X**: Text durchstreichen
- **Strg+Umschalt+C**: Codeblock einfügen
- Dateien können auf das Programmfenster gezogen werden
- **Strg+1**: Leseansicht
- **Strg+2**: Editor
- JSON-Dateien werden im Reader strukturiert dargestellt; den ursprünglichen JSON-Quelltext kannst du dort zusätzlich aufklappen.
- Ein Klick auf einen lokalen JSON-Link öffnet die Datei direkt in MD ReadEdit. Beispielsweise öffnet ein Markdown-Link mit dem Ziel `Daten.json` die gleichnamige JSON-Datei im selben Ordner wie das Markdown-Dokument.

## Konfiguration und Daten

Dokumente bleiben an ihrem gewählten Speicherort. Einstellungen und WebView2-Profildaten liegen unter `%LOCALAPPDATA%\de.solvex.mdreadedit` (technische Kennung `de.solvex.mdreadedit`); der bisherige Ordner `%LOCALAPPDATA%\MD ReadEdit` wird beim ersten Start übernommen und danach entfernt; das Design wird lokal gespeichert. Die App verwendet keinen eigenen Cloud-Dienst. Externe Markdown-Bilder, beispielsweise Badges, werden über HTTP/HTTPS geladen und kontaktieren damit deren Anbieter. Lokale relative Bilder werden aus dem Dokumentverzeichnis aufgelöst; automatische Zugriffe auf Netzwerkfreigaben sind gesperrt.

Skripte, Frames, automatische Downloads und Browserberechtigungen sind deaktiviert. Web-/Mail-Links sowie ausgewählte passive Dateitypen öffnen sich nur nach einer Nutzeraktion extern. Ausführbare Dateien und unbekannte lokale Linktypen bleiben gesperrt. Lokale Markdown-, JSON- und Textlinks öffnen sich in Tabs. Das ist keine Zusicherung, dass jedes fremde Dokument ungefährlich ist.

Beim Speichern wird zuerst eine vollständige Transaktionsdatei im selben Verzeichnis geschrieben. UTF-8-/UTF-16-Kodierungen und vorhandene BOMs bleiben erhalten. Erkannte externe Änderungen verhindern das Überschreiben; verwende dann **Neu laden** oder **Speichern unter**. Die Prüfung ersetzt keine gemeinsame Dateisperre gegenüber parallel schreibenden Programmen. Große Dokumente und lokale Bilder werden derzeit synchron verarbeitet; die Oberfläche kann dabei kurz warten.

## Entwicklung

Der vollständige Build- und Prüfweg steht in der [Entwicklungsanleitung](docs/ENTWICKLUNG.md).

## Hilfe und Mitwirken

Stimme Fehler und Verbesserungsvorschläge mit dem Verantwortlichen ab. Beschreibe Reproduktion, erwartetes Verhalten und Umgebung mit synthetischen Beispieldaten. Führe vor Beiträgen die lokalen Prüfungen aus.

## Lizenz und Verantwortliche

Die Verantwortlichkeit für den neuen Bereich wird mit dem Maintainer des Monorepositories abgestimmt. Die eigene Projektlizenz ist noch nicht festgelegt. Die [Fremdkomponenten und ihre Lizenztexte](THIRD_PARTY_NOTICES.md) werden getrennt davon gepflegt und mit dem Programm ausgeliefert.
