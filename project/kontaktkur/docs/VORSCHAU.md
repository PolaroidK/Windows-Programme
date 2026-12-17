# Vorschau erzeugen

Die Aufnahme verwendet ausschließlich erfundene Kontakte. Das Vorschauwerkzeug startet den Kontaktkur-Server auf 127.0.0.1, koppelt die TestApp (die Nachbildung der Android-App aus den Tests) mit einem frischen Code, lädt die Kontakte und rendert das echte Hauptfenster außerhalb der Arbeitsfläche, ohne Fokus und ohne Desktopaufnahme. Der Datenordner liegt unter `build/kontaktkur/tests/` und wird danach entfernt. Die Befehle laufen unter Windows im Repository-Stamm; Voraussetzungen stehen in der [Entwicklungsanleitung](ENTWICKLUNG.md).

```powershell
dotnet run --project project/kontaktkur/tests/Kontaktkur.Tests/Kontaktkur.Tests.csproj -c Release -- --vorschau
```

Prüfausgabe: `build/kontaktkur/preview-candidate.png` (wird überschrieben). Das verwendete Vorschaubild liegt unter `project/kontaktkur/docs/screenshots/kontaktkur.png`. Vor einer Übernahme Inhalt, Lesbarkeit und ausschließlich synthetische Angaben prüfen; echte Kontakte gehören nie in ein Vorschaubild.

Für die Sichtprüfung des Designs rendert `-- --vorschau-alle` alle Bereiche in hell und dunkel sowie die Dialoge „Handy koppeln“ und „Änderungen prüfen“ nach `build/kontaktkur/preview-*.png`. Diese Bilder sind nur Prüfausgabe; der Koppeln-Dialog zeigt den echten Rechnernamen und gehört deshalb nie ins Repository.
