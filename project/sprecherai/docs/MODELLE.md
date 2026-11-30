# Dienst- und Modellübersicht

SprecherAI enthält keine lokalen TTS-Modelle. Die Anwendung verwendet die ElevenLabs-API und bietet Eleven v4, Eleven v4 Turbo und Eleven v3 zur Auswahl. Verfügbare Stimmen und Modelle richten sich nach dem Konto und dem aktuellen Angebot des Dienstes.

Audio-Tags in eckigen Klammern steuern unter anderem Emotion, Stimmführung, Tempo, Pausen und hörbare Reaktionen. Die deutsche Regie-Auswahl fügt englische Tags an der Cursorposition ein. v4, v4 Turbo und v3 unterstützen Audio-Tags; SSML-`break`-Tags sind für v4/v3 ungeeignet. `[pause]` und `[long pause]` erzeugen kontextabhängige Pausen, keine fest eingestellte Dauer.

Quellen: [Audio-Tags](https://elevenlabs.io/docs/help-center/product/core-capabilities/text-to-speech/how-do-audio-tags-work-with-eleven-v3-and-v4), [Pausen](https://elevenlabs.io/docs/help-center/product/core-capabilities/text-to-speech/how-can-i-add-pauses), [Stimmensuche](https://elevenlabs.io/docs/api-reference/voices/search), [Spracherzeugung](https://elevenlabs.io/docs/api-reference/text-to-speech/convert).
