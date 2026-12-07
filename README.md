# neapnote

A local, encrypted diary and tracking app for people living with Long COVID or post-COVID, made to take as little energy as possible. It records daily habits and circumstances and shows possible connections with crashes (PEM).

- Android 8.0 and later (.NET MAUI Blazor Hybrid)
- No server, no telemetry, no account; the release build has no `INTERNET` permission
- Diary in modules you choose, history, analysis with a crash review, report (print, PDF, CSV), encrypted backup, optionally values from Health Connect (read only, Android 14 and later)
- Languages: English, German; Spanish and Bosnian/Croatian/Serbian are machine-translated and not yet reviewed ([TRANSLATIONS.md](TRANSLATIONS.md))

> **Not a medical device.** neapnote is a personal diary for self-observation. It is not a medical device and gives no medical assessment or treatment advice. See [intended use](docs/INTENDED_USE.en.md).

neapnote is not in any app store yet.

## Support the project

neapnote is free and will stay free. If you like it and want to say thanks, you can [buy me a coffee on Ko-fi](https://ko-fi.com/neapnote). Feedback and stars are just as welcome.

Depending on the payment service, I see the name and email address you pay with.

## No warranty

neapnote is a free hobby project and is provided without warranty. Using it is voluntary and your own responsibility. Your entries exist only on your device: a backup can protect against loss.

The license excludes warranty and liability as far as the law allows, see sections 15 and 16 of the [GPL-3.0](LICENSE).

## Issues and pull requests

- Issues are welcome. I read them, but I can't promise a reply or a fix.
- **Please never put health data in an issue** (entries, symptoms, screenshots with your values, reports, backups): issues are public.
- Forks are welcome. I don't accept pull requests.

neapnote is developed with the help of AI (Claude Code).

## Documentation

| File | Contents |
|---|---|
| [docs/TECHSTACK.md](docs/TECHSTACK.md) | overview: projects, building blocks, data flow, encryption |
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | how the app works, section by section |
| [docs/TESTING.md](docs/TESTING.md) | what the tests cover and how to run them |
| [docs/STATISTICS.en.md](docs/STATISTICS.en.md), [docs/STATISTICS.de.md](docs/STATISTICS.de.md) | how the analysis calculates, with examples |
| [docs/INTENDED_USE.en.md](docs/INTENDED_USE.en.md), [docs/INTENDED_USE.de.md](docs/INTENDED_USE.de.md) | intended use |
| [docs/SECURITY.en.md](docs/SECURITY.en.md), [docs/SECURITY.de.md](docs/SECURITY.de.md) | how the encryption works and what it protects |
| [TRANSLATIONS.md](TRANSLATIONS.md) | languages, status and glossaries |

## Building

Requires the .NET 10 SDK.

```bash
dotnet build -m:2
dotnet test -m:1
dotnet run --project src/Neapnote.DevHost   # http://localhost:5000 (sample data: /dev/seed)
```

The DevHost listens on all network interfaces and has no login: anyone on the same network can open it and read everything in it. Its key lies unprotected next to the database (`src/Neapnote.DevHost/App_Data/`). Use it for sample data only.

### Android

Also needed: the `maui-android` workload, a JDK and the Android SDK (checked with JDK 21, platform 36, build tools 36.0.0).

```bash
dotnet workload install maui-android
dotnet build src/Neapnote.App -f net10.0-android -c Debug \
  -p:AndroidSdkDirectory=<Android SDK> -p:JavaSdkDirectory=<JDK>
adb install --no-incremental -r src/Neapnote.App/bin/Debug/net10.0-android/app.neapnote-Signed.apk
```

The debug build is for sample data only: it has `INTERNET` (Hot Reload), WebView developer tools, verbose logs and a page that can replace entries with sample data. For your own entries, build with `-c Release`.

The app is not part of `dotnet build` and `dotnet test` of the solution. With little memory, build with `-m:1 -p:JavaMaximumHeapSize=1G`.

## License

GPL-3.0, see [LICENSE](LICENSE). Third-party licenses: [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

---

Made with love ❤️
