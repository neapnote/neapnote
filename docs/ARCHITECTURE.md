# Architecture – neapnote

This page describes how neapnote works, section by section. It states what the app does, not the history of each decision. The numbers of the sections stay fixed; other documents refer to them (for example “§5”).

## 1. Goals and non-goals

**Goals**
- A daily entry in under 30 seconds.
- Each person chooses what to track.
- All data stays on the device and is encrypted.
- The analysis can be explained.
- A report for the talk with a doctor.

**Non-goals**
- Medical assessment, forecasts or treatment advice
- Cloud sync and accounts
- Use on several devices
- iOS

## 2. Hosts

- **App** (`Neapnote.App`, .NET MAUI Blazor Hybrid, Android only): application ID `app.neapnote`, minSdk 26, targetSdk 36. It hosts the Razor UI from `Neapnote.Ui` and provides the platform services (key store, files, notifications, haptics, Health Connect).
- **DevHost** (`Neapnote.DevHost`, Blazor Web App): the same UI in a browser, for development. It uses browser services for files, clipboard, image picking and the report, and stand-ins for notifications, haptics, screen and Health Connect. Its key is stored unprotected next to the database; it is meant for sample data only.
- **Sample data** (`Neapnote.DevTools`): a deterministic generator for 120 or 730 days, used by the DevHost and the debug app (`/dev/seed`). A release build that contains DevTools fails.
- Platform access goes through interfaces in `Neapnote.Core.Platform`; without a platform implementation most of them have a default that does nothing.

**Android specifics**
- Start: the database opens asynchronously, never on the main thread. Errors show a calm message and delete nothing. Theme, font and language are applied before the first screen is shown.
- Storage: everything lies in the app’s internal storage. The app writes no plaintext health data to files and creates no temporary files with health data. The only exception is an export the user chooses (§9).
- Android backup and device transfer are switched off for all data (`allowBackup="false"` plus extraction rules). Data moves to another device only through an encrypted backup file (§5).
- Permissions: the release manifest has no `INTERNET` permission. The release build compares the merged manifest (and the store bundle) with an allowlist and fails on anything else. Allowed are `POST_NOTIFICATIONS`, `RECEIVE_BOOT_COMPLETED` and the 13 Health Connect read permissions. The debug build adds `INTERNET` for Hot Reload.
- WebView: navigation only within the app’s own origin. A tap on one of the project’s own addresses goes through a platform service instead: it checks the address against a closed list (the website’s pages and the project mail address) and hands it to the browser or the mail app; the app itself loads nothing. File and content access, zoom, extra windows and geolocation are off. A Content Security Policy allows no external sources; fonts are bundled. Remote debugging only in debug builds.
- Release builds map source paths (`PathMap`) and carry no commit ID and no Source Link.
- Install with `adb install --no-incremental`: an incremental install made the WebView fail on a test device.
- Edge-to-edge: the host measures system bars, display cutout and keyboard and passes them to the UI as CSS variables.
- Back button: closes an open sheet first, then goes back; the app leaves only from the start page.
- Haptics: short feedback when a value is set; follows the system setting and can be switched off in the app.
- Daily reminder: off by default. An inexact alarm with a 10-minute window from the set time, plus an alarm allowed while idle 15 minutes later as a fallback for Doze; both rescheduled after each reminder, reboot or time zone change. Neither needs the exact-alarm permission. The notification text never contains data. The background receivers never open the database.

## 3. Modules

A module is an area one can track. For each module the app stores whether it is on, its position, its detail level (minimal, standard, detailed) and custom items. Higher levels show more fields; a level is only offered if it differs from the one below.

| Module | Minimal | Can add |
|---|---|---|
| Well-being | emoji scale 1–5 | energy, mood (0–10) |
| Sleep | quality (emoji scale) | duration, awakenings |
| Pain | body map with intensity | kind of pain |
| Symptoms | choice with intensity | catalog plus own symptoms |
| Exertion | overall (0–10) | physical, cognitive, emotional |
| Movement | emoji scale | activities with duration |
| Nutrition | tags | number of meals, time of last meal |
| Fluids & salt | “enough” yes/no each | amount |
| Medication & supplements | own list | dose note (free text, no dose logic) |
| Cycle | yes/no | phase |
| Crash | own flow | start, end, severity, “What came before?” |
| Note | text | – |

