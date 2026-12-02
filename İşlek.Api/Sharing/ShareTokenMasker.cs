namespace Islek.Api.Sharing;

public static class ShareTokenMasker
{
    public static bool IsSharePath(PathString path) => path.StartsWithSegments("/e") || path.StartsWithSegments("/s");

    public static string MaskPath(string? path)
    {
        if (string.IsNullOrEmpty(path)) return string.Empty;
        if (path.StartsWith("/e/", StringComparison.OrdinalIgnoreCase)) return "/e/[redacted]";
        if (path.StartsWith("/s/", StringComparison.OrdinalIgnoreCase)) return "/s/[redacted]";
        return path;
    }
}
