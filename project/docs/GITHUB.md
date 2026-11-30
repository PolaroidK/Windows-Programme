# GitHub-Einrichtung und Releasewege

Diese Anleitung beschreibt die vorbereitete Konfiguration. Das Repository liegt bisher nur lokal; GitHub-Läufe und veröffentlichte Releases sind noch nicht nachgewiesen.

## Repository und Prüfungen

Das neue Repository benötigt einen festgelegten Eigentümer, eine Sichtbarkeit und ein `origin`-Remote. Der Arbeitsstand wird nach entsprechender Beauftragung committed und übertragen. Die vier Windows-Builds benötigen keine zusätzlichen Repository-Secrets. Der Zugriff auf ein privates Repository setzt die entsprechende Berechtigung voraus.

Die Bereichsworkflows prüfen Änderungen auf `main`, Pull Requests und passende Produkt-Tags. Sie lassen sich auch manuell ausführen. `publish` ist standardmäßig `false`; eine Veröffentlichung erfordert einen gesonderten Auftrag. Für manuelle Läufe muss die Workflowdatei auf dem Standardbranch vorhanden sein.

| Produkt | Workflow | Bereichstag | Freigegebener Installer | Lokale Ablage unter Dokumente |
| --- | --- | --- | --- | --- |
| AblageLotse | `ablage-lotse-ci.yml` | `ablage-lotse/v1.1` | `AblageLotse-Setup-1.1-win-x64.exe` | `Releases/Windows/AblageLotse/` |
| MD ReadEdit | `md-readedit-ci.yml` | `md-readedit/v1.0` | `MDReadEdit-1.0-Setup.exe` | `Releases/Windows/MD ReadEdit/` |
| SprecherAI | `sprecherai-checks.yml` | `sprecherai/v1.0` | `SprecherAI-1.0-Setup.exe` | `Releases/Windows/SprecherAI/` |
| UpdateChecker | `update-checker-windows.yml` | `update-checker/v1.0` | `UpdateChecker-Setup-1.0.exe` | `Releases/Windows/UpdateChecker/` |

Die Tags werden aus der jeweiligen Produktversion abgeleitet und müssen auf den geprüften Versionscommit zeigen. Vor der Übertragung sind die lokalen Bereichstags und ihre Commit-Zuordnung zu prüfen. Ein Tag-Push prüft den Bereich und lädt ein kurzlebiges Actions-Artefakt hoch; er veröffentlicht keinen Release automatisch.

## Beauftragte Veröffentlichung und lokale Ablage

Für einen freigegebenen Produktrelease den zugehörigen Workflow auf dem passenden Bereichstag ausdrücklich mit `publish=true` starten. Der Releasejob wartet auf den erfolgreichen Prüfjob desselben Laufs und überträgt dessen Installer. Die Erstellung vorhandener Releases wird abgewiesen. Die Actions-Artefakte sind nur für die Übergabe vorgesehen und werden nach einem Tag gelöscht.

Nach erfolgreicher Veröffentlichung legt das gemeinsame Werkzeug den veröffentlichten Installer anhand des passenden Tags und bestätigten GitHub-SHA-256-Digests lokal ab:

```powershell
pwsh -NoProfile -File project/tools/Publish-WindowsRelease.ps1 -Area update-checker
```

Als Bereich sind `ablage-lotse`, `md-readedit`, `sprecherai` und `update-checker` zulässig. Der Arbeitsstand muss sauber sein und der betroffene Produktbereich darf sich seit dem Tag nicht verändert haben. Der GitHub-Tag muss auf denselben Commit zeigen. Änderungen in anderen Bereichen blockieren den Export nicht. GitHub CLI, Leserechte und der veröffentlichte Asset-Digest sind erforderlich. Der Download wird vor der Ablage geprüft; eine abweichende oder fehlende Prüfsumme verhindert das Ersetzen einer vorhandenen Datei.

## Noch offen

Vor dem ersten echten Release müssen die GitHub-Läufe, Berechtigungen, Installationsprüfungen auf dem Runner und der tatsächliche Download geprüft werden. Die Programme werden derzeit ohne eigenes Authenticode-Zertifikat gebaut. Die Regeln und produktbezogenen Auslieferungsverträge stehen in [agent-rules.json](../../agent-rules.json).
