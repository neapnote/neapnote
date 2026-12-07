namespace Neapnote.E2E.Tests;

/// <summary>
/// A browser test: runs only with NEAPNOTE_E2E=1, so that the normal test run starts no DevHost and no browser
/// (they need a lot of memory). Build first, stop any running DevHost, then
/// <c>NEAPNOTE_E2E=1 dotnet test tests/Neapnote.E2E.Tests -m:1</c>.
/// </summary>
public sealed class E2EFactAttribute : FactAttribute
{
    public static bool Enabled => Environment.GetEnvironmentVariable("NEAPNOTE_E2E") == "1";

    public E2EFactAttribute()
    {
        if (!Enabled)
        {
            Skip = "Browser test; set NEAPNOTE_E2E=1 to run it.";
        }
    }
}
