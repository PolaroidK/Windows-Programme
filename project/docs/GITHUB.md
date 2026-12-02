# GitHub-Einrichtung und Releasewege

Diese Anleitung beschreibt die Konfiguration des privaten GitHub-Repositories und die Releasewege. Für alle vier Bereiche wurden Releases veröffentlicht und die Installer lokal abgeglichen.

## Repository und Prüfungen

Das Repository liegt unter `PolaroidK/Windows-Programme` und ist privat. Die vier Windows-Builds benötigen keine zusätzlichen Repository-Secrets. Der Zugriff auf ein privates Repository setzt die entsprechende Berechtigung voraus.

Die Bereichsworkflows prüfen Änderungen ihres Bereichs auf `main`, Pull Requests und passende Produkt-Tags. Die gemeinsame Stammprüfung prüft Regeldatei, Einstiege, Dokumentation und Workflow-Konfiguration; ihr lokaler Aufruf ist `python -B project/tools/check-repository.py`. Sie lassen sich auch manuell ausführen. `publish` ist standardmäßig `false`; eine Veröffentlichung erfordert einen gesonderten Auftrag. Für manuelle Läufe muss die Workflowdatei auf dem Standardbranch vorhanden sein.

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

Als Bereich sind `ablage-lotse`, `md-readedit`, `sprecherai` und `update-checker` zulässig. Der Arbeitsstand muss sauber sein. Änderungen im Produktbereich seit dem Tag blockieren den Export, außer bei ausdrücklich freigegebenen, nicht zum Build oder Installer gehörenden Dokumenten: `UEBERBLICK.md` in allen Bereichen, bei AblageLotse zusätzlich `docs/ARCHITEKTUR.md` und bei SprecherAI `docs/ENTWICKLUNG.md` sowie `docs/RELEASE_NOTES.md`. Andere Dokumente bleiben von der Ausnahme ausgeschlossen. Der GitHub-Tag muss auf denselben Commit zeigen. Änderungen in anderen Bereichen blockieren den Export nicht. GitHub CLI, Leserechte und der veröffentlichte Asset-Digest sind erforderlich. Der Download wird vor der Ablage geprüft; eine abweichende oder fehlende Prüfsumme verhindert das Ersetzen einer vorhandenen Datei.

## Hinweise

Der Standardbranch `main` ist laut GitHub derzeit nicht geschützt. Die Abfragen für Branch-Schutz und Regelsätze werden für das private Repository mit HTTP 403 und einem Hinweis auf GitHub Pro abgewiesen. Ein vorhandener Schutz oder erforderliche Statusprüfungen sind damit nicht nachgewiesen; der Schutz muss nach Freischaltung der Funktion geprüft und eingerichtet werden. Die Sichtbarkeit des privaten Repositories bleibt unverändert.

Für weitere Releases sind die jeweiligen GitHub-Läufe, Berechtigungen, Installationsprüfungen und Downloads erneut zu prüfen. Die Programme werden derzeit ohne eigenes Authenticode-Zertifikat gebaut. Die Regeln und produktbezogenen Auslieferungsverträge stehen in [agent-rules.json](../../agent-rules.json).

Die Release-Beschreibungen stehen in den jeweiligen `docs/RELEASE_NOTES.md` und sind mit den bestehenden GitHub-Releases abzugleichen. Änderungen veröffentlichter Releases erfordern einen entsprechenden Auftrag.
