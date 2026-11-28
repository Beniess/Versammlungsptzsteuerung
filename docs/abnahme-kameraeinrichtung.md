# Abnahme: Kameraeinrichtung und Diagnose

Diese Kriterien wurden vor der Implementierung festgelegt. Eine erfüllte
Einzelprüfung ersetzt nicht die Prüfung mit einer echten Kamera.

**Status des Branches: nicht abgenommen.** Bislang sind nur die getrennte
RTSP-TCP-Portprüfung und erste verständlichere Hinweise umgesetzt. Die
automatische Kameraerkennung, Profilabfrage, tatsächliche Bildprüfung des
Entwurfs, automatische Übernahme und der Diagnosebericht fehlen noch. Der
Windows-Build und die nativen Prüfungen sind in der aktuellen Linux-Umgebung
nicht nachgewiesen.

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
  Zugangsdaten werden nur an das gewählte Ziel gesendet, nicht an unbekannte
  Weiterleitungen oder von Geräten gelieferte fremde Adressen.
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
