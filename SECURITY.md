# Sicherheitsrichtlinie

## Geltung

Diese Richtlinie gilt für die Programme dieses Repositorys, die sich an Nutzerkonten anmelden oder fremde persönliche Daten verarbeiten:

- **UpdateChecker** (`project/update-checker`): meldet sich am Solvex-Konto an, um den Solvex-Katalog und den
  Solvex Appstore abzufragen. Eine gemerkte Anmeldung liegt als an das Windows-Konto gebundenes, mit DPAPI
  verschlüsseltes Refresh-Token unter `%LOCALAPPDATA%\de.solvex.updatechecker`; Passwörter werden nicht
  gespeichert.
- **Brieftaube** (`project/brieftaube`): meldet sich über die GitHub-App „Brieftaube (Solvex)“ per Gerätecode
  oder mit einem Fine-grained Token am GitHub-Konto an. Die Anmeldung liegt in der
  Windows-Anmeldeinformationsverwaltung des Benutzers; Tokens erscheinen nie im Protokoll.
- **Kontaktkur** (`project/kontaktkur`): verarbeitet die Kontakte eines Handys, also Daten anderer Menschen, und
  nimmt im lokalen Netz Verbindungen der gekoppelten Kontaktkur-App an (TLS 1.3, Zertifikat per QR-Code
  festgelegt, Einmalcode zum Koppeln). Gespeichert werden nur Hashes der Gerätetoken; das Serverzertifikat liegt
  DPAPI-geschützt und die Sicherungen im Klartext unter `%LOCALAPPDATA%\de.solvex.kontaktkur`. Die Firewall-Freigabe
  gilt nur in privaten Netzen. Meldungen bitte ohne echte Kontaktdaten, Sicherungen oder Kopplungsdateien.

AblageLotse, MD ReadEdit und SprecherAI betreiben kein eigenes Backend und melden sich an keinem eigenen Dienst
an. Fehler dieser Programme werden über den normalen Weg in den Bereichsüberblicken gemeldet; Sicherheitslücken
dürfen trotzdem über den unten beschriebenen privaten Weg gemeldet werden.

Sicherheitskorrekturen werden für den aktuellen Stand des `main`-Branches und die jeweils neueste veröffentlichte
Version bewertet. Ältere Installer und lokale Builds erhalten keine zugesicherte Unterstützung.

## Schwachstellen melden

Bitte Sicherheitslücken nicht öffentlich offenlegen. Verantwortlich ist Solvex
([PolaroidK](https://github.com/PolaroidK)); Meldungen gehen für jedes Produkt privat dorthin. Bitte beschreiben:

- betroffenes Produkt, Komponente und Version,
- reproduzierbare Schritte, möglichst mit synthetischen Beispielen,
- mögliche Auswirkungen,
- bekannte Umgehungen oder einen Fix-Vorschlag.

Passwörter, Tokens, Token-Dateien, Einstellungsordner, Protokolle mit persönlichen Daten oder persönliche
Dokumente dürfen nicht an einen Bericht angehängt werden.

## Geheimnisse

Die Programme enthalten keine eingebetteten Zugangsdaten. Anmeldungen bleiben je Benutzer in DPAPI-geschützten
Dateien oder in der Windows-Anmeldeinformationsverwaltung. Die Prüf- und Release-Wege benötigen keine
Repository-Secrets; die öffentliche Client-ID von Brieftaube ist kein Geheimnis. Ein versehentlich
veröffentlichter Schlüssel gilt als kompromittiert und wird zuerst widerrufen oder rotiert, bevor die
Git-Historie bereinigt wird.
