# Wie neapnote rechnet

Diese Seite beschreibt den ganzen Weg vom Eintrag zum Hinweis, mit Formeln und Beispielen. Die kurze Fassung ohne Fachwörter steht in der App unter „So funktioniert die Analyse“.

Alle Beispiele sind erfunden. Die im Quelltext dieser Seite markierten Zahlen (Ergebnisse, Regelwerte und die Eingaben der Hauptbeispiele) rechnet ein Test mit dem Code nach, der auch die Hinweise berechnet (`StatisticsDocTests`). Nicht markiert sind die Formeln, die übrigen Eingaben und die Werte im Abschnitt „Gemessen“ und im Anhang.

neapnote ist kein Medizinprodukt. Ein Hinweis zeigt eine Auffälligkeit in den eigenen Einträgen, also einen möglichen Zusammenhang. Er sagt nichts darüber, warum etwas gemeinsam vorkommt. Die Nutzung ist freiwillig und erfolgt auf eigene Verantwortung, ohne Gewähr.

## 1. Welche Tage zählen

- Betrachtet werden die letzten <!--v:range-->730<!--/v--> Tage. Der Zeitraum ist fest, ebenso alle anderen Regeln: Was man drehen kann, bis ein Hinweis erscheint, macht die Prüfung wertlos.
- Merkmale und erfasste Tage kommen nur aus eingeschalteten Modulen, Pulswerte nur mit „Pulswerte lesen“. Crashes zählen auch, wenn das Modul „Crash“ ausgeschaltet ist.
- Ein Tag ist **erfasst**, wenn an ihm etwas außer Crash und Notiz eingetragen ist. Werte aus Health Connect allein genügen nicht.
- Ein **nutzbarer Tag** ist erfasst, liegt nicht in einem Crash und nicht in den <!--v:after-->2<!--/v--> Tagen danach. Außerdem muss der letzte der <!--v:window-->3<!--/v--> Tage nach ihm spätestens heute sein, und an einem dieser Tage muss etwas erfasst sein oder ein Crash begonnen haben. Sonst ist unbekannt, ob ein Crash folgte.
- Ein fehlender Wert bleibt eine Lücke. Ausnahme bei Auswahllisten: Wer an einem Tag bei Ernährung oder Medikamenten etwas einträgt, hat alles nicht Gewählte mit „nein“ beantwortet; bei Bewegungsarten gilt das an Tagen mit mindestens einer Aktivität, bei der Zyklusphase an Tagen mit gewählter Phase.

## 2. Vom Eintrag zur Ja/Nein-Frage

Jedes Merkmal wird zu einer Frage, die ein Tag mit Ja oder Nein beantwortet.

- Ja/Nein-Merkmale (etwa „Kaffee“) gehen direkt ein.
- Zahlen (etwa Schlafdauer) werden am eigenen unteren und oberen Viertel geteilt. Gesucht ist der Grenzwert, der einem Viertel der Tage am nächsten kommt; erlaubt sind <!--v:quarter.min-->15<!--/v--> bis <!--v:quarter.max-->50<!--/v--> %. Nötig sind mindestens <!--v:distinct-->4<!--/v--> verschiedene Werte.
- Dazu kommen Paare („wenig Schlaf und hohe Belastung am selben Tag“) aus höchstens <!--v:pairs.candidates-->12<!--/v--> Kandidaten, also höchstens <!--v:pairs.max-->66<!--/v--> Paare. Welche das sind, hängt nur von der Datenlage und einer festen Reihenfolge ab, nie vom Ergebnis.

Geprüft wird nur, wenn es mindestens <!--v:min.known-->14<!--/v--> nutzbare Tage mit Wert gibt, mindestens <!--v:min.side-->5<!--/v--> Tage mit und <!--v:min.side-->5<!--/v--> ohne das Merkmal, bei Paaren mindestens <!--v:min.pair-->7<!--/v--> Tage, an denen beide Hälften zutreffen.

Symptome und Schmerz sind keine Merkmale der Hinweise, weil sie oft Vorboten oder Folge sind.

## 3. Was verglichen wird

