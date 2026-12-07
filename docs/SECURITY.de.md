# Wie neapnote deine Einträge schützt

Diese Seite erklärt, was die Verschlüsselung in neapnote schützt und wo sie nicht hilft. Der erste Teil braucht kein Technikwissen, die Einzelheiten stehen am Ende.

neapnote ist ein kostenloses Hobbyprojekt. Die Nutzung ist freiwillig und erfolgt auf eigene Verantwortung, ohne Gewähr.

## Kurz gesagt

- Deine Einträge bleiben auf deinem Telefon. neapnote hat keinen Server, kein Konto und keinen Zugang zum Internet.
- Sie werden verschlüsselt gespeichert. Wer eine Kopie der Datei bekommt, sieht, an welchen Tagen und zu welcher Uhrzeit in welchem Modul etwas gespeichert wurde, und bei Werten aus Health Connect, welche Art (etwa Puls oder Schritte), aus welcher App und von wann bis wann. Was eingetragen ist und die Werte selbst sieht man nicht.
- Eine Backup-Datei ist mit deiner Passphrase verschlossen. Ohne sie kann niemand die Datei öffnen, auch neapnote nicht.
- neapnote hat **keine eigene Sperre**. Wer dein Telefon entsperren kann, kann neapnote öffnen und alles lesen. Geschützt ist es durch die Displaysperre deines Telefons.
- Ein Report (PDF) und ein CSV-Export sind **nicht** verschlüsselt.

## Was die Verschlüsselung schützt

Sie schützt den Inhalt deiner Einträge in drei Fällen:

**Wenn jemand eine Kopie der Datenbankdatei bekommt.** Android trennt den Speicher jeder App schon von anderen Apps. Die Verschlüsselung von neapnote ist eine zusätzliche Schicht für den Fall, dass trotzdem eine Kopie der Datei nach außen gelangt, etwa wenn der Speicher des Telefons mit besonderen Werkzeugen ausgelesen wird. In der Datei sieht man dann zum Beispiel, dass am 3. März um 21:14 ein Eintrag „Crash“ gespeichert wurde und dass Health Connect am 4. März um 10:12 eine Pulsmessung aus einer bestimmten App geliefert hat. Man sieht nicht, was eingetragen oder gemessen wurde: keine Werte, keine Symptome, keine Notizen. Der Schlüssel zum Lesen verlässt dein Telefon nie.

**Wenn jemand deine Backup-Datei bekommt.** Beispiel: Du hast sie in einem Cloud-Speicher abgelegt, und jemand erhält Zugriff darauf. Ohne die Passphrase ist die Datei nur Zeichensalat. Sichtbar sind nur ihr Name (mit dem Datum, an dem sie entstand) und ihre Größe; im Inneren ist nichts lesbar, auch nicht die Tage.

**Wenn jemand die Datei verändert.** Wird ein Datensatz verändert oder an eine andere Stelle der Datei kopiert, merkt neapnote das beim Lesen und zeigt keine falschen Werte. Nicht bemerkt werden ein gelöschter Datensatz und eine ältere Fassung eines Datensatzes, die zurückgelegt wird.

## Wo sie nicht hilft

- **Ein entsperrtes Telefon.** neapnote hat keine eigene PIN- oder Fingerabdrucksperre. Wer dein entsperrtes Telefon benutzen kann, kann neapnote öffnen. Eine Displaysperre am Telefon schützt davor.
- **Report und CSV.** Sie sind zum Lesen für andere gedacht, zum Beispiel für deine Ärztin oder deinen Arzt, und nicht verschlüsselt. Wer die Datei hat, kann sie lesen. Beim Teilen geht sie an die App, die du auswählst, und eine Kopie bleibt im Speicher von neapnote bis zum nächsten Start der App oder zum nächsten Teilen.
- **Tage, Uhrzeiten und Arten.** Wie oben beschrieben, zeigt eine Kopie der Datenbankdatei, wann es in welchem Modul einen Eintrag gab und welche Arten von Werten Health Connect wann aus welcher App geliefert hat.
- **Das Protokoll.** neapnote führt ein technisches Protokoll ohne Gesundheitsdaten (bis 768 KiB). Es zeigt aber, wann die App benutzt wurde.
- **Schadsoftware mit vollem Zugriff.** Hat jemand die volle Kontrolle über dein Telefon übernommen (etwa über Schadsoftware mit Root-Rechten), kann er deine Einträge genauso lesen wie neapnote.
- **Zwischenablage und Tastatur.** Eine kopierte Passphrase wird nach 60 Sekunden aus der Zwischenablage entfernt, ein Zwischenablage-Manager oder der Verlauf der Tastatur kann sie aber behalten. Deine Tastatur-App kann Wörter lernen, die du in Notizen oder eigene Einträge tippst.
- **Die Übersicht der letzten Apps.** Ab Android 13 zeigt sie keine Vorschau von neapnote, bei älteren Versionen ein kleines Bild des letzten Bildschirms.
- **Health Connect selbst.** Werte, die neapnote liest, bleiben in Health Connect nach dessen Regeln. neapnote schützt nur seine eigene Kopie.
- **Eine vergessene Passphrase.** Ohne sie lässt sich eine Backup-Datei nicht öffnen. Es gibt kein Zurücksetzen und nirgends eine Kopie der Passphrase.
- **Ein verlorenes Telefon ohne Backup.** Der Schlüssel bleibt auf dem Telefon und lässt sich nicht kopieren. Ohne Backup sind die Einträge dann weg. Ein Backup kann vor Verlust schützen.

