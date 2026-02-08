using System.IO;
using System.Security.Cryptography;

namespace ImageManager.Helpers;

/// <summary>
/// Provides SHA256 file hash computation for duplicate detection.
/// </summary>
public static class FileHashHelper
{
    /// <summary>
    /// Computes the SHA256 hash of a file asynchronously.
    /// </summary>
    /// <param name="filePath">The path to the file to hash.</param>
    /// <returns>The SHA256 hash as a lowercase hexadecimal string.</returns>
    public static async Task<string> ComputeHashAsync(string filePath)
    {
        using var sha256 = SHA256.Create();
        using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 8192, useAsync: true);
        var hashBytes = await sha256.ComputeHashAsync(stream);
        return Convert.ToHexString(hashBytes).ToLowerInvariant();
    }
}
