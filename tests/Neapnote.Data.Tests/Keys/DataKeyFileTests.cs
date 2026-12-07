using System.Security.Cryptography;
using Neapnote.Data.Keys;

namespace Neapnote.Data.Tests.Keys;

public class DataKeyFileTests
{
    private static WrappedKey Sample() => new(
        RandomNumberGenerator.GetBytes(12), RandomNumberGenerator.GetBytes(32), RandomNumberGenerator.GetBytes(16));

    [Fact]
    public void The_format_is_61_bytes_and_round_trips()
    {
        var wrapped = Sample();

        var bytes = DataKeyFile.Encode(wrapped);
        var decoded = DataKeyFile.Decode(bytes);

        Assert.Equal(61, bytes.Length);
        Assert.Equal(1, bytes[0]);
        Assert.NotNull(decoded);
        Assert.Equal(wrapped.Nonce, decoded.Nonce);
        Assert.Equal(wrapped.Ciphertext, decoded.Ciphertext);
        Assert.Equal(wrapped.Tag, decoded.Tag);
    }

    [Fact]
    public void An_unknown_version_is_not_decoded()
    {
        var bytes = DataKeyFile.Encode(Sample());
        bytes[0] = 2;

        Assert.Null(DataKeyFile.Decode(bytes));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(60)]
    [InlineData(62)]
    public void A_wrong_length_is_not_decoded(int length)
    {
        var bytes = new byte[length];
        if (length > 0)
        {
            bytes[0] = 1;
        }

        Assert.Null(DataKeyFile.Decode(bytes));
    }

    [Fact]
    public void Encoding_rejects_a_wrapped_key_of_the_wrong_shape()
    {
        Assert.Throws<ArgumentException>(() => DataKeyFile.Encode(new WrappedKey(new byte[12], new byte[31], new byte[16])));
    }

    [Fact]
    public void Generation_one_is_written_as_the_unchanged_version_1_file()
    {
        var wrapped = Sample();

        Assert.Equal(DataKeyFile.Encode(wrapped), DataKeyFile.Encode(wrapped, 1));
        Assert.Equal(1, DataKeyFile.Read(DataKeyFile.Encode(wrapped, 1))!.Generation);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(300)]
    [InlineData(DataKeyFile.MaxGeneration)]
    public void A_later_generation_is_written_as_version_2_and_round_trips(int generation)
    {
        var wrapped = Sample();

        var bytes = DataKeyFile.Encode(wrapped, generation);
        var read = DataKeyFile.Read(bytes);

        Assert.Equal(63, bytes.Length);
        Assert.Equal(2, bytes[0]);
        Assert.NotNull(read);
        Assert.Equal(generation, read.Generation);
        Assert.Equal(wrapped.Ciphertext, read.Key.Ciphertext);
        Assert.Equal(wrapped.Nonce, read.Key.Nonce);
        Assert.Equal(wrapped.Tag, read.Key.Tag);
    }

    [Fact]
    public void Version_1_files_stay_readable_as_generation_one()
    {
        var bytes = DataKeyFile.Encode(Sample());

        Assert.Equal(1, DataKeyFile.Read(bytes)!.Generation);
    }

    [Fact]
    public void The_generation_is_part_of_the_associated_data()
    {
        Assert.NotEqual(DataKeyFile.AssociatedDataFor(2), DataKeyFile.AssociatedDataFor(3));
        Assert.Equal(DataKeyFile.AssociatedData(DataKeyFile.CurrentVersion), DataKeyFile.AssociatedDataFor(1));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(DataKeyFile.MaxGeneration + 1)]
    public void An_invalid_generation_is_not_written(int generation)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DataKeyFile.Encode(Sample(), generation));
    }

    [Fact]
    public void A_version_2_file_that_claims_generation_one_or_has_a_wrong_length_is_not_read()
    {
        var bytes = DataKeyFile.Encode(Sample(), 2);
        var claimsOne = (byte[])bytes.Clone();
        claimsOne[1] = 0;
        claimsOne[2] = 1;

        Assert.Null(DataKeyFile.Read(claimsOne));
        Assert.Null(DataKeyFile.Read(bytes[..62]));
        Assert.Null(DataKeyFile.Read([.. bytes, 0]));
    }
}
