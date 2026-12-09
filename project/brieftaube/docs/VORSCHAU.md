# Vorschau erzeugen

Die Vorschau führt zwei echte Abgleiche gegen die simulierte GitHub-API mit erfundenen Repositories des Kontos „beispiel-konto“ aus und rendert danach das echte Hauptfenster außerhalb der Arbeitsfläche, ohne Fokus und ohne Desktopaufnahme. Programmdaten liegen unter der Build-Ausgabe; angezeigt wird die erfundene Ablage `C:\Beispiel\Releases`. Die echten Einstellungen, die Releases-Ablage, die Anmeldeinformationsverwaltung und eine laufende Brieftaube bleiben unberührt, weil die Vorschau den Programmstart (Einzelinstanz, Infobereich, Dienste des Benutzers) nicht ausführt. Die Befehle laufen unter Windows im Repository-Stamm; Voraussetzungen stehen in der [Entwicklungsanleitung](ENTWICKLUNG.md).

```powershell
dotnet run --project project/brieftaube/tests/Brieftaube.Tests/Brieftaube.Tests.csproj -c Release -- --vorschau
```

Prüfausgabe: `build/brieftaube/preview-candidate.png` (wird überschrieben). Das verwendete Vorschaubild liegt unter `project/brieftaube/docs/screenshots/brieftaube-hauptfenster.png`. Vor einer Übernahme Inhalt, Lesbarkeit und ausschließlich synthetische Angaben prüfen.
