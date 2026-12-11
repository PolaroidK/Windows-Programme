Brieftaube 1.4

Neu in 1.4: Brieftaube räumt seine eigenen älteren Versionen auf. Jede abgelegte Datei wird mit Prüfsumme im Ablagebuch verzeichnet; erscheint eine neue Version eines Produkts, ersetzt Brieftaube die eigene ältere Datei gleichen Namens beziehungsweise entfernt ältere Dateien mit Version im Namen (etwa `Programm-1.0.msi` neben `Programm-1.1.msi`). Das gilt für MSI, APK, Userscripts und alle anderen Dateiarten und auch dann, wenn das ältere Release auf GitHub bereits gelöscht ist.

Unangetastet bleiben Dateien, die seit dem Ablegen verändert wurden (mit Hinweis), und Dateien, die nicht von Brieftaube stammen. Dateien aus der Zeit vor 1.4 kennt das Ablagebuch noch nicht: Bereits doppelt liegende ältere Versionen bitte einmalig von Hand löschen; eine dadurch gemeldete abweichende Datei gleichen Namens ebenfalls löschen, dann legt Brieftaube die aktuelle Fassung neu ab.
