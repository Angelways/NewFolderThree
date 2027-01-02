using System.Collections.Concurrent;

namespace DeepDungeon.Fsd.Core;

public static class DetailedMapCatalogTrust
{
    public const string KeyId = "catalog-p256-v1";
    public const string AngelwaysKeyId = "angelways-p256-v1";

    private const string SubjectPublicKeyInfoBase64 =
        "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEhBosvNVpQ5c/vqFH1NKIca7RemC8wK0YYDxhHrFO+jGwXv+9Uf9/dH91rMNmtVJzFehf3fo1JTYG36LUiI273Q==";

    private const string AngelwaysSubjectPublicKeyInfoBase64 =
        "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEwXK1fY/xGXYIO8Q5Yxi58NEnko3YLKPUJH8bDXmgWIYbJKTxXt9xj9/BS+8MGTmBcMYJ52OTU6MZVBRV9wHxog==";

    private static readonly byte[] SubjectPublicKeyInfo =
        Convert.FromBase64String(SubjectPublicKeyInfoBase64);

    private static readonly ConcurrentDictionary<string, byte[]> TrustedKeys = new(StringComparer.Ordinal)
    {
        [KeyId] = SubjectPublicKeyInfo,
        [AngelwaysKeyId] = Convert.FromBase64String(AngelwaysSubjectPublicKeyInfoBase64)
    };

    public static void RegisterTrustedKey(string keyId, string subjectPublicKeyInfoBase64)
    {
        if (string.IsNullOrWhiteSpace(keyId) || keyId.Length > 64)
            throw new ArgumentException("Catalog signing keyId is invalid.", nameof(keyId));
        if (string.IsNullOrWhiteSpace(subjectPublicKeyInfoBase64))
            throw new ArgumentException("Catalog signing public key is required.", nameof(subjectPublicKeyInfoBase64));
        TrustedKeys[keyId] = Convert.FromBase64String(subjectPublicKeyInfoBase64);
    }

    public static bool Verify(
        ReadOnlySpan<byte> canonicalCatalog,
        DetailedMapCatalogSignature signature) =>
        TrustedKeys.TryGetValue(signature.KeyId, out byte[]? key) &&
        DetailedMapCatalogContract.Verify(
            canonicalCatalog,
            signature,
            key);

    public static byte[] ExportSubjectPublicKeyInfo() =>
        [.. SubjectPublicKeyInfo];
}
