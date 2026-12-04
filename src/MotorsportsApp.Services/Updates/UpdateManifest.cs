using System.Security.Cryptography;
using System.Text.Json;

namespace MotorsportsApp.Services.Updates;

/// <summary>Verifies a publisher-signed stable-channel manifest and its local payload.</summary>
public sealed record UpdateManifest(Version Version, string Payload, long Size, byte[] Sha256)
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private const long MaximumPayloadSize = 256L * 1024 * 1024;

    // The public key is deployment configuration. Callers must supply a trusted, preconfigured key.
    public static UpdateManifest Read(ReadOnlySpan<byte> body, ReadOnlySpan<byte> signature, ECDsa trustedKey,
        Version currentVersion)
    {
        if (body.IsEmpty || body.Length > 4096 || signature.Length != 64 || trustedKey.KeySize != 256 ||
            !trustedKey.VerifyData(body, signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
            throw new InvalidDataException("Manifest signature is invalid.");
        var manifest = JsonSerializer.Deserialize<ManifestFields>(body, Json);
        if (manifest is null || manifest.Schema != 1 ||
            !Version.TryParse(manifest.Version, out var version) || version.Build < 0 || version.Revision != -1 ||
            version <= currentVersion || manifest.Version != version.ToString(3) ||
            manifest.Payload != $"MotorsportsWorkbench-Setup-{version.ToString(3)}-win-x64.exe" ||
            manifest.Size is <= 0 or > MaximumPayloadSize ||
            manifest.Sha256 is not { Length: 64 } hex || !hex.All(Uri.IsHexDigit))
            throw new InvalidDataException("Manifest metadata is invalid or describes an older release.");
        return new UpdateManifest(version, manifest.Payload!, manifest.Size, Convert.FromHexString(hex));
    }

    public async Task<bool> MatchesAsync(Stream payload, CancellationToken token)
    {
        if (!payload.CanRead || !payload.CanSeek || payload.Length != Size || Size is <= 0 or > MaximumPayloadSize)
            return false;
        payload.Position = 0;
        var actual = await SHA256.HashDataAsync(payload, token).ConfigureAwait(false);
        return CryptographicOperations.FixedTimeEquals(actual, Sha256);
    }

    private sealed record ManifestFields(int Schema, string? Version, string? Payload, long Size, string? Sha256);
}
