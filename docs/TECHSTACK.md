# Tech stack

This page explains what neapnote is made of and why. It is an introduction; the details are in [ARCHITECTURE.md](ARCHITECTURE.md), and the references (§) lead there.

## Structure

```
Neapnote.App (Android)        Neapnote.DevHost (browser)
        └────────────┬───────────────┘
   Neapnote.Ui   pages and components (Razor)
   Neapnote.Data storage, encryption, backup
        └────────────┬───────────────┘
   Neapnote.Core rules, modules, analysis, interfaces
```

Projects in `src/`:

- **Core** knows only the .NET base library: what a module is, when an entry is valid, how the analysis calculates. Core does not log and stores nothing itself.
- **Data** implements the storage interfaces from Core: SQLite, encryption, backup file.
- **Ui** holds the pages of the app (the developer pages are in DevTools) and knows neither Data nor a host. The same interface therefore runs in the app and in the browser.
- **App** and **DevHost** put everything together and provide what depends on the device (key store, files, haptics, reminder, Health Connect). The interfaces for this are in `Neapnote.Core.Platform`; without an implementation of its own, most of them have one that does nothing. The DevHost uses browser services in part (files, clipboard, image picking, report) and stand-ins in part (notification, haptics, screen, Health Connect).
- **DevTools** creates sample data and is only part of the DevHost and the debug app. A release build with DevTools fails.

Tests check the dependencies of Core, Data and Ui (`ArchitectureTests`).

## Building blocks and reasons

| Building block | What for | Why |
|---|---|---|
| .NET 10, MAUI Blazor Hybrid | Android app with a Razor interface | one language for everything; the same interface can be developed in the browser (§2) |
| Plain CSS with variables | look, themes, large text | no framework; fonts are bundled, nothing is loaded from other servers |
| Own SVG components | charts, body map | no chart library; fits themes and screen readers |
| `Microsoft.Data.Sqlite`, hand-written SQL | storage | few tables; own migration runner instead of EF Core (§4) |
| `System.Security.Cryptography` | encryption | only proven building blocks from .NET, no third-party crypto (§5) |
| Android Keystore | protecting the key | used directly instead of MAUI `SecureStorage`, which can delete values after an error (§5) |
| `android.health.connect` (platform API) | reading values from Android 14 | no extra package; read only, off by default (§7) |
| `Microsoft.Extensions.Localization`, `.resx` | four languages | standard in .NET; tests check completeness and wording (§6, §8) |
| `ILogger` with `[LoggerMessage]` | logs | only IDs, counts, durations, error types; never health data (§11) |
| xUnit, bUnit, Playwright | tests | see [TESTING.md](TESTING.md) |

New packages are the exception and need a decision. Everything shipped with the app is listed with its license in [THIRD_PARTY_NOTICES.md](../THIRD_PARTY_NOTICES.md).

## Data flow

**Entering.** Example: someone enters their sleep duration on “Today”.
1. The card (Ui) hands the state to `AutosaveSession`. It waits briefly, so quick changes are saved only once.
2. `ModuleEntryService` (Core) creates the entry of the day, changes it, or deletes it when nothing is entered any more.
3. `EntryRepository` (Data) checks it, encrypts it and writes it to SQLite.
4. `EntryChanges` counts up. Cached results (day, history, analysis) are then out of date.

**Analysis.** `AnalysisService` loads the switched-on modules without notes for a fixed period, plus all crashes, and decrypts them into memory. `AnalysisEngine` computes away from the interface. The same entries give the same result on the same day with the same settings. Only the result is kept, not the decrypted entries (§8, [STATISTICS.en.md](STATISTICS.en.md)).

**Health Connect.** If it is switched on, `HealthSyncService` fetches new raw values. From them one row of daily values per day is made (`HealthDayStore`). Display, history, analysis and report read only these daily values (§7).

**Report.** `ReportService` gathers the data, `ReportDocument` turns it into an HTML document in memory. Preview, print and PDF use the same document. PDF and CSV are a deliberate export in plaintext: when shared, the file stays in the app’s cache until the next share or app start; when printing or saving as PDF, the Android print service has the pages (§9, §10).

**Backup.** Entries, settings and values from Health Connect go into a `.neapbak` file, the background image only on request. Not included are unreadable records, internal settings and older raw values from Health Connect (their daily values are). When restoring, the whole file is checked first, then a copy of the database is made and everything is written in one transaction (§5).

## Encryption in brief

- A random 256-bit key (DataKey) is created at first start. A key in the Android Keystore, which no app can read out, encrypts it.
- Each record is encrypted on its own with AES-256-GCM. The encrypted content is bound to its row: if it is changed or copied into another row, this shows when reading. Not detected are deleted rows, an older state of the same row and changed time columns outside this binding.
- **Not encrypted** are the columns the database needs for searching and matching: for entries ID, day, module, times and format version; for raw values from Health Connect ID, day, type, source app, start and end; for daily values the day; for settings the name (for set-aside ones also the time). Someone with the file can therefore see which module had an entry on which day, for example a crash, and when, say, a sleep began and ended. Entered values and texts cannot be seen. The file lies in the app’s internal storage. Which other copies exist is listed in §10; unencrypted besides are only the reminder time and the language choice (§5) and the logs without health data (§11).
- The backup file is protected with a passphrase (PBKDF2, AES-256-GCM). Without the passphrase it cannot be opened.
- If the key does not match, the app deletes nothing and does not create a new one without asking (§5).
- In the DevHost the key lies unprotected on disk. It is for sample data only.

More, in plain words: [SECURITY.en.md](SECURITY.en.md).

## No network

The app does not access the network. The release build compares the final manifest with an allowlist and fails as soon as another permission is in it, such as `INTERNET`. The debug build has `INTERNET` for Hot Reload (§2).
