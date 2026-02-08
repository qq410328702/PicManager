using System.IO;
using FluentAssertions;
using ImageManager.Data;
using ImageManager.Helpers;
using ImageManager.Models;
using ImageManager.Services;
using NSubstitute;

namespace ImageManager.Tests.Services;

public class ImageImportServiceTests : IDisposable
{
    private readonly IImageRepository _mockRepository;
    private readonly string _storageDirectory;
    private readonly string _tempSourceDirectory;
    private readonly ImageImportService _service;
    private readonly List<string> _tempFiles = new();

    public ImageImportServiceTests()
    {
        _mockRepository = Substitute.For<IImageRepository>();
        _storageDirectory = Path.Combine(Path.GetTempPath(), $"ImageImportTest_Storage_{Guid.NewGuid():N}");
        _tempSourceDirectory = Path.Combine(Path.GetTempPath(), $"ImageImportTest_Source_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_storageDirectory);
        Directory.CreateDirectory(_tempSourceDirectory);
        _service = new ImageImportService(_mockRepository, _storageDirectory);

        // Default: AddAsync returns the image with an Id assigned
        _mockRepository.AddAsync(Arg.Any<ImageInfo>())
            .Returns(callInfo =>
            {
                var img = callInfo.Arg<ImageInfo>();
                img.Id = Random.Shared.Next(1, 100000);
                return Task.FromResult(img);
            });

        // Default: no duplicates
        _mockRepository.GetByHashAsync(Arg.Any<string>())
            .Returns(Task.FromResult<ImageInfo?>(null));
    }

    public void Dispose()
    {
        foreach (var file in _tempFiles)
        {
            if (File.Exists(file))
                File.Delete(file);
        }

        if (Directory.Exists(_storageDirectory))
            Directory.Delete(_storageDirectory, recursive: true);

        if (Directory.Exists(_tempSourceDirectory))
            Directory.Delete(_tempSourceDirectory, recursive: true);
    }

    /// <summary>
    /// Creates a minimal valid BMP file (1x1 pixel, 24-bit) for testing.
    /// Custom pixel values can be provided to produce files with different hashes.
    /// </summary>
    private string CreateMinimalBmpFile(string? fileName = null, byte pixelBlue = 0xFF, byte pixelGreen = 0x00, byte pixelRed = 0x00)
    {
        fileName ??= $"test_{Guid.NewGuid():N}.bmp";
        var filePath = Path.Combine(_tempSourceDirectory, fileName);

        // Minimal 1x1 24-bit BMP file
        // BMP Header (14 bytes) + DIB Header (40 bytes) + Pixel Data (4 bytes, padded row)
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
        // Compression = 0 (BI_RGB), rest can be 0

        // Pixel data: 1 pixel (3 bytes BGR) + 1 byte padding = 4 bytes
        bmpData[54] = pixelBlue;
        bmpData[55] = pixelGreen;
        bmpData[56] = pixelRed;
        bmpData[57] = 0x00; // Padding

        File.WriteAllBytes(filePath, bmpData);
        _tempFiles.Add(filePath);
        return filePath;
    }

    private string CreateTempFile(string fileName, string content = "not an image")
    {
        var filePath = Path.Combine(_tempSourceDirectory, fileName);
        File.WriteAllText(filePath, content);
        _tempFiles.Add(filePath);
        return filePath;
    }

    // --- IsSupportedFormat Tests ---

    [Theory]
    [InlineData("photo.jpg", true)]
    [InlineData("photo.png", true)]
    [InlineData("photo.bmp", true)]
    [InlineData("photo.gif", true)]
    [InlineData("photo.webp", true)]
    [InlineData("photo.tiff", true)]
    [InlineData("document.pdf", false)]
    [InlineData("video.mp4", false)]
    [InlineData("noext", false)]
    public void IsSupportedFormat_ShouldDelegateToImageFormatHelper(string filePath, bool expected)
    {
        _service.IsSupportedFormat(filePath).Should().Be(expected);
    }

    // --- ImportFilesAsync: Format Filtering ---

    [Fact]
    public async Task ImportFilesAsync_ShouldSkipUnsupportedFormats()
    {
        var pdfFile = CreateTempFile("doc.pdf");
        var txtFile = CreateTempFile("notes.txt");

        var result = await _service.ImportFilesAsync(new[] { pdfFile, txtFile });

        result.ImportedImages.Should().BeEmpty();
        result.SkippedFiles.Should().HaveCount(2);
        result.SkippedFiles.Should().Contain(pdfFile);
        result.SkippedFiles.Should().Contain(txtFile);
    }

    [Fact]
    public async Task ImportFilesAsync_ShouldImportSupportedFormats()
    {
        var bmpFile = CreateMinimalBmpFile("test.bmp");

        var result = await _service.ImportFilesAsync(new[] { bmpFile });

        result.ImportedImages.Should().HaveCount(1);
        result.SkippedFiles.Should().BeEmpty();
        result.DuplicateFiles.Should().BeEmpty();
    }

    // --- ImportFilesAsync: File Not Found ---

    [Fact]
    public async Task ImportFilesAsync_ShouldSkipNonExistentFiles()
    {
        var nonExistent = Path.Combine(_tempSourceDirectory, "missing.png");

        var result = await _service.ImportFilesAsync(new[] { nonExistent });

        result.ImportedImages.Should().BeEmpty();
        result.SkippedFiles.Should().HaveCount(1);
        result.SkippedFiles.Should().Contain(nonExistent);
    }

    // --- ImportFilesAsync: Duplicate Detection ---

    [Fact]
    public async Task ImportFilesAsync_ShouldDetectDuplicates()
    {
        var bmpFile = CreateMinimalBmpFile("dup.bmp");
        var hash = await FileHashHelper.ComputeHashAsync(bmpFile);

        // Simulate that this hash already exists in the repository
        _mockRepository.GetByHashAsync(hash)
            .Returns(Task.FromResult<ImageInfo?>(new ImageInfo { FileHash = hash }));

        var result = await _service.ImportFilesAsync(new[] { bmpFile });

        result.ImportedImages.Should().BeEmpty();
        result.DuplicateFiles.Should().HaveCount(1);
        result.DuplicateFiles.Should().Contain(bmpFile);
    }

    // --- ImportFilesAsync: File Copy to Storage ---

    [Fact]
    public async Task ImportFilesAsync_ShouldCopyFileToStorageDirectory()
    {
        var bmpFile = CreateMinimalBmpFile("copy_test.bmp");

        var result = await _service.ImportFilesAsync(new[] { bmpFile });

        result.ImportedImages.Should().HaveCount(1);
        var imported = result.ImportedImages[0];
        imported.StoragePath.Should().StartWith(_storageDirectory);
        File.Exists(imported.StoragePath).Should().BeTrue();
    }

    [Fact]
    public async Task ImportFilesAsync_ShouldUseHashBasedStorageName()
    {
        var bmpFile = CreateMinimalBmpFile("hashname.bmp");
        var hash = await FileHashHelper.ComputeHashAsync(bmpFile);

        var result = await _service.ImportFilesAsync(new[] { bmpFile });

        var imported = result.ImportedImages[0];
        var expectedStorageName = $"{hash}.bmp";
        Path.GetFileName(imported.StoragePath).Should().Be(expectedStorageName);
    }

    // --- ImportFilesAsync: Metadata Extraction ---

    [Fact]
    public async Task ImportFilesAsync_ShouldExtractCorrectMetadata()
    {
        var bmpFile = CreateMinimalBmpFile("meta.bmp");
        var fileInfo = new FileInfo(bmpFile);
        var hash = await FileHashHelper.ComputeHashAsync(bmpFile);

        var result = await _service.ImportFilesAsync(new[] { bmpFile });

        result.ImportedImages.Should().HaveCount(1);
        var imported = result.ImportedImages[0];

        imported.FileName.Should().Be("meta.bmp");
        imported.FilePath.Should().Be(bmpFile);
        imported.FileSize.Should().Be(fileInfo.Length);
        imported.FileHash.Should().Be(hash);
        imported.Width.Should().Be(1);
        imported.Height.Should().Be(1);
        imported.ImportedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(5));
    }

