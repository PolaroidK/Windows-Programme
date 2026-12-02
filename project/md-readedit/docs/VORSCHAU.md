# Vorschau erzeugen

Die isolierte WPF-/WebView2-Aufnahme verwendet synthetische Dokumente und ein getrenntes Profil. Die Befehle laufen unter Windows im Repository-Stamm. Voraussetzungen und weitere Angaben stehen in der [Entwicklungsanleitung](ENTWICKLUNG.md).

```powershell
python -B project/md-readedit/tools/build.py check --update-preview
```

Prüfausgabe: `build/md-readedit/`. Die verwendeten Vorschaubilder liegen unter `project/md-readedit/docs/screenshots/md-readedit-leseansicht.png`. Vor einer Übernahme Inhalt, Lesbarkeit und ausschließlich synthetische Angaben prüfen.

Die JSON-Aufnahme entsteht zusätzlich unter `build/md-readedit/json-preview.png`. Nach Sichtprüfung kann sie als `project/md-readedit/docs/screenshots/md-readedit-json.png` übernommen werden. Der JSON-Editor wird ebenfalls synthetisch unter `build/md-readedit/json-editor-preview.png` aufgenommen.
