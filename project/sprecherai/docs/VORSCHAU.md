# Vorschau erzeugen

Die Offscreen-Aufnahmen verwenden synthetische Stimmen und Medien ohne externe Anfragen. Die Befehle laufen unter Windows im Repository-Stamm. Voraussetzungen und weitere Angaben stehen in der [Entwicklungsanleitung](ENTWICKLUNG.md).

```powershell
pwsh -NoProfile -File project/sprecherai/tools/Capture-Screenshot.ps1 -OutputPath build/sprecherai/sprecherai-pruefung.png
pwsh -NoProfile -File project/sprecherai/tools/Capture-Screenshot.ps1 -Workspace Contribution -Width 1080 -Height 820 -OutputPath build/sprecherai/sprecherai-beitrag-pruefung.png
```

Prüfausgabe: `build/sprecherai/`. Die verwendeten Vorschaubilder liegen unter `project/sprecherai/docs/screenshots/`. Vor einer Übernahme Inhalt, Lesbarkeit und ausschließlich synthetische Angaben prüfen.
