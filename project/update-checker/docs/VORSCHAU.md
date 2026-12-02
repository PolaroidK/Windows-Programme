# Vorschau erzeugen

Die isolierte WPF-Aufnahme verwendet synthetische Pakete und simuliertes HTTP. Die Befehle laufen unter Windows im Repository-Stamm. Voraussetzungen und weitere Angaben stehen in der [Entwicklungsanleitung](ENTWICKLUNG.md).

```powershell
dotnet run --project project/update-checker/tests/UpdateChecker.Tests.csproj -c Release -- --capture build/update-checker/preview-candidate.png
```

Prüfausgabe: `build/update-checker/preview-candidate.png`. Die verwendeten Vorschaubilder liegen unter `project/update-checker/docs/screenshots/update-checker.png`. Vor einer Übernahme Inhalt, Lesbarkeit und ausschließlich synthetische Angaben prüfen.
