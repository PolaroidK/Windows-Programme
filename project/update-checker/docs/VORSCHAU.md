# Vorschau erzeugen

Die isolierte WPF-Aufnahme verwendet synthetische Pakete und simuliertes HTTP. Sie entsteht im Oberflächentest „Plattformnavigation und Suche filtern die angezeigten Ergebnisse“, wenn `UPDATECHECKER_VORSCHAU=1` gesetzt ist; der Test rendert das echte Fenster nach dem Abgleich außerhalb der Arbeitsfläche, ohne Fokus und Desktopaufnahme. Die Befehle laufen unter Windows im Repository-Stamm. Voraussetzungen und weitere Angaben stehen in der [Entwicklungsanleitung](ENTWICKLUNG.md).

```powershell
$env:UPDATECHECKER_VORSCHAU = '1'
dotnet test project/update-checker/tests/UpdateChecker.Tests/UpdateChecker.Tests.csproj -c Release --filter "FullyQualifiedName~NavigationUndSuche"
Remove-Item Env:\UPDATECHECKER_VORSCHAU
```

Prüfausgabe: `build/update-checker/preview-candidate.png` (wird überschrieben). Die verwendeten Vorschaubilder liegen unter `project/update-checker/docs/screenshots/update-checker.png`. Vor einer Übernahme Inhalt, Lesbarkeit und ausschließlich synthetische Angaben prüfen.