- Field types: scale 0–10, emoji scale 1–5, yes/no, tag set, single choice, body map, duration, number, timestamp, text.
- Intensity of symptoms and pain is stored as 0–10. At the minimal level three buttons store 3, 6 and 9.
- Keys of modules, tags and body regions are stable and never change. Tags are never deleted, only hidden, so old entries stay readable. Own tags are health data.
- At most one entry per module and day; crashes can be several per day. Should the store still hold two (a replaced backup can bring both), every view and the editor use the last changed one; emptying the card removes both. Missing values stay empty and never count as 0. If all fields of a card are empty, the entry is deleted.
- **Crash flow:** start with one tap (“I’m in a crash”), end with one tap in the banner. At most one crash runs at a time; crashes must not overlap or lie in the future. The day of a crash is the local day of its start.
- Entries for past days can be added at any time.
- **History** (`/history`): calendar with crash spans, crash list and small charts per value for 7, 30 or 90 days. Each value has its own chart; colour never carries meaning on its own. Charts are custom SVG components.

## 4. Data model (SQLite)

- `Microsoft.Data.Sqlite`, hand-written SQL and a small migration runner.
- Tables for entries, settings, raw values and daily values from Health Connect. Each payload is JSON and encrypted (§5).
- Unencrypted are only the columns needed to find and match records: for entries ID, day, module, times and format version; for raw Health Connect values ID, day, type, source app, start, end and whether the value came from a backup (to recognise the same record after a restore); for daily values the day; for settings the name. Someone with the file can therefore see on which days which module had an entry, not what was entered.
- Write-ahead log (WAL). Deleted rows are overwritten (`secure_delete`); after deleting Health Connect values the database is compacted.
- All writes run in call order through one queue; database work never runs on the calling thread.
- Analysis and report load a period, decrypt it in memory and compute there.

## 5. Cryptography

Algorithms only from .NET (`System.Security.Cryptography`) and, for the Keystore key that wraps the DataKey, from Android itself. No third-party cryptography library.

- **DataKey:** 256 random bits, created at first start. On Android it is wrapped by a key in the Android Keystore that no app can read out. If the key and the database do not match, the app deletes nothing and does not create a new key without asking.
- **Records:** AES-256-GCM with a random 12-byte nonce per write and a 16-byte tag. The associated data binds each record to its table and row, so records cannot be swapped. Not detected: deleted rows, an older state of the same row and changed time columns or backup marks outside this binding.
- A record that cannot be read is skipped and counted, never deleted automatically.
- Unencrypted outside the database are only a copy of the reminder time (the background receivers read it without opening the database), the chosen language (for the first screen before the database is open), the log (no health data) and a shared report or CSV until the next start or share.
- **Backup file `.neapbak`:** header (magic, version, KDF, iterations, salt, nonce) as associated data, then gzip-compressed JSON encrypted with AES-256-GCM. The key comes from the passphrase with PBKDF2-HMAC-SHA256, 600,000 iterations (stored in the file, can be raised later). Size limits are checked before reading. The whole content is validated before anything is written: all or nothing.
- Passphrase: the app suggests six random words; without the passphrase the file cannot be opened.
- Restore: decrypt, validate, re-encrypt with the device key, then “replace” or “merge”. A copy of the database is kept for 7 days before replacing.
- A golden file from an earlier version is read in the tests, so older backups stay readable.

How this works, in plain words: [SECURITY.en.md](SECURITY.en.md).

## 6. Localization

- `Microsoft.Extensions.Localization` with `.resx`: English (fallback), German, Spanish and Bosnian/Croatian/Serbian. Spanish and Bosnian/Croatian/Serbian are machine-translated and not yet reviewed ([TRANSLATIONS.md](../TRANSLATIONS.md)).
- Keys follow `Area_Element`. Tests check the same keys and placeholders in every language.
- The language is chosen in the settings (default: system language, otherwise English) and switches without a restart. Dates and numbers follow the language.
- Legal texts (privacy policy) are embedded XHTML fragments in German and English; the other languages show the English text.

## 7. Health Connect (read only)

- Android platform API from Android 14, without an extra package. Below Android 14 Health Connect counts as not available.
- Off by default. Permissions are requested only after switching it on, only for types of active modules; a screen explains what for first. The app never writes to Health Connect.
- Types: sleep, steps, exercise, distance, elevation, floors, active calories, wheelchair pushes, nutrition, hydration, heart rate, resting heart rate and heart rate variability (one read permission each). Each type is optional: read if available, otherwise stay silent.
- Raw values are stored encrypted per record. From them the app computes one row of daily values per day; display, history, analysis and report read only the daily values.
- Several sources: per type one preferred source, by default the one with the most days.
- Sync at start, when returning to the app (at most every 30 minutes) and by hand, only in the foreground. A sync asked for while one runs gets one follow-up run afterwards, so a type allowed in the meantime is read right away.
- “Delete read values” removes raw values, daily values and the sync state from the database file. The app works fully without Health Connect.

