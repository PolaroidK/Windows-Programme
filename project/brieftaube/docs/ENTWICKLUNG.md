# Entwicklung und Prüfung

Brieftaube ist ein WPF-Programm für Windows x64 auf .NET 10. Die Produktversion steht in `project/brieftaube/Directory.Build.props` (`<Version>`), ebenso Produktname, Hersteller Solvex und der Name der Auslieferungsdatei (`<ReleaseAsset>`).

## Voraussetzungen

- Windows 10 oder 11 x64 mit dem .NET-SDK aus `project/brieftaube/global.json`.
- PowerShell 7 und Python 3 für die gemeinsamen Teststufen (`project/tools/dotnet-tests/`, `project/tools/select_tests.py`).
- Für die MSI genügt das NuGet-Paket `WixToolset.Sdk`; eine lokale WiX-Installation ist nicht nötig.

## Einrichtung

Die Anmeldung per Gerätecode braucht eine öffentliche Client-ID. Sie ist kein Geheimnis und wird nur im Build gesetzt; ohne sie bietet Brieftaube ausschließlich die Anmeldung mit Fine-grained Token.

### GitHub-App „Brieftaube (Solvex)“ einrichten (empfohlen)

1. Auf GitHub unter **Settings → Developer settings → GitHub Apps → New GitHub App** eine App mit dem Namen „Brieftaube (Solvex)“ anlegen.
2. Homepage-URL: das Repository. Callback-URL und Webhook werden nicht gebraucht; **Webhook → Active** ausschalten.
3. **Enable Device Flow** einschalten.
4. Berechtigungen unter **Repository permissions**: **Contents: Read-only** (Releases, Release-Dateien und `signing/release.json`) und **Metadata: Read-only**. Keine Schreibrechte, keine Kontoberechtigungen.
5. **Where can this GitHub App be installed?** „Only on this account“. Die App anschließend unter **Install App** für das eigene Konto installieren, mit Zugriff auf alle Repositories, damit künftige Repositories ohne Nacharbeit erfasst werden.
6. Die angezeigte **Client ID** (beginnt mit `Iv`) übernehmen. Ein Client Secret wird nicht erzeugt.

Alternativ geht eine OAuth-App mit demselben Namen und eingeschaltetem **Enable Device Flow**; sie fordert den Bereich `repo` an und hat damit mehr Rechte als nötig.

### Client-ID setzen

- Lokal: `dotnet build … -p:GitHubClientId=<Client-ID>` oder dauerhaft in `Directory.Build.props` (`<GitHubClientId>`).
- Release: Repository-Variable `BRIEFTAUBE_GITHUB_CLIENT_ID` unter **Settings → Secrets and variables → Actions → Variables**. Der Release-Weg übergibt sie an den MSI-Build.

### Fine-grained Token als Alternative

Unter **Settings → Developer settings → Personal access tokens → Fine-grained tokens** ein Token für das eigene Konto mit **All repositories** sowie **Contents: Read-only** und **Metadata: Read-only** anlegen und in den Einstellungen einfügen. Läuft es ab, meldet Brieftaube „Anmeldung erforderlich“.

## Aufbau

- `src/Brieftaube.Core/` ohne Oberfläche:
  - `GitHub/`: API-Zugriff mit ETag, Ratenlimit, Weiterleitungen ohne Anmeldedaten auf fremde Hosts und Fehlerarten.
  - `Auth/`: Gerätecode-Anmeldung, Token-Speicher in der Windows-Anmeldeinformationsverwaltung.
  - `Catalog/`: Tags nach Standard, neuestes Release je Bereich, Produktnamen.
  - `Delivery/`: Auslieferungsarten und Ablageverfahren. `DeliveryKinds` ist die einzige Stelle, an der neue Arten ergänzt werden.
  - `Storage/`: Pfade, Einstellungen, Zustand, Protokoll, atomares Schreiben.
  - `Sync/`: Abgleich mit Fehlertrennung je Produkt und Freigabe.
  - `Platform/`: Kennung `de.solvex.brieftaube` und Autostart.
- `src/Brieftaube.App/`: Infobereich, Einzelinstanz, Hauptfenster, Einstellungen und Einrichtung, Benachrichtigungen.
- `tests/Brieftaube.Tests/`: xUnit gegen die simulierte GitHub-API `FakeGitHub` mit Datenordnern unter dem Testausgabeordner in `build/brieftaube/`.
- `installer/`: WiX-Projekt für die MSI (Programme\Solvex\Brieftaube, Startmenüverknüpfung mit AppUserModelID, MajorUpgrade, Entfernen des Autostarts bei der Deinstallation).

Alle Build-Ausgaben liegen unter `build/brieftaube/`.

## Bauen

```powershell
dotnet build project/brieftaube/Brieftaube.slnx -c Release
dotnet build project/brieftaube/installer/Brieftaube.Installer.wixproj -c Release -o build/brieftaube/delivery
```

