# Vorschau erzeugen

Die isolierten WPF-Aufnahmen verwenden synthetische Daten. Die Befehle laufen unter Windows im Repository-Stamm. Voraussetzungen und weitere Angaben stehen in der [Entwicklungsanleitung](ENTWICKLUNG.md).

```powershell
pwsh -NoProfile -File project/ablage-lotse/tools/capture.ps1
```

Prüfausgabe: `build/ablage-lotse/screenshots/`. Die verwendeten Vorschaubilder liegen unter `project/ablage-lotse/docs/screenshots/`. Vor einer Übernahme Inhalt, Lesbarkeit und ausschließlich synthetische Angaben prüfen.
