using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ImageManager.Models;
using ImageManager.Services;

namespace ImageManager.ViewModels;

/// <summary>
/// ThumbnailGridViewModel - manages the thumbnail grid display.
/// Maintains both an Items collection (ThumbnailItem) for the grid UI
/// and an Images collection (ImageInfo) for backward compatibility with MainViewModel.
/// </summary>
public partial class ThumbnailGridViewModel : ObservableObject
{
    private readonly IThumbnailService? _thumbnailService;

    [ObservableProperty]
    private ObservableCollection<ImageInfo> images = new();

    [ObservableProperty]
    private ObservableCollection<ThumbnailItem> items = new();

    [ObservableProperty]
    private bool isLoading;

    /// <summary>
    /// Callback invoked when a thumbnail item is selected (for preview).
    /// MainViewModel subscribes to this to open the image preview.
    /// The int parameter is the ImageId of the selected item.
    /// </summary>
    public Action<int>? ImageSelectedCallback { get; set; }

    /// <summary>
    /// Parameterless constructor for backward compatibility (used in tests and design-time).
    /// </summary>
    public ThumbnailGridViewModel()
    {
    }

    /// <summary>
    /// DI constructor that accepts the thumbnail service dependency.
    /// </summary>
    public ThumbnailGridViewModel(IThumbnailService thumbnailService)
    {
        _thumbnailService = thumbnailService;
    }

    /// <summary>
    /// Updates the displayed images collection and synchronizes the Items collection.
    /// This is the main entry point called by MainViewModel after search/filter operations.
    /// After updating collections, triggers async thumbnail loading.
    /// </summary>
    public void UpdateImages(IEnumerable<ImageInfo> newImages)
    {
        var imageList = newImages.ToList();
        Images = new ObservableCollection<ImageInfo>(imageList);

        var thumbnailItems = imageList.Select(img => new ThumbnailItem
        {
            ImageId = img.Id,
            FileName = img.FileName,
            FilePath = img.StoragePath
        }).ToList();

        Items = new ObservableCollection<ThumbnailItem>(thumbnailItems);

        // Fire and forget async thumbnail loading
        _ = LoadThumbnailsAsync(thumbnailItems);
    }

    /// <summary>
    /// LoadImages command - converts the current Images collection to ThumbnailItems
    /// and asynchronously loads thumbnails for each item using IThumbnailService.
    /// (Requirement 1.1, 1.6)
    /// </summary>
    [RelayCommand]
    private async Task LoadImagesAsync()
    {
        var thumbnailItems = Images.Select(img => new ThumbnailItem
        {
            ImageId = img.Id,
            FileName = img.FileName,
            FilePath = img.StoragePath
        }).ToList();

        Items = new ObservableCollection<ThumbnailItem>(thumbnailItems);

        await LoadThumbnailsAsync(thumbnailItems);
    }

    /// <summary>
    /// SelectImage command - triggers the ImageSelectedCallback with the selected item's ImageId.
    /// MainViewModel uses this to open the image preview. (Requirement 2.1)
    /// </summary>
    [RelayCommand]
    private void SelectImage(ThumbnailItem? item)
    {
        if (item == null) return;
        ImageSelectedCallback?.Invoke(item.ImageId);
    }

    /// <summary>
    /// Asynchronously loads thumbnails for the given items using IThumbnailService.
    /// Sets IsLoading = true during loading, false when done. (Requirement 1.6)
    /// </summary>
    private async Task LoadThumbnailsAsync(List<ThumbnailItem> thumbnailItems)
    {
        if (_thumbnailService == null || thumbnailItems.Count == 0)
            return;

        IsLoading = true;
        try
        {
            foreach (var item in thumbnailItems)
            {
                try
                {
                    var thumbnail = await _thumbnailService.GetThumbnailAsync(item.FilePath);
                    item.Thumbnail = thumbnail;
                }
                catch
                {
                    // If thumbnail generation fails, leave Thumbnail as null
                    // The UI can show a placeholder (Requirement: error handling - show default placeholder)
                }
            }
        }
        finally
        {
            IsLoading = false;
        }
    }
}
