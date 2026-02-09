using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ImageManager.Data;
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
    private readonly IDialogService? _dialogService;
    private readonly IImageRepository? _imageRepository;
    private readonly ISearchService? _searchService;
    private readonly ICategoryRepository? _categoryRepository;
    private readonly ITagRepository? _tagRepository;

    [ObservableProperty]
    private ObservableCollection<ImageInfo> images = new();

    [ObservableProperty]
    private ObservableCollection<ThumbnailItem> items = new();

    [ObservableProperty]
    private bool isLoading;

    [ObservableProperty]
    private SortMode currentSortMode = SortMode.ImportTimeDesc;

    /// <summary>
    /// Collection of currently selected ThumbnailItems.
    /// Updated when items' IsSelected property changes.
    /// (Requirement 11.1)
    /// </summary>
    [ObservableProperty]
    private ObservableCollection<ThumbnailItem> selectedItems = new();

    /// <summary>
    /// True when one or more items are selected (multi-select mode is active).
    /// (Requirement 11.1)
    /// </summary>
    [ObservableProperty]
    private bool isMultiSelectMode;

    /// <summary>
    /// The number of currently selected items. Displayed in the UI when items are selected.
    /// (Requirement 11.1)
    /// </summary>
    [ObservableProperty]
    private int selectedCount;

    /// <summary>
    /// Tracks the last selected item index for Shift+Click range selection.
    /// </summary>
    private int _lastSelectedIndex = -1;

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
    /// Constructor that accepts only the thumbnail service dependency (backward compatibility).
    /// </summary>
    public ThumbnailGridViewModel(IThumbnailService thumbnailService)
    {
        _thumbnailService = thumbnailService;
    }

    /// <summary>
    /// Full DI constructor that accepts all dependencies needed for batch operations.
    /// (Requirements: 11.2, 11.3, 11.4, 11.5)
    /// </summary>
    public ThumbnailGridViewModel(
        IThumbnailService thumbnailService,
        IDialogService dialogService,
        IImageRepository imageRepository,
        ISearchService searchService,
        ICategoryRepository categoryRepository,
        ITagRepository tagRepository)
    {
        _thumbnailService = thumbnailService;
        _dialogService = dialogService;
        _imageRepository = imageRepository;
        _searchService = searchService;
        _categoryRepository = categoryRepository;
        _tagRepository = tagRepository;
    }

    /// <summary>
    /// Toggles the selection state of a single item (Ctrl+Click behavior).
    /// If the item is already selected, it is deselected; otherwise it is selected.
    /// Other items' selection state is not affected.
    /// (Requirement 11.1)
    /// </summary>
    [RelayCommand]
    private void ToggleSelection(ThumbnailItem? item)
    {
        if (item == null) return;
        item.IsSelected = !item.IsSelected;
        SyncSelectedItems();
        _lastSelectedIndex = item.IsSelected ? Items.IndexOf(item) : -1;
    }

    /// <summary>
    /// Selects a range of items from the last selected item to the given item (Shift+Click behavior).
    /// Clears existing selection first, then selects all items in the range.
    /// (Requirement 11.1)
    /// </summary>
    [RelayCommand]
    private void SelectRange(ThumbnailItem? item)
    {
        if (item == null) return;

        var clickedIndex = Items.IndexOf(item);
        if (clickedIndex < 0) return;

        // If no previous selection anchor, treat as single toggle
        if (_lastSelectedIndex < 0 || _lastSelectedIndex >= Items.Count)
        {
            ClearAllSelections();
            item.IsSelected = true;
            _lastSelectedIndex = clickedIndex;
            SyncSelectedItems();
            return;
        }

        // Determine range
        var start = Math.Min(_lastSelectedIndex, clickedIndex);
        var end = Math.Max(_lastSelectedIndex, clickedIndex);

        // Clear all, then select range
        ClearAllSelections();
        for (var i = start; i <= end; i++)
        {
            Items[i].IsSelected = true;
        }

        SyncSelectedItems();
    }

    /// <summary>
    /// Clears all item selections and resets multi-select state.
    /// </summary>
    [RelayCommand]
    private void ClearSelection()
    {
        ClearAllSelections();
        SyncSelectedItems();
        _lastSelectedIndex = -1;
    }

    /// <summary>
    /// Clears IsSelected on all items without syncing SelectedItems (internal helper).
    /// </summary>
    private void ClearAllSelections()
    {
        foreach (var i in Items)
        {
            i.IsSelected = false;
        }
    }

    /// <summary>
    /// Synchronizes the SelectedItems collection with the current IsSelected state of all items.
    /// Updates IsMultiSelectMode and SelectedCount accordingly.
    /// </summary>
    private void SyncSelectedItems()
    {
        var selected = Items.Where(i => i.IsSelected).ToList();
        SelectedItems = new ObservableCollection<ThumbnailItem>(selected);
        SelectedCount = selected.Count;
        IsMultiSelectMode = selected.Count > 0;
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
            FilePath = img.StoragePath,
            FileSize = img.FileSize,
            ImportedAt = img.ImportedAt
        }).ToList();

        Items = new ObservableCollection<ThumbnailItem>(thumbnailItems);

        // Clear selection when images are refreshed
        SyncSelectedItems();
        _lastSelectedIndex = -1;

        // Apply current sort order
        ApplySort();

        // Fire and forget async thumbnail loading
        _ = LoadThumbnailsAsync(Items.ToList());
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
            FilePath = img.StoragePath,
            FileSize = img.FileSize,
            ImportedAt = img.ImportedAt
        }).ToList();

        Items = new ObservableCollection<ThumbnailItem>(thumbnailItems);

        // Apply current sort order
        ApplySort();

        await LoadThumbnailsAsync(Items.ToList());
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
    /// Sort command - sorts the Items collection by the specified sort mode.
    /// Updates CurrentSortMode and reorders the Items collection in place.
    /// (Requirement 12.2, 12.3)
    /// </summary>
    [RelayCommand]
    private void Sort(SortMode mode)
    {
        CurrentSortMode = mode;
        ApplySort();
    }

    /// <summary>
    /// Batch delete command - deletes all selected images from the database and storage.
    /// Shows a confirmation dialog before proceeding. Handles partial failures by
    /// continuing to process remaining items and reporting failures at the end.
    /// (Requirements: 11.2, 11.5)
    /// </summary>
    [RelayCommand]
    private async Task BatchDeleteAsync()
    {
        if (_dialogService == null || _imageRepository == null)
            return;

        var itemsToDelete = SelectedItems.ToList();
        if (itemsToDelete.Count == 0)
            return;

        // Show confirmation dialog (e.g., "确定删除选中的 N 张图片？")
        var confirmed = await _dialogService.ShowConfirmDeleteDialogAsync(
            $"选中的 {itemsToDelete.Count} 张图片");
        if (!confirmed)
            return;

        var failedItems = new List<string>();

        foreach (var item in itemsToDelete)
        {
            try
            {
                // Delete from database
                await _imageRepository.DeleteAsync(item.ImageId);

                // Delete storage file (try/catch, continue on failure)
                try
                {
                    if (!string.IsNullOrEmpty(item.FilePath) && File.Exists(item.FilePath))
                    {
                        File.Delete(item.FilePath);
                    }
                }
                catch
                {
                    // Storage file deletion failed, but DB record is already removed.
                    // Continue processing remaining items (Requirement 11.5).
                }

                // Clean up disk cache
                if (_thumbnailService != null)
                {
                    try
                    {
                        await _thumbnailService.CleanupDiskCacheAsync(item.FilePath);
                    }
                    catch
                    {
                        // Cache cleanup failure is non-critical, continue.
                    }
                }

                // Remove from Items and Images collections
                Items.Remove(item);
                var imageInfo = Images.FirstOrDefault(img => img.Id == item.ImageId);
                if (imageInfo != null)
                {
                    Images.Remove(imageInfo);
                }
            }
            catch (Exception)
            {
                // Database deletion or other critical failure for this item
                failedItems.Add(item.FileName);
            }
        }

        // Clear selection after batch operation
        ClearAllSelections();
        SyncSelectedItems();
        _lastSelectedIndex = -1;

        // Invalidate search cache since data changed
        _searchService?.InvalidateCache();

        // Report failures if any (Requirement 11.5)
        if (failedItems.Count > 0)
        {
            var failedNames = string.Join("\n", failedItems);
            await _dialogService.ShowConfirmDeleteDialogAsync(
                $"以下 {failedItems.Count} 张图片删除失败：\n{failedNames}");
        }
    }

    /// <summary>
    /// Batch change category command - updates the CategoryId of all selected images
    /// to the target category. Shows an input dialog to get the category name,
    /// looks up or reports if the category doesn't exist.
    /// (Requirements: 11.3, 11.5)
    /// </summary>
    [RelayCommand]
    private async Task BatchChangeCategoryAsync()
    {
        if (_dialogService == null || _imageRepository == null || _categoryRepository == null)
            return;

        var itemsToUpdate = SelectedItems.ToList();
        if (itemsToUpdate.Count == 0)
            return;

        // Show input dialog to get the target category name
        var categoryName = await _dialogService.ShowInputDialogAsync(
            "批量修改分类", "请输入目标分类名称：");
        if (string.IsNullOrWhiteSpace(categoryName))
            return;

        // Look up the category by name
        var allCategories = await _categoryRepository.GetAllAsync();
        var targetCategory = allCategories.FirstOrDefault(
            c => c.Name.Equals(categoryName.Trim(), StringComparison.OrdinalIgnoreCase));

        if (targetCategory == null)
        {
            // Category not found - inform the user
            await _dialogService.ShowInputDialogAsync(
                "分类不存在", $"未找到名为 \"{categoryName.Trim()}\" 的分类，请先创建该分类。");
            return;
        }

        var failedItems = new List<string>();

        foreach (var item in itemsToUpdate)
        {
            try
            {
                // Fetch the image, update CategoryId, and save
                var imageInfo = Images.FirstOrDefault(img => img.Id == item.ImageId);
                if (imageInfo != null)
                {
                    imageInfo.CategoryId = targetCategory.Id;
                    await _imageRepository.UpdateAsync(imageInfo);
                }
            }
            catch (Exception)
            {
                failedItems.Add(item.FileName);
            }
        }

        // Clear selection after batch operation
        ClearAllSelections();
        SyncSelectedItems();
        _lastSelectedIndex = -1;

        // Invalidate search cache since data changed
        _searchService?.InvalidateCache();

        // Report failures if any (Requirement 11.5)
        if (failedItems.Count > 0)
        {
            var failedNames = string.Join("\n", failedItems);
            await _dialogService.ShowInputDialogAsync(
                "批量修改分类失败",
                $"以下 {failedItems.Count} 张图片修改分类失败：\n{failedNames}");
        }
    }

    /// <summary>
    /// Batch add tag command - adds a tag association to all selected images.
    /// Shows an input dialog to get the tag name, creates the tag if it doesn't exist,
    /// then adds the tag association for each selected image.
    /// (Requirements: 11.4, 11.5)
    /// </summary>
    [RelayCommand]
    private async Task BatchAddTagAsync()
    {
        if (_dialogService == null || _imageRepository == null || _tagRepository == null)
            return;

        var itemsToTag = SelectedItems.ToList();
        if (itemsToTag.Count == 0)
            return;

        // Show input dialog to get the tag name
        var tagName = await _dialogService.ShowInputDialogAsync(
            "批量打标签", "请输入标签名称：");
        if (string.IsNullOrWhiteSpace(tagName))
            return;

        var failedItems = new List<string>();

        // Get or create the tag
        var tag = await _tagRepository.GetOrCreateAsync(tagName.Trim());

        foreach (var item in itemsToTag)
        {
            try
            {
                // Add the tag association for this image
                await _tagRepository.AddImageTagAsync(item.ImageId, tag.Id);
            }
            catch (Exception)
            {
                failedItems.Add(item.FileName);
            }
        }

        // Clear selection after batch operation
        ClearAllSelections();
        SyncSelectedItems();
        _lastSelectedIndex = -1;

        // Invalidate search cache since data changed
        _searchService?.InvalidateCache();

        // Report failures if any (Requirement 11.5)
        if (failedItems.Count > 0)
        {
            var failedNames = string.Join("\n", failedItems);
            await _dialogService.ShowInputDialogAsync(
                "批量打标签失败",
                $"以下 {failedItems.Count} 张图片打标签失败：\n{failedNames}");
        }
    }

    /// <summary>
    /// Applies the current sort mode to the Items collection.
    /// Reorders items in place by clearing and re-adding in sorted order.
    /// </summary>
    private void ApplySort()
    {
        if (Items.Count == 0)
            return;

        var sorted = CurrentSortMode switch
        {
            SortMode.ImportTimeDesc => Items.OrderByDescending(x => x.ImportedAt),
            SortMode.ImportTimeAsc => Items.OrderBy(x => x.ImportedAt),
            SortMode.FileNameAsc => Items.OrderBy(x => x.FileName, StringComparer.OrdinalIgnoreCase),
            SortMode.FileNameDesc => Items.OrderByDescending(x => x.FileName, StringComparer.OrdinalIgnoreCase),
            SortMode.FileSizeAsc => Items.OrderBy(x => x.FileSize),
            SortMode.FileSizeDesc => Items.OrderByDescending(x => x.FileSize),
            _ => Items.OrderByDescending(x => x.ImportedAt)
        };

        var sortedList = sorted.ToList();
        Items.Clear();
        foreach (var item in sortedList)
        {
            Items.Add(item);
        }
    }

    /// <summary>
    /// Asynchronously loads thumbnails for the given items using IThumbnailService.
    /// Uses SemaphoreSlim to limit concurrency to 5 simultaneous loads.
    /// Sets IsLoading = true during loading, false when done.
    /// (Requirement 1.6, 2.1, 2.2, 2.4)
    /// </summary>
    private async Task LoadThumbnailsAsync(List<ThumbnailItem> thumbnailItems)
    {
        if (_thumbnailService == null || thumbnailItems.Count == 0)
            return;

        IsLoading = true;
        try
        {
            var semaphore = new SemaphoreSlim(5, 5);
            var tasks = thumbnailItems.Select(async item =>
            {
                await semaphore.WaitAsync();
                try
                {
                    var thumbnail = await _thumbnailService.GetThumbnailAsync(item.FilePath);
                    item.Thumbnail = thumbnail;
                }
                catch
                {
                    // If thumbnail generation fails, leave Thumbnail as null
                    // The UI can show a placeholder (Requirement 2.4: single failure doesn't affect others)
                }
                finally
                {
                    semaphore.Release();
                }
            });
            await Task.WhenAll(tasks);
        }
        finally
        {
            IsLoading = false;
        }
    }
}
