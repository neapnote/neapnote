using Neapnote.Data.Logging;

namespace Neapnote.Data.Tests.Logging;

public sealed class RotatingLogFileTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "neapnote-tests", Guid.NewGuid().ToString("N"));

    private string[] Files() =>
        Directory.Exists(_directory)
            ? [.. Directory.GetFiles(_directory).Select(Path.GetFileName).Order()!]
            : [];

    [Fact]
    public void Lines_are_appended_to_one_file_below_the_limit()
    {
        var log = new RotatingLogFile(_directory, maxBytes: 100, maxFiles: 3);

        log.Append("aaaa");
        log.Append("bbbb");

        Assert.Equal("aaaa\nbbbb\n", File.ReadAllText(log.CurrentPath));
        Assert.Equal(["app.log"], Files());
    }

    [Fact]
    public void A_line_that_exactly_fills_the_file_stays_and_the_next_one_rotates()
    {
        var log = new RotatingLogFile(_directory, maxBytes: 20, maxFiles: 3);

        log.Append(new string('a', 9));
        log.Append(new string('b', 9));
        Assert.Equal(["app.log"], Files());
        Assert.Equal(20, new FileInfo(log.CurrentPath).Length);

        log.Append("c");

        Assert.Equal(["app.log", "app.log.1"], Files());
        Assert.Equal("c\n", File.ReadAllText(log.CurrentPath));
        Assert.Equal(new string('a', 9) + "\n" + new string('b', 9) + "\n", File.ReadAllText(log.CurrentPath + ".1"));
    }

    [Fact]
    public void Never_more_files_than_allowed_and_the_oldest_content_is_dropped()
    {
        var log = new RotatingLogFile(_directory, maxBytes: 16, maxFiles: 3);

        for (var i = 0; i < 12; i++)
        {
            log.Append($"line-{i:00}-xxxxx");
        }

        Assert.Equal(["app.log", "app.log.1", "app.log.2"], Files());
        var all = string.Concat(Files().Select(f => File.ReadAllText(Path.Combine(_directory, f))));
        Assert.DoesNotContain("line-00", all);
        Assert.Contains("line-11", File.ReadAllText(log.CurrentPath));
        Assert.All(Files(), f => Assert.True(new FileInfo(Path.Combine(_directory, f)).Length <= 16));
    }

    [Fact]
    public void Order_is_newest_in_app_log_then_older_in_higher_numbers()
    {
        var log = new RotatingLogFile(_directory, maxBytes: 16, maxFiles: 3);

        log.Append("aaaaaaaaaaaaaa");
        log.Append("bbbbbbbbbbbbbb");
        log.Append("cccccccccccccc");

        Assert.StartsWith("c", File.ReadAllText(log.CurrentPath));
        Assert.StartsWith("b", File.ReadAllText(log.CurrentPath + ".1"));
        Assert.StartsWith("a", File.ReadAllText(log.CurrentPath + ".2"));
    }

    [Fact]
    public void A_single_file_setting_keeps_only_the_newest_content()
    {
        var log = new RotatingLogFile(_directory, maxBytes: 16, maxFiles: 1);

        log.Append("aaaaaaaaaaaaaa");
        log.Append("bbbbbbbbbbbbbb");

        Assert.Equal(["app.log"], Files());
        Assert.Equal("bbbbbbbbbbbbbb\n", File.ReadAllText(log.CurrentPath));
    }

    [Fact]
    public void One_oversized_line_is_cut_so_the_limit_holds()
    {
        var log = new RotatingLogFile(_directory, maxBytes: 32, maxFiles: 3);

        log.Append(new string('x', 500));

        Assert.Equal(32, new FileInfo(log.CurrentPath).Length);
    }

    [Fact]
    public void The_defaults_are_three_files_of_256_KiB()
    {
        Assert.Equal(256 * 1024, RotatingLogFile.DefaultMaxBytes);
        Assert.Equal(3, RotatingLogFile.DefaultMaxFiles);
    }

    [Fact]
    public void A_location_that_cannot_be_written_loses_the_line_and_throws_nothing()
    {
        Directory.CreateDirectory(_directory);
        var blocker = Path.Combine(_directory, "blocked");
        File.WriteAllText(blocker, "a file where a directory should be");
        var log = new RotatingLogFile(Path.Combine(blocker, "logs"));

        log.Append("lost");

        Assert.Equal("a file where a directory should be", File.ReadAllText(blocker));
    }

    [Fact]
    public async Task Parallel_writers_neither_lose_lines_nor_break_the_limit()
    {
        var log = new RotatingLogFile(_directory, maxBytes: 4096, maxFiles: 50);

        await Task.WhenAll(Enumerable.Range(0, 8).Select(t => Task.Run(() =>
        {
            for (var i = 0; i < 100; i++)
            {
                log.Append($"t{t}-{i:000}");
            }
        })));

        var lines = Files().SelectMany(f => File.ReadAllLines(Path.Combine(_directory, f))).ToList();
        Assert.Equal(800, lines.Distinct().Count());
        Assert.All(Files(), f => Assert.True(new FileInfo(Path.Combine(_directory, f)).Length <= 4096));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