Gezählt werden **Crashes, nicht Tage**. Crashes, die am selben Tag beginnen, zählen als einer.

- `c`: Crashes, vor denen es in den <!--v:window-->3<!--/v--> Tagen mindestens einen nutzbaren Tag mit Wert gab
- `a`: davon die Crashes, vor denen das Merkmal an mindestens einem dieser Tage vorkam
- `p₀`: derselbe Anteil für alle anderen Tage, an denen ein Crash hätte beginnen können (nicht in einem Crash, und ebenfalls mit mindestens einem nutzbaren Tag mit Wert davor)

Kam das Merkmal vor keinem dieser anderen Tage vor, rechnet der Test mit einem halben Tag: p₀ = <!--v:floor-->0,5<!--/v--> / Zahl der anderen Tage. Sonst wären p = 0 und der Lift unendlich. Das kommt nur vor, wenn das Merkmal ausschließlich direkt vor Crashes vorkam.

**Beispiel:** <!--v:hint.c-->12<!--/v--> Crashes, vor <!--v:hint.a-->9<!--/v--> davon Hausarbeit; sonst in <!--v:hint.share-->25<!--/v--> % der Fälle. Also `c = 12`, `a = 9`, `p₀ = 0,25`. Ohne Unterschied wären `c · p₀` = <!--v:hint.expected-->3<!--/v--> zu erwarten.

Weil die Frage „an mindestens einem von <!--v:window-->3<!--/v--> Tagen“ lautet, ist `p₀` größer als der Anteil der Tage. Sind die Tage unabhängig und ist `x` der Anteil der Tage mit dem Merkmal, gilt

```
p₀ = 1 − (1 − x)³
```

Ein Merkmal an etwa <!--v:rare.days-->9<!--/v--> % der Tage ergibt so 25 %. Umfasst das untere Viertel <!--v:quarter.min-->15<!--/v--> bis <!--v:quarter.aim-->25<!--/v--> % der Tage, sind es schon <!--v:quarter.low-->39<!--/v--> bis <!--v:quarter.high-->58<!--/v--> %, bei kurzen Skalen mit mehr Tagen noch mehr.

## 4. Der Binomialtest

Frage: Wie oft kämen `a` oder mehr Treffer unter `c` Crashes zustande, wenn jeder Crash unabhängig mit dem Anteil `p₀` trifft? Das ist wie Ziehen aus einem Beutel mit 25 % roten Kugeln, mit Zurücklegen.

```
p = Summe über k = a … c von  (c über k) · p₀^k · (1 − p₀)^(c − k)
```

Der Test ist exakt gerechnet und einseitig; `p₀` selbst ist aus denselben Tagen geschätzt. Gefragt wird nur nach „öfter“. „Seltener“ zeigt die App nie, es läse sich wie ein Rat.

| Treffer | sonst | p |
|---|---|---|
| <!--v:hint.a-->9<!--/v--> von <!--v:hint.c-->12<!--/v--> | <!--v:hint.share-->25<!--/v--> % | <!--v:hint.p-->0,00039<!--/v--> |
| <!--v:nohint.a-->7<!--/v--> von <!--v:nohint.c-->10<!--/v--> | <!--v:nohint.share-->30<!--/v--> % | <!--v:nohint.p-->0,0106<!--/v--> |
| 4 von 10 | 30 % | <!--v:four.p-->0,35<!--/v--> |
| 3 von 3 | 25 % | <!--v:three.p-->0,016<!--/v--> |

Ein kleines p heißt: Zufall allein ergibt so etwas selten. Es sagt nicht, wie sicher etwas an der Auffälligkeit ist.

## 5. Viele Prüfungen: Benjamini-Hochberg

Bei einer üblichen Modulwahl werden etwa <!--v:checks-->100<!--/v--> Merkmale und Paare geprüft, höchstens <!--v:max.tests-->200<!--/v-->. Wer so oft fragt, findet auch durch Zufall etwas. Deshalb wird aus p der strengere Wert q. Die p-Werte werden aufsteigend sortiert (Rang 1 ist der kleinste), `m` ist die Zahl der Prüfungen:

