Brieftaube 1.1

Neu in 1.1: „Mit GitHub anmelden“ funktioniert jetzt. Ein Klick zeigt einen Code, den du auf github.com bestätigst; einen Token musst du dafür nicht mehr anlegen. Ein bereits gespeicherter Token gilt weiter.

Brieftaube legt die veröffentlichten Releases aller Repositories deines GitHub-Kontos automatisch und geprüft in der Releases-Ablage ab. Es läuft im Infobereich, prüft beim Start und alle 30 Minuten, kontrolliert jede Datei gegen den SHA-256-Digest von GitHub und überschreibt nie eine abweichende vorhandene Datei. Neue Repositories werden ohne Programmänderung erkannt; Hinweise zeigen, wo Brieftaube Angaben ergänzen musste.

Knuddels-UserApps werden geprüft, entpackt und mit dem Manifest abgeglichen bereitgelegt; ein Klick gibt sie frei, auf Wunsch je Produkt automatisch. Die Anmeldung erfolgt per GitHub-Gerätecode oder mit einem Fine-grained Token und liegt verschlüsselt in der Windows-Anmeldeinformationsverwaltung.

Die MSI installiert nach C:\Program Files\Solvex\Brieftaube und richtet beim ersten Start Anmeldung, Repository-Auswahl, Ablageort und Autostart ein.
