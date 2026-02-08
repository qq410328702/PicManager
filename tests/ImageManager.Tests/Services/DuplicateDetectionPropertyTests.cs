using System.IO;
using FluentAssertions;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using ImageManager.Data;
using ImageManager.Models;
using ImageManager.Services;
using ImageManager.Tests;
using Microsoft.EntityFrameworkCore;

namespace ImageManager.Tests.Services;

/// <summary>
/// **Feature: image-manager, Property 7: 重复文件检测**
/// **Validates: Requirements 3.5**
///
/// For any image file, importing it twice should result in only one record
/// in the database, and the second import result should have that file
/// in the DuplicateFiles list.
/// </summary>
public class DuplicateDetectionPropertyTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _storageDir;

    public DuplicateDetectionPropertyTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"DupDetectPBT_Src_{Guid.NewGuid():N}");
        _storageDir = Path.Combine(Path.GetTempPath(), $"DupDetectPBT_Store_{Guid.NewGuid():N}");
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
    /// Represents unique pixel data for generating distinct BMP files.
    /// </summary>
    public record BmpPixelData(byte Blue, byte Green, byte Red, byte Extra);

    /// <summary>
    /// Custom Arbitrary that generates unique pixel data for BMP files.
    /// </summary>
    public static Arbitrary<BmpPixelData> BmpPixelDataArbitrary()
    {
        var gen = from blue in Gen.Choose(0, 255).Select(x => (byte)x)
                  from green in Gen.Choose(0, 255).Select(x => (byte)x)
                  from red in Gen.Choose(0, 255).Select(x => (byte)x)
                  from extra in Gen.Choose(0, 255).Select(x => (byte)x)
                  select new BmpPixelData(blue, green, red, extra);

        return gen.ToArbitrary();
    }

    /// <summary>
    /// Creates a minimal valid BMP file (1x1 pixel, 24-bit) with the given pixel data.
    /// The extra byte is appended to ensure unique file hashes.
    /// </summary>
    private string CreateMinimalBmpFile(string fileName, BmpPixelData pixelData)
    {
        var filePath = Path.Combine(_tempDir, fileName);

        // Minimal 1x1 24-bit BMP: 14 (header) + 40 (DIB) + 4 (pixel row) = 58 bytes
        // We append extra bytes to ensure unique hashes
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

        // Pixel data (BGR) + padding
        bmpData[54] = pixelData.Blue;
        bmpData[55] = pixelData.Green;
        bmpData[56] = pixelData.Red;
        bmpData[57] = 0x00; // Row padding

        // Extra bytes for hash uniqueness
        bmpData[58] = pixelData.Extra;
        bmpData[59] = (byte)(pixelData.Blue ^ pixelData.Green);
        bmpData[60] = (byte)(pixelData.Red ^ pixelData.Extra);
        bmpData[61] = (byte)(pixelData.Blue ^ pixelData.Extra);

        File.WriteAllBytes(filePath, bmpData);
        return filePath;
    }

    /// <summary>
    /// Creates a fresh in-memory SQLite context and repository.
    /// </summary>
    private static (AppDbContext context, ImageRepository repository) CreateInMemoryDb()
    {
        var factory = new TestDbContextFactory();
        var context = factory.CreateContextForSeeding();
        var repository = new ImageRepository(factory);
        return (context, repository);
    }

    /// <summary>
    /// **Property 7: 重复文件检测**
    /// **Validates: Requirements 3.5**
    ///
    /// For any image file, importing it twice should result in only one record
    /// in the database, and the second import result should have that file
    /// in the DuplicateFiles list.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(DuplicateDetectionPropertyTests) })]
    public void DuplicateDetection_ImportingFileTwice_ShouldResultInOneRecordAndDuplicateReport(BmpPixelData pixelData)
    {
        // Arrange: create a fresh in-memory database and real repository
        var (context, repository) = CreateInMemoryDb();

        // Use a unique storage directory per iteration to avoid cross-test interference
        var iterationStorageDir = Path.Combine(_storageDir, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(iterationStorageDir);

        try
        {
            var service = new ImageImportService(repository, iterationStorageDir);

            // Create a unique BMP file
            var fileName = $"img_{Guid.NewGuid():N}.bmp";
            var filePath = CreateMinimalBmpFile(fileName, pixelData);

            // Act: First import
            var firstResult = service.ImportFilesAsync(new[] { filePath }).GetAwaiter().GetResult();

            // Assert: First import should succeed
            firstResult.ImportedImages.Should().HaveCount(1,
                "the first import of a file should succeed");
            firstResult.DuplicateFiles.Should().BeEmpty(
                "the first import should not detect any duplicates");
            firstResult.SkippedFiles.Should().BeEmpty(
                "a valid BMP file should not be skipped");

            // Act: Second import of the same file
            var secondResult = service.ImportFilesAsync(new[] { filePath }).GetAwaiter().GetResult();

            // Assert: Second import should detect duplicate
            secondResult.ImportedImages.Should().BeEmpty(
                "the second import of the same file should not create a new record");
            secondResult.DuplicateFiles.Should().HaveCount(1,
                "the second import should report the file as duplicate");
            secondResult.DuplicateFiles.Should().Contain(filePath,
                "the duplicate file path should match the original file path");
            secondResult.SkippedFiles.Should().BeEmpty(
                "a valid BMP file should not be skipped on second import");

            // Assert: Database should contain exactly one record
            var allImages = repository.GetAllAsync().GetAwaiter().GetResult();
            allImages.Should().HaveCount(1,
                "importing the same file twice should result in only one database record");

            // Assert: The single record should match the first import
            var dbImage = allImages.Single();
            dbImage.FileName.Should().Be(fileName,
                "the database record should have the correct file name");
            dbImage.FileHash.Should().Be(firstResult.ImportedImages[0].FileHash,
                "the database record should have the correct file hash");
        }
        finally
        {
            context.Database.CloseConnection();
            context.Dispose();

            // Cleanup iteration storage
            if (Directory.Exists(iterationStorageDir))
                Directory.Delete(iterationStorageDir, recursive: true);
        }
    }
}
