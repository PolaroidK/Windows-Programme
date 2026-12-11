# Änderungen

## Version 1.4 – 11. Dezember 2026

- Ablagebuch: Brieftaube verzeichnet jede selbst abgelegte Datei mit SHA-256-Prüfsumme. Erscheint eine neue Version, werden diese eigenen älteren Dateien ersetzt (gleicher Name) beziehungsweise nach vollständiger Ablage entfernt (Version im Dateinamen) – auch wenn das ältere Release auf GitHub nicht mehr existiert. Seit dem Ablegen veränderte Dateien und fremde Dateien bleiben unverändert; eine veränderte ältere Datei wird als Hinweis gemeldet.

## Version 1.3 – 9. Dezember 2026

- Neue Auslieferungsart „Browser“ für Userscripts (`*.js`): Ablage unter `<Ablage>\Browser\<Produkt>` statt unter „Sonstige“ mit Hinweis.

## Version 1.2 – 9. Dezember 2026

- Gleichnamige Dateien eines älteren Releases desselben Produkts werden in der Ablage durch die neue Version ersetzt (geprüft über die SHA-256-Prüfsummen der älteren Releases). Abweichende Dateien, die keinem Release entsprechen, bleiben unverändert.

## Version 1.1 – 4. Dezember 2026

- Anmeldung mit „Mit GitHub anmelden“ per Gerätecode freigeschaltet (GitHub-App „Brieftaube (Solvex)“); der Fine-grained Token bleibt als Alternative.

## Version 1.0 – 4. Dezember 2026

- Erste Version: Programm im Infobereich, das veröffentlichte Releases aller Repositories des angemeldeten GitHub-Kontos beim Start und im eingestellten Abstand geprüft in der Releases-Ablage ablegt.
- Anmeldung per GitHub-Gerätecode oder Fine-grained Token, gespeichert in der Windows-Anmeldeinformationsverwaltung; Abmelden jederzeit möglich.
- Ablage unter `<Ablage>\<Art>\<Produkt>` mit SHA-256-Prüfung, atomarem Ablegen und ohne Überschreiben abweichender Dateien; Android-Unterordner aus `signing/release.json`, sichtbare Hinweise bei Ersatzannahmen.
- Knuddels-UserApps: Prüfung, Entpacken, exakter Abgleich mit dem Manifest und Freigabe per Klick oder automatisch je Produkt.
- MSI-Installation unter `C:\Program Files\Solvex\Brieftaube`, Autostart, Einrichtung beim ersten Start und Windows-Benachrichtigungen.
