# Abnahme: Kameraeinrichtung und Diagnose

Diese Kriterien wurden vor der Implementierung festgelegt. Eine erfüllte
Einzelprüfung ersetzt nicht die Prüfung mit einer echten Kamera.

**Status: vom Auftraggeber mit der nachfolgenden Sicherheitsabweichung
freigegeben; Windows- und Kameranachweise bleiben offen.** ONVIF-Suche,
Profilabfrage, VISCA-Portsuche, RTSP-Antwortprüfung ohne Passwort,
Bildprüfung mit und ohne Zugangsdaten und Diagnosebericht sind implementiert.
Der eingesetzte VLC-Player kann bei RTSP-Weiterleitungen Zugangsdaten an ein
anderes Ziel senden; eine Begrenzung ist nicht implementiert. Die Prüfung nutzt
denselben Player wie die reguläre Vorschau. Bei erfolgreicher
Prüfung werden Werte in den Entwurf übernommen; Speichern erfordert eine
explizite Aktion. ONVIF-Stream-Adressen mit Query oder Fragment werden nicht
automatisch übernommen, da sie Zugangstokens enthalten können. Der
Windows-Build, native Prüfungen und die echte Kamera
sind in der aktuellen Linux-Umgebung nicht nachgewiesen.

## Bedienung

- Die Einstellungen erklären Kameraadresse, VISCA-TCP-Port und vollständige
  RTSP-Adresse getrennt. Das Webbild und ein erfolgreicher Steuerungstest
  gelten nicht als Videonachweis.
- Eine ausdrücklich gestartete ONVIF-Suche zeigt gefundene Geräte zur Auswahl.
  Sie läuft begrenzt und ist abbrechbar. Es gibt keinen IP-Bereichsscan.
- Für das ausgewählte Gerät werden vorhandene Medienprofile und ihre
  Stream-Adressen gelesen. Erforderliche Zugangsdaten werden erfragt; weder
  Kennwörter noch Kameraeinstellungen werden geraten oder verändert.
- Eine Stream-Adresse wird erst nach einem tatsächlich angezeigten Bild
  übernommen. Ein VISCA-TCP-Port wird nur nach gültiger Antwort auf eine
  nicht bewegende Anfrage übernommen. Fehler oder Abbruch überschreiben keine
  gespeicherte Einrichtung. Bei mehreren Geräten erfolgt keine stille Auswahl.
- Die manuelle Einrichtung bleibt benutzbar. Wird keine Kamera oder kein
  passendes Profil gefunden, erklärt die Oberfläche die nächsten Schritte.

## Diagnose und Sicherheit

- Steuerung und Livebild sind getrennt prüfbar. Die Oberfläche unterscheidet
  Eingabefehler, Namensauflösung, TCP-Verbindungsfehler, nicht verfügbaren
  Player und Zeitüberschreitung; weitere Ursachen werden nur bei verlässlichem
  Nachweis eindeutig benannt. Ein offener Port ist kein Bildnachweis.
- Ein Test benennt, ob er Entwurf oder gespeicherte Werte verwendet, speichert
  nichts ohne ausdrückliche Aktion und erhält bestehende Verbindungen und
  Fotos. Bereits geöffnete Vorschau und laufende Kameraaufträge dürfen nicht
  unbemerkt gestört werden.
- Proben erfolgen nur nach Benutzeraktion, zeitlich begrenzt und mit Abbruch.
  **Abweichung vom ursprünglichen Kriterium:** Der Player kann
  RTSP-Weiterleitungen folgen und dabei Zugangsdaten an andere Ziele senden.
  Die Oberfläche und Anleitung weisen darauf hin. ONVIF-Abfragen bleiben auf
  das gewählte Gerät beschränkt.
- Ein kopierbarer Diagnosebericht enthält nur freigegebene strukturierte
  Angaben, keine Zugangsdaten, vollständigen URLs oder rohen Playerprotokolle.
  Der Inhalt ist vor dem Kopieren sichtbar.
- Nicht unterstützte `rtsps`-Adressen werden ausdrücklich erklärt, ohne
  bestehende Dateien oder Einstellungen still zu verändern.

## Nachweise

- Automatisierte Tests decken Suche, mehrere Geräte, Auswahl, Authentifizierung,
  Profile, fremde Endpunkte, TCP-Fehler, Zeitüberschreitung, Abbruch,
  Übernahmebedingungen und Geheimnisschutz ab. Testendpunkte sind lokal.
- Unter Windows werden die native Oberfläche, tatsächliche RTSP-Frames,
  Foto, erneutes Verbinden, Abbruch und Schließen geprüft. Bei nicht verfügbarer
  Windows-Umgebung bleiben diese Nachweise ausdrücklich offen.
- Ein echter Kameratest ist vor der Behauptung gerätespezifischer
  Kompatibilität erforderlich.

## Bisheriger Nachweis im Entwicklungsbranch

- Die gezielten Core-Fälle für ONVIF, RTSP, VISCA, Übernahme und
  Foto-Fehlerweitergabe wurden unter Linux mit vorhandenem .NET 11 und
  Runtime-Rollforward ausgeführt. Dies ersetzt nicht den vorgegebenen
  .NET-10- und Windows-Nachweis.
- Der vollständige Core-Testlauf hat unter dieser Umgebung fünf Fehler, die
  bereits vor den Änderungen auftraten: vier erwartete Schreibfehler und ein
  Fall mit einer geöffneten Datei. Die Ursache ist nicht abschließend geklärt.
- Windows-Serviceadapter und die geänderten UI-C#-Dateien wurden mit dem
  vorhandenen SDK übersetzt. Für die UI-Übersetzung wurden XAML-Stubs
  verwendet; weder der vollständige Windows-Build noch native UI-Tests oder
  ein Kamera- und Bildnachweis sind damit erbracht.
- Für die Bildprüfung ohne Zugangsdaten gibt es einen nativen
  Loopback-Testfall; dessen Ausführung bleibt offen.
- Für die Weitergabe von Zugangsdaten an den Bildprüfungsadapter wurde ein
  Servicetest ergänzt; seine Ausführung wurde in dieser Sitzung nicht
  genehmigt. Ein nativer Nachweis für authentifizierte RTSP-Frames steht
  ebenfalls noch aus.
- Ein ergänzter Test für geänderten Benutzernamen bei beibehaltenem Passwort
  wurde übersetzt, konnte unter Linux aber nicht ausgeführt werden: Die
  benötigte Windows-Desktop-Runtime ist nicht vorhanden.