```
q(Rang) = p(Rang) · m / Rang        höchstens 1, und nie größer als q des nächsten Rangs
```

`p · m` ist die Zahl der Treffer, die Zufall allein bis zu dieser Grenze erwarten ließe, der Rang die Zahl der gefundenen.

**Beispiel mit 10 Prüfungen** (die übrigen sechs haben p = 1):

| Rang | p | q |
|---|---|---|
| 1 | 0,0005 | <!--v:bh.1-->0,005<!--/v--> |
| 2 | 0,008 | <!--v:bh.2-->0,040<!--/v--> |
| 3 | 0,02 | <!--v:bh.3-->0,067<!--/v--> |
| 4 | 0,03 | <!--v:bh.4-->0,075<!--/v--> |

Im Beispiel mit <!--v:hint.a-->9<!--/v--> von <!--v:hint.c-->12<!--/v--> ist bei 100 Prüfungen auf Rang 1 q = <!--v:hint.q-->0,039<!--/v-->.

## 6. Lift und Stärke

Der Lift sagt, wie viel mal so oft das Merkmal vor Crashes vorkam:

```
Lift = (a / c) / p₀
```

`p₀` wie in Abschnitt 3, also mindestens der halbe Tag. Im Beispiel: 75 % / 25 % = <!--v:hint.lift-->3<!--/v-->.

| Stärke | q höchstens | Lift mindestens |
|---|---|---|
| deutlich | <!--v:q.clear-->0,01<!--/v--> | <!--v:lift.clear-->2<!--/v--> |
| mittel | <!--v:q.medium.max-->0,05<!--/v--> | <!--v:lift.medium.min-->1,5<!--/v--> |
| schwach | <!--v:q.weak-->0,10<!--/v--> | <!--v:lift.weak-->1,25<!--/v--> |

Dazu muss das Merkmal vor mindestens <!--v:min.crashes-->3<!--/v--> Crashes vorgekommen sein. Hinweise erscheinen erst ab <!--v:unlock.days-->28<!--/v--> erfassten Tagen und <!--v:unlock.crashes-->3<!--/v--> Crashes.

- <!--v:hint.a-->9<!--/v--> von <!--v:hint.c-->12<!--/v--> bei <!--v:hint.share-->25<!--/v--> %: Lift <!--v:hint.lift-->3<!--/v-->, q <!--v:hint.q-->0,039<!--/v-->, also **mittel**.
- <!--v:nohint.a-->7<!--/v--> von <!--v:nohint.c-->10<!--/v--> bei <!--v:nohint.share-->30<!--/v--> %: Lift <!--v:nohint.lift-->2,33<!--/v-->, auf Rang 1 aber q = <!--v:nohint.q-->1<!--/v-->, also **kein Hinweis**. Fällt anderes stärker auf, steht das Ergebnis weiter hinten (Rang 2, 3 …), und q kann kleiner sein.

Ein starkes Merkmal zieht leicht viele Paare mit. Deshalb erscheint ein Paar nur, wenn kein besser eingestuftes Paar eine seiner Hälften enthält. Das hält die meisten Mitläufer fern, nicht alle.

## 7. Fisher und Mann-Whitney

Beide laufen nebenbei mit. Sie entscheiden nichts, und kein Bildschirm zeigt ihre p-Werte.

- **Fisher-Test** zählt Tage, einseitig (nur „öfter“): Nach <!--v:fisher.hits-->9<!--/v--> von <!--v:fisher.days-->30<!--/v--> Tagen mit Merkmal begann innerhalb von <!--v:window-->3<!--/v--> Tagen ein Crash, ohne Merkmal nach <!--v:fisher.otherhits-->11<!--/v--> von <!--v:fisher.otherdays-->90<!--/v-->; p = <!--v:fisher.p-->0,028<!--/v-->.
- **Mann-Whitney-Test** vergleicht die Rangplätze von Werten: 5 / 5,5 / 6 Stunden Schlaf gegen 6,5 / 7 / 7,5 / 8; p = <!--v:mw.p-->0,052<!--/v--> (Normalnäherung, zweiseitig), obwohl die Gruppen vollständig getrennt sind. Sieben Werte sind wenig.

