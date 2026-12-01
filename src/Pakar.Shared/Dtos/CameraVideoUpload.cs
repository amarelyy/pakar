namespace Pakar.Shared.Dtos;

public static class CameraVideoUpload
{
    public const int MaxMegabytes = 200;
    public const long MaxBytes = MaxMegabytes * 1_000_000L;
    public const string AcceptedExtensions = ".mp4,.webm";
    private const string Prefix = "uploaded-";

    public static bool SupportsExtension(string extension) =>
        extension.Equals(".mp4", StringComparison.OrdinalIgnoreCase) ||
        extension.Equals(".webm", StringComparison.OrdinalIgnoreCase);

    public static string CreateFileName(string originalName)
    {
        var stem = Path.GetFileNameWithoutExtension(originalName);
        var safeStem = string.Concat(stem.Take(48).Select(c => char.IsLetterOrDigit(c) ? c : '-')).Trim('-');
        return $"{Prefix}{(safeStem.Length == 0 ? "video" : safeStem)}-{Guid.NewGuid():N}{Path.GetExtension(originalName).ToLowerInvariant()}";
    }

    public static string ResolvePath(string videoRoot, string? uploadRoot, string fileName)
    {
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var separator = stem.LastIndexOf('-');
        var isUpload = stem.StartsWith(Prefix, StringComparison.Ordinal) &&
            separator >= Prefix.Length &&
            Guid.TryParseExact(stem.AsSpan(separator + 1), "N", out _);

        var root = isUpload ? uploadRoot ?? Path.Combine(videoRoot, "uploads") : videoRoot;
        return Path.Combine(Path.GetFullPath(root), fileName);
    }
}
