# Änderungen

## Version 1.2 – 11. Dezember 2026

- Dateizuordnungen auf die Solvex-Kennung umgestellt: Die MSI registriert „Öffnen mit“ für `.md`, `.markdown` und `.json` über `de.solvex.mdreadedit.markdown` und `de.solvex.mdreadedit.json`. Die bisherigen Kennungen `MDReadEdit.Markdown` und `MDReadEdit.Json` bleiben als ausgeblendeter Verweis auf dieselbe App bestehen, damit eine gewählte Standard-App weiter funktioniert; Windows kann einmalig nach der App fragen. Die Deinstallation entfernt alte und neue Kennungen.

## Version 1.1 – 4. Dezember 2026

- Solvex-Identität: Hersteller Solvex, technische Kennung `de.solvex.mdreadedit`, Installation unter `C:\Program Files\Solvex\MD ReadEdit`. Einstellungen und WebView2-Profil werden beim ersten Start aus `%LOCALAPPDATA%\MD ReadEdit` übernommen; eine Installation im bisherigen Programmordner entfernt das Setup selbst.

- Lange JSON-Dokumente beginnen übersichtlich mit eingeklappten Unterabschnitten; Listeneinträge verwenden vorhandene Titel. Dateinamen und technische Schlüssel bleiben korrekt, und Markdown-Links im Text sind sicher anklickbar.

- JSON als lesbares Dokument mit lesbaren Überschriften, aufgeklappten, einklappbaren Bereichen und Listen darstellen. Der JSON-Editor hebt Werte und Schlüssel passend zum Design hervor und bietet eine rückgängig machbare Formatierung.

- JSON-Objektüberschriften wiederholen keine langen Werte; Textwerte verwenden die normale Lesefarbe.

- Markdown- und JSON-Darstellung fachlich getrennt; Dokumentation und Prüfabläufe angepasst.

## Version 1.0 – 1. Dezember 2026

- MD ReadEdit liest und bearbeitet Markdown- und JSON-Dateien in einer Windows-Anwendung.
