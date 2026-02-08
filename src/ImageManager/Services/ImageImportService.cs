using System.IO;
using System.Windows.Media.Imaging;
using ImageManager.Data;
using ImageManager.Helpers;
using ImageManager.Models;

namespace ImageManager.Services;

public class ImageImportService : IImageImportService
{
    private readonly IImageRepository _imageRepository;
    private readonly string _storageDirectory;

    public ImageImportService(IImageRepository imageRepository, string? storageDirectory = null)
    {
        _imageRepository = imageRepository;
        _storageDirectory = storageDirectory
            ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "images");
    }

    public bool IsSupportedFormat(string filePath)
    {
        return ImageFormatHelper.IsSupportedFormat(filePath);
    }

    public async Task<ImportResult> ImportFilesAsync(
        IEnumerable<string> filePaths,
        ImportMode mode = ImportMode.Copy,
        IProgress<ImportProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var importedImages = new List<ImageInfo>();
        var skippedFiles = new List<string>();
        var duplicateFiles = new List<string>();

        var fileList = filePaths.ToList();
        var total = fileList.Count;

        Directory.CreateDirectory(_storageDirectory);

        for (int i = 0; i < fileList.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var filePath = fileList[i];

            progress?.Report(new ImportProgress(i + 1, total, Path.GetFileName(filePath)));

            // Check if file exists
            if (!File.Exists(filePath))
            {
                skippedFiles.Add(filePath);
                continue;
            }

            // Check if format is supported
            if (!IsSupportedFormat(filePath))
            {
                skippedFiles.Add(filePath);
                continue;
            }

            // Compute file hash for duplicate detection
            var fileHash = await FileHashHelper.ComputeHashAsync(filePath);

            // Check for duplicates
            var existing = await _imageRepository.GetByHashAsync(fileHash);
            if (existing != null)
            {
                duplicateFiles.Add(filePath);
                continue;
            }

            // Copy file to storage directory with hash-based name to avoid conflicts
            var extension = Path.GetExtension(filePath);
            var storageName = $"{fileHash}{extension}";
            var storagePath = Path.Combine(_storageDirectory, storageName);

            if (!File.Exists(storagePath))
            {
                if (mode == ImportMode.Move)
                    File.Move(filePath, storagePath);
                else
                    File.Copy(filePath, storagePath, overwrite: false);
            }
            else if (mode == ImportMode.Move)
            {
                // Storage file already exists (same hash), just delete the source
                File.Delete(filePath);
            }

            // Extract metadata (use storagePath since file may have been moved)
            var fileInfo = new FileInfo(storagePath);
            var (width, height) = GetImageDimensions(storagePath);

            var imageInfo = new ImageInfo
            {
                FileName = Path.GetFileName(filePath),
                FilePath = filePath,
                StoragePath = storagePath,
                FileSize = fileInfo.Length,
                Width = width,
                Height = height,
                FileHash = fileHash,
                ImportedAt = DateTime.UtcNow
            };

            // Save to repository
            var saved = await _imageRepository.AddAsync(imageInfo);
            importedImages.Add(saved);
        }

        return new ImportResult(importedImages, skippedFiles, duplicateFiles);
    }

    private static (int Width, int Height) GetImageDimensions(string filePath)
    {
        try
        {
            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            if (decoder.Frames.Count > 0)
            {
                var frame = decoder.Frames[0];
                return (frame.PixelWidth, frame.PixelHeight);
            }
        }
        catch
        {
            // If we can't read dimensions, return 0,0
        }

        return (0, 0);
    }
}
