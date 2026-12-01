SprecherAI 1.0 – Starter-Vorabversion

SprecherAI erzeugt Sprache über ElevenLabs. Stimmen werden aus der ElevenLabs-Stimmenbibliothek geladen; der API-Schlüssel wird durch den Windows-Anmeldeinformationsspeicher geschützt. Deutsche Regie-Buttons fügen Audio-Tags an der Cursorposition ein. Das Setup enthält keine lokalen Engines, Sprachmodelle, Python- oder CUDA-Laufzeiten.

Die Anwendung ist für die neue API-Architektur gebaut. Eine echte Spracherzeugung muss mit einem eigenen API-Schlüssel und ElevenLabs-Konto verifiziert werden.

Ausdrucksvoll (Eleven v4) verarbeitet bis zu 10.000 Zeichen, Kreativ (v3) bis zu 5.000 und Schnell (v4 Turbo) derzeit bis zu 3.000. Regie-Tags zählen mit. Überlange Texte bleiben vollständig erhalten; ein Modellwechsel schneidet nichts ab. Die Gesangs-Regie [sings] ist experimentell und garantiert keine feste Melodie.

**Beitrag zusammenstellen** öffnet einen eigenen Bereich innerhalb von SprecherAI. Intro, Nachrichten, Wetter, Verkehr und Outro lassen sich frei anordnen und gemeinsam als MP3, WAV oder FLAC exportieren. Vorhandene Jingles können unabhängig von ihrer Herkunft importiert werden. Eigene lokale Bibliothekskopien bleiben dauerhaft wiederverwendbar; Originaldateien und frühere Aufnahmen bleiben erhalten. Jeder erzeugte Teil behält Text, Stimme und Modelleinstellungen. Eine Neuerzeugung betrifft nur den ausdrücklich gewählten Teil und verlangt bei vorhandener Aufnahme erneut die Credits-Bestätigung.

Schnittgrenzen, Pegelkorrektur, direkte Übergänge, Pausen und Überblendungen lassen sich pro Teil einstellen. Die Montage gleicht zunächst auf −18 LUFS an und schützt den Gesamtpegel vor Übersteuerung. MP3 erhält weiterhin ReplayGain 89 dB; Spitzen können einen geringeren Pegel erfordern. Vorschau und Export verwenden dieselbe fertige Datei. Import, Wiederverwendung, Zusammenführung und Export laufen lokal ohne ElevenLabs-Credits. Beiträge einschließlich Ausgabeformat lassen sich speichern und wieder öffnen.

Die Windows-CI prüft Installation, Offline-Start, Aktualisierung und Deinstallation in einem frischen Runner; der Releaseworkflow für Version 1.0 wurde erfolgreich ausgeführt. Projekte, Exporte, Jingles, Bibliotheksindex und Beitragsdateien müssen dabei bytegleich erhalten bleiben. Der Release-Job ist an die erfolgreiche Windows-Prüfung gebunden. Der lokale Export vergleicht den Download mit dem GitHub-Asset-Digest.

Der deutsche Stimmenkatalog wird automatisch vollständig geladen und alphabetisch angezeigt, einschließlich mehrsprachiger Stimmen mit anderer Hauptsprache. Das Dropdown für Geschichten, Podcasts, Nachrichten und weitere Einsatzbereiche steht direkt neben der Namenssuche. Erkannte Einsatzbereiche werden automatisch am Namen angezeigt. Beide Filter lassen sich kombinieren; nach einem Abbruch oder Ladefehler kann das Laden fortgesetzt werden. Auch Stimmen ohne Hörprobe bleiben sichtbar. Vorhandene Stimmproben werden ohne Spracherzeugung und ohne Credits abgespielt.

Der Katalog bleibt lokal gespeichert. Beim nächsten Start wird ein vollständiger Katalog ohne Netzabfrage genutzt; ein unvollständiger Download wird fortgesetzt. Nur **Aktualisieren** lädt einen vollständigen Katalog erneut. Eine fehlgeschlagene Aktualisierung überschreibt keinen zuvor vollständig gespeicherten Katalog.

Nach der Erzeugung wird die tatsächliche Audiodauer angezeigt. Die Wiedergabe lässt sich pausieren und an derselben Stelle fortsetzen. Vor einer erneuten Erzeugung erscheint eine Rückfrage zum erneuten Credits-Verbrauch. Bisherige Aufnahmen bleiben gespeichert; eine fehlgeschlagene Neuerzeugung oder Dauerermittlung verwirft keine vorhandene Aufnahme.

Stimmen lassen sich mit einem Stern als Favoriten markieren. Kurze, ausschließlich lokal gespeicherte Kommentare erscheinen beim Darüberfahren. Favoritenfilter, Einsatzbereich und Namenssuche lassen sich kombinieren.

Das Hauptfenster passt seine Aufteilung der verfügbaren Fläche an und erzeugt keine Scrollflächen. Große Ansichten zeigen die Regieanweisungen direkt; kompakte Ansichten blättern durch die Anweisungen. Stimmenlisten und Textfelder dürfen weiterhin scrollen.

MP3-Exporte werden automatisch auf den MP3Gain-/ReplayGain-Zielwert von 89 dB angepasst. Das benötigte Pegelwerkzeug wird mitgeliefert; eine separate Installation ist nicht erforderlich. Die Anpassung wirkt direkt in der exportierten MP3, ohne erneute MP3-Kodierung oder zusätzlichen Credits-Verbrauch. Originalaufnahmen bleiben unverändert. MP3-Pegelstufen und der Schutz vor Übersteuerung können zu Abweichungen vom Zielwert führen; bei hohen Spitzen bleibt das Ergebnis leiser. WAV- und FLAC-Exporte behalten ihren bisherigen Pegel.

Repository-Pflege vom 14. November 2026: vollständiger lokaler Standard 7, eindeutiger AGENTS.md-Verweis auf agent-rules.json, aktueller Einrichtungs-/Release-Weg und geprüfte Artefaktbereinigung. Relative Offscreen-Aufnahmepfade und der Schutz lokaler Installationen sind nachgeführt. Produktversion bleibt 1.0.
