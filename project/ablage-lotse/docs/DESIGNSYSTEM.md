# Lotse UI

Bestätigter Entwurf vom 10.11.2026: Tintenblau, Papierweiß und Kupfer. Grün, Mint und Petrol sind ausgeschlossen. Nach der ausdrücklichen Klarstellung vom 11.11.2026 bleiben Suche mit dem Abgleich, Importaktionen und Dateiliste drei getrennte, getönte Glasflächen. Das Archivmotiv bleibt durch alle drei Flächen erkennbar, auch durch Listenhintergrund, Dateizeilen und Spaltenkopf. Die Glasflächen besitzen exakt gleiche Außenkanten; „Abgleichen“ steht genau über „Ordner wählen“. Die dunkle Glasdarstellung ist die bevorzugte Hauptansicht, Hell bleibt auswählbar. Die Listenhöhe wächst mit dem Inhalt bis zum verfügbaren Platz; danach scrollt nur die Liste. Dateidetails bleiben kompakt.

| Rolle | Hell | Dunkel |
| --- | --- | --- |
| Grundfläche | `#EEE7DD` | `#142039` |
| Inhaltsflächen | `#FFFDF9` | `#202C43` |
| Text | `#101C2D` | `#F2F4F8` |
| Ergänzende Texte | `#152238` | `#BDC6D5` |
| Linien | `#DCD4CA` | `#414D64` |
| Kupfer / Hauptaktion | `#96562E` | `#E0AC75` |
| Text auf Hauptaktion | `#FFFFFF` | `#17233A` |
| Dezente Hervorhebung | `#F0E3D4` | `#3B302B` |

Segoe UI, Grundgröße 14 DIP, Titel 22–24 DIP. Abstände überwiegend 8, 12, 16 und 22 DIP. Ecken 8–10 DIP. Dateizeilen sind 40 DIP hoch; Suchtreffer nutzen darin eine zweite Zeile für den passenden Textauszug. Tastaturfokus erhält einen sichtbaren Rahmen. Suchfeld, Auswahlfelder und Aktionen haben verständliche Namen für Hilfstechniken. Die Oberfläche skaliert über WPF mit der Windows-Anzeigeskalierung; Mindestfenstergröße 980 × 650 DIP.

Hell und Dunkel können ausdrücklich gewählt oder der Windows-Einstellung überlassen werden. Das eigene App-Icon ist eine plastisch gestaltete Archivbox mit kupferfarbenem Kompass und Papierregistern. Es wurde als Rasterbild mit transparentem Hintergrund gestaltet; einfache Vektorsymbole entsprechen nicht dem gewünschten Stil. Windows-Icon, Programmkopf und Installer verwenden dasselbe Motiv. [Motiv und Entwurfsvorgabe](ICON.md) sind dokumentiert. Das Archivfoto wurde für diesen Entwurf generiert und lokal als JPEG eingebunden. Die Anwendung lädt keine externen Schriftarten, Bilder oder Designelemente nach.

![Dunkles Farbschema mit synthetischem Archiv](screenshots/ablagelotse-dark.png)

Die [dunkle Übersicht](screenshots/ablagelotse-overview.png) zeigt die drei getrennten Glasflächen und die durchlaufende Fotografie. Alle Bereiche verwenden denselben Außenabstand und dieselbe Innenpolsterung. Die Schaltflächenspalten beider Werkzeugleisten teilen ihre Breiten. Der Zähler liegt ebenfalls auf einer getönten Lesefläche. „Abgleichen“ und „Dateien wählen“ behalten die kupferfarbene Hervorhebung. Glas wird durch Hintergrundfarben mit Alphaanteil erzeugt; die Deckkraft von Schrift und Symbolen bleibt vollständig erhalten. Die Tönungen sichern für normalen Text und Hinweistexte rechnerisch mindestens 4,5:1 Kontrast auch über schwarzen und weißen Bildstellen unter der gemeinsamen Hintergrundtönung.

