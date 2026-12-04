# Änderungen

## Version 1.1 – 4. Dezember 2026

- Herausgeber Solvex und Kennung `de.solvex.sprecherai`: Installation unter `Programme\Solvex\SprecherAI`, Daten unter `ProgramData\de.solvex.sprecherai`, API-Schlüssel im Anmeldeinformationsspeicher unter `de.solvex.sprecherai`, User-Agent `de.solvex.sprecherai/<Version>`.
- Übernahme beim ersten Start: Der bisherige Datenordner `ProgramData\SprecherAI` und der Schlüssel `SprecherAI:ElevenLabs` werden übernommen und danach entfernt; das Setup entfernt eine Installation unter `Programme\SprecherAI`.
- Bereichsdokumentation, Lizenzhinweise und Prüfabläufe an den gemeinsamen Standard angepasst.

## Version 1.0 – 1. Dezember 2026

- Modellabhängige Textgrenzen: 10.000 Zeichen für Eleven v4, 5.000 für v3 und weiterhin 3.000 für v4 Turbo. Überlange Texte bleiben vollständig erhalten; die Gesangs-Regie ist als experimentell gekennzeichnet.
- Separates Beitragsfenster im Hauptprogramm mit frei sortierbaren Teilen, dauerhaft wiederverwendbarer lokaler Jingle-Bibliothek und Import von MP3, WAV und FLAC.
- Beiträge mit eigenen Texten, Stimmen und Modelleinstellungen pro Teil speichern, wieder öffnen und gezielt neu erzeugen. Frühere Aufnahmen und Originaldateien bleiben erhalten.
- Lokale Audiomontage mit Schnittgrenzen, Lautstärkeausgleich, Pegelkorrektur, Pausen und Überblendungen. Gemeinsame Vorschau und bytegleicher Export als MP3, WAV oder FLAC; MP3 weiterhin mit ReplayGain 89 dB und zusätzlichem Spitzenpegel-Schutz für die Montage.

- MP3-Export mit festem ReplayGain-Zielwert von 89 dB und Übersteuerungsschutz. MP3Gain-kompatibles Pegelwerkzeug wird ohne separate Installation mitgeliefert; Originalaufnahmen und vorhandene Exporte bleiben bei Fehlern erhalten.
- Lokale Favoriten mit Stern, kurzen Kommentaren beim Darüberfahren und kombinierbarem Favoritenfilter.
- Flexible Fensteraufteilung ohne Hauptfenster-Scrollflächen; kompakte Regieauswahl zum Blättern und direkte Gesamtauswahl bei ausreichend Platz.
- Größenprüfungen von 512 × 384 bis 1920 × 1080 mit synthetischen Profilen in CI.

- Tatsächliche Audiodauer nach der Erzeugung anzeigen; Wiedergabe ohne Neuladen pausieren und fortsetzen.
- Erneute Erzeugung mit einer standardmäßig verneinten Credits-Rückfrage absichern; Doppelklicks verhindern zusätzliche Anfragen.
- Neue Aufnahmen in eindeutigen Dateien speichern. Vorherige Aufnahme und Dauer bei Fehlern erhalten; optionale Dauerermittlung darf fertige Aufnahmen nicht verwerfen.

- Mehrsprachige Stimmen der deutschen API-Suche vollständig übernehmen, statt sie wegen einer anderen Hauptsprache auszusortieren; nach Möglichkeit die deutsche Hörprobe verwenden.
- Öffentliche Stimmenmetadaten und Ladefortschritt atomar lokal speichern. Vollständige Kataloge beim Neustart ohne Netzabfrage nutzen; Teildownloads fortsetzen.
- Einsatzbereiche für Filter und Namenszusätze gemeinsam ermitteln, einschließlich API-Metadaten, deutscher Beschreibungen und nachgeladener Stimmen.

- Vollständigen deutschen Stimmenkatalog automatisch laden und alphabetisch sortieren.
- Einsatzbereiche im Dropdown mit einer danebenliegenden Namenssuche kombinieren.
- Laden abbrechen und nach Abbruch oder Fehler fortsetzen; vorhandene Stimmen bleiben nutzbar.
- Stimmen ohne Hörprobe ebenfalls anzeigen.

- Spracherzeugung auf ElevenLabs-API umgestellt.
- Lokale Engines, Modelle, Python-, CUDA- und Worker-Laufzeiten aus App und Paketierung entfernt.
- API-Schlüssel im Windows-Anmeldeinformationsspeicher.
- Stimmen suchen, Modelle wählen, Vorschau abspielen und MP3/WAV/FLAC exportieren.
- Deutsche Regie-Schaltflächen für Audio-Tags direkt am Textcursor.
- Projekte und Exporte bleiben bei Aktualisierungen erhalten; alte Modellgewichte werden entfernt.

## Version 1.0 – 14. November 2026 – Starter-Stand

- Standard 7 vollständig in `agent-rules.json` übernommen und den AGENTS.md-Verweis angepasst; gültige Projektregeln erhalten.
- README, lokalen Release-Weg, sichere Prüfungen und Fork-Konfiguration aktualisiert. Historische Starter-Aufträge von aktuellen Freigaben getrennt.
- SDK-Auswahl, CI-Regelprüfung, Versionsabgleich und Artefaktbereinigung samt Tests nachgeführt; laufende Übergaben und erneute Laufversuche geschützt.
- Relative Aufnahmepfade an den PowerShell-Arbeitsordner gebunden; SDK-Auswahl auch bei externem Aufruf erhalten.
- Installerprüfung auf gehostete Runner begrenzt, lokale Aufnahme-Ersetzungen über den Papierkorb bereinigt. Produktversion bleibt 1.0; sämtliche Änderungen werden auf ausdrücklichen Auftrag als einzelner Starter-Commit mit v1.0 veröffentlicht.
