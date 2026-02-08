using System.IO;

namespace ImageManager.Helpers;

/// <summary>
/// Provides image format validation for supported file types.
/// </summary>
public static class ImageFormatHelper
{
    /// <summary>
    /// The set of supported image file extensions (lowercase, with leading dot).
    /// </summary>
    public static readonly IReadOnlySet<string> SupportedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg",
        ".jpeg",
        ".png",
        ".bmp",
        ".gif",
        ".webp",
        ".tiff",
        ".tif"
    };

    /// <summary>
    /// Determines whether the file at the given path has a supported image format based on its extension.
    /// </summary>
    /// <param name="filePath">The file path to check.</param>
    /// <returns>True if the file extension is a supported image format; otherwise, false.</returns>
    public static bool IsSupportedFormat(string filePath)
    {
        var extension = Path.GetExtension(filePath);
        if (string.IsNullOrEmpty(extension))
            return false;

        return SupportedExtensions.Contains(extension);
    }
}
