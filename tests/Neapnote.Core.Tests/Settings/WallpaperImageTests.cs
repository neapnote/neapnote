using Neapnote.Core.Settings;
using Neapnote.Core.Tests.Fakes;

namespace Neapnote.Core.Tests.Settings;

public class WallpaperImageTests
{
    private static byte[] Jpeg(int length = 100)
    {
        var bytes = new byte[length];
        bytes[0] = 0xFF;
        bytes[1] = 0xD8;
        bytes[2] = 0xFF;
        return bytes;
    }

    [Theory]
    [InlineData(4000, 3000, 1440, 1080)]   // landscape photo: the short edge decides
    [InlineData(3000, 4000, 1080, 1440)]   // portrait photo
    [InlineData(1080, 2400, 1080, 2400)]   // a phone screenshot fits as it is
    [InlineData(1440, 3200, 1080, 2400)]   // a larger phone screenshot
    [InlineData(1000, 6000, 400, 2400)]    // a long panorama: the long edge decides
    [InlineData(800, 600, 800, 600)]       // small pictures are never scaled up
    [InlineData(1, 1, 1, 1)]
    public void The_stored_size_fits_both_edges(int width, int height, int expectedWidth, int expectedHeight) =>
        Assert.Equal((expectedWidth, expectedHeight), WallpaperImage.TargetSize(width, height));

    [Theory]
    [InlineData(0, 10)]
    [InlineData(10, 0)]
    public void A_size_without_pixels_is_refused(int width, int height) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => WallpaperImage.TargetSize(width, height));

    [Theory]
    [InlineData(8160, 6120, 4)]   // 50 megapixels: 2040 × 1530 still covers 1440 × 1080
    [InlineData(4000, 3000, 2)]
    [InlineData(1080, 2400, 1)]
    [InlineData(800, 600, 1)]
    public void Decoding_samples_down_by_powers_of_two_but_never_below_the_target(int width, int height, int expected)
    {
        var sample = WallpaperImage.SampleSize(width, height);
        var (targetWidth, targetHeight) = WallpaperImage.TargetSize(width, height);

        Assert.Equal(expected, sample);
        Assert.True(width / sample >= targetWidth && height / sample >= targetHeight);
    }

    [Fact]
    public void Only_jpegs_within_the_limit_are_storable()
    {
        Assert.True(WallpaperImage.IsStorable(Jpeg()));
        Assert.False(WallpaperImage.IsStorable([0x89, 0x50, 0x4E, 0x47, 0x0D]));
        Assert.False(WallpaperImage.IsStorable([0xFF, 0xD8]));
        Assert.False(WallpaperImage.IsStorable(Jpeg(WallpaperImage.MaxStoredBytes + 1)));
        Assert.True(WallpaperImage.IsStorable(Jpeg(WallpaperImage.MaxStoredBytes)));
    }

    [Theory]
    [InlineData(60, 60)]
    [InlineData(0, 40)]
    [InlineData(100, 90)]
    [InlineData(64, 60)]
    [InlineData(65, 70)]
    [InlineData(-5, 40)]
    public void The_dimming_stays_in_steps_within_the_readable_range(int stored, int expected) =>
        Assert.Equal(expected, WallpaperDimming.Normalize(stored));

    // --- store -------------------------------------------------------------------------------------------------

    private readonly FakeSettingsRepository _repository = new();

    [Fact]
    public async Task A_stored_picture_is_read_back_by_a_new_store()
    {
        var image = Jpeg(500);
        await new WallpaperImageStore(_repository).SetAsync(image);

        var read = await new WallpaperImageStore(_repository).GetAsync();

        Assert.Equal(image, read);
        Assert.True(_repository.Values.ContainsKey(WallpaperImageStore.Key));
        Assert.False(_repository.Values.ContainsKey(AppSettingsService.PreferencesKey));
    }

    [Fact]
    public async Task Without_a_picture_there_is_none() =>
        Assert.Null(await new WallpaperImageStore(_repository).GetAsync());

    [Theory]
    [InlineData("not base64 at all!")]
    [InlineData("iVBORw0KGgo=")]   // a PNG header
    public async Task A_damaged_value_counts_as_no_picture_and_stays_in_place(string stored)
    {
        _repository.Values[WallpaperImageStore.Key] = stored;

        Assert.Null(await new WallpaperImageStore(_repository).GetAsync());
        Assert.Equal(stored, _repository.Values[WallpaperImageStore.Key]);
    }

    [Fact]
    public async Task Something_other_than_a_jpeg_is_refused_and_nothing_is_written()
    {
        var store = new WallpaperImageStore(_repository);

        await Assert.ThrowsAsync<ArgumentException>(() => store.SetAsync([1, 2, 3, 4, 5]));
        Assert.Equal(0, _repository.Writes);
    }

    [Fact]
    public async Task Removing_deletes_the_value_and_announces_it()
    {
        var store = new WallpaperImageStore(_repository);
        var changes = 0;
        store.Changed += () => changes++;
        await store.SetAsync(Jpeg());

        await store.RemoveAsync();

        Assert.Null(await store.GetAsync());
        Assert.False(_repository.Values.ContainsKey(WallpaperImageStore.Key));
        Assert.Equal(2, changes);
    }

    [Fact]
    public async Task The_picture_is_read_from_storage_once()
    {
        _repository.Values[WallpaperImageStore.Key] = Convert.ToBase64String(Jpeg());
        var store = new WallpaperImageStore(_repository);

        var first = await store.GetAsync();
        _repository.Values.Remove(WallpaperImageStore.Key);
        var second = await store.GetAsync();

        Assert.Same(first, second);
    }
}
