using System.Net;
using System.Net.Http;
using System.Security.Cryptography;

namespace DeepDungeon.Fsd.Dalamud;

public sealed class DetailedMapHostOptions
{
    public const string NoOnlineCatalogServiceMessage =
        "此構建未配置詳細地圖服務。";

    public DetailedMapHostOptions(
        Uri? catalogBaseUri,
        bool contributesAnonymousEvidence,
        bool deleteCatalogsWhenDisabled)
    {
        if (catalogBaseUri != null)
        {
            if (!catalogBaseUri.IsAbsoluteUri ||
                !string.Equals(
                    catalogBaseUri.Scheme,
                    Uri.UriSchemeHttps,
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException(
                    "The detailed-map catalog endpoint must be an absolute HTTPS URI.",
                    nameof(catalogBaseUri));
            }

            CatalogBaseUri = catalogBaseUri.AbsoluteUri.EndsWith(
                "/",
                StringComparison.Ordinal)
                ? catalogBaseUri
                : new Uri($"{catalogBaseUri.AbsoluteUri}/", UriKind.Absolute);
        }
        else
        {
            CatalogBaseUri = null;
            if (contributesAnonymousEvidence)
            {
                throw new ArgumentException(
                    "Anonymous detailed-map evidence contribution requires an online catalog service.",
                    nameof(contributesAnonymousEvidence));
            }
        }

        ContributesAnonymousEvidence = contributesAnonymousEvidence;
        DeleteCatalogsWhenDisabled = deleteCatalogsWhenDisabled;
    }

    /// <summary>
    /// Absolute HTTPS catalog base URI, or <c>null</c> when this host build has no
    /// online detailed-map catalog service.
    /// </summary>
    public Uri? CatalogBaseUri { get; }

    public bool HasOnlineCatalogService => CatalogBaseUri != null;

    public bool ContributesAnonymousEvidence { get; }
    public bool DeleteCatalogsWhenDisabled { get; }
    public string? PinnedCertificateSha256 { get; init; }
    public Func<bool>? IsDetailedMapAllowed { get; init; }

    public static HttpMessageHandler? CreatePinnedHttpMessageHandler(string? sha256Hex)
    {
        if (string.IsNullOrWhiteSpace(sha256Hex))
            return null;
        string trimmed = sha256Hex.Trim();
        if (trimmed.Length != 64)
            throw new ArgumentException("Pinned certificate SHA-256 must be 64 hex characters.", nameof(sha256Hex));
        byte[] expected = Convert.FromHexString(trimmed);
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression =
                DecompressionMethods.GZip |
                DecompressionMethods.Deflate |
                DecompressionMethods.Brotli
        };
        handler.SslOptions.RemoteCertificateValidationCallback = (_, presented, _, _) =>
            presented != null && CryptographicOperations.FixedTimeEquals(
                presented.GetCertHash(HashAlgorithmName.SHA256), expected);
        return handler;
    }
    // Keep older standalone hosts buildable when they supply the disabled flag.
    public DetailedMapHostOptions(Uri? catalogBaseUri, bool contributesAnonymousEvidence,
        bool deleteCatalogsWhenDisabled, bool supportsControlledPtSurvey)
        : this(catalogBaseUri, contributesAnonymousEvidence, deleteCatalogsWhenDisabled)
    {
        if (supportsControlledPtSurvey)
            throw new ArgumentException("Controlled PT survey has been removed.", nameof(supportsControlledPtSurvey));
    }
}
