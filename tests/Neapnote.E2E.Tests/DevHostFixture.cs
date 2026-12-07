using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Microsoft.Playwright;

namespace Neapnote.E2E.Tests;

/// <summary>
/// Starts the built DevHost on a free port with an empty data folder, goes through the onboarding once and gives
/// the tests a headless Chromium. Everything is gone after the run.
/// </summary>
public class DevHostFixture : IAsyncLifetime
{
    private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(60);

    private readonly string _dataDirectory = Path.Combine(Path.GetTempPath(), "neapnote-e2e-" + Guid.NewGuid().ToString("N"));
    private Process? _host;
    private IPlaywright? _playwright;

    public string BaseUrl { get; private set; } = "";

    public IBrowser Browser { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        if (!E2EFactAttribute.Enabled)
        {
            return;
        }

        Directory.CreateDirectory(_dataDirectory);
        var port = FreePort();
        BaseUrl = $"http://127.0.0.1:{port}";
        _host = StartHost(port);
        await WaitUntilServingAsync();

        _playwright = await Playwright.CreateAsync();
        Browser = await _playwright.Chromium.LaunchAsync();
        await CompleteOnboardingAsync();
        await PrepareAsync();
    }

    /// <summary>After the onboarding: what a fixture adds before its tests run (data, settings).</summary>
    protected virtual Task PrepareAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        if (Browser is not null)
        {
            await Browser.DisposeAsync();
        }

        _playwright?.Dispose();
        if (_host is { HasExited: false })
        {
            _host.Kill(entireProcessTree: true);
            await _host.WaitForExitAsync();
        }

        _host?.Dispose();
        if (Directory.Exists(_dataDirectory))
        {
            Directory.Delete(_dataDirectory, recursive: true);
        }
    }

    /// <summary>A phone-sized page with touch input, 360 px wide and short enough that "Today" scrolls.</summary>
    public async Task<IPage> NewPhonePageAsync()
    {
        var context = await Browser.NewContextAsync(new()
        {
            ViewportSize = new() { Width = 360, Height = 560 },
            IsMobile = true,
            HasTouch = true,
            Locale = "en-US",
        });
        return await context.NewPageAsync();
    }

    private async Task CompleteOnboardingAsync()
    {
        var context = await Browser.NewContextAsync(new() { Locale = "en-US" });
        var page = await context.NewPageAsync();
        await page.GotoAsync(BaseUrl + "/");
        await page.WaitForURLAsync("**/onboarding");
        var next = page.Locator(".onboarding__footer .button--primary");
        var heading = page.Locator("main h1");

        // Each step renders over the circuit, which may not be connected yet when the prerendered page shows:
        // tap again until the heading changes.
        async Task NextAsync()
        {
            var current = await heading.TextContentAsync();
            for (var attempt = 0; attempt < 40 && await heading.TextContentAsync() == current; attempt++)
            {
                await next.ClickAsync();
                await page.WaitForTimeoutAsync(250);
            }

            await Assertions.Expect(heading).Not.ToHaveTextAsync(current ?? "");
        }

        await NextAsync();
        await NextAsync();
        await page.Locator("main input[type=checkbox]").CheckAsync();
        await Assertions.Expect(next).ToBeEnabledAsync();
        await NextAsync();
        await NextAsync();
        await page.Locator("main .button--text").ClickAsync();
        await page.WaitForURLAsync(BaseUrl + "/");
        await context.DisposeAsync();
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private Process StartHost(int port)
    {
        // tests/Neapnote.E2E.Tests/bin/<Configuration>/net10.0/ → src/Neapnote.DevHost/bin/<Configuration>/net10.0/
        var output = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
        var configuration = output.Parent!.Name;
        var root = output.Parent.Parent!.Parent!.Parent!.Parent!.FullName;
        var project = Path.Combine(root, "src", "Neapnote.DevHost");
        var dll = Path.Combine(project, "bin", configuration, "net10.0", "Neapnote.DevHost.dll");

        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = project,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.ArgumentList.Add(dll);
        start.ArgumentList.Add("--urls");
        start.ArgumentList.Add(BaseUrl);
        start.ArgumentList.Add("--contentRoot");
        start.ArgumentList.Add(project);
        start.ArgumentList.Add("--DataDirectory=" + _dataDirectory);
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";

        var process = Process.Start(start) ?? throw new InvalidOperationException("The DevHost did not start.");
        // NEAPNOTE_E2E_HOSTLOG=<file> keeps the DevHost output (circuit errors only show there).
        var log = Environment.GetEnvironmentVariable("NEAPNOTE_E2E_HOSTLOG");
        process.OutputDataReceived += (_, e) => { if (log is not null && e.Data is not null) { lock (process) { File.AppendAllText(log, e.Data + "\n"); } } };
        process.ErrorDataReceived += (_, e) => { if (log is not null && e.Data is not null) { lock (process) { File.AppendAllText(log, e.Data + "\n"); } } };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        return process;
    }

    private async Task WaitUntilServingAsync()
    {
        using var client = new HttpClient(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(5) };
        var deadline = DateTime.UtcNow + StartTimeout;
        while (DateTime.UtcNow < deadline)
        {
            if (_host!.HasExited)
            {
                throw new InvalidOperationException($"The DevHost exited with code {_host.ExitCode}.");
            }

            try
            {
                using var response = await client.GetAsync(BaseUrl + "/");
                if (response.IsSuccessStatusCode)
                {
                    return;
                }
            }
            catch (HttpRequestException)
            {
            }
            catch (TaskCanceledException)
            {
            }

            await Task.Delay(250);
        }

        throw new TimeoutException("The DevHost did not answer in time.");
    }
}

[CollectionDefinition(Name)]
public sealed class DevHostCollection : ICollectionFixture<DevHostFixture>
{
    public const string Name = "DevHost";
}
