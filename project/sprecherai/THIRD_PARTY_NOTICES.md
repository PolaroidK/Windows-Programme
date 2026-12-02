# Drittanbieterhinweise

SprecherAI verwendet .NET 10, NAudio und RecursiveAI.OneAudio. Lizenzhinweise liegen im installierten Unterordner `licenses`.

Für den MP3-Export wird das unveränderte Windows-x64-Kommandozeilenprogramm [mp3rgain 3.16.1](https://github.com/M-Igashi/mp3rgain/releases/tag/v3.16.1) mitgeliefert und als separater Prozess aufgerufen. Es verwendet standardmäßig die MP3Gain-kompatible ReplayGain-1.0-Analyse mit 89 dB. Die MIT-Lizenz sowie Lizenztexte und genaue Quellpaketlinks der Abhängigkeiten stehen in `licenses/mp3rgain-LICENSE-MIT.txt` und `licenses/mp3rgain-THIRD-PARTY.txt`. Dazu gehören die MPL-2.0-Komponenten von Symphonia und id3; ihre vollständigen unveränderten Quellen sind über die dort verlinkten versionsgebundenen Quellpakete erhältlich.

SprecherAI enthält weder ElevenLabs-Modelle noch einen API-Schlüssel. Der externe Dienst wird über seine API angesprochen. Dafür gelten die Nutzungsbedingungen und Datenschutzbestimmungen von ElevenLabs sowie der vom Nutzer gewählte Tarif.
