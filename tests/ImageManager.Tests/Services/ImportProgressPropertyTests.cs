using System.IO;
using FluentAssertions;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using ImageManager.Data;
using ImageManager.Models;
using ImageManager.Services;
using NSubstitute;

namespace ImageManager.Tests.Services;

/// <summary>
/// **Feature: image-manager, Property 5: 导入进度报告正确性**
/// **Validates: Requirements 3.3**
///
/// For any batch of N files to import, the IProgress callback should be called
/// N times, with Completed values monotonically increasing from 1 to N, and
/// Total always equal to N.
/// </summary>
public class ImportProgressPropertyTests : IDisposable
{
    private static readonly string[] SupportedExtensions =
        { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".webp", ".tiff", ".tif" };

    private static readonly string[] UnsupportedExtensions =
        { ".pdf", ".txt", ".mp4", ".zip", ".exe" };

    private readonly string _tempDir;
    private readonly string _storageDir;

    public ImportProgressPropertyTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"ProgressPBT_Src_{Guid.NewGuid():N}");
        _storageDir = Path.Combine(Path.GetTempPath(), $"ProgressPBT_Store_{Guid.NewGuid():N}");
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
    /// Represents a file entry that may be supported or unsupported format.
    /// </summary>
    public record FileEntry(string FileName, bool IsSupported);

    /// <summary>
    /// Custom Arbitrary that generates a non-empty list of FileEntry items (1 to 15),
    /// mixing supported and unsupported extensions to exercise all code paths.
    /// </summary>
    public static Arbitrary<FileEntry[]> MixedFileListArbitrary()
    {
        var supportedGen = Gen.Elements(SupportedExtensions)
            .Select(ext => new FileEntry($"img_{Guid.NewGuid():N}{ext}", true));

        var unsupportedGen = Gen.Elements(UnsupportedExtensions)
            .Select(ext => new FileEntry($"file_{Guid.NewGuid():N}{ext}", false));

        var mixedGen = Gen.OneOf(supportedGen, unsupportedGen)
            .ArrayOf()
            .Where(arr => arr.Length >= 1 && arr.Length <= 15);

        return mixedGen.ToArbitrary();
    }

    /// <summary>
    /// Creates a minimal valid BMP file content (1x1 pixel, 24-bit).
    /// Each call produces unique content via the uniqueSeed.
    /// </summary>
    private static byte[] CreateMinimalBmpContent(int uniqueSeed)
    {
        var bmpData = new byte[62];

        // BMP Header
        bmpData[0] = 0x42; // 'B'
        bmpData[1] = 0x4D; // 'M'
        BitConverter.GetBytes(62).CopyTo(bmpData, 2);   // File size
        BitConverter.GetBytes(54).CopyTo(bmpData, 10);  // Pixel data offset

        // DIB Header (BITMAPINFOHEADER)
        BitConverter.GetBytes(40).CopyTo(bmpData, 14);  // DIB header size
        BitConverter.GetBytes(1).CopyTo(bmpData, 18);   // Width
        BitConverter.GetBytes(1).CopyTo(bmpData, 22);   // Height
        BitConverter.GetBytes((short)1).CopyTo(bmpData, 26);  // Color planes
        BitConverter.GetBytes((short)24).CopyTo(bmpData, 28); // Bits per pixel

        // Pixel data with unique seed to ensure different hashes
        bmpData[54] = (byte)(uniqueSeed & 0xFF);
        bmpData[55] = (byte)((uniqueSeed >> 8) & 0xFF);
        bmpData[56] = (byte)((uniqueSeed >> 16) & 0xFF);
        bmpData[57] = 0x00; // Padding

        // Extra bytes for hash uniqueness
        BitConverter.GetBytes(uniqueSeed).CopyTo(bmpData, 58);

        return bmpData;
    }

    /// <summary>
    /// Creates a temp file on disk with unique content.
    /// </summary>
    private string CreateTempFile(FileEntry entry, int index)
    {
        var filePath = Path.Combine(_tempDir, entry.FileName);

        if (entry.IsSupported)
        {
            var content = CreateMinimalBmpContent(index);
            File.WriteAllBytes(filePath, content);
        }
        else
        {
            File.WriteAllText(filePath, $"unsupported_content_{index}_{Guid.NewGuid()}");
        }

        return filePath;
    }

    /// <summary>
    /// **Property 5: 导入进度报告正确性**
    /// **Validates: Requirements 3.3**
    ///
    /// For any batch of N files to import, the IProgress callback should be called
    /// N times, with Completed values monotonically increasing from 1 to N, and
    /// Total always equal to N.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(ImportProgressPropertyTests) })]
    public void ImportProgress_ShouldReportNTimesWithMonotonicallyIncreasingCompleted(FileEntry[] fileEntries)
    {
        // Arrange: create mock repository that accepts all adds and returns no duplicates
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

        // Use a unique storage directory per iteration
        var iterationStorageDir = Path.Combine(_storageDir, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(iterationStorageDir);

        try
        {
            var service = new ImageImportService(mockRepository, iterationStorageDir);

            // Create actual files on disk
            var filePaths = new List<string>();
            for (int i = 0; i < fileEntries.Length; i++)
            {
                filePaths.Add(CreateTempFile(fileEntries[i], i));
            }

            var n = filePaths.Count;

            // Capture all progress reports
            var progressReports = new List<ImportProgress>();
            var progress = new Progress<ImportProgress>(report => progressReports.Add(report));

            // Use a synchronous IProgress implementation to avoid timing issues
            // with the async Progress<T> class which posts to SynchronizationContext
            var syncProgress = new SynchronousProgress(progressReports);

            // Act: import all files
            var result = service.ImportFilesAsync(filePaths, ImportMode.Copy, syncProgress).GetAwaiter().GetResult();

            // Assert 1: Progress should be reported exactly N times
            progressReports.Should().HaveCount(n,
                $"progress should be reported exactly {n} times for {n} files");

            // Assert 2: Completed values should be monotonically increasing from 1 to N
            var completedValues = progressReports.Select(p => p.Completed).ToList();
            for (int i = 0; i < n; i++)
            {
                completedValues[i].Should().Be(i + 1,
                    $"Completed value at index {i} should be {i + 1} (monotonically increasing from 1 to N)");
            }

            // Assert 3: Total should always equal N
            foreach (var report in progressReports)
            {
                report.Total.Should().Be(n,
                    $"Total should always equal {n} for a batch of {n} files");
            }

            // Assert 4: CurrentFile should be non-empty for each report
            foreach (var report in progressReports)
            {
                report.CurrentFile.Should().NotBeNullOrEmpty(
                    "CurrentFile should contain the file name being processed");
            }
        }
        finally
        {
            // Cleanup iteration storage
            if (Directory.Exists(iterationStorageDir))
                Directory.Delete(iterationStorageDir, recursive: true);
        }
    }

    /// <summary>
    /// Synchronous IProgress implementation that avoids the SynchronizationContext
    /// issues of the built-in Progress&lt;T&gt; class in test environments.
    /// </summary>
    private class SynchronousProgress : IProgress<ImportProgress>
    {
        private readonly List<ImportProgress> _reports;

        public SynchronousProgress(List<ImportProgress> reports)
        {
            _reports = reports;
        }

        public void Report(ImportProgress value)
        {
            _reports.Add(value);
        }
    }
}
