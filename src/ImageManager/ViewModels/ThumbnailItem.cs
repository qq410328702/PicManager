using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using ImageManager.Services;

namespace ImageManager.ViewModels;

/// <summary>
/// Represents a single thumbnail item in the grid.
/// Extends ObservableObject so Thumbnail can be set asynchronously and notify the UI.
/// Supports automatic reload when the thumbnail has been released (set to null by
/// VirtualizingWrapPanel container recycling) and the item re-enters the viewport.
/// (Requirements: 10.2, 10.3)
/// </summary>
public partial class ThumbnailItem : ObservableObject
{
    public int ImageId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public long FileSize { get; set; }
    public DateTime ImportedAt { get; set; }

    /// <summary>
    /// Optional reference to the thumbnail service for reloading thumbnails
    /// after they have been released by VirtualizingWrapPanel container recycling.
    /// Set during creation in ThumbnailGridViewModel.
    /// (Requirement 10.2)
    /// </summary>
    public IThumbnailService? ThumbnailService { get; set; }

    /// <summary>
    /// Indicates that this item had a thumbnail loaded previously but it was
    /// released (set to null) by VirtualizingWrapPanel container recycling.
    /// When true, the thumbnail should be reloaded from cache when the item
    /// re-enters the viewport.
    /// (Requirement 10.2)
    /// </summary>
    private bool _needsReload;

    [ObservableProperty]
    private BitmapImage? thumbnail;

    /// <summary>
    /// Called by the source generator when Thumbnail property changes.
    /// Tracks when a previously-loaded thumbnail is released so it can be
    /// reloaded from cache when the item re-enters the viewport.
    /// (Requirement 10.2)
    /// </summary>
    partial void OnThumbnailChanged(BitmapImage? oldValue, BitmapImage? newValue)
    {
        if (oldValue != null && newValue == null)
        {
            // Thumbnail was released (e.g., by VirtualizingWrapPanel container recycling)
            // Mark for reload when the item re-enters the viewport
            _needsReload = true;
        }
        else if (newValue != null)
        {
            // Thumbnail was loaded or reloaded successfully
            _needsReload = false;
        }
    }

    [ObservableProperty]
    private bool isSelected;

    /// <summary>
    /// Reloads the thumbnail from cache if it was previously released.
    /// Called when the item's container is re-prepared by VirtualizingWrapPanel
    /// (i.e., the item re-enters the viewport).
    /// The reload goes through the ThumbnailService cache pipeline:
    /// memory LRU cache → disk cache → generate (but typically hits cache).
    /// (Requirements: 10.2, 10.3)
    /// </summary>
    public async Task ReloadThumbnailIfNeededAsync()
    {
        if (!_needsReload || ThumbnailService == null || string.IsNullOrEmpty(FilePath))
            return;

        try
        {
            var thumbnail = await ThumbnailService.GetThumbnailAsync(FilePath);
            Thumbnail = thumbnail;
        }
        catch
        {
            // Reload failed - leave thumbnail as null, UI shows placeholder.
            // Don't reset _needsReload so it can be retried on next viewport entry.
        }
    }
}
