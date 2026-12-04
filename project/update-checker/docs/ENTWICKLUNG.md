# Entwicklung und Prüfung

UpdateChecker ist eine WPF-Anwendung für Windows x64. Die Produktversion steht in `Directory.Build.props` und ist 1.1; die technische Assembly-Version lautet 1.1.0.0. Die feste Installation enthält die .NET-Laufzeit selbst.

## Voraussetzungen

### Voraussetzungen und frischer Arbeitsstand

Benötigt werden Windows 10 ab 22H2 oder Windows 11, PowerShell 7, das SDK aus `global.json` (10.0.403 mit kompatiblen Patchständen) ; die MSI entsteht mit dem NuGet-Paket `WixToolset.Sdk` ohne lokale WiX-Installation. Öffentliche Bezugswege: [Microsoft .NET SDK](https://dotnet.microsoft.com/download/dotnet/10.0) und [PowerShell](https://learn.microsoft.com/powershell/scripting/install/installing-powershell-on-windows). `NuGet.Config` verwendet ausschließlich den öffentlichen NuGet-Feed. Die gepackte Laufzeit ist auf 10.0.14 festgelegt.

```powershell
cd Windows-Programme
pwsh -File project/update-checker/tools/test.ps1
dotnet build project/update-checker/installer/UpdateChecker.Installer.wixproj -c Release -o build/update-checker/delivery
```

Alle weiteren Befehle beziehen sich auf den Repository-Stamm. Build und Tests benötigen keine persönlichen Einstellungen, produktiven Konten, GitHub-Secrets oder vorherigen Ausgaben. Der lokale Installer ist unsigniert; ein privater Signierschlüsselvertrag besteht nicht.

## Einrichtung

Das Repository klonen und die folgenden Befehle im Repository-Stamm ausführen.

## Aufbau

| Pfad | Inhalt |
| --- | --- |
| `project/update-checker/src/UpdateChecker` | WPF-Oberfläche, Modelle, Versionsvergleich, Solvex-Anbindung und lokale Einstellungen |
| `project/update-checker/src/UpdateChecker/Assets` | Unveränderte Logoquellen für Anwendung, README und Setup |
| `project/update-checker/src/UpdateChecker/Styles/Theme.xaml` | Gemeinsames Design mit Bahnschrift |
| `project/update-checker/tests/UpdateChecker.Tests` | xUnit-Tests der Stufen 1 bis 3 mit synthetischen Paketen, simuliertem HTTP und echten WPF-Fenstern |
| `project/update-checker/tools` | `test.ps1`: Teststufen 1 bis 3 über den Baustein dotnet-tests |
| `project/update-checker/installer` | WiX-Projekt der MSI |
| `project/update-checker/licenses` | Unveränderte Microsoft-Texte aus den offiziellen Laufzeitpaketen 10.0.14 |
| `project/update-checker/docs/screenshots` | Echte Vorschau mit synthetischen Beispieldaten |
| `build` | Ausschließlich temporäre Compiler-, Publish- und Prüfausgaben |
| `build/update-checker/delivery` | Der lokal gebaute Installer |

Das WiX-Projekt veröffentlicht die Anwendung als eigenständige Einzeldatei und erzeugt die unsignierte MSI `UpdateChecker-<Version>.msi` unter `build/update-checker/delivery/`. Sie installiert für alle Benutzer nach `C:\Program Files\Solvex\UpdateChecker`. Eine frühere benutzerbezogene Installation bis Version 1.0 (HKCU-Deinstallationseintrag `{BD84E0AC-1BBC-4DCF-A110-E3C7EC0C95CE}_is1`) entfernt die MSI im Kontext des installierenden Benutzers still. Der Build überschreibt keine persönliche Releasekopie.

## Bauen

`dotnet build project/update-checker/installer/UpdateChecker.Installer.wixproj -c Release -o build/update-checker/delivery` erzeugt die MSI unter `build/update-checker/delivery/`.

## Prüfen

Die Teststufen laufen über den Baustein dotnet-tests im Repository-Stamm:

```powershell
pwsh project/tools/dotnet-tests/Test-Stufen.ps1 -Bereich update-checker -Stufe 1
pwsh project/tools/dotnet-tests/Test-Stufen.ps1 -Bereich update-checker -Stufe 2
pwsh project/tools/dotnet-tests/Test-Stufen.ps1 -Bereich update-checker -Stufe 3
pwsh project/tools/dotnet-tests/Test-Stufen.ps1 -Bereich update-checker -Stufe 3 -Alle
pwsh project/tools/dotnet-tests/Test-Stufen.ps1 -Bereich update-checker -Stufe 4
```

Das einzige Testprojekt ist `tests/UpdateChecker.Tests/` (xUnit); jeder Test trägt genau eine Kategorie (`[Trait("Category", …)]`). `tools/test.ps1` führt die Stufen 1, 2 und 3 mit `-Alle` nacheinander aus.

- Stufe 1 (`Grundlagen`): Einstellungen speichern und laden, beschädigte Einstellungen, DPAPI-geschützte Anmeldung ohne Klartext sowie die Übernahme der Daten aus Version 1.0 nach `de.solvex.updatechecker`; dazu die bereichseigenen Eingaben (Projektdateien, Logo, Installerdefinition, Vorschau, `global.json`, `NuGet.Config`) und dass neben den Quellen weder persönliche Einstellungen, Token-Dateien noch Build-Ausgaben in `bin/` oder `obj/` liegen.
- Stufe 2 (`Grundtest`): ein Abgleich im echten Hauptfenster mit synthetischen App-/Watch-Paketen und simuliertem Solvex, danach ein Neustart mit demselben Profil, in dem Einstellungen und gemerkte Anmeldung erhalten bleiben und der Abgleich erneut gelingt.
- Stufe 3 (`Funktion:<einheit>`): wählt über `testplan.json` gegen `TEST_BASIS`, sonst `origin/main`, die Einheiten `abgleich` (Versionsvergleich, Windows-Katalog, APK-Manifeste, App-/Watch-Zuordnung), `solvex` (Anmeldung, Tokenerneuerung, Paginierung, Fehler ohne Antwortinhalte, Abbruch), `filter` (Ergebnisfilter) und `oberflaeche` (Eingabefelder, Kontrast, Tabellenlayout, Navigation und Suche). `-Alle` wählt alle Einheiten.
- Stufe 4 (`Abnahme`): baut mit dem Baustein windows-release (`project/tools/windows-release/Test-WindowsInstaller.ps1`) die MSI der Version 0.0.1 und der aktuellen Version. Installiert, aktualisiert und deinstalliert wird nur auf einem gehosteten GitHub-Runner; lokal endet die Stufe nach dem Bau mit einem Hinweis.

### Prüfungen und Isolation

Der HTTP-Transport ist vollständig simuliert; installierte Programme werden durch synthetische Einträge ersetzt. WPF-Tests laufen auf einem eigenen STA-Thread mit dem Design der Anwendung, ohne die produktive `App` und ohne echte Einstellungen; Fenster liegen außerhalb der Arbeitsfläche, ohne Fokus und Taskleisteneintrag. Jeder Test arbeitet in einem eigenen neuen Ordner unter `build/update-checker/test-work/` und löscht ihn danach. Diagnoseausgaben fehlgeschlagener Installationen bleiben bis zur gezielten Prüfung unter `build`.

### Abnahme

- [ ] MSI über eine installierte Vorversion installieren: Einstellungen und gemerkte Anmeldung bleiben erhalten.
- [ ] Erststart nach Neuinstallation: Fenster erscheint, Versionsangabe stimmt mit `Directory.Build.props` überein.
- [ ] Anmeldung mit einem echten Solvex-Konto und ein Abgleich zeigen Windows- und Android-Ergebnisse.
- [ ] Ohne Netz meldet der Abgleich den Ausfall verständlich, ohne abzustürzen.
- [ ] Deinstallation entfernt Programm und Startmenüeintrag; `%LOCALAPPDATA%\de.solvex.updatechecker` bleibt erhalten.

## Vorschau

Die Vorschau entsteht im Oberflächentest mit `UPDATECHECKER_VORSCHAU=1`; der Aufnahmeweg steht in [VORSCHAU.md](VORSCHAU.md). Die PNG-Datei `build/update-checker/preview-candidate.png` auf Lesbarkeit, vollständige Oberfläche und ausschließlich synthetische Angaben prüfen; erst danach `project/update-checker/docs/screenshots/update-checker.png` durch die geprüfte Aufnahme ersetzen. Die README verweist genau darauf.

Für eine manuelle Prüfung der Oberfläche die Anwendung mit einem isolierten Profil starten (`UPDATECHECKER_DATA_ROOT`, siehe unten); simuliertes HTTP ersetzt keine Anmeldung mit einem echten Solvex-Konto.

## Version und Release

### Veröffentlichung und Releases-Ablage

Commit, Push, Tag, GitHub-Release und Sichtbarkeitsänderungen benötigen einen entsprechenden Nutzerauftrag. Historische abgeschlossene Starter-Aufträge sind keine neue Freigabe. Die lokale Vorbereitung verändert keine GitHub-Auslieferung.

Releases-Ablage: Brieftaube ruft den veröffentlichten GitHub-Release nach `<Dokumente>\Releases\Windows\UpdateChecker\` ab; lokale Builds bleiben unter `build/update-checker/`. Der normale lokale Build benötigt keine GitHub-Anmeldung.

Die Dateien `dotnet-LICENSE.txt`, `dotnet-ThirdPartyNotices.txt` und `windowsdesktop-LICENSE.txt` stammen unverändert aus `Microsoft.NETCore.App.Runtime.win-x64` und `Microsoft.WindowsDesktop.App.Runtime.win-x64` 10.0.14 und werden unter `Lizenzen` mitinstalliert. Für den eigenen Quellcode ist keine Lizenzfreigabe hinterlegt.

## CI

`update-checker-check.yml` führt bei Änderungen am Bereich die Stufen 2 und 3 aus. `update-checker-release.yml` ruft diese Prüfung auf, führt Stufe 4 auf einem gehosteten Runner aus, baut die MSI und veröffentlicht sie mit dem Tag `update-checker/v<Version>`.

## Weitere Hinweise

### Vergleichsgrenzen und Konfiguration

Windows lädt den Katalog aus der separaten Solvex-Collection `windowsApps` und vergleicht ihn mit den 32-/64-Bit-Deinstallationseinträgen von HKLM und HKCU. Installierte Apps werden über `Publisher` exakt der Publisher-ID zugeordnet. Der Windows-Katalog erfordert ein Solvex-Administratorkonto. Store-Apps ohne Deinstallationseintrag werden nicht erkannt. Versionsmetadaten stammen aus Solvex, nicht aus lokalen Installerdateien. Android filtert anhand von `publisherId` und trennt App und Watch.

Der APK-Leser unterstützt binäres Android-XML. Bei AAB-Protobuf erfolgt der Rückfall auf Dateiname und Ordnerstruktur; die Version wird nicht aus beliebigen Bytes geraten. Mehrdeutige Namen werden nicht willkürlich einer App zugeordnet.

Solvex verwendet die vorhandene öffentliche Firebase-Clientkonfiguration. Anmeldung und Storeberechtigungen sind weiterhin erforderlich. Echte Passwörter und Zugriffstokens bleiben im Arbeitsspeicher; nur ausdrücklich gemerkte Refresh-Tokens werden benutzergebunden mit Windows DPAPI verschlüsselt abgelegt. Persönliche Einstellungen und Token-Dateien unter `%LOCALAPPDATA%\de.solvex.updatechecker` gehören nicht ins Repository. `UPDATECHECKER_DATA_ROOT` erlaubt ein ausdrücklich isoliertes Profil; vor dem Teststart dort `AutoCheck=false` und einen leeren Android-Ordner setzen, um den automatischen produktiven Abgleich zu verhindern.
