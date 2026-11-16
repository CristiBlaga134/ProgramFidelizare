using System.Globalization;
using System.Text.Json;

namespace Fidelizare.Core.Services;

/// <summary>
/// O versiune publicată a programului, așa cum o descrie GitHub Releases.
///
/// Partea de rețea stă în aplicație; aici rămâne doar citirea răspunsului și
/// decizia „e mai nouă decât ce am instalat?”, ca să poată fi testate fără internet.
/// </summary>
public sealed class ReleaseInfo
{
    /// <summary>Numele fișierului de instalare publicat de pipeline: ProgramFidelizare-Setup-1.2.0.exe.</summary>
    public const string SetupPrefix = "ProgramFidelizare-Setup-";

    public required Version Version { get; init; }

    public required string Tag { get; init; }

    public string Title { get; init; } = string.Empty;

    /// <summary>Ce s-a schimbat, așa cum a fost scris la publicare.</summary>
    public string Notes { get; init; } = string.Empty;

    /// <summary>Pagina versiunii, pentru cine vrea să o descarce de mână.</summary>
    public string? PageUrl { get; init; }

    public DateTime? PublishedAt { get; init; }

    public string? SetupFileName { get; init; }

    public string? SetupUrl { get; init; }

    public long SetupSize { get; init; }

    /// <summary>Fișierul cu amprenta SHA-256 a installerului. Fără el, actualizarea nu se instalează.</summary>
    public string? ChecksumUrl { get; init; }

    public bool CanInstall => SetupUrl is not null && ChecksumUrl is not null;

    /// <summary>Adevărat dacă această versiune e mai nouă decât cea instalată.</summary>
    public bool IsNewerThan(Version current) => Normalize(Version) > Normalize(current);

    /// <summary>
    /// Citește răspunsul de la /releases/latest. Întoarce null dacă răspunsul nu
    /// descrie o versiune utilizabilă: eticheta nu e un număr de versiune, sau e
    /// o versiune de probă ori o ciornă.
    /// </summary>
    public static ReleaseInfo? Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        if (root.ValueKind != JsonValueKind.Object)
            return null;

        if (GetBool(root, "draft") || GetBool(root, "prerelease"))
            return null;

        var tag = GetString(root, "tag_name");
        var version = tag is null ? null : ParseVersion(tag);
        if (version is null)
            return null;

        string? setupName = null, setupUrl = null, checksumUrl = null;
        long setupSize = 0;

        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assets.EnumerateArray())
            {
                var name = GetString(asset, "name");
                var url = GetString(asset, "browser_download_url");
                if (name is null || url is null)
                    continue;

                if (name.StartsWith(SetupPrefix, StringComparison.OrdinalIgnoreCase) &&
                    name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    setupName = name;
                    setupUrl = url;
                    setupSize = asset.TryGetProperty("size", out var size) && size.TryGetInt64(out var bytes) ? bytes : 0;
                }
            }

            // Amprenta se caută după numele installerului găsit, ca să nu se
            // potrivească din greșeală amprenta altui fișier.
            if (setupName is not null)
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    if (string.Equals(GetString(asset, "name"), setupName + ".sha256", StringComparison.OrdinalIgnoreCase))
                        checksumUrl = GetString(asset, "browser_download_url");
                }
            }
        }

        DateTime? published = DateTime.TryParse(GetString(root, "published_at"), CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var at)
            ? at.ToLocalTime()
            : null;

        return new ReleaseInfo
        {
            Version = version,
            Tag = tag!,
            Title = GetString(root, "name") ?? tag!,
            Notes = GetString(root, "body") ?? string.Empty,
            PageUrl = GetString(root, "html_url"),
            PublishedAt = published,
            SetupFileName = setupName,
            SetupUrl = setupUrl,
            SetupSize = setupSize,
            ChecksumUrl = checksumUrl,
        };
    }

    /// <summary>„v1.2.0”, „1.2.0” sau „1.2” → 1.2.0. Altceva → null.</summary>
    public static Version? ParseVersion(string tag)
    {
        var text = tag.Trim();
        if (text.StartsWith('v') || text.StartsWith('V'))
            text = text[1..];

        return Version.TryParse(text, out var version) && version.Major >= 0
            ? Normalize(version)
            : null;
    }

    /// <summary>
    /// Citește amprenta dintr-un fișier .sha256, în forma scrisă de pipeline
    /// („a1b2…  ProgramFidelizare-Setup-1.2.0.exe”) sau doar ca șir hexazecimal.
    /// </summary>
    public static string? ParseChecksum(string text)
    {
        var first = text.Trim().Split([' ', '\t', '\r', '\n', '*'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (first is null || first.Length != 64)
            return null;

        return first.All(Uri.IsHexDigit) ? first.ToLowerInvariant() : null;
    }

    /// <summary>Trei componente: 1.2 și 1.2.0.0 sunt aceeași versiune cu 1.2.0.</summary>
    public static Version Normalize(Version version) =>
        new(Math.Max(0, version.Major), Math.Max(0, version.Minor), Math.Max(0, version.Build));

    private static string? GetString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static bool GetBool(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
}
