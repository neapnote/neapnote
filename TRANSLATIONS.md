# Translations

| Language | File | Culture | Status |
|---|---|---|---|
| English | `Strings.resx` (fallback) | `en` | complete |
| German | `Strings.de.resx` | `de` | complete |
| Spanish | `Strings.es.resx` | `es` | **machine-translated, not reviewed** |
| Bosnian / Croatian / Serbian (BCS) | `Strings.bs.resx` | `bs` | **machine-translated, not reviewed** |

The DevTools (`DevStrings*.resx`, only DevHost and debug app) stay English/German; es and BCS fall back to English there.

## Review first

These texts carry the limits of the app (not a medical device, only possible connections, no instructions). A review by a native speaker starts here:

1. Disclaimer and consent: `Onboarding_Disclaimer*`, `Consent_*`, `Analysis_Disclaimer`, `Report_Disclaimer`, `Report_Footer`, plus “without warranty” and the required pages: `About_*`, `Privacy_*`, `Backup_Responsibility`
2. Analysis hints: all `Analysis*` keys (`Analysis_*`, `AnalysisMethod_*`, `AnalysisName_*`, `AnalysisPhrase_*`, `AnalysisInline_*`, `AnalysisFeature_*`) and `CrashReview_*`
3. Report for the doctor: all `Report_*` (first person or neutral, no form of address)
4. Then: Health Connect (`Health*`), backup and restore (`Backup_*`, `Restore_*`), everything else

The wording tests (`Wording.cs`) check every language against its list of forbidden words (§8 in [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)); they do not replace the review.

## Rules for all translations

- The source is German, cross-checked against English. Placeholders (`{0}`) and markup stay unchanged, non-breaking spaces as well (test: as many per key as in German).
- Form of address: informal (es: tú, BCS: ti), calm, without filler sentences. `Report_*` in first person or neutral.
- The grammatical gender of the reader is avoided (present tense, passive, noun instead of participle or adjective); a slash only where nothing else works (so far nowhere).
- Number with word: `{0:plural:# dan|# dana|# dana}`, one form per plural category of the language (en/de/es: one, other; BCS: one, few, other). Every key with this notation is listed with its arguments in `PluralKeyTests`.
- “Crash” stays a loanword (es: el crash, los crashes). In BCS it is declined as little as possible: a colon or “crash epizoda” carries the case (“3 crash epizode”, “Osvrt na crash”).
- Inserted features (`AnalysisPhrase_*`) are in the nominative in BCS; the surrounding sentences are built (with a colon) so that this fits.

## Glossary Spanish

| German | English | Spanish |
|---|---|---|
| Eintrag / eintragen | entry / to log | entrada / anotar |
| Hinweis (Analyse) | hint (analysis) | observación |
| Auffälligkeit | pattern | patrón (estadístico) |
| möglicher Zusammenhang | possible connection | posible relación |
| Crash-Rückblick | crash review | revisión del crash |
| Befinden | well-being | bienestar |
| Belastung | exertion | esfuerzo |
| Verlauf | history | historial |
| Einstellungen | settings | ajustes |
| Backup | backup | copia de seguridad |
| Passphrase | passphrase | frase de contraseña |
| Ärztin oder Arzt | doctor | tu médica o tu médico (report: mi médica o mi médico) |
| Report | report | informe |

## Glossary BCS

The basis is the Bosnian standard language (ijekavian); where the three variants differ, the word understood in all of them is used.

| German | English | BCS | Note |
|---|---|---|---|
| Eintrag | entry | unos | |
| Hinweis (Analyse) | hint (analysis) | napomena | |
| Auffälligkeit | pattern | zapažanje | |
| möglicher Zusammenhang | possible connection | moguća povezanost | never “veza” (also means “connection” in a technical sense) |
| Health Connect verbinden | connect Health Connect | povezivanje, pristup | never “veza” |
| Woche | week | sedmica | bs/sr; hr “tjedan” |
| Einstellungen | settings | postavke | |
| Speichern | save | sačuvaj, čuvanje | |
| Arzt | doctor | doktor | without “doktorica” |
| Verlauf | history | pregled | |
| Vorschau | preview | pretpregled | |
| Befinden | well-being | stanje | |
| Belastung | exertion | opterećenje | |
| Schmerz | pain | bol | |
| Backup | backup | backup | |
| Passphrase | passphrase | pristupna fraza | |
| Report | report | izvještaj (document: izvod) | |
| Drucken | print | ispis | |