Der zweite Befehl veröffentlicht die Anwendung eigenständig mit Laufzeit und erzeugt `Brieftaube-<Version>.msi`. Eine Entwicklungsfassung startet mit `dotnet run --project project/brieftaube/src/Brieftaube.App`; sie verwendet den echten Datenordner und die echte Anmeldung des Benutzers.

## Prüfen

Die Teststufen laufen über den Baustein dotnet-tests im Repository-Stamm:

```powershell
pwsh project/tools/dotnet-tests/Test-Stufen.ps1 -Bereich brieftaube -Stufe 1
pwsh project/tools/dotnet-tests/Test-Stufen.ps1 -Bereich brieftaube -Stufe 2
pwsh project/tools/dotnet-tests/Test-Stufen.ps1 -Bereich brieftaube -Stufe 3 -Alle
pwsh project/tools/dotnet-tests/Test-Stufen.ps1 -Bereich brieftaube -Stufe 4
```

Stufe 1 prüft Grundlagen (Einstellungen, Pfade, Autostart in einem Testschlüssel, Schwärzen von Tokens im Protokoll). Stufe 2 führt einen vollständigen Abgleich, einen zweiten Lauf ohne erneute Downloads, Freigabe und Neustart aus. Stufe 3 wählt die Einheiten `abgleich`, `ablage`, `userapp` und `github` aus `testplan.json`. Stufe 4 baut zwei MSI-Versionen und installiert sie nur auf einem GitHub-Runner (Installation, Update, Deinstallation).

Alle Tests laufen gegen die simulierte API; sie verwenden kein echtes Token und berühren weder die echte Releases-Ablage noch die Anmeldeinformationsverwaltung.

### Abnahme

- [ ] MSI auf einem Rechner mit Vorversion installieren: Update ohne Verlust von Einstellungen, Abgleichstand und Ablage.
- [ ] Erststart: Einrichtung erscheint, Anmeldung per Gerätecode gelingt, Versionsangabe im Hauptfenster stimmt.
- [ ] Erster Abgleich legt die veröffentlichten Releases mit korrekten Ordnern ab; eine absichtlich veränderte vorhandene Datei wird gemeldet und nicht überschrieben.
- [ ] Eine Knuddels-UserApp liegt nach dem Abgleich bereit und wird per Klick freigegeben.
- [ ] Ohne Netz meldet der Abgleich den Ausfall im Fenster, behält den bisherigen Stand und holt ihn danach nach.
- [ ] Nach einer Windows-Anmeldung startet Brieftaube unsichtbar im Infobereich; Benachrichtigungen erscheinen unter „Brieftaube“.
- [ ] Deinstallation entfernt Programm, Startmenüeintrag und Autostart; Ablage und Einstellungen bleiben erhalten.

## Vorschau

Die Vorschau entsteht auf ausdrücklichen Aufruf; der Aufnahmeweg steht in [VORSCHAU.md](VORSCHAU.md). Die PNG-Datei `build/brieftaube/preview-candidate.png` auf Lesbarkeit, vollständige Oberfläche und ausschließlich synthetische Angaben prüfen; erst danach `project/brieftaube/docs/screenshots/brieftaube-hauptfenster.png` durch die geprüfte Aufnahme ersetzen. README und Überblick verweisen genau darauf.

## Version und Release

1. `<Version>` in `Directory.Build.props` erhöhen, `CHANGELOG.md` ergänzen und die erste Zeile von `docs/RELEASE_NOTES.md` auf „Brieftaube <Version>“ setzen.
2. Den Tag `brieftaube/v<Version>` auf den geprüften Stand setzen.
3. Den Workflow **Brieftaube Release** auf genau diesem Tag starten: zuerst ohne `publish` als Abnahmelauf, danach mit `publish`.

Der Release-Weg prüft Tag, Versionsstelle und Release-Notes, führt den Prüfweg per `workflow_call` und Stufe 4 aus, baut die MSI mit der Client-ID aus `BRIEFTAUBE_GITHUB_CLIENT_ID` selbst und legt den Release „Brieftaube <Version>“ mit der MSI an. Bestehende Releases werden nicht überschrieben. Releases-Ablage: Brieftaube ruft den veröffentlichten GitHub-Release nach `<Dokumente>\Releases\Windows\Brieftaube\` ab, auch den eigenen; lokale Builds bleiben unter `build/brieftaube/`. Eine neue eigene Version meldet Brieftaube als Benachrichtigung.

## CI

- `.github/workflows/brieftaube-check.yml`: Stufen 1 bis 3 bei Änderungen im Bereich und an den genutzten gemeinsamen Werkzeugen; aufrufbar per `workflow_call`.
- `.github/workflows/brieftaube-release.yml`: Release-Weg nach Standard.
- `.github/workflows/repository-check.yml` prüft im Job `windows_werkzeuge` die gemeinsamen Bausteine dotnet-tests und windows-release.