Beide behandeln jeden Tag als eigenständig, obwohl sich benachbarte Tage oft ähneln. Das täuscht mehr Belege vor, als es gibt. Beim Fisher-Test kommt hinzu, dass ein Crash gleich <!--v:window-->3<!--/v--> Tage davor markiert; der Mann-Whitney-Test läuft für jeden Abstand von 1 bis <!--v:window-->3<!--/v--> Tagen getrennt.

## 8. Der Crash-Rückblick

Der Rückblick beschreibt einen einzelnen Crash. Er ist kein Test und ergibt nie einen Hinweis.

- Verglichen werden die <!--v:window-->3<!--/v--> Tage vor dem Crash mit den <!--v:review.base-->90<!--/v--> Tagen davor, ohne Crash- und Erholungstage. Nötig sind <!--v:review.min-->14<!--/v--> nutzbare Tage, je Merkmal mindestens <!--v:review.window-->2<!--/v--> Tage mit Wert im Fenster und <!--v:review.windows-->10<!--/v--> gleich lange Vergleichsfenster.
- Eine Zahl erscheint, wenn höchstens <!--v:review.number-->5<!--/v--> % der Vergleichsfenster auf dieser Seite mindestens so weit außen liegen und der Abstand zum Schnitt im Alltag spürbar ist. Ein Ja/Nein-Merkmal erscheint bei höchstens <!--v:review.yesno-->10<!--/v--> %, und nur, wenn es öfter vorkam.
- Hier stehen auch Symptome und Schmerz. An einem erfassten Tag mit eingeschaltetem Modul gilt kein Eintrag dort als „keine“ (0).
- Ein Ja/Nein-Merkmal, das vor dem Crash vorkam, in den <!--v:review.base-->90<!--/v--> Tagen davor aber gar nicht oder nur an Crash- und Erholungstagen, steht ohne Vergleich in einer von zwei eigenen Zeilen.
- Auch in ganz gewöhnlichen <!--v:window-->3<!--/v--> Tagen liegen meist ein paar Werte außerhalb. Eine einzelne Zeile sagt deshalb wenig.

## 9. Gemessen

Mit erzeugten Tagebüchern ohne jeden eingebauten Effekt (2.000 je Variante, 365 Tage) erschien irgendein Hinweis in 86, 90 und 92 Fällen, ein deutlicher in 5, 9 und 9 (unabhängige Tage, einander stark ähnelnde Nachbartage, gehäufte Crashes). Mit dem Fisher-Test über Tage waren es bei einander stark ähnelnden Nachbartagen in einer früheren Messung 37,6 % der Tagebücher.

Ein deutlicher eingebauter Effekt eines Paars war nach zwei Jahren in 90 % der Tagebücher der stärkste Paar-Hinweis; nach einem Jahr erschien er in 62 %, nach einem halben in 18 %.

Wie gemessen wurde, steht im Anhang.

## 10. Grenzen

- **Wenige Crashes:** 3 von 3 bei 25 % ergibt p = <!--v:three.p-->0,016<!--/v-->. Bei 100 Prüfungen genügt das auf Rang 1 nicht.
- **Häufige Merkmale:** Kaffee an <!--v:coffee-->60<!--/v--> % der Tage ergibt `p₀` = <!--v:frequent.expected-->94<!--/v--> %. Selbst vor 10 von 10 Crashes wäre der Lift nur <!--v:frequent.lift-->1,07<!--/v-->. Merkmale an mehr als etwa 40 % der Tage können kaum auffallen.
- **Paare:** Teilen sich zwei Paare eine Hälfte (etwa „hohe Belastung“), erscheint höchstens das stärkere. Hinweise auf einzelne Merkmale verdrängt diese Regel nicht.
- **Gemeinsam heißt nicht warum:** Etwas Drittes kann mit beidem einhergehen, und manches ist schon ein Vorbote.
- **Kein Hinweis heißt nicht, dass nichts da ist.**
- **Einträge sind nicht neutral:** Wer an schlechten Tagen mehr oder weniger einträgt, verschiebt die Zahlen.

