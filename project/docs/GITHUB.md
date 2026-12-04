# GitHub-Einrichtung und Releasewege

Diese Anleitung beschreibt die Konfiguration des privaten GitHub-Repositories und die Releasewege. Für AblageLotse, MD ReadEdit, SprecherAI und UpdateChecker wurden Releases veröffentlicht; Brieftaube ist noch nicht veröffentlicht.

## Repository und Prüfungen

Das Repository liegt unter `PolaroidK/Windows-Programme` und ist privat. Die Windows-Builds benötigen keine Repository-Secrets. Der Release-Weg von Brieftaube liest die öffentliche Client-ID der GitHub-App „Brieftaube (Solvex)“ aus der Repository-Variablen `BRIEFTAUBE_GITHUB_CLIENT_ID` (kein Secret). Der Zugriff auf ein privates Repository setzt die entsprechende Berechtigung voraus.

Die Bereichsworkflows prüfen Änderungen ihres Bereichs auf `main`, Pull Requests und passende Produkt-Tags. Die gemeinsame Stammprüfung prüft Regeldatei, Einstiege, Dokumentation und Workflow-Konfiguration; ihr lokaler Aufruf ist `python -B project/tools/check_repository.py`. Sie lassen sich auch manuell ausführen. `publish` ist standardmäßig `false`; eine Veröffentlichung erfordert einen gesonderten Auftrag. Für manuelle Läufe muss die Workflowdatei auf dem Standardbranch vorhanden sein.

| Produkt | Workflows | Letzter Bereichstag | Künftiger Installer | Releases-Ablage durch Brieftaube unter Dokumente |
| --- | --- | --- | --- | --- |
| AblageLotse | `ablage-lotse-check.yml`, `ablage-lotse-release.yml` | `ablage-lotse/v1.1` | `AblageLotse-<Version>.msi` | `Releases/Windows/AblageLotse/` |
| MD ReadEdit | `md-readedit-check.yml`, `md-readedit-release.yml` | `md-readedit/v1.0` | `MDReadEdit-<Version>.msi` | `Releases/Windows/MD ReadEdit/` |
| SprecherAI | `sprecherai-check.yml`, `sprecherai-release.yml` | `sprecherai/v1.0` | `SprecherAI-<Version>.msi` | `Releases/Windows/SprecherAI/` |
| UpdateChecker | `update-checker-check.yml`, `update-checker-release.yml` | `update-checker/v1.0` | `UpdateChecker-<Version>.msi` | `Releases/Windows/UpdateChecker/` |
| Brieftaube | `brieftaube-check.yml`, `brieftaube-release.yml` | noch keiner | `Brieftaube-<Version>.msi` | `Releases/Windows/Brieftaube/` |

Die bis zu den genannten Tags veröffentlichten Installer waren Inno-Setup-EXE-Dateien; die MSI entfernt eine solche Installation beim ersten Einspielen selbst.

Die Tags werden aus der jeweiligen Produktversion abgeleitet und müssen auf den geprüften Versionscommit zeigen. Vor der Übertragung sind die lokalen Bereichstags und ihre Commit-Zuordnung zu prüfen. Ein Tag-Push prüft den Bereich und lädt ein kurzlebiges Actions-Artefakt hoch; er veröffentlicht keinen Release automatisch.

## Beauftragte Veröffentlichung und Releases-Ablage

Für einen freigegebenen Produktrelease den zugehörigen Workflow auf dem passenden Bereichstag ausdrücklich mit `publish=true` starten. Der Releasejob wartet auf den erfolgreichen Prüfjob desselben Laufs und überträgt dessen Installer. Die Erstellung vorhandener Releases wird abgewiesen. Die Actions-Artefakte sind nur für die Übergabe vorgesehen und werden nach einem Tag gelöscht.

Releases werden nur auf GitHub gebaut und veröffentlicht; Nachweis einer Auslieferung ist der veröffentlichte Release mit Tag, Quellcommit und GitHub-Digest der MSI. Releases-Ablage: Brieftaube ruft den veröffentlichten GitHub-Release nach `<Dokumente>\Releases\Windows\<Product>\` ab; lokale Builds bleiben unter `build/<bereich>/`. Kein Skript und kein Workflow dieses Repositories legt dort etwas ab. Version, Produktname und Name der Auslieferungsdatei stehen je Bereich in `Directory.Build.props` (`<Version>`, `<Product>`, `<ReleaseAsset>`).

## Hinweise

Der Standardbranch `main` ist laut GitHub derzeit nicht geschützt. Die Abfragen für Branch-Schutz und Regelsätze werden für das private Repository mit HTTP 403 und einem Hinweis auf GitHub Pro abgewiesen. Der Nutzer arbeitet allein und hat entschieden, auf Branch-Schutz zu verzichten. Die CI läuft weiterhin; ihre Ergebnisse werden nach einem Push geprüft. Die Sichtbarkeit des privaten Repositories bleibt unverändert.

Für weitere Releases sind die jeweiligen GitHub-Läufe, Berechtigungen, Installationsprüfungen und Downloads erneut zu prüfen. Die Programme werden derzeit ohne eigenes Authenticode-Zertifikat gebaut. Die Regeln und produktbezogenen Auslieferungsverträge stehen in [agent-rules.json](../../agent-rules.json).

Die Release-Beschreibungen stehen in den jeweiligen `docs/RELEASE_NOTES.md` und sind mit den bestehenden GitHub-Releases abzugleichen. Änderungen veröffentlichter Releases erfordern einen entsprechenden Auftrag.
