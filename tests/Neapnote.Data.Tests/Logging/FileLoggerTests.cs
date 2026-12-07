using Microsoft.Extensions.Logging;
using Neapnote.Data.Logging;

namespace Neapnote.Data.Tests.Logging;

/// <summary>Nothing from an exception, a payload or a multi-line text reaches the log file but its type.</summary>
public sealed class FileLoggerTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "neapnote-tests", Guid.NewGuid().ToString("N"));

    private static readonly DateTimeOffset Now = new(2026, 10, 31, 12, 30, 15, 250, TimeSpan.FromHours(1));

    private ILogger CreateLogger(string category = "Neapnote.Test")
    {
        var file = new RotatingLogFile(_directory);
        return new RotatingFileLoggerProvider(file, () => Now).CreateLogger(category);
    }

    private string Content() => File.ReadAllText(Path.Combine(_directory, "app.log"));

    [Fact]
    public void A_line_has_utc_time_level_category_event_id_and_message()
    {
        CreateLogger("Neapnote.Data.Keys").Log(LogLevel.Warning, new EventId(4002), "state", null, (_, _) => "retrying once");

        Assert.Equal("2026-10-31T11:30:15.250Z WARN  Neapnote.Data.Keys [4002] retrying once\n", Content());
    }

    [Fact]
    public void An_exception_is_reduced_to_its_type_and_the_formatter_never_sees_it()
    {
        var ex = new InvalidOperationException("SENTINEL-MESSAGE", new ArgumentException("SENTINEL-INNER"));
        Exception? seen = new();

        CreateLogger().Log(LogLevel.Error, new EventId(1), "state", ex, (_, e) =>
        {
            seen = e;
            return "failed";
        });

        Assert.Null(seen);
        Assert.Contains("failed [System.InvalidOperationException]", Content());
        Assert.DoesNotContain("SENTINEL", Content());
    }

    [Fact]
    public void A_multi_line_message_becomes_one_line()
    {
        CreateLogger().Log(LogLevel.Error, new EventId(1), "state", null, (_, _) => "first\r\nsecond\nthird\rfourth");

        var lines = Content().TrimEnd('\n').Split('\n');
        Assert.Single(lines);
        Assert.EndsWith("first second third fourth", lines[0]);
    }

    [Fact]
    public void The_none_level_is_not_written()
    {
        CreateLogger().Log(LogLevel.None, new EventId(1), "state", null, (_, _) => "x");

        Assert.False(File.Exists(Path.Combine(_directory, "app.log")));
    }

    [Fact]
    public void The_formatter_for_logcat_has_no_timestamp_but_the_same_rules()
    {
        var line = LogLineFormatter.Format("Cat", LogLevel.Error, new EventId(7), "a\nb", new FormatException("SECRET"));

        Assert.Equal("ERROR Cat [7] a b [System.FormatException]", line);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