## Anhang: Messwerte

Alle Messungen nutzen erzeugte Tagebücher mit 365 Tagen und einer üblichen Auswahl an Modulen, in drei Varianten: unabhängige Tage; einander stark ähnelnde Nachbartage (jeder Wert folgt zu 70 % dem Vortag, AR(1) mit φ = 0,7); gehäufte Crashes (nach einem Crash 7 Tage lang die dreifache Crash-Rate). Die Messungen laufen als Tests mit festen Startzahlen.

**Hinweise ohne eingebauten Effekt.** Ein korrekter Test ergibt in etwa 10 % der Tagebücher irgendeinen Hinweis und in etwa 1 % einen deutlichen. Der Test scheitert, wenn die Rate deutlich darüber liegt (einseitig, exakt binomial, α = 0,01): im normalen Lauf 500 Tagebücher je Variante mit höchstens 11 deutlichen und 66 beliebigen Hinweisen, im langen Lauf 2.000 mit höchstens 31 und 232. Ein Tagebuch mit zu wenigen Crashes zählt als „kein Hinweis“. Gemessen bei 2.000: irgendein Hinweis in 86 / 90 / 92 Tagebüchern, ein deutlicher in 5 / 9 / 9.

**Warum über Crashes gezählt wird, nicht über Tage.** Mit dem Fisher-Test über Tage (jeder Tag als unabhängig gezählt) ergaben einander stark ähnelnde Nachbartage in 37,6 % der Tagebücher einen Hinweis und in 9,6 % einen deutlichen (500 Tagebücher je Variante); schon bei φ = 0,3 lag „deutlich“ über der Grenze. Jeder Crash markiert drei aufeinanderfolgende Tage, und Nachbartage tragen fast dieselben Werte. Gezählt über Crashes (Abschnitt 4) blieben alle drei Varianten in den Grenzen.

**Eingebauter Effekt.** An 12 % der Tage kommen wenig Schlaf und hohe Belastung zusammen vor, danach folgt mit 60 % ein Crash nach 2 Tagen; sonst gibt es im Mittel einen Crash in 30 Tagen (φ = 0,3, je 100 Tagebücher). Nach 730 Tagen war dieses Paar in 90 % der Tagebücher der stärkste Paar-Hinweis (der Test verlangt mindestens 85 %), nach 365 Tagen erschien es in 62 % (mindestens 40 %), nach 180 Tagen in 18 % (nur mitgeschrieben). Ein Paar mit einem Merkmal außerhalb des Effekts erschien nach 730 Tagen in 10 % der Tagebücher (höchstens 15 %), nach 365 Tagen in 20 % (höchstens 30 %).

**Crash-Rückblick.** 200 Tagebücher je Variante, dazu Symptome und Schmerz ohne jeden Bezug zu den Crashes. Gezählt wird je Tagebuch der Anteil der Vergleiche, die eine Zeile ergeben. Erwartet sind höchstens 10 % (bei Zahlen 5 % je Seite); Gleichstände, Stufen und die Mindestabweichung drücken den Anteil.

| Variante | Rückblicke | mit Zeile | Zeilen je Crash | mehr als 5 Zeilen | Zahlen | Ja/Nein | Symptome und Schmerz |
|---|---|---|---|---|---|---|---|
| unabhängig | 2.176 | 77 % | 1,91 | 2,6 % | 9,1 % | 4,1 % | 5,8 % |
| gehäuft | 3.168 | 60 % | 1,56 | 2,7 % | 9,9 % | 4,2 % | 6,2 % |
| ähnliche Nachbartage | 2.176 | 82 % | 2,33 | 4,3 % | 12,1 % | 3,5 % | 5,8 % |

Bei einander stark ähnelnden Nachbartagen liegen die Zahlen leicht über 10 %: Die 90 Vergleichstage enthalten dann weniger voneinander unabhängige Tage, und das Fenster vor dem Crash liegt an ihrem Rand. Der Test lässt dort höchstens 15 % zu.
