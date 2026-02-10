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

        // Phase 1: Concurrent hash computation + duplicate detection
        var semaphore = new SemaphoreSlim(5, 5);
        var prepTasks = fileList.Select(async filePath =>
        {
            await semaphore.WaitAsync(cancellationToken);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (!File.Exists(filePath) || !IsSupportedFormat(filePath))
                    return (FilePath: filePath, Hash: (string?)null, Status: "skipped");

                var hash = await FileHashHelper.ComputeHashAsync(filePath);
                var existing = await _imageRepository.GetByHashAsync(hash);
                if (existing != null)
                    return (FilePath: filePath, Hash: (string?)hash, Status: "duplicate");

                return (FilePath: filePath, Hash: (string?)hash, Status: "ready");
            }
            finally
            {
                semaphore.Release();
            }
        });

        var prepResults = await Task.WhenAll(prepTasks);

        // Classify results from Phase 1 and report progress for skipped/duplicate files
        var completed = 0;
        var readyFiles = new List<(string FilePath, string? Hash, string Status)>();

        foreach (var prep in prepResults)
        {
            if (prep.Status == "skipped")
            {
                skippedFiles.Add(prep.FilePath);
                completed++;
                progress?.Report(new ImportProgress(completed, total, Path.GetFileName(prep.FilePath)));
            }
            else if (prep.Status == "duplicate")
            {
                duplicateFiles.Add(prep.FilePath);
                completed++;
                progress?.Report(new ImportProgress(completed, total, Path.GetFileName(prep.FilePath)));
            }
            else
            {
                readyFiles.Add(prep);
            }
        }

        // Phase 2: Serial file copy + database write
        foreach (var prep in readyFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();

            completed++;
            progress?.Report(new ImportProgress(completed, total, Path.GetFileName(prep.FilePath)));

            var fileHash = prep.Hash!;
            var extension = Path.GetExtension(prep.FilePath);
            var storageName = $"{fileHash}{extension}";
            var storagePath = Path.Combine(_storageDirectory, storageName);

            if (!File.Exists(storagePath))
            {
                if (mode == ImportMode.Move)
                    File.Move(prep.FilePath, storagePath);
                else
                    File.Copy(prep.FilePath, storagePath, overwrite: false);
            }
            else if (mode == ImportMode.Move)
            {
                // Storage file already exists (same hash), just delete the source
                File.Delete(prep.FilePath);
            }

            // Extract metadata (use storagePath since file may have been moved)
            var fileInfo = new FileInfo(storagePath);
            var (width, height) = GetImageDimensions(storagePath);

            var imageInfo = new ImageInfo
            {
                FileName = Path.GetFileName(prep.FilePath),
                FilePath = prep.FilePath,
                StoragePath = storagePath,
                FileSize = fileInfo.Length,
                Width = width,
                Height = height,
                FileHash = fileHash,
                ImportedAt = DateTime.UtcNow
            };

            // Save to repository (serial to avoid concurrent DB conflicts)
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