## Wie stark ist die Passphrase?

Beim Backup schlägt neapnote sechs zufällige Wörter vor, etwa „*lantern pebble orbit …*“. Sie stammen aus einer Liste mit 1.024 Wörtern und sind alle verschieden. Das ergibt etwa 1.000.000.000.000.000.000 mögliche Kombinationen (etwa 2⁶⁰).

Für einen einzigen Rateversuch muss ein Computer eine Rechnung 600.000-mal wiederholen. Das macht Raten absichtlich langsam: Selbst eine schnelle Grafikkarte schafft so nur etwa zehntausend Versuche pro Sekunde (geschätzt). Um die Hälfte aller Kombinationen durchzuprobieren, bräuchte sie weit länger als ein Menschenleben.

Du kannst auch eine eigene Passphrase wählen (mindestens 12 Zeichen). Wie stark sie ist, liegt dann bei dir: Ein kurzer, bekannter oder persönlicher Satz lässt sich viel schneller erraten als sechs zufällige Wörter.

## Technische Einzelheiten

**Auf dem Telefon**
- Beim ersten Start erzeugt neapnote einen zufälligen 256-Bit-Schlüssel (den Datenschlüssel).
- Der Datenschlüssel ist selbst mit einem Schlüssel im Android Keystore verschlüsselt. Dieser lässt sich nicht auslesen, auch nicht von neapnote; er lässt sich nur auf diesem Telefon benutzen. Hat das Telefon einen eigenen Sicherheitschip (StrongBox), liegt der Schlüssel dort.
- Der Keystore-Schlüssel hängt nicht an der Displaysperre. Ändern oder Entfernen der Displaysperre macht die Einträge deshalb nicht unlesbar, ist aber auch kein zusätzlicher Schutz.
- Jeder Datensatz wird einzeln mit AES-256-GCM verschlüsselt, mit einer neuen zufälligen 12-Byte-Nonce bei jedem Schreiben und einem 16-Byte-Tag. Zusätzlich authentifizierte Daten binden jeden Datensatz an seine Tabelle und Zeile (bei Einträgen auch an Tag und Modul), sodass sich Datensätze nicht unbemerkt vertauschen oder verschieben lassen.
- Nicht erkannt werden: eine gelöschte Zeile, ein älterer Stand derselben Zeile und geänderte Zeitspalten oder Backup-Merker außerhalb dieser Bindung.
- Unverschlüsselt sind in der Datenbank nur die Spalten, die sie zum Finden und Abgleichen braucht: bei Einträgen ID, Tag, Modul, Zeitpunkte von Anlegen und Ändern und Formatversion, bei Rohwerten aus Health Connect ID, Tag, Art, Quell-App, Beginn, Ende und ob der Wert aus einem Backup kam, bei Tageswerten der Tag, bei Einstellungen der Name (bei beiseitegelegten unlesbaren Einstellungen auch die Zeit).
- Außerhalb der Datenbank liegen unverschlüsselt: eine Kopie der Erinnerungszeit und die gewählte Sprache (damit Erinnerung und erster Bildschirm funktionieren, bevor die Datenbank offen ist), das Protokoll (IDs, Zähler, Dauern und Fehlerarten, keine Gesundheitsdaten) und ein geteilter Report oder eine geteilte CSV bis zum nächsten Start oder Teilen. Ein geteiltes Backup und die Sicherungskopie vor einem Restore sind verschlüsselt.
- Passen Schlüssel und Datenbank nicht zusammen, löscht neapnote nichts und legt ohne Rückfrage keinen neuen Schlüssel an.
- Androids eigenes Backup und die Geräteübertragung sind für alle Daten von neapnote abgeschaltet.

**Backup-Datei (`.neapbak`)**
- Der Schlüssel entsteht aus der Passphrase mit PBKDF2-HMAC-SHA256, 600.000 Iterationen und einem zufälligen 16-Byte-Salt. Die Zahl der Iterationen steht in der Datei und kann später erhöht werden.
- Der Inhalt wird komprimiert und mit AES-256-GCM verschlüsselt. Der Kopf der Datei (Format, Iterationen, Salt, Nonce) ist mit authentifiziert.
- Eine falsche Passphrase und eine veränderte Datei sehen gleich aus: Die Datei wird nicht geöffnet.

**Bausteine**
- Die Verfahren stammen nur aus .NET (`System.Security.Cryptography`: AES-GCM, PBKDF2 und der Zufallszahlengenerator des Systems) und, für den Schlüssel im Android Keystore, von Android selbst. neapnote setzt kein Verfahren selbst um und nutzt keine fremde Kryptografie-Bibliothek; der eigene Code fügt diese Bausteine nur zusammen (Dateiformate, Nonces, Bindung der Datensätze).
- Der Quellcode ist offen (GPL-3.0). Tests prüfen unter anderem, dass keine Gesundheitsdaten im Klartext in der Datenbank (auch nach dem Löschen) oder im Protokoll landen und dass alte Backup-Dateien lesbar bleiben.

## Was nicht gemacht wurde

neapnote wurde **nicht** von unabhängiger Seite auf Sicherheit geprüft (kein Audit). Diese Seite beschreibt, wie der Code arbeitet; außerhalb des Projekts hat das niemand geprüft.
