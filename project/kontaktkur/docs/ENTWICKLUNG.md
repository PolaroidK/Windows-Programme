# Entwicklung und Prüfung

Kontaktkur ist eine WPF-Anwendung für Windows x64 mit einer oberflächenfreien Kernbibliothek. Die Produktversion steht in `Directory.Build.props` und ist 1.0. Die feste Installation enthält die .NET-Laufzeit selbst. Gegenstück ist die Kontaktkur-App im Bereich `project/kontaktkur` des Repositorys Apps-Normal; beide sprechen das Protokoll aus `contracts/protokoll.json`.

## Voraussetzungen

### Voraussetzungen und frischer Arbeitsstand

Benötigt werden Windows 10 ab 22H2 oder Windows 11, PowerShell 7, Python 3 (für die Testauswahl der Stufe 3) und das SDK aus `global.json` (10.0.403 mit kompatiblen Patchständen). Die MSI entsteht mit den NuGet-Paketen `WixToolset.Sdk` und `WixToolset.Firewall.wixext` ohne lokale WiX-Installation. Öffentliche Bezugswege: [Microsoft .NET SDK](https://dotnet.microsoft.com/download/dotnet/10.0), [PowerShell](https://learn.microsoft.com/powershell/scripting/install/installing-powershell-on-windows) und [Python](https://www.python.org/downloads/). `NuGet.Config` verwendet ausschließlich den öffentlichen NuGet-Feed. Die gepackte Laufzeit ist auf 10.0.14 festgelegt.

```powershell
cd Windows-Programme
pwsh -File project/kontaktkur/tools/test.ps1
dotnet build project/kontaktkur/installer/Kontaktkur.Installer.wixproj -c Release -o build/kontaktkur/delivery
```

Alle weiteren Befehle beziehen sich auf den Repository-Stamm. Build und Tests benötigen weder ein Handy noch persönliche Daten, Konten, GitHub-Secrets oder vorherige Ausgaben. Der lokale Installer ist unsigniert.

## Einrichtung

Das Repository klonen und die folgenden Befehle im Repository-Stamm ausführen.

## Aufbau

| Pfad | Inhalt |
| --- | --- |
| `project/kontaktkur/contracts/protokoll.json` | Protokollvertrag (JSON Schema) mit Version, Transport, Kopplung und allen Nachrichten; führende Fassung des Bausteins `vertrag-kontaktkur` |
| `project/kontaktkur/src/Kontaktkur.Core/Protokoll` | Nachrichten, JSON-Abbildung und Rahmen mit Längenpräfix |
| `project/kontaktkur/src/Kontaktkur.Core/Verbindung` | TLS-Server, Serverzertifikat, Kopplungen, QR-Link und Sitzung mit Anfrage, Antwort und Ping |
| `project/kontaktkur/src/Kontaktkur.Core/Kontakte` | Arbeitsstand, Personen, Dublettensuche, Zusammenführung, Telefonnummern, Änderungsplan und Übertragung |
| `project/kontaktkur/src/Kontaktkur.Core/Sicherung` | Sicherungen, vCard-Export und Wiederherstellung |
| `project/kontaktkur/src/Kontaktkur` | WPF-Oberfläche: Hauptfenster, Koppeln, Vorschau der Änderungen, Ansichtsmodelle, Design und Logo |
| `project/kontaktkur/tests/Kontaktkur.Tests` | xUnit-Tests der Stufen 1 bis 3; `Hilfen/TestApp.cs` bildet die Android-App nach dem Vertrag nach, `Hilfen/Beispielkontakte.cs` enthält ausschließlich erfundene Kontakte |
| `project/kontaktkur/tools` | `test.ps1`: Teststufen 1 bis 3 über den Baustein dotnet-tests |
| `project/kontaktkur/installer` | WiX-Projekt der MSI mit Firewall-Freigabe |
| `project/kontaktkur/licenses` | Unveränderte Lizenztexte der mitgelieferten Bestandteile |
| `project/kontaktkur/docs/screenshots` | Echte Vorschau mit synthetischen Beispieldaten |
| `build/kontaktkur` | Ausschließlich temporäre Compiler-, Publish-, Test- und Prüfausgaben |
| `build/kontaktkur/delivery` | Der lokal gebaute Installer |

### Ablauf einer Übertragung

1. Die App verbindet sich per TLS 1.3 und prüft den Fingerabdruck aus dem QR-Code; beide Seiten tauschen ihre Protokollversion (`hallo`).
2. Beim ersten Mal koppelt die App mit dem Einmalcode und erhält Geräte-ID und Token; später meldet sie sich damit an.
3. Kontaktkur liest alle Konten und Rohkontakte (`kontakteLesen`) und bildet daraus den Ausgangsstand und eine veränderbare Kopie, den Arbeitsstand.
4. Bearbeiten, Zusammenführen, Umziehen, Vereinheitlichen und Wiederherstellen ändern nur den Arbeitsstand.
5. Der Änderungsplan vergleicht beide Stände und bildet Pakete zu höchstens 100 Änderungen; alle Änderungen einer Person liegen im selben Paket, Anlegen vor Ändern vor Löschen.
6. Vor dem ersten Paket entsteht eine Sicherung; jedes Paket (`aenderungenAnwenden`) gelingt auf dem Handy ganz oder gar nicht und prüft die erwartete Version jedes geänderten Eintrags.

Protokolländerungen zuerst in `contracts/protokoll.json`, `Protokoll/Nachrichten.cs`, der TestApp und den Tests umsetzen, dann die byte-gleiche Kopie in Apps-Normal übernehmen und dort `project/tools/bausteine.json` nachziehen. Unverträgliche Änderungen erhöhen `x-protokollversion` und `ProtokollJson.Version`.

## Bauen

`dotnet build project/kontaktkur/installer/Kontaktkur.Installer.wixproj -c Release -o build/kontaktkur/delivery` erzeugt die MSI `Kontaktkur-<Version>.msi` unter `build/kontaktkur/delivery/`. Sie installiert für alle Benutzer nach `C:\Program Files\Solvex\Kontaktkur` und legt die Firewall-Regel „Kontaktkur (Begleit-App im privaten Netz)“ an.

## Prüfen

Die Teststufen laufen über den Baustein dotnet-tests im Repository-Stamm:

```powershell
pwsh project/tools/dotnet-tests/Test-Stufen.ps1 -Bereich kontaktkur -Stufe 1
pwsh project/tools/dotnet-tests/Test-Stufen.ps1 -Bereich kontaktkur -Stufe 2
pwsh project/tools/dotnet-tests/Test-Stufen.ps1 -Bereich kontaktkur -Stufe 3
pwsh project/tools/dotnet-tests/Test-Stufen.ps1 -Bereich kontaktkur -Stufe 3 -Alle
pwsh project/tools/dotnet-tests/Test-Stufen.ps1 -Bereich kontaktkur -Stufe 4
```

Das einzige Testprojekt ist `tests/Kontaktkur.Tests/` (xUnit); jeder Test trägt genau eine Kategorie (`[Trait("Category", …)]`). `tools/test.ps1` führt die Stufen 1, 2 und 3 mit `-Alle` nacheinander aus.

- Stufe 1 (`Grundlagen`): jede Nachricht des Programms erfüllt den Protokollvertrag und liest sich gleich zurück, Programm und Vertrag nennen dieselbe Protokollversion, Rahmen und Grenzwerte; dazu die bereichseigenen Eingaben und dass neben den Quellen weder Kontaktdaten, Sicherungen, Kopplungen noch Build-Ausgaben liegen.
- Stufe 2 (`Grundtest`): koppeln, alle Kontakte nach Google umziehen, übertragen und nach einem Neustart des Servers ohne neuen Code wieder verbinden.
- Stufe 3 (`Funktion:<einheit>`): wählt über `testplan.json` gegen `TEST_BASIS`, sonst `origin/main`, die Einheiten `verbindung` (Fingerabdruck, Kopplung, Anmeldung, falscher Code, Protokollversion, Ping und Trennung), `kontakte` (Dubletten, Zusammenführen, Umzug, Änderungsplan, Pakete, Konflikte, Gruppen, nicht beschreibbare Konten, Listenzeilen), `oberflaeche` (Hauptmodell mit der TestApp: Laden, Suche, Filter, Bearbeiten, Verwerfen, Übertragen, Wiederherstellen, Gruppen samt Kontofilter und leeren Gruppen; Textposition in Eingabefeldern; Erreichbarkeit für Bedienungshilfen) und `sicherung` (Sicherung, vCard, Wiederherstellung). `-Alle` wählt alle Einheiten.
- Stufe 4 (`Abnahme`): baut mit dem Baustein windows-release die MSI der Version 0.0.1 und der aktuellen Version. Installiert, aktualisiert und deinstalliert wird nur auf einem gehosteten GitHub-Runner; lokal endet die Stufe nach dem Bau mit einem Hinweis.

### Prüfungen und Isolation

Alle Tests verbinden Server und TestApp über 127.0.0.1 mit zufälligem Port und arbeiten mit erfundenen Kontakten in einem eigenen Ordner unter `build/kontaktkur/tests/`, der danach entfernt wird. Ein Handy, die Firewall oder der echte Datenordner `%LOCALAPPDATA%\de.solvex.kontaktkur` werden nicht berührt.

### Abnahme

Die Abnahme mit echtem Gerät erfolgt zusammen mit der Kontaktkur-App aus Apps-Normal. Zuerst auf dem Emulator, dann auf dem freigegebenen Galaxy des Nutzers (siehe Bereichsregeln in `agent-rules.json`).

- [ ] MSI installieren: Startmenüeintrag vorhanden, Firewall-Regel nur im Profil „Privat“ für TCP 48623 und das lokale Subnetz.
- [ ] Erststart: Fenster erscheint, Versionsangabe im Titel stimmt mit `Directory.Build.props` überein.
- [ ] Koppeln per QR-Code im selben WLAN; das Koppelfenster schließt sich, die Kontakte erscheinen.
- [ ] App schließen und wieder öffnen: Sie verbindet sich ohne neuen Code.
- [ ] Eine kleine Änderung übertragen: Vorschau stimmt, Sicherung liegt unter `Sicherungen`, die Änderung ist auf dem Handy sichtbar.
- [ ] Eine Änderung auf dem Handy während der Bearbeitung führt beim Übertragen zum Konflikt statt zum Überschreiben.
- [ ] Wiederherstellen eines gelöschten Testkontakts aus der Sicherung.
- [ ] Deinstallation entfernt Programm, Startmenüeintrag und Firewall-Regel; `%LOCALAPPDATA%\de.solvex.kontaktkur` bleibt erhalten.

### Zusammenspiel mit dem Emulator

Im Emulator lässt sich kein QR-Code scannen. **Link kopieren** im Koppelfenster legt den Kopplungslink in die Zwischenablage; `adb shell am start -a android.intent.action.VIEW -d "<Link>"` übergibt ihn der App als Deep Link. Der Emulator erreicht den PC über dessen WLAN-Adresse aus dem Link; auf einem Entwicklungsrechner ohne installierte MSI fragt Windows dafür einmal nach einer Firewall-Freigabe. Der Link enthält den Einmalcode und gilt wie der QR-Code fünf Minuten.

## Vorschau

Die Vorschau entsteht auf ausdrücklichen Aufruf; der Aufnahmeweg steht in [VORSCHAU.md](VORSCHAU.md). Die PNG-Datei `build/kontaktkur/preview-candidate.png` auf Lesbarkeit, vollständige Oberfläche und ausschließlich synthetische Angaben prüfen; erst danach `project/kontaktkur/docs/screenshots/kontaktkur.png` durch die geprüfte Aufnahme ersetzen. Die README verweist genau darauf.

## Version und Release

### Veröffentlichung und Releases-Ablage

Commit, Push, Tag, GitHub-Release und Sichtbarkeitsänderungen benötigen einen entsprechenden Nutzerauftrag. Die lokale Vorbereitung verändert keine GitHub-Auslieferung.

Releases-Ablage: Brieftaube ruft den veröffentlichten GitHub-Release nach `<Dokumente>\Releases\Windows\Kontaktkur\` ab; lokale Builds bleiben unter `build/kontaktkur/`. Der normale lokale Build benötigt keine GitHub-Anmeldung.

Die Dateien `dotnet-LICENSE.txt`, `dotnet-ThirdPartyNotices.txt` und `windowsdesktop-LICENSE.txt` stammen unverändert aus den Laufzeitpaketen 10.0.14, `qrcoder-LICENSE.txt` aus dem NuGet-Paket QRCoder 1.9.0 und `libphonenumber-csharp-LICENSE.txt` aus dem Quellrepository von libphonenumber-csharp 9.0.45; alle werden unter `Lizenzen` mitinstalliert. Für den eigenen Quellcode ist keine Lizenzfreigabe hinterlegt.

## CI

`kontaktkur-check.yml` führt bei Änderungen am Bereich die Stufen 2 und 3 aus. `kontaktkur-release.yml` ruft diese Prüfung auf, führt Stufe 4 auf einem gehosteten Runner aus, baut die MSI und veröffentlicht sie mit dem Tag `kontaktkur/v<Version>`.

## Weitere Hinweise

### Grenzen

Übertragen werden Name, Telefonnummern, Mailadressen, Adressen, Organisation, Notizen, Webseiten, Spitznamen, Ereignisse, Beziehungen sowie Messenger- und SIP-Adressen. Fotos werden nicht über das Netz übertragen; beim Zusammenführen übernimmt die App das Foto auf dem Handy selbst vom bisherigen Eintrag (`fotoVon`). Gruppenmitgliedschaften bleiben im jeweiligen Konto; beim Umzug übernimmt der Eintrag eine gleichnamige Gruppe des Zielkontos. Neue und umbenannte Gruppen gehen im ersten Paket an die App, gelöschte im letzten; Mitgliedschaften in neuen Gruppen erhalten dazwischen die Kennung, die die App beim Anlegen meldet. Angaben anderer Apps bleiben im jeweiligen Konto. Konten, die keine Änderungen annehmen (etwa WhatsApp), sind schreibgeschützt; deren Einträge verschwinden nicht durch einen Umzug.