    // --- ImportFilesAsync: Progress Reporting ---

    [Fact]
    public async Task ImportFilesAsync_ShouldReportProgress()
    {
        var bmp1 = CreateMinimalBmpFile("prog1.bmp");
        var bmp2 = CreateMinimalBmpFile("prog2.bmp");
        var progressReports = new List<ImportProgress>();
        var progress = new Progress<ImportProgress>(p => progressReports.Add(p));

        // We need to use a synchronous progress to capture reports immediately
        var syncProgress = new SynchronousProgress<ImportProgress>(progressReports);

        var result = await _service.ImportFilesAsync(new[] { bmp1, bmp2 }, ImportMode.Copy, syncProgress);

        progressReports.Should().HaveCount(2);
        progressReports[0].Completed.Should().Be(1);
        progressReports[0].Total.Should().Be(2);
        progressReports[0].CurrentFile.Should().Be("prog1.bmp");
        progressReports[1].Completed.Should().Be(2);
        progressReports[1].Total.Should().Be(2);
        progressReports[1].CurrentFile.Should().Be("prog2.bmp");
    }

    // --- ImportFilesAsync: Cancellation ---

    [Fact]
    public async Task ImportFilesAsync_ShouldSupportCancellation()
    {
        var bmpFile = CreateMinimalBmpFile("cancel.bmp");
        var cts = new CancellationTokenSource();
        cts.Cancel();

        var act = () => _service.ImportFilesAsync(new[] { bmpFile }, cancellationToken: cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    // --- ImportFilesAsync: Mixed Input ---

    [Fact]
    public async Task ImportFilesAsync_ShouldHandleMixedInput()
    {
        var bmpFile = CreateMinimalBmpFile("valid.bmp");
        var pdfFile = CreateTempFile("doc.pdf");
        var nonExistent = Path.Combine(_tempSourceDirectory, "missing.png");

        // Create a distinct BMP file with different pixel data so it has a different hash
        var dupBmp = CreateMinimalBmpFile("dup.bmp", pixelBlue: 0x00, pixelGreen: 0xFF, pixelRed: 0x00);
        var dupHash = await FileHashHelper.ComputeHashAsync(dupBmp);

        // Mark the dup file's hash as already existing in the repository
        _mockRepository.GetByHashAsync(dupHash)
            .Returns(Task.FromResult<ImageInfo?>(new ImageInfo { FileHash = dupHash }));

        var result = await _service.ImportFilesAsync(new[] { bmpFile, pdfFile, nonExistent, dupBmp });

        result.ImportedImages.Should().HaveCount(1);
        result.SkippedFiles.Should().HaveCount(2); // pdf + nonExistent
        result.DuplicateFiles.Should().HaveCount(1); // dupBmp
    }

    // --- ImportFilesAsync: Empty Input ---

    [Fact]
    public async Task ImportFilesAsync_ShouldHandleEmptyInput()
    {
        var result = await _service.ImportFilesAsync(Array.Empty<string>());

        result.ImportedImages.Should().BeEmpty();
        result.SkippedFiles.Should().BeEmpty();
        result.DuplicateFiles.Should().BeEmpty();
    }

    // --- ImportFilesAsync: Repository Interaction ---

    [Fact]
    public async Task ImportFilesAsync_ShouldCallAddAsyncForEachImportedFile()
    {
        var bmpFile = CreateMinimalBmpFile("repo.bmp");

        await _service.ImportFilesAsync(new[] { bmpFile });

        await _mockRepository.Received(1).AddAsync(Arg.Any<ImageInfo>());
    }

    [Fact]
    public async Task ImportFilesAsync_ShouldNotCallAddAsyncForSkippedOrDuplicateFiles()
    {
        var pdfFile = CreateTempFile("skip.pdf");
        var bmpFile = CreateMinimalBmpFile("dup.bmp");
        var hash = await FileHashHelper.ComputeHashAsync(bmpFile);
        _mockRepository.GetByHashAsync(hash)
            .Returns(Task.FromResult<ImageInfo?>(new ImageInfo { FileHash = hash }));

        await _service.ImportFilesAsync(new[] { pdfFile, bmpFile });

        await _mockRepository.DidNotReceive().AddAsync(Arg.Any<ImageInfo>());
    }

    /// <summary>
    /// Synchronous IProgress implementation for deterministic test assertions.
    /// </summary>
    private class SynchronousProgress<T> : IProgress<T>
    {
        private readonly List<T> _reports;

        public SynchronousProgress(List<T> reports)
        {
            _reports = reports;
        }

        public void Report(T value)
        {
            _reports.Add(value);
        }
    }
}
