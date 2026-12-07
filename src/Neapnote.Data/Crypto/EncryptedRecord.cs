namespace Neapnote.Data.Crypto;

/// <summary>The three encrypted columns of a row: <c>nonce</c>, <c>ciphertext</c>, <c>tag</c>.</summary>
internal sealed record EncryptedRecord(byte[] Nonce, byte[] Ciphertext, byte[] Tag);
