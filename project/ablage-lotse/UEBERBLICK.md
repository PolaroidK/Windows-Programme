<p align="center"><img src="src/AblageLotse.App/Assets/logo.png" width="96" alt="AblageLotse: Archivbox mit kupferfarbenem Kompass"></p>

# AblageLotse

![Version 1.3](https://img.shields.io/badge/Version-1.3-996B45) ![Windows](https://img.shields.io/badge/Plattform-Windows-0078D6)

[Zurück zur Übersicht aller Windows-Programme](../../README.md)

Windows-Anwendung zum Ablegen und Wiederfinden: Themenordner öffnen, Begriffe im Dokumentinhalt suchen und bestätigte Zuordnungen für neue Dateien merken. Originale bleiben beim Import erhalten.

Der Bereich **AblageLotse** in diesem Mono-Repository enthält das Programm. Die Daten liegen weiterhin in einem **separaten privaten Git-Klon**. Über **Ordner verbinden** wird dieser Datenordner gewählt; Anmeldung, Laden und Sichern beziehen sich ausschließlich auf dessen GitHub-Gegenstelle. Bestehende Einstellungen und gemerkte Zuordnungen bleiben erhalten. Das Programm-Repository selbst ist keine Datenablage.

Das Programm-Repository liegt lokal und privat auf GitHub vor. Es übernimmt keine Git-Historie oder echten Dateien des privaten Datenarchivs.

[![CI](https://github.com/PolaroidK/Windows-Programme/actions/workflows/ablage-lotse-check.yml/badge.svg)](https://github.com/PolaroidK/Windows-Programme/actions/workflows/ablage-lotse-check.yml)

## Vorschau

[Aufnahmeweg](docs/VORSCHAU.md)

<p align="center"><img src="docs/screenshots/ablagelotse-overview.png" alt="Themenübersicht mit synthetischen Beispieldaten" width="640"></p>

## Funktionen

### Schnell finden

Die Übersicht zeigt Themenordner. Darunter erscheinen jeweils nur direkte Unterordner und Dateien. Doppelklick oder Enter öffnet den Eintrag; der anklickbare Pfad und der Aufwärtspfeil führen zu Elternordnern.

Die Suche findet Begriffe in **Namen, Ordnerpfaden und lesbaren Dokumenttexten**. Mehrere Suchwörter müssen gemeinsam passen; sie können in verschiedenen Teilen derselben Datei vorkommen. Ein Beispiel: `Radio Jingles` findet einen passenden Text auch bei unbekanntem Dateinamen. Treffer zeigen den Ablageort und bei Inhaltstreffern einen Textauszug. **Nur in diesem Ordner** begrenzt die Suche auf den geöffneten Teilbaum. Ohne Häkchen wird die gesamte Sammlung durchsucht.

Der Index entsteht lokal im Hintergrund und bleibt nur im Arbeitsspeicher. Unveränderte Dateien werden beim Bestandsabgleich nicht erneut gelesen. Unterstützt werden lesbare Texte, PDF und die vorhandenen Office-/E-Book-Formate; die [Formatübersicht](docs/FORMATE.md) beschreibt die Vorschau. Je Datei gelten höchstens 120.000 Zeichen und 20 PDF-Seiten, insgesamt 16 Millionen Zeichen. Begrenzte Auszüge werden angezeigt. Es gibt keine OCR oder automatische Erkennung von Bildmotiven. Bilder lassen sich weiterhin nach Namen und Ordnern finden und als Vorschau öffnen. Zugangsdaten, FTP-Zugänge, Wiederherstellungsdaten und Schlüssel bleiben von der Inhaltssuche ausgeschlossen; deren Namen und Pfade bleiben auffindbar. Es werden keine Inhalte an eine externe KI gesendet.

| Bedienung | Aktion |
| --- | --- |
| Zurück / Vorwärts, seitliche Maustasten, Alt+Links / Alt+Rechts | Vorherige oder nächste Ansicht mit Suchbegriff, Auswahl und Scrollposition |
| Alt+Oben | Übergeordneter Ordner |
| Strg+F | Suche fokussieren |
| Escape im Suchfeld | Suche leeren |
| F2 | Auswahl umbenennen |
| Doppelklick / Enter | Ordner öffnen, Textdatei direkt bearbeiten, andere Dateien mit dem Windows-Programm öffnen |
| Entf | Dateien und Unterordner in den Papierkorb |
| Strg+Z | Löschen, Verschieben, Zuordnen oder Umbenennen rückgängig machen |
| Strg+D | Zu den Favoriten hinzufügen oder daraus entfernen |
| Strg+C / Strg+V | Dateien für andere Programme kopieren / Dateien aus der Zwischenablage übernehmen |

### Direkt bearbeiten

Textdateien öffnen per Doppelklick in einem eigenen Bearbeitungsfenster; **Strg+S** speichert. Kodierung und einheitliche Zeilenenden bleiben erhalten. Wurde die Datei inzwischen anderswo geändert, wird nichts überschrieben; die eigene Fassung lässt sich daneben ablegen. Bearbeitbar sind Textformate bis 5 MB; vertrauliche Dateien öffnen weiterhin extern. Die Vorschau erscheint direkt neben der Liste. Über die Auswahl unter der Suche lassen sich Dateien nach Art oder „Letzte 7 Tage“ filtern. Fenstergröße und zuletzt geöffneter Ordner werden gemerkt. Strg+Z gilt bis zum Beenden oder Archivwechsel.

### Eingang einsortieren und Ordner überwachen

Im Eingang öffnet **Alles einsortieren …** eine Liste aller Einträge. Vorschläge stammen ausschließlich aus gemerkten Zuordnungen. Mehrere Einträge lassen sich gemeinsam zuweisen; ein optionaler Begriff merkt das Ziel für künftige Dateien. Ein Klick sortiert alles ein, Strg+Z nimmt es zurück. Einträge mit Namenskonflikt bleiben im Eingang. Eingang und Archiv stehen immer bereit; ihre Ordner entstehen erst, wenn dort etwas abgelegt wird.

Unter **Überwachte Ordner** lassen sich bis zu zehn Ordner wie Downloads hinzufügen. AblageLotse meldet neue, fertig geschriebene Dateien direkt darin, ohne Unterordner, über **… neue Dateien**. **Kopiert wird erst auf Klick**; Originale bleiben am Ort. Übernommene Dateien folgen den gemerkten Zuordnungen oder landen im Eingang. Beim Hinzufügen vorhandene Dateien werden nicht angeboten. Die Überwachung läuft, solange AblageLotse geöffnet ist.

### Favoriten und frühere Fassungen

**★ Favoriten** links zeigt gemerkte Dateien und Ordner. Hinzufügen per Rechtsklick oder Strg+D; Verschieben und Umbenennen in der App nimmt Favoriten mit. Sie liegen im lokalen Benutzerprofil und werden nicht nach GitHub übertragen.

**Frühere Fassungen …** im Rechtsklickmenü zeigt die letzten bis zu 200 gespeicherten Stände einer Datei, auch über Umbenennungen hinweg. Fassungen entstehen beim Abgleichen. Text und gängige Bilder haben eine Vorschau. **Wiederherstellen** ersetzt den Inhalt und lässt sich mit Strg+Z zurücknehmen; ein noch nicht gesicherter Stand bleibt zusätzlich als „… (vorheriger Stand …)“ erhalten. Alternativ lässt sich eine Fassung als Kopie speichern. Gelöschte Dateien werden darüber nicht aufgelistet.

### Einfach ablegen und merken

Dateien oder Ordner hineinziehen, **Dateien wählen** oder **Ordner wählen** verwenden. Reguläre Dateien sind unabhängig von der Endung erlaubt. Im geöffneten Themenordner ist dieser das Ziel. In der Übersicht und im Eingang wird eine gemerkte Zuordnung verwendet; ohne eindeutigen Treffer wartet Neues im Eingang. Zusammengehörige importierte Ordner bleiben zusammen: Eine gemerkte Zuordnung ihres Ordnernamens bestimmt das Ziel; sonst bleiben sie gesammelt im Eingang. Es gibt keine versteckte Sortierung nach Dateityp oder vermutetem Verwendungszweck.

Zum Einordnen Dateien auswählen und **Zuordnen …** öffnen. Es gibt ein Feld **Ablegen in**, das vorhandene Ziele anbietet und neue Unterordner zulässt. **Für ähnliche Dateien merken** speichert einen selbst gewählten Begriff in Dateiname oder Dokumentinhalt. Eine erneute Zuordnung mit demselben Begriff korrigiert das frühere Ziel. Unterschiedliche passende Ziele bleiben zur Prüfung im Eingang. Unter **Gemerkte Zuordnungen** lassen sich diese Begriffe ändern, deaktivieren oder entfernen. **Speichern und Vorschläge prüfen** verschiebt vorhandene Dateien erst nach bewusster Auswahl.

Originale werden bytegleich kopiert und bleiben am Quellort. Identische Inhalte werden erkannt; abweichende Inhalte mit demselben Zielnamen überschreiben nichts. Namen mit Umlauten, ß, Leerzeichen und Unicode bleiben erhalten. Verknüpfungen werden nicht verfolgt. Ein Import enthält höchstens 10.000 Dateien. Zugangsdaten und Schlüssel erfordern eine ausdrückliche Übernahmebestätigung. Mitgebrachte README- und INDEX-Dokumente bleiben reguläre Dateien; die App erzeugt keine zusätzlichen Inhaltslisten.

### Rechtsklick und Ordner

Im Rechtsklickmenü bleiben **Neuer Ordner …**, **Umbenennen …**, Öffnen, Zuordnen, Vorschau, Kopieren und Explorer erreichbar. Nicht passende Aktionen sind deaktiviert. Bei einem Ordner heißt die Anlage **Neuer Unterordner …** und schlägt diesen als Ziel vor. In der Übersicht heißt die direkte Rechtsklickaktion **Neue Ablage erstellen**. Sie fragt nur nach dem Namen und legt die Ablage unmittelbar neben den vorhandenen Themen an. Auch beim Rechtsklick auf ein vorhandenes Thema bleibt diese Aktion verfügbar; **Neuer Unterordner …** legt weiterhin darin einen Unterordner an. Der Button in der Übersicht heißt entsprechend **Neue Ablage …**. Eingang und Archiv behalten ihre Namen.

<p align="center"><img src="docs/screenshots/ablagelotse-new-collection.png" alt="Neue Ablage mit einem einzigen Namensfeld, ohne Zielauswahl" width="640"></p>

Umbenennen erhält Inhalte und führt README-Verweise, gemerkte Zielordner und Verlaufspfade mit. Vorhandene Ziele werden nicht überschrieben. Reine Änderungen der Großschreibung werden mit einem Hinweis abgewiesen. Internes Drag-and-drop verschiebt Dateien und Unterordner einschließlich Unterbaum; Ziele werden kupferfarben hervorgehoben. Mehrfachauswahl mit Strg oder Umschalt ist möglich. Ordner werden nicht zusammengeführt und Hauptthemen nicht ineinander verschoben.

Eine einzelne Ablage in der Übersicht lässt sich per Rechtsklick über **Ablage löschen …** entfernen. Die Rückfrage nennt Namen, Dateizahl und Unterordner; **Abbrechen** ist vorausgewählt. Nach der Bestätigung wird die gesamte Ablage in den **Windows-Papierkorb** verschoben. Ist das nicht möglich, gibt es keinen Rückfall auf endgültiges Löschen. Eingang und Archiv bleiben geschützt. Haben sich Inhalte seit der Rückfrage geändert, muss die Aktion erneut geprüft werden.

Zum Wiederherstellen links **Gelöschte Ablagen …** anklicken oder in der Übersicht per Rechtsklick **Gelöschte Ablagen wiederherstellen …** wählen. Die Liste zeigt nur Hauptablagen dieses Archivs, jeweils mit Löschzeitpunkt. Eine Ablage auswählen und **Wiederherstellen** anklicken. Unter **Wiederherstellen als** lässt sich bei einem belegten Namen ein anderer Name wählen; vorhandene Inhalte werden nicht ersetzt. Auch bereits vor dem App-Update gelöschte Ablagen und mehrere gelöschte Fassungen desselben Namens können erscheinen. Die Liste funktioniert nach einem Neustart ohne eigenen Löschverlauf, solange der Inhalt noch im Windows-Papierkorb liegt. Ein geleerter Papierkorb lässt sich damit nicht rückgängig machen.

Die wiederhergestellte Ablage wird unmittelbar in der Übersicht ausgewählt; ihre Inhalte erscheinen wieder in der Suche. **Beim Löschen pausierte Zuordnungen werden automatisch wieder aktiviert.** Bei einem anderen Ablagenamen folgen ihre Ziele diesem Namen; Unterordner und Merkbegriffe bleiben erhalten. Das funktioniert auch nach einem Neustart. Zuvor bewusst ausgeschaltete, inzwischen geänderte oder entfernte Zuordnungen werden nicht automatisch reaktiviert. Fehlt ein zugehöriger Zielordner, bleibt die Zuordnung deaktiviert.

Für ältere Löschungen fehlen diese Angaben zum früheren Aktivzustand. Falls passende ausgeschaltete Zuordnungen vorhanden sind, bietet der Dialog deshalb **Zusätzlich … zuvor deaktivierte oder ältere Zuordnungen aktivieren** an. Diese Zusatzoption ist zunächst ausgeschaltet. Sie erlaubt auch die ausdrückliche Reaktivierung einer bereits zuvor ausgeschalteten Zuordnung. Die automatische Reaktivierung benötigt die Wiederherstellung in der App; bei Wiederherstellung über den Windows-Papierkorb lassen sich die Zuordnungen unter **Gemerkte Zuordnungen** aktivieren. Löschen und Wiederherstellen bleiben zunächst lokal; **Abgleichen** überträgt den gewählten Stand.

<p align="center"><img src="docs/screenshots/ablagelotse-restore-collection.png" alt="Gelöschte Ablagen direkt auswählen und unter dem bisherigen oder einem anderen Namen wiederherstellen" width="640"></p>

**Als Kopie verwenden …** funktioniert für jede einzelne Datei. Der Speicherdialog wählt Namen und Ziel, ohne vorhandene Dateien zu überschreiben. **Kopie öffnen** öffnet erst auf bewussten Klick. Leere selbst angelegte Ordner erhalten die interne, in der App unsichtbare Datei `.ablagelotse-folder`, die unter Windows ausgeblendet wird. Die globale Explorer-Einstellung bleibt unverändert.

### Mit GitHub abgleichen

Ein Klick auf **Abgleichen** erledigt alles: GitHub prüfen, eigene Änderungen lokal sichern, neue Änderungen laden und hochladen. Ist eine Anmeldung nötig, öffnet sich das vorhandene Anmeldefenster von Git; Zugangsdaten verwaltet der [Git Credential Manager](https://github.com/git-ecosystem/git-credential-manager/blob/main/docs/environment.md), nicht die App. Nach dem Upload wird der gespeicherte Stand auf GitHub bestätigt.

Änderungen auf beiden Seiten werden zusammengeführt. **Nur bei einem echten Konflikt fragt die App nach:** Auf Wunsch bleiben beide Fassungen erhalten; der GitHub-Stand behält den Namen, die eigene Fassung liegt als „… (meine Fassung …)“ daneben. Bei „Nein“ bleibt alles lokal gesichert und nichts wird hochgeladen.

Es gibt keinen Force-Push. Vorgemerkte oder ausstehende Programmänderungen und inhaltliche Änderungen der Stamm-README werden nicht mitgesichert, sondern gemeldet. **Lokal** und **GitHub** in der Seitenleiste zeigen den zuletzt bekannten Stand. Offline bleiben Suche, Import und Bearbeiten nutzbar. Git-Name und E-Mail müssen eingerichtet sein; das Zusammenführen benötigt Git 2.40 oder neuer.

#### Zugänge

Der Ordner **Zugänge** ist ein geschützter Bereich: Auf GitHub liegt nur das verschlüsselte Archiv `Zugänge/Zugangsdaten.tar.gpg`, die entpackten Dateien bleiben auf dem Gerät und sind in der `.gitignore` des Archivs ausgenommen. Beim ersten **Abgleichen** einer Sitzung fragt AblageLotse einmal das Passwort ab. Es bleibt nur im Arbeitsspeicher und wird beim Schließen verworfen; **Ohne Zugänge** gleicht alles andere ab und lässt die Zugänge unverändert.

- Lokal geänderte Zugänge werden beim Abgleichen neu verschlüsselt und nur als Archiv hochgeladen. Unveränderte Zugänge erzeugen keine neue Fassung.
- Ist auf GitHub ein neueres Archiv eingetroffen, werden die Zugänge danach automatisch entpackt und aktualisiert.
- Wurden die Zugänge hier geändert und zugleich auf einem anderen Gerät neu gesichert, fragt die App, welche Fassung gelten soll. Ersetzte Dateien dieses Geräts kommen in den Papierkorb, die GitHub-Fassung bleibt im Git-Verlauf erhalten.
- Würden entpackte Zugänge versehentlich mitgesichert, bricht der Abgleich vor dem Commit ab.

Verschlüsselt wird mit GnuPG (AES-256) aus Git für Windows oder Gpg4win; fehlt GnuPG, meldet die App das und lässt die Zugänge unverändert.

## Voraussetzungen und Installation

[Installer für Version 1.3 herunterladen](https://github.com/PolaroidK/Windows-Programme/releases/download/ablage-lotse/v1.3/AblageLotse-1.3.msi); Brieftaube legt ihn auch automatisch in der Releases-Ablage ab. Der Download aus dem privaten Repository erfordert eine GitHub-Anmeldung mit Zugriffsberechtigung. Der Installer lässt sich auch lokal bauen. Eine portable Ausgabe gibt es nicht. Der Installer ist eine MSI (`AblageLotse-<Version>.msi`); sie installiert fest unter `C:\Program Files\Solvex\AblageLotse` und benötigt Administratorrechte. Eine frühere Installation bis Version 1.1 (Standardordner `C:\Program Files\AblageLotse`) entfernt die MSI dabei selbst. Die App läuft danach mit normalen Benutzerrechten. Windows 10/11 x64 und die enthaltene .NET-Laufzeit sind die Grundlage; GitHub-Funktionen benötigen zusätzlich [Git für Windows](https://git-scm.com/download/win); dessen GnuPG oder ein installiertes [Gpg4win](https://gpg4win.org/) verschlüsselt die Zugänge.

## Erste Schritte

1. Installieren und AblageLotse starten.
2. Über **Ordner verbinden** den vorhandenen lokalen Klon des privaten Archivs wählen. Die App klont kein Repository selbstständig.
3. Ein Thema öffnen oder direkt einen Begriff suchen.
4. **Abgleichen** anklicken, um mit GitHub zu sichern und zu laden.

## Konfiguration und Daten

Archivpfad, Farbschema und gemerkte Zuordnungen einschließlich ihrer Löschpausen liegen unter `%LOCALAPPDATA%\de.solvex.ablagelotse`, getrennt nach lokalem Archiv; ein Profil unter dem bisherigen Ordner `%LOCALAPPDATA%\AblageLotse` übernimmt AblageLotse beim ersten Start und entfernt danach den alten Ordner. Dort steht je Archiv auch `credentials.json` mit der Git-Kennung des zuletzt abgeglichenen Zugänge-Archivs, kein Passwort und kein Inhalt. Dieser Profilordner wird nicht automatisch nach GitHub gesichert. Installation und Deinstallation erhalten Archiv und Profil. Alte Regelziele werden beim Laden auf die Themenordnung übertragen; beschädigte Regeldateien werden gemeldet.

## Entwicklung

Für Entwickler: .NET SDK 10, PowerShell 7 und Git für Windows; die MSI entsteht mit dem NuGet-Paket `WixToolset.Sdk`. Im Repository-Stamm:

```powershell
./project/ablage-lotse/tools/build.ps1
pwsh -NoProfile -File project/tools/dotnet-tests/Test-Stufen.ps1 -Bereich ablage-lotse -Stufe 2
dotnet build project/ablage-lotse/installer/AblageLotse.Installer.wixproj -c Release -o build/ablage-lotse/delivery
```

Stufe 2 führt Fachtests und unsichtbare WPF-Prüfungen aus. Quellen liegen unter `project/ablage-lotse/`, Bauzwischenstände unter `build/ablage-lotse/`. Der MSI-Build erzeugt `build/ablage-lotse/delivery/AblageLotse-<Version>.msi`; eine Veröffentlichung löst er nicht aus. Veröffentlicht wird nur auf GitHub; Brieftaube legt den Release im Ordner `Releases\Windows\AblageLotse` der eigenen Dokumente ab. Frische geprüfte Screenshots aus `build/ablage-lotse/screenshots/` werden nach `project/ablage-lotse/docs/screenshots/` übernommen.

Der lokale Release-Build benötigt weder private Archivdaten noch GitHub-Secrets oder Signierschlüssel. Die MSI wird derzeit ohne Authenticode-Signierung erzeugt; eine offizielle Signieridentität ist nicht eingerichtet. Ein frischer Checkout benötigt die genannten Werkzeuge und Zugriff auf die deklarierten NuGet-Pakete. Der Datenzugriff in der gestarteten App setzt weiterhin einen eigenen zugänglichen privaten Datenklon und dessen bestehende Git-Anmeldung voraus.

## Hilfe und Mitwirken

Für Fragen und Beiträge mit Alex beziehungsweise PolaroidK abstimmen.

## Lizenz und Verantwortliche

Maintainer ist Alex. Eine öffentliche Lizenz für den eigenen Programmcode ist noch nicht festgelegt; eine Lizenzfreigabe ist damit nicht erteilt. Die enthaltenen Drittanbieterhinweise bleiben davon getrennt.

Weitere Informationen: [Architektur](docs/ARCHITEKTUR.md), [Entwicklung und Prüfung](docs/ENTWICKLUNG.md), [Designsystem](docs/DESIGNSYSTEM.md), [Drittanbieterhinweise](THIRD_PARTY_NOTICES.md).