## 8. Analysis

Pure, deterministic functions in `Neapnote.Core`, without a library. The same entries give the same result on the same day with the same settings.

- Fixed period: the last 730 days. Days in a crash and the 2 days after it are not used as “days before”.
- Day features from switched-on modules only (and Health Connect daily values, if switched on). Symptoms and pain appear only in the crash review, not as features.
- Hints compare how often a feature came up before crashes with how often it comes up on usable days: a binomial test at crash level (if no other day had the feature before, half a day is assumed, so p and the lift stay finite), then a correction for many checks (Benjamini-Hochberg). Fisher’s test and the Mann-Whitney test are shown for description only.
- Pairs of two features on the same day are checked as well; a pair appears only if no better ranked pair contains one of its halves.
- The crash review compares the 3 days before a crash with the 90 days before those. It is not a test and never gives a hint.
- A feature can be hidden; this only changes the display.
- Texts speak only of possible connections and patterns, always with the data they rest on and an invitation to check for oneself; never of causes, forecasts or advice. Tests check this in every language.
- The full method with formulas, examples and measured values: [STATISTICS.en.md](STATISTICS.en.md) ([German](STATISTICS.de.md)). The figures marked there are recomputed by a test.

## 9. Report

- An HTML document built in memory: cover page with period, key figures and calendar, charts per module, weekly heat map, body map sum, crash list, hints and crash reviews, disclaimer in the footer. Fixed light look and bundled font.
- Period 30, 90 or 180 days, modules selectable; notes only on request.
- PDF through the Android print service (print or “Save as PDF”), without a PDF library. Sharing a PDF uses the same print adapter and writes the file to the app’s cache.
- CSV export of the day features.
- PDF and CSV are a deliberate export in plaintext. A short line says so before saving, printing or sharing. A shared file stays in the cache until the next share or app start.

## 10. Legal, privacy and store

- **Intended use:** a personal diary for self-observation, not a medical device ([INTENDED_USE.en.md](INTENDED_USE.en.md)). The disclaimer is shown in the onboarding (consent required), on the analysis and report screens and on “About”.
- **No warranty:** neapnote is a free hobby project and is provided without warranty. The legal exclusion is that of the GPL-3.0.
- **In the app:** “About” (version, disclaimer, contact, links to the project’s own pages), the full privacy policy offline, and the open-source licenses from [THIRD_PARTY_NOTICES.md](../THIRD_PARTY_NOTICES.md). The release build fails if a shipped package is missing from that list.
- **Donations:** the app links the project’s start page; it contains no donation link and no payment.
- **Copies of data:**

| Copy | Where | Content | Removed by |
|---|---|---|---|
| Database copy before a restore | app storage | encrypted like the database | expiry after 7 days, next restore |
| Archive after a key error | app storage | old database, key no longer available | the next “start over” (at most three) |
| Shared backup | app cache | backup, encrypted with the passphrase | next start or share |
| Logs | app storage, not backed up | IDs, counts, durations, error types only | rotation (3 × 256 KiB) |
| Print job of the report | Android print service | plaintext | Android, at the end of the job |
| Shared report or CSV | app cache | plaintext | next start or share |
| Saved backup, report or CSV | place chosen by the user | as exported | the user |

- Uninstalling or clearing the app data removes everything above except exported files.
- **Store:** Google Play, category “Health & Fitness”, no data collected or shared.

## 11. Logging

- `ILogger<T>` with source-generated `[LoggerMessage]` methods only; no third-party logging package. Core does not log.
- Logs contain only IDs, counters, durations and error types. Never health data, payloads (not even encrypted), free text, tag names, settings values or key material, and never the day and module of an entry together.
- Exceptions are never passed to the logger, only their type name.
- Release: level `Warning`. Debug: level `Debug`.
- Providers: console in the DevHost; Logcat (tag `neapnote`) and a rotating file (3 × 256 KiB, not backed up) in the app.
- Tests check with sentinel values that no plaintext reaches the logs, also on error paths.
