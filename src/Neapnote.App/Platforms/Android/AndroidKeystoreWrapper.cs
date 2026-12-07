using Android.Security.Keystore;
using Java.Security;
using Javax.Crypto;
using Javax.Crypto.Spec;
using Neapnote.Data.Keys;

namespace Neapnote.App;

/// <summary>
/// Wraps the data key with a non-exportable AES-256-GCM key in the Android Keystore.
/// The key needs no user authentication, so changing or removing the screen lock cannot invalidate it.
/// StrongBox is used where the device has it. Nothing is ever deleted. Only a certainly unusable key or a failed
/// authentication is <see cref="KeyWrapFailure.Invalid"/>; every other Keystore error counts as temporary, which is
/// retried and then reported without changing anything.
/// </summary>
internal sealed class AndroidKeystoreWrapper : IKeyWrapper
{
    private const string AliasPrefix = "datakey-wrap-v1";
    /// <summary>Generation 1 keeps the original alias; later ones are new aliases next to it.</summary>
    private static string Alias(int generation) => generation == 1 ? AliasPrefix : $"{AliasPrefix}-{generation}";

    private const string Provider = "AndroidKeyStore";
    private const string Transformation = "AES/GCM/NoPadding";
    private const int TagBits = 128;

    public bool WrappingKeyExists(int generation = 1) => Guard(() => LoadStore().ContainsAlias(Alias(generation)));

    public void EnsureWrappingKey(int generation = 1) => Guard(() =>
    {
        if (LoadStore().ContainsAlias(Alias(generation)))
        {
            return true;
        }

        if (OperatingSystem.IsAndroidVersionAtLeast(28))
        {
            try
            {
                Generate(generation, strongBox: true);
                return true;
            }
            catch (StrongBoxUnavailableException)
            {
                // No StrongBox on this device: fall back to the normal Keystore.
            }
        }

        Generate(generation, strongBox: false);
        return true;
    });

    public WrappedKey Wrap(ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> associatedData, int generation = 1)
    {
        var data = plaintext.ToArray();
        var aad = associatedData.ToArray();
        return Guard(() =>
        {
            using var cipher = Cipher.GetInstance(Transformation)!;
            cipher.Init(CipherMode.EncryptMode, GetKey(generation));
            cipher.UpdateAAD(aad);
            var nonce = cipher.GetIV()!;
            var output = cipher.DoFinal(data)!;
            var tagStart = output.Length - TagBits / 8;
            return new WrappedKey(nonce, output[..tagStart], output[tagStart..]);
        });
    }

    public byte[] Unwrap(WrappedKey wrapped, ReadOnlySpan<byte> associatedData, int generation = 1)
    {
        var aad = associatedData.ToArray();
        return Guard(() =>
        {
            using var cipher = Cipher.GetInstance(Transformation)!;
            cipher.Init(CipherMode.DecryptMode, GetKey(generation), new GCMParameterSpec(TagBits, wrapped.Nonce));
            cipher.UpdateAAD(aad);
            return cipher.DoFinal([.. wrapped.Ciphertext, .. wrapped.Tag])!;
        });
    }

    private static KeyStore LoadStore()
    {
        var store = KeyStore.GetInstance(Provider)!;
        store.Load(null);
        return store;
    }

    private static IKey GetKey(int generation) =>
        LoadStore().GetKey(Alias(generation), null) ?? throw new KeyWrapException(KeyWrapFailure.Invalid);

    private static void Generate(int generation, bool strongBox)
    {
        var builder = new KeyGenParameterSpec.Builder(Alias(generation), KeyStorePurpose.Encrypt | KeyStorePurpose.Decrypt)
            .SetBlockModes(KeyProperties.BlockModeGcm)!
            .SetEncryptionPaddings(KeyProperties.EncryptionPaddingNone)!
            .SetKeySize(256)!
            .SetRandomizedEncryptionRequired(true)!;
        if (strongBox && OperatingSystem.IsAndroidVersionAtLeast(28))
        {
            builder.SetIsStrongBoxBacked(true);
        }

        var generator = KeyGenerator.GetInstance(KeyProperties.KeyAlgorithmAes, Provider)!;
        generator.Init(builder.Build());
        generator.GenerateKey();
    }

    private static T Guard<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (KeyWrapException)
        {
            throw;
        }
        catch (Exception ex) when (ex is KeyPermanentlyInvalidatedException or AEADBadTagException)
        {
            throw new KeyWrapException(KeyWrapFailure.Invalid);
        }
        catch (Exception)
        {
            throw new KeyWrapException(KeyWrapFailure.Unavailable);
        }
    }
}
