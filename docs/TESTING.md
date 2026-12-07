# Tests

## Test projects

| Project | What it covers |
|---|---|
| `Neapnote.Core.Tests` | rules without an interface: entries, modules, crashes, Health Connect daily values, backup rules, report data, statistics. Also: Core uses only the base library, and the marked figures in `STATISTICS.*.md` match the code (`StatisticsDocTests`) |
| `Neapnote.Data.Tests` | real SQLite files and real encryption: migrations, key states, backup and restore. Also: no health data in plaintext in files or logs (`NoPlaintextTests`), deleted data does not stay readable (`DeletedDataTests`), old backup files stay readable (`GoldenFileTests`, `GoldenHealthFileTests`) |
| `Neapnote.Ui.Tests` | components and pages with bUnit. Also: the same keys and placeholders in all languages (`ResourceTests`), wording (`WordingTests`, also for `STATISTICS.*.md`, `SECURITY.*.md`, the README and the issue template) |
| `Neapnote.DevTools.Tests` | sample data is valid and repeatable; the built-in effect gives the matching hint (`AnalysisSeedTests`) |
| `Neapnote.E2E.Tests` | real Chromium against its own DevHost, see “Browser tests” |

## Commands

```bash
dotnet build -m:2
dotnet test -m:1                                   # everything except the browser tests (shown as “skipped”)
dotnet test tests/Neapnote.Core.Tests -m:1         # one project
dotnet test tests/Neapnote.Core.Tests -m:1 --filter "FullyQualifiedName~CrashServiceTests"
```

What counts is the exit code of `dotnet test`, not that of a `grep` after it.

| Variable | Effect |
|---|---|
| `NEAPNOTE_E2E=1` | browser tests run |
| `NEAPNOTE_E2E_HOSTLOG=<file>` | writes the output of the DevHost |
| `NEAPNOTE_SLOW_TESTS=1` | noise tests with more data sets |
| `NEAPNOTE_WRITE_GOLDEN=<file>`, `NEAPNOTE_WRITE_GOLDEN_HEALTH=<file>` | create a new backup fixture; never to make a test pass (§5 in [ARCHITECTURE.md](ARCHITECTURE.md)). Without the variable the two `Fixture_generator` tests do nothing and count as passed |

## Browser tests

```bash
NEAPNOTE_E2E=1 dotnet test tests/Neapnote.E2E.Tests -m:1
```

- They check what only a browser shows: sliders with touch and scrolling, overlays, focus, the tour with large text, page breaks in the report.
- They start the built DevHost themselves, on a free port and with an empty data folder, and clean up afterwards.
- They run alone: no other DevHost, no build alongside.
- Install Chromium once after a build:

```bash
cd tests/Neapnote.E2E.Tests/bin/Debug/net10.0
pwsh playwright.ps1 install chromium
```

Without PowerShell (Linux x64), in the same folder:

```bash
.playwright/node/linux-x64/node .playwright/package/cli.js install chromium
```

Limit: the browser is not the Android WebView. Text selection by long press, haptics, keyboard and system dialogs are checked only on a device.

## Noise tests

Random entries without a built-in effect may only rarely give a hint. `SyntheticAnalysisTests` creates artificial diaries in three variants for this (independent days, dependent days, clustered crashes) and fails if hints come up clearly more often than with a correct test. The same class also checks the counterpart (a built-in effect is found) and the noise in the crash review. The seeds are fixed; every run gives the same result. Limits and measured values: [STATISTICS.en.md](STATISTICS.en.md), section 9 and appendix.

With more data sets (only the hints; the filter starts the whole class):

```bash
NEAPNOTE_SLOW_TESTS=1 dotnet test tests/Neapnote.Core.Tests -m:1 --filter "FullyQualifiedName~SyntheticAnalysisTests"
```

## Device tests

What only works on a phone is checked by hand: key store, Health Connect, reminder, printing and sharing, haptics, TalkBack, the back button and the behaviour after a reboot.

- Always install with `adb install --no-incremental` (§2 in [ARCHITECTURE.md](ARCHITECTURE.md)).
- The release build also checks its manifest (permissions, file sharing, Health Connect) and that no DevTools are included. A debug build does not check this.
- Logs: Logcat with the tag `neapnote`. A release build logs from “Warning” on.

## Memory

With little memory (about 6 GB), run builds and tests one at a time: `dotnet build -m:2`, `dotnet test -m:1`, never an Android build, tests and the DevHost at the same time. Build Android with `-m:1 -p:JavaMaximumHeapSize=1G` and run `dotnet build-server shutdown` afterwards.
