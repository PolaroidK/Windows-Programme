# Dateitypen und Vorschauen

**Import ist endungsunabhängig.** Jede reguläre Datei kann als unverändertes Original archiviert werden, einschließlich neuer Dateitypen und Dateien ohne Endung. Der Import konvertiert nichts. Große Dateien sind lokal möglich; neue oder geänderte Dateien über 100 MiB blockieren die GitHub-Sicherung vor dem Commit, damit kein nicht übertragbarer Verlauf entsteht. AblageLotse richtet kein Git LFS automatisch ein und benötigt für solche Dateien eine gesonderte Ablageentscheidung.

| Gruppe | Beispiele | Interne Unterstützung |
| --- | --- | --- |
| Markdown und Text | `.md`, `.markdown`, `.txt`, `.rst`, `.adoc`, `.nfo` | Textauszug; Markdown wird nicht als aktiver Inhalt ausgeführt |
| Daten und Konfiguration | `.json`, `.jsonl`, `.xml`, `.yaml`, `.yml`, `.toml`, `.ini`, `.cfg`, `.csv`, `.tsv`, `.sql` | Textauszug; Originalformat bleibt erhalten |
| Quellcode und Web | `.cs`, `.js`, `.ts`, `.py`, `.ps1`, `.java`, `.kt`, `.cpp`, `.rs`, `.go`, `.html`, `.css`, `.svg` | Quelltextvorschau ohne Ausführung, auch für HTML und SVG |
| PDF | `.pdf` | Textauszug aus bis zu 20 Seiten; vollständige Anzeige extern; kein OCR |
| Word | `.docx`, `.docm`, `.dotx`, `.dotm` | Begrenzter Textauszug ohne Makroausführung |
| Excel | `.xlsx`, `.xlsm`, `.xltx` | Text, gemeinsame Zeichenketten und gespeicherte Zellwerte; keine Berechnung oder Tabellenlayout-Vorschau |
| PowerPoint | `.pptx`, `.pptm`, `.potx` | Textauszug aus Folien |
| OpenDocument | `.odt`, `.ods`, `.odp`, `.ott`, `.ots`, `.otp` | Textauszug aus dem Dokumentpaket |
| E-Books | `.epub` | Textauszug aus XML-konformen HTML-/XHTML-Kapiteln |
| Rich Text | `.rtf` | Textauszug über WPF im begrenzten Vorschauprozess |
| Rasterbilder | `.jpg`, `.jpeg`, `.png`, `.bmp`, `.gif`, `.tif`, `.tiff`, `.ico` | Verkleinerte Bildvorschau mit Windows-WPF-Decodern; bei GIF und TIFF keine vollständige Animations-/Mehrseitenanzeige |
| Weitere Bildformate | `.webp`, `.avif`, `.heic`, `.heif`, `.raw`, `.dng`, `.psd`, `.xcf` | Archivierung, Typanzeige und Öffnen über die Windows-Dateizuordnung; keine zugesicherte interne Bildvorschau |
| Audio und Video | `.mp3`, `.wav`, `.flac`, `.ogg`, `.opus`, `.m4a`, `.mp4`, `.mkv`, `.mov`, `.avi`, `.webm` | Archivierung und externe Wiedergabe; keine interne Medienwiedergabe |
| Archivdateien | `.zip`, `.7z`, `.rar`, `.tar`, `.gz`, `.bz2`, `.xz`, `.tgz`, `.lz` | Begrenzte Inhaltsliste, soweit SharpCompress das konkrete Format unterstützt; kein Entpacken und keine Ausführung |
| E-Mail, Kalender und Kontakte | `.eml`, `.ics`, `.vcf` | Begrenzter Rohtext; keine vollständige MIME-/Anlagenvorschau |
| Alte Office- und Spezialformate | `.doc`, `.xls`, `.ppt`, `.msg`, CAD, Datenbanken, Installationsdateien | Original archivieren und extern öffnen; gegebenenfalls generischer Textauszug bei tatsächlich textbasiertem Inhalt |
| Unbekannte Endung oder keine Endung | beliebig | Begrenzte Texterkennung anhand der Bytes, andernfalls Metadaten und externes Öffnen |

Für externe Programme müssen die passenden Windows-Dateizuordnungen und Anwendungen vorhanden sein. Ausführbare Dateien und Skripte erhalten vor dem Öffnen eine zusätzliche bewusste Bestätigung.

## Grenzen

- Interne Dokumentvorschauen sind auf Dateien bis 32 MB begrenzt. Text wird auf 120.000 Zeichen gekürzt; normale Textdateien werden zunächst bis 512 KB gelesen. UTF-8, UTF-16 mit BOM und Windows-1252 werden berücksichtigt.
- Dokumentpakete verarbeiten begrenzte Einträge mit XML-Längen- und Dekompressionsbudgets; DTDs und externe XML-Ressourcen sind gesperrt. ZIP-Bomben werden nicht vollständig entpackt.
- Die Dokumentauswertung läuft in einem separaten Prozess mit zwölf Sekunden Zeitlimit je Dokument. Beschädigte, verschlüsselte oder nicht auswertbare Dateien erhalten eine verständliche Rückmeldung.
- Dateinamen und Metadaten sind für Suche und Sortierung ausreichend. Inhalte werden für eine Vorschau auf Wunsch und bei unklaren Importen für begrenzte Handbuchhinweise gelesen. Als vertraulich erkannte Dateien werden nicht automatisch inhaltlich ausgewertet.
- Die Sortierung ist regelbasiert. Es gibt keinen externen KI-Dienst und keine Übermittlung von Dokumentinhalten an solche Dienste.
- Eine Dateiendung ist ein Format-Hinweis, keine Garantie für Inhalt, Lesbarkeit oder Verwendungszweck.

Neue native Inhaltsleser lassen sich in `ContentReader` ergänzen, ohne die Ablage vorhandener Dateien zu verändern. Eigene fachliche Regeln sind über die Oberfläche erweiterbar.
