using Neapnote.Data.Keys;

namespace Neapnote.Data.Tests.Keys;

public sealed class AtomicFileTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "neapnote-tests", Guid.NewGuid().ToString("N"));

    private string Target => Path.Combine(_directory, "keys", "datakey.v1.bin");

    [Fact]
    public void A_new_file_appears_complete_and_leaves_no_temp_file()
    {
        AtomicFile.WriteNew(Target, [1, 2, 3]);

        Assert.Equal([1, 2, 3], File.ReadAllBytes(Target));
        Assert.False(File.Exists(Target + ".tmp"));
    }

    [Fact]
    public void An_existing_file_is_never_replaced()
    {
        AtomicFile.WriteNew(Target, [1, 2, 3]);

        Assert.Throws<IOException>(() => AtomicFile.WriteNew(Target, [9, 9, 9]));

        Assert.Equal([1, 2, 3], File.ReadAllBytes(Target));
    }

    [Fact]
    public void A_failure_before_the_rename_leaves_no_target_and_the_next_write_succeeds()
    {
        Assert.Throws<InvalidOperationException>(() =>
            AtomicFile.WriteNew(Target, [1, 2, 3], () => throw new InvalidOperationException()));

        Assert.False(File.Exists(Target));

        AtomicFile.WriteNew(Target, [4, 5]);

        Assert.Equal([4, 5], File.ReadAllBytes(Target));
        Assert.False(File.Exists(Target + ".tmp"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
