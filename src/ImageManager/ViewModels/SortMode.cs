namespace ImageManager.ViewModels;

/// <summary>
/// Defines the available sort modes for the thumbnail grid.
/// </summary>
public enum SortMode
{
    /// <summary>Import time descending (newest first) - default.</summary>
    ImportTimeDesc,

    /// <summary>Import time ascending (oldest first).</summary>
    ImportTimeAsc,

    /// <summary>File name ascending (A-Z).</summary>
    FileNameAsc,

    /// <summary>File name descending (Z-A).</summary>
    FileNameDesc,

    /// <summary>File size ascending (smallest first).</summary>
    FileSizeAsc,

    /// <summary>File size descending (largest first).</summary>
    FileSizeDesc
}