Die helle Glasdarstellung verwendet auf ausdrücklichen Wunsch weniger Weiß: Die neutral getönte Hauptfläche besitzt 40 Prozent, die Importfläche rund 44 Prozent Deckkraft. Normale Bedienelemente erhalten nur eine sehr leichte Tönung. Dunklere Schrift erhält den Kontrast, ohne die Flächen milchig aufzuhellen. Die Kopfaktionen bleiben in beiden Farbschemata tintenblau mit heller Schrift; Status und Versionszeile erhalten ebenfalls eine durchlässige Tönung.

## Oberflächentexte

Im Kopf steht nur der Programmname. Die Inhaltsüberschrift benennt die aktuelle Ansicht, etwa „Übersicht“ oder den geöffneten Ordner. Aktionen und Statusmeldungen bleiben kurz und alltagstauglich. Wiederholte Untertitel und technische Erklärtexte entfallen. Technische Einzelheiten bleiben in dieser Dokumentation.

Die Übersicht zeigt fünf Bereiche als Ordner; Unterordner werden schrittweise geöffnet. Ein anklickbarer Pfad und der Aufwärtspfeil dienen der Navigation. Nur die bewusste Suche zeigt Treffer aus dem jeweiligen Teilbaum. Die Dateiliste ist der einzige Scrollbereich in der Hauptansicht. Der kompakte Detailbereich zeigt Dateiname und Pfad sowie vier Aktionen. Für eine einzelne Vorlage kommt „Als Kopie verwenden …“ hinzu; nach erfolgreichem Kopieren erscheint „Kopie öffnen“ neben der Statuszeile. Zuordnung und Vorschau öffnen eigene Fenster. Die Vorschau besitzt bei längeren Texten genau eine eigene Scrollleiste. Bei schmaleren Listen entfallen zuerst Änderungsdatum und dann Typ, damit Namen und Inhalt sichtbar bleiben. Ausgewählte Zeilen verwenden die dezente Kupferfläche des Designsystems statt des Windows-Standardblaus.

## Fenster und laufende Vorgänge

Alle eigenen Fenster verwenden eine tintenblaue Titelleiste mit dem vorhandenen Rastericon und eigenen Schaltflächen für Minimieren, Maximieren und Schließen. Der Programmkopf ist in diese Leiste integriert und wird nicht doppelt angezeigt. Fensterrahmen und Meldungen übernehmen das Farbschema. Die Windows-Datei- und Ordnerauswahl bleiben Systemdialoge.

Gesperrte Navigation behält ihren transparenten Hintergrund über der tintenblauen Seitenleiste. Nur die Bedienbarkeit und Deckkraft ändern sich. Die Aktivitätsanzeige verwendet Kupfer. Die Seitenleiste stellt lokale Sicherung und GitHub-Stand als zwei getrennte Abschnitte dar. Eigene Hinweise und Rückfragen verwenden die gemeinsamen Schrift-, Flächen- und Schaltflächenstile.

Zusätzliche echte WPF-Aufnahmen zeigen einen [laufenden Vorgang](screenshots/ablagelotse-busy.png) und ein [Meldungsfenster](screenshots/ablagelotse-dialog.png), jeweils mit synthetischen Beispieldaten.

„Neuer Ordner …“ steht neben den Importaktionen und zusätzlich im farblich passenden Kontextmenü der Dateiliste. Beim Rechtsklick auf einen Ordner heißt die Aktion „Neuer Unterordner …“. Der [Ordnerdialog](screenshots/ablagelotse-new-folder.png) zeigt nur Ziel, Name sowie „Abbrechen“ und „Anlegen“; ungültige Namen erhalten einen Hinweis unmittelbar im Dialog.

Die [Aufnahme einer Verschiebung](screenshots/ablagelotse-drag.png) zeigt den kupferfarbenen Zielrahmen beim internen Drag-and-drop sowie das durch die Glasflächen sichtbare Archivmotiv. Der Status benennt das Ziel mit seinem lesbaren Archivpfad. Die aktive Ziehauswahl wird nicht als externer Import behandelt.
