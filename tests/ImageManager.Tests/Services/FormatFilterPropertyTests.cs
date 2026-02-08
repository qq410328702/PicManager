using System.IO;
using FluentAssertions;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using ImageManager.Data;
using ImageManager.Helpers;
using ImageManager.Models;
using ImageManager.Services;
using NSubstitute;

namespace ImageManager.Tests.Services;

/// <summary>
/// **Feature: image-manager, Property 6: 格式过滤正确性**
/// **Validates: Requirements 3.4, 3.8**
///
/// For any list of files mixing supported formats (JPEG, PNG, BMP, GIF, WebP, TIFF)
/// and unsupported formats, after import, ImportedImages should only contain supported
/// format files, SkippedFiles should only contain unsupported format files, and the
/// union of both should equal the original list.
/// </summary>
public class FormatFilterPropertyTests : IDisposable
{
    private static readonly string[] SupportedExtensions =
        { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".webp", ".tiff", ".tif" };

    private static readonly string[] UnsupportedExtensions =
        { ".pdf", ".txt", ".mp4", ".zip", ".exe", ".doc", ".csv", ".xml", ".html", ".svg" };

    private readonly string _tempDir;
    private readonly string _storageDir;

    public FormatFilterPropertyTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"FormatFilterPBT_Src_{Guid.NewGuid():N}");
        _storageDir = Path.Combine(Path.GetTempPath(), $"FormatFilterPBT_Store_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        Directory.CreateDirectory(_storageDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
        if (Directory.Exists(_storageDir))
            Directory.Delete(_storageDir, recursive: true);
    }

    /// <summary>
    /// Represents a file entry with a name and whether it has a supported extension.
    /// </summary>
    public record FileEntry(string FileName, bool IsSupported);

    /// <summary>
    /// Custom Arbitrary that generates a non-empty list of FileEntry items,
    /// mixing supported and unsupported extensions.
    /// </summary>
    public static Arbitrary<FileEntry[]> MixedFileListArbitrary()
    {
        var supportedGen = Gen.Elements(SupportedExtensions)
            .Select(ext => new FileEntry($"img_{Guid.NewGuid():N}{ext}", true));

        var unsupportedGen = Gen.Elements(UnsupportedExtensions)
            .Select(ext => new FileEntry($"file_{Guid.NewGuid():N}{ext}", false));

        // Generate a mix of supported and unsupported files (1 to 10 items)
        var mixedGen = Gen.OneOf(supportedGen, unsupportedGen)
            .ArrayOf()
            .Where(arr => arr.Length > 0 && arr.Length <= 10);

        return mixedGen.ToArbitrary();
    }

    /// <summary>
    /// Creates a minimal valid BMP file content (1x1 pixel, 24-bit).
    /// Each call produces unique content via the uniqueSeed byte.
    /// </summary>
    private static byte[] CreateMinimalBmpContent(byte uniqueSeed)
    {
        var bmpData = new byte[58];

        // BMP Header
        bmpData[0] = 0x42; // 'B'
        bmpData[1] = 0x4D; // 'M'
        BitConverter.GetBytes(58).CopyTo(bmpData, 2);   // File size
        BitConverter.GetBytes(54).CopyTo(bmpData, 10);  // Pixel data offset

        // DIB Header (BITMAPINFOHEADER)
        BitConverter.GetBytes(40).CopyTo(bmpData, 14);  // DIB header size
        BitConverter.GetBytes(1).CopyTo(bmpData, 18);   // Width
        BitConverter.GetBytes(1).CopyTo(bmpData, 22);   // Height
        BitConverter.GetBytes((short)1).CopyTo(bmpData, 26);  // Color planes
        BitConverter.GetBytes((short)24).CopyTo(bmpData, 28); // Bits per pixel

        // Pixel data with unique seed to ensure different hashes
        bmpData[54] = uniqueSeed;
        bmpData[55] = (byte)(uniqueSeed ^ 0xAA);
        bmpData[56] = (byte)(uniqueSeed ^ 0x55);
        bmpData[57] = 0x00; // Padding

        return bmpData;
    }

    /// <summary>
    /// Creates a temp file on disk with unique content so each file has a distinct hash.
    /// For supported formats, creates a minimal BMP-like binary content.
    /// For unsupported formats, creates a text file with unique content.
    /// </summary>
    private string CreateTempFile(FileEntry entry, int index)
    {
        var filePath = Path.Combine(_tempDir, entry.FileName);

        if (entry.IsSupported)
        {
            // Write unique binary content for supported image files.
            // We use BMP-like content; GetImageDimensions will gracefully return (0,0)
            // for non-BMP extensions, which is fine for this test.
            var content = CreateMinimalBmpContent((byte)(index % 256));
            // Append index bytes to ensure uniqueness across all files
            var uniqueContent = content.Concat(BitConverter.GetBytes(index)).ToArray();
            File.WriteAllBytes(filePath, uniqueContent);
        }
        else
        {
            // Unsupported format: just write unique text content
            File.WriteAllText(filePath, $"unsupported_content_{index}_{Guid.NewGuid()}");
        }

        return filePath;
    }

    /// <summary>
    /// **Property 6: 格式过滤正确性**
    /// **Validates: Requirements 3.4, 3.8**
    ///
    /// For any mixed list of supported and unsupported format files:
    /// 1. ImportedImages should only contain files with supported extensions
    /// 2. SkippedFiles should only contain files with unsupported extensions
    /// 3. The union of ImportedImages file paths and SkippedFiles should equal the original file list
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(FormatFilterPropertyTests) })]
    public void FormatFilter_ShouldCorrectlyClassifySupportedAndUnsupportedFiles(FileEntry[] fileEntries)
    {
        // Arrange: create mock repository
        var mockRepository = Substitute.For<IImageRepository>();
        mockRepository.AddAsync(Arg.Any<ImageInfo>())
            .Returns(callInfo =>
            {
                var img = callInfo.Arg<ImageInfo>();
                img.Id = Random.Shared.Next(1, 100000);
                return Task.FromResult(img);
            });
        mockRepository.GetByHashAsync(Arg.Any<string>())
            .Returns(Task.FromResult<ImageInfo?>(null));

        var service = new ImageImportService(mockRepository, _storageDir);

        // Create actual files on disk
        var filePaths = new List<string>();
        for (int i = 0; i < fileEntries.Length; i++)
        {
            filePaths.Add(CreateTempFile(fileEntries[i], i));
        }

        // Act: import all files
        var result = service.ImportFilesAsync(filePaths).GetAwaiter().GetResult();

        // Collect the original file paths that are supported vs unsupported
        var expectedSupportedPaths = new HashSet<string>();
        var expectedUnsupportedPaths = new HashSet<string>();
        for (int i = 0; i < fileEntries.Length; i++)
        {
            if (fileEntries[i].IsSupported)
                expectedSupportedPaths.Add(filePaths[i]);
            else
                expectedUnsupportedPaths.Add(filePaths[i]);
        }

        // Assert 1: ImportedImages should only contain supported format files
        var importedPaths = result.ImportedImages.Select(img => img.FilePath).ToHashSet();
        foreach (var path in importedPaths)
        {
            ImageFormatHelper.IsSupportedFormat(path).Should().BeTrue(
                $"ImportedImages should only contain supported formats, but found: {Path.GetExtension(path)}");
        }

        // Assert 2: SkippedFiles should only contain unsupported format files
        var skippedPaths = result.SkippedFiles.ToHashSet();
        foreach (var path in skippedPaths)
        {
            ImageFormatHelper.IsSupportedFormat(path).Should().BeFalse(
                $"SkippedFiles should only contain unsupported formats, but found: {Path.GetExtension(path)}");
        }

        // Assert 3: The union of ImportedImages and SkippedFiles should equal the original list
        // (DuplicateFiles is empty since we mock no duplicates and each file has unique content)
        var allResultPaths = importedPaths.Union(skippedPaths).Union(result.DuplicateFiles.ToHashSet());
        allResultPaths.Should().BeEquivalentTo(filePaths,
            "the union of ImportedImages, SkippedFiles, and DuplicateFiles should equal the original file list");

        // Assert 4: ImportedImages paths should match expected supported paths
        importedPaths.Should().BeEquivalentTo(expectedSupportedPaths,
            "all supported format files should be imported");

        // Assert 5: SkippedFiles should match expected unsupported paths
        skippedPaths.Should().BeEquivalentTo(expectedUnsupportedPaths,
            "all unsupported format files should be skipped");

        // Cleanup: remove created files to avoid accumulation across iterations
        foreach (var path in filePaths)
        {
            if (File.Exists(path))
                File.Delete(path);
        }

        // Clean storage directory contents for next iteration
        foreach (var file in Directory.GetFiles(_storageDir))
        {
            File.Delete(file);
        }
    }
}
