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
/// **Feature: image-manager-optimizations-v2, Property 5: 并发导入结果一致性**
/// **Validates: Requirements 8.3**
///
/// For any file path list (containing valid files, invalid files, and duplicate files),
/// after concurrent import, the sum of imported count + skipped count + duplicate count
/// should equal the total input file count.
///
/// This property verifies that the concurrent import pipeline (SemaphoreSlim-based
/// parallel hash computation + serial DB write) correctly classifies every input file
/// into exactly one of the three categories: imported, skipped, or duplicate.
/// No files are lost or double-counted during concurrent processing.
/// </summary>
public class ConcurrentImportConsistencyPropertyTests : IDisposable
{
    private readonly string _tempDirectory;
    private readonly string _storageDirectory;

    public ConcurrentImportConsistencyPropertyTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), $"ImportConsistencyTest_{Guid.NewGuid():N}");
        _storageDirectory = Path.Combine(_tempDirectory, "storage");
        Directory.CreateDirectory(_tempDirectory);
        Directory.CreateDirectory(_storageDirectory);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
            Directory.Delete(_tempDirectory, recursive: true);
    }

    /// <summary>
    /// Represents a generated import scenario for property-based testing.
    /// ValidCount: number of valid, unique image files to create
    /// InvalidCount: number of non-existent file paths (will be skipped)
    /// DuplicateCount: number of valid image files whose hashes already exist in the repository
    /// </summary>
    public record ImportScenario(int ValidCount, int InvalidCount, int DuplicateCount)
    {
        public int TotalCount => ValidCount + InvalidCount + DuplicateCount;
    }

    /// <summary>
    /// FsCheck Arbitrary for generating random import scenarios.
    /// Each category count is 0-5, ensuring manageable test sizes while covering
    /// edge cases (all-valid, all-invalid, all-duplicate, mixed, empty).
    /// </summary>
    public static Arbitrary<ImportScenario> ImportScenarioArbitrary()
    {
        var gen =
            from validCount in Gen.Choose(0, 5)
            from invalidCount in Gen.Choose(0, 5)
            from duplicateCount in Gen.Choose(0, 5)
            select new ImportScenario(validCount, invalidCount, duplicateCount);

        return gen.ToArbitrary();
    }

    /// <summary>
    /// **Property 5: 并发导入结果一致性**
    /// **Validates: Requirements 8.3**
    ///
    /// For any mix of valid, invalid, and duplicate file paths,
    /// ImportFilesAsync should classify every file into exactly one category:
    ///   ImportedImages.Count + SkippedFiles.Count + DuplicateFiles.Count == total input count
    ///
    /// This uses real file I/O with minimal BMP files and mocks IImageRepository
    /// to control which hashes are considered duplicates.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(ConcurrentImportConsistencyPropertyTests) })]
    public void ConcurrentImport_ResultCounts_ShouldSumToTotalInputCount(ImportScenario scenario)
    {
        // Need STA thread for BitmapDecoder used in GetImageDimensions
        Exception? exception = null;

        var thread = new Thread(() =>
        {
            try
            {
                RunImportConsistencyTest(scenario);
            }
            catch (Exception ex)
            {
                exception = ex;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (exception != null)
            throw new AggregateException("STA thread test failed", exception);
    }

    private void RunImportConsistencyTest(ImportScenario scenario)
    {
        // Create a unique subdirectory for this test iteration to avoid cross-contamination
        var iterationId = Guid.NewGuid().ToString("N");
        var iterationDir = Path.Combine(_tempDirectory, iterationId);
        var iterationStorageDir = Path.Combine(iterationDir, "storage");
        Directory.CreateDirectory(iterationDir);
        Directory.CreateDirectory(iterationStorageDir);

        // Track which hashes should be treated as duplicates
        var duplicateHashes = new HashSet<string>();

        // Build the file path list
        var filePaths = new List<string>();

        // 1. Create valid unique image files (distinct pixel values => distinct hashes)
        for (int i = 0; i < scenario.ValidCount; i++)
        {
            var path = CreateMinimalBmpFile(iterationDir, pixelValue: (byte)(i + 1));
            filePaths.Add(path);
        }

        // 2. Create duplicate image files (valid files whose hashes exist in repository)
        for (int i = 0; i < scenario.DuplicateCount; i++)
        {
            // Use pixel values offset from valid files to ensure distinct files,
            // but mark their hashes as "already in repository"
            var path = CreateMinimalBmpFile(iterationDir, pixelValue: (byte)(100 + i));
            filePaths.Add(path);

            // Pre-compute the hash so we can tell the mock to treat it as duplicate
            var hash = ComputeFileHashSync(path);
            duplicateHashes.Add(hash);
        }

        // 3. Add non-existent file paths (will be skipped)
        for (int i = 0; i < scenario.InvalidCount; i++)
        {
            filePaths.Add(Path.Combine(iterationDir, $"nonexistent_{i}.bmp"));
        }

        // Setup mock repository
        var mockRepository = Substitute.For<IImageRepository>();

        // GetByHashAsync: return non-null for duplicate hashes, null for new hashes
        mockRepository.GetByHashAsync(Arg.Any<string>())
            .Returns(callInfo =>
            {
                var hash = callInfo.Arg<string>();
                if (duplicateHashes.Contains(hash))
                {
                    return Task.FromResult<ImageInfo?>(new ImageInfo
                    {
                        Id = 999,
                        FileName = "existing.bmp",
                        FilePath = "/existing.bmp",
                        StoragePath = "/storage/existing.bmp",
                        FileHash = hash
                    });
                }
                return Task.FromResult<ImageInfo?>(null);
            });

        // AddAsync: return the image with an assigned Id
        var addedId = 0;
        mockRepository.AddAsync(Arg.Any<ImageInfo>())
            .Returns(callInfo =>
            {
                var img = callInfo.Arg<ImageInfo>();
                img.Id = Interlocked.Increment(ref addedId);
                return Task.FromResult(img);
            });

        // Create the service under test
        var service = new ImageImportService(mockRepository, iterationStorageDir);

        // Act: Run the concurrent import
        var result = service.ImportFilesAsync(filePaths, ImportMode.Copy)
            .GetAwaiter().GetResult();

        // Assert: The sum invariant must hold
        var importedCount = result.ImportedImages.Count;
        var skippedCount = result.SkippedFiles.Count;
        var duplicateCount = result.DuplicateFiles.Count;
        var totalInput = filePaths.Count;

        (importedCount + skippedCount + duplicateCount).Should().Be(totalInput,
            $"imported({importedCount}) + skipped({skippedCount}) + duplicate({duplicateCount}) " +
            $"should equal total input({totalInput}) for scenario: " +
            $"valid={scenario.ValidCount}, invalid={scenario.InvalidCount}, duplicate={scenario.DuplicateCount}");

        // Additional structural assertions to strengthen the property:
        // Valid unique files should be imported
        importedCount.Should().Be(scenario.ValidCount,
            $"all {scenario.ValidCount} valid unique files should be imported");

        // Non-existent files should be skipped
        skippedCount.Should().Be(scenario.InvalidCount,
            $"all {scenario.InvalidCount} non-existent files should be skipped");

        // Files with existing hashes should be detected as duplicates
        duplicateCount.Should().Be(scenario.DuplicateCount,
            $"all {scenario.DuplicateCount} duplicate files should be detected");
    }

    /// <summary>
    /// Creates a minimal valid BMP file (1x1 pixel, 24-bit) for testing.
    /// Different pixelValue produces different file content and thus different SHA256 hashes.
    /// </summary>
    private static string CreateMinimalBmpFile(string directory, byte pixelValue)
    {
        var fileName = $"import_test_{Guid.NewGuid():N}.bmp";
        var filePath = Path.Combine(directory, fileName);

        // Minimal 1x1 24-bit BMP: 54 byte header + 4 bytes pixel data (3 + 1 padding)
        var bmpData = new byte[58];

        // BMP File Header (14 bytes)
        bmpData[0] = 0x42; // 'B'
        bmpData[1] = 0x4D; // 'M'
        BitConverter.GetBytes(58).CopyTo(bmpData, 2);   // File size
        BitConverter.GetBytes(54).CopyTo(bmpData, 10);  // Pixel data offset

        // DIB Header - BITMAPINFOHEADER (40 bytes)
        BitConverter.GetBytes(40).CopyTo(bmpData, 14);  // DIB header size
        BitConverter.GetBytes(1).CopyTo(bmpData, 18);   // Width = 1
        BitConverter.GetBytes(1).CopyTo(bmpData, 22);   // Height = 1
        BitConverter.GetBytes((short)1).CopyTo(bmpData, 26);  // Color planes = 1
        BitConverter.GetBytes((short)24).CopyTo(bmpData, 28); // Bits per pixel = 24

        // Pixel data (BGR format) - vary by pixelValue to produce distinct hashes
        bmpData[54] = pixelValue;       // Blue
        bmpData[55] = (byte)(pixelValue ^ 0xAA); // Green
        bmpData[56] = (byte)(pixelValue ^ 0x55); // Red
        bmpData[57] = 0x00;             // Row padding

        File.WriteAllBytes(filePath, bmpData);
        return filePath;
    }

    /// <summary>
    /// Synchronously computes SHA256 hash of a file (mirrors FileHashHelper.ComputeHashAsync).
    /// Used to pre-compute hashes for setting up duplicate detection in the mock repository.
    /// </summary>
    private static string ComputeFileHashSync(string filePath)
    {
        using var sha256 = System.Security.Cryptography.SHA256.Create();
        using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        var hashBytes = sha256.ComputeHash(stream);
        return Convert.ToHexString(hashBytes).ToLowerInvariant();
    }
}
