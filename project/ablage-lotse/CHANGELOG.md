# Änderungen

## Version 1.3 – 4. Dezember 2026

- Zugänge: Archive mit globalem pax-Kopfeintrag (etwa aus Python oder `git archive`) werden gelesen; bisher brach das Abgleichen mit „unzulässiger Eintrag“ ab.

## Version 1.2 – 4. Dezember 2026

- Eingang und Archiv sind feste, bei Bedarf angelegte Sonderordner: Sie funktionieren auch, wenn das Datenarchiv sie leer nicht enthält.
- Zugänge als geschützter Bereich: Beim Abgleichen werden geänderte Zugänge mit GnuPG neu zu `Zugänge/Zugangsdaten.tar.gpg` verschlüsselt, neuere Archive von GitHub automatisch entpackt und Kollisionen mit einem anderen Gerät zur Entscheidung vorgelegt. Das Passwort wird einmal je Sitzung abgefragt und nur im Speicher gehalten; Klartext wird nie mitgesichert.
- Solvex-Identität: Hersteller Solvex, technische Kennung `de.solvex.ablagelotse`, Installation unter `Programme\Solvex\AblageLotse`.
- Das Profil unter `%LOCALAPPDATA%\AblageLotse` wird beim ersten Start nach `%LOCALAPPDATA%\de.solvex.ablagelotse` übernommen; eine bisherige Installation im alten Programmordner entfernt das Setup selbst.
- Bereichsdokumentation und Prüfabläufe an den gemeinsamen Repository-Standard angepasst.

## Version 1.1 – 1. Dezember 2026

- AblageLotse unterstützt beim Ordnen und Wiederfinden von Dateien in einem eigenen Archiv.
