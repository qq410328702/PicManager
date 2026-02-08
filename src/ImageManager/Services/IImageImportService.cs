using ImageManager.Models;

namespace ImageManager.Services;

public enum ImportMode
{
    Copy,
    Move
}

public record ImportProgress(int Completed, int Total, string CurrentFile);

public record ImportResult(
    List<ImageInfo> ImportedImages,
    List<string> SkippedFiles,
    List<string> DuplicateFiles);

public interface IImageImportService
{
    Task<ImportResult> ImportFilesAsync(
        IEnumerable<string> filePaths,
        ImportMode mode = ImportMode.Copy,
        IProgress<ImportProgress>? progress = null,
        CancellationToken cancellationToken = default);

    bool IsSupportedFormat(string filePath);
}
