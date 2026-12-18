# Änderungen

## Version 1.0 – 18. Dezember 2026

- Erste Version von Kontaktkur: Kontakte eines Android-Handys über die Kontaktkur-App im WLAN lesen, bearbeiten, Dubletten zusammenführen, in ein Zielkonto umziehen, Nummern vereinheitlichen, vor jeder Übertragung sichern und aus Sicherungen wiederherstellen.
- Kontakte direkt am PC pflegen: Namensteile, Telefon, E-Mail, Adresse, Geburtstag und Jahrestag, Firma, Webseite, Beziehung, Spitzname, Notiz, Gruppen und Favorit.
- Bereich „Gruppen“: Gruppen je Konto anlegen, umbenennen und löschen, nach Konto filtern und leere Gruppen gesammelt löschen; die Kontakte einer gelöschten Gruppe bleiben erhalten, Systemgruppen wie „Meine Kontakte“ bleiben unverändert. Neue Gruppen lassen sich auch direkt im Kontakt anlegen.
- Übertragen wird nur, was am PC tatsächlich geändert wurde; leere Angaben, die das Handy selbst anlegt, bleiben unberührt.
- Kompakte Kontaktliste: Konten in Kurzform, jede Telefonnummer nur einmal, auch wenn sie in mehreren Einträgen verschieden geschrieben ist.
- Alle Bereiche und Listeneinträge sind für Screenreader und andere Bedienungshilfen erreichbar und tragen lesbare Namen.
- Eigenes Design in Indigo und Lavendel mit hellem und dunklem Modus nach der Windows-Einstellung.
- Protokollvertrag `contracts/protokoll.json` in Version 2 mit Kopplung per QR-Code und TLS 1.3; die Kontaktliste enthält die Gruppen der Konten, Änderungspakete können Gruppen anlegen, umbenennen und löschen.
- MSI mit Firewall-Freigabe nur in privaten Netzen.
