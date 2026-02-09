using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ImageManager.Data;
using ImageManager.Models;
using ImageManager.Services;

namespace ImageManager.ViewModels;

/// <summary>
/// ImagePreviewViewModel - manages the full-size image preview display,
/// metadata display (file name, resolution, file size), and tag management.
/// (Requirements: 2.1, 2.2, 2.3, 5.1, 5.2, 9.2)
/// </summary>
public partial class ImagePreviewViewModel : ObservableObject
{
    private readonly ITagRepository _tagRepository;
    private readonly IImageRepository _imageRepository;
    private readonly ICategoryRepository _categoryRepository;
    private readonly IDialogService _dialogService;
    private readonly ISearchService _searchService;
    private ImageInfo? _currentImage;
    private int _currentImageId;
    private bool _isLoadingCategory;

    // Navigation state for image list traversal (Requirements: 3.1-3.6)
    private IReadOnlyList<ImageInfo> _imageList = Array.Empty<ImageInfo>();
    private int _currentIndex;

    [ObservableProperty]
    private BitmapImage? previewImage;

    [ObservableProperty]
    private string fileName = string.Empty;

    [ObservableProperty]
    private string resolution = string.Empty;

    [ObservableProperty]
    private string fileSize = string.Empty;

    [ObservableProperty]
    private ObservableCollection<Tag> imageTags = new();

    [ObservableProperty]
    private ObservableCollection<Category> availableCategories = new();

    [ObservableProperty]
    private Category? selectedCategory;

    [ObservableProperty]
    private bool canGoNext;

    [ObservableProperty]
    private bool canGoPrevious;

    /// <summary>
    /// Callback for MainViewModel to subscribe to, invoked when the preview is closed.
    /// MainViewModel uses this to set IsPreviewOpen = false.
    /// </summary>
    public Action? CloseCallback { get; set; }

    /// <summary>
    /// Callback invoked after an image is successfully deleted.
    /// MainViewModel uses this to refresh the thumbnail grid.
    /// </summary>
    public Action? ImageDeletedCallback { get; set; }

    /// <summary>
    /// Single DI constructor accepting all dependencies.
    /// (Requirements: 10.1, 10.2)
    /// </summary>
    public ImagePreviewViewModel(ITagRepository tagRepository, IImageRepository imageRepository, ICategoryRepository categoryRepository, IDialogService dialogService, ISearchService searchService)
    {
        _tagRepository = tagRepository;
        _imageRepository = imageRepository;
        _categoryRepository = categoryRepository;
        _dialogService = dialogService;
        _searchService = searchService;
    }

    /// <summary>
    /// Gets the current image ID being previewed.
    /// Exposed for testing purposes.
    /// </summary>
    public int CurrentImageId => _currentImageId;

    /// <summary>
    /// Gets the current index in the image list.
    /// Exposed for testing purposes.
    /// </summary>
    public int CurrentIndex => _currentIndex;

    /// <summary>
    /// Gets the current image list.
    /// Exposed for testing purposes.
    /// </summary>
    public IReadOnlyList<ImageInfo> ImageList => _imageList;

    /// <summary>
    /// Sets the image list and starting index for navigation.
    /// Updates navigation state (CanGoNext/CanGoPrevious) based on position.
    /// (Requirements: 3.1, 3.2, 3.5, 3.6)
    /// </summary>
    public void SetImageList(IReadOnlyList<ImageInfo> images, int startIndex)
    {
        _imageList = images ?? Array.Empty<ImageInfo>();
        _currentIndex = Math.Clamp(startIndex, 0, Math.Max(0, _imageList.Count - 1));
        UpdateNavigationState();
    }

    /// <summary>
    /// Navigates to the next image in the list.
    /// Loads the image at the new index and updates navigation state.
    /// (Requirements: 3.1, 3.3)
    /// </summary>
    [RelayCommand]
    private async Task GoNextAsync()
    {
        if (_currentIndex < _imageList.Count - 1)
        {
            _currentIndex++;
            await LoadImageAsync(_imageList[_currentIndex]);
            UpdateNavigationState();
        }
    }

    /// <summary>
    /// Navigates to the previous image in the list.
    /// Loads the image at the new index and updates navigation state.
    /// (Requirements: 3.2, 3.4)
    /// </summary>
    [RelayCommand]
    private async Task GoPreviousAsync()
    {
        if (_currentIndex > 0)
        {
            _currentIndex--;
            await LoadImageAsync(_imageList[_currentIndex]);
            UpdateNavigationState();
        }
    }

    /// <summary>
    /// Updates CanGoNext and CanGoPrevious based on current index and list size.
    /// (Requirements: 3.1, 3.2, 3.5, 3.6)
    /// </summary>
    private void UpdateNavigationState()
    {
        CanGoNext = _imageList.Count > 0 && _currentIndex < _imageList.Count - 1;
        CanGoPrevious = _imageList.Count > 0 && _currentIndex > 0;
    }

    /// <summary>
    /// Loads an image for preview - sets all metadata properties, loads the full-size image
    /// as BitmapImage, and loads tags for the image.
    /// (Requirements: 2.1, 2.3)
    /// </summary>
    public async Task LoadImageAsync(ImageInfo image)
    {
        _currentImage = image;
        _currentImageId = image.Id;
        FileName = image.FileName;
        Resolution = $"{image.Width} x {image.Height}";
        FileSize = FormatFileSize(image.FileSize);

        // Load the full-size preview image from storage path (where the file actually lives)
        await LoadPreviewImageAsync(image.StoragePath);

        // Load categories and set current selection
        await LoadCategoriesAsync();

        // Load tags for this image
        await RefreshTagsAsync();
    }

    /// <summary>
    /// Close command - clears the preview state and invokes CloseCallback
    /// so MainViewModel can set IsPreviewOpen = false.
    /// (Requirement: 2.2)
    /// </summary>
    [RelayCommand]
    private void Close()
    {
        PreviewImage = null;
        FileName = string.Empty;
        Resolution = string.Empty;
        FileSize = string.Empty;
        ImageTags = new ObservableCollection<Tag>();
        _isLoadingCategory = true;
        SelectedCategory = null;
        AvailableCategories = new ObservableCollection<Category>();
        _isLoadingCategory = false;
        _currentImage = null;
        _currentImageId = 0;
        _imageList = Array.Empty<ImageInfo>();
        _currentIndex = 0;
        CanGoNext = false;
        CanGoPrevious = false;

        CloseCallback?.Invoke();
    }

    /// <summary>
    /// Saves the current FileName back to the database when the user edits it.
    /// </summary>
    [RelayCommand]
    private async Task SaveFileNameAsync()
    {
        if (_imageRepository == null || _currentImage == null || string.IsNullOrWhiteSpace(FileName))
            return;

        var trimmed = FileName.Trim();
        if (trimmed == _currentImage.FileName)
            return;

        _currentImage.FileName = trimmed;
        FileName = trimmed;
        await _imageRepository.UpdateAsync(_currentImage);
    }

    /// <summary>
    /// DeleteImage command - deletes the current image after user confirmation.
    /// Removes from database, deletes storage file, closes preview, and notifies MainViewModel.
    /// Uses IDialogService for delete confirmation (Requirement 9.2).
    /// </summary>
    [RelayCommand]
    private async Task DeleteImageAsync()
    {
        if (_imageRepository == null || _currentImage == null || _currentImageId == 0)
            return;

        // 二次确认弹窗 via IDialogService
        if (_dialogService != null)
        {
            var confirmed = await _dialogService.ShowConfirmDeleteDialogAsync(_currentImage.FileName);
            if (!confirmed) return;
        }

        // Delete storage file
        try
        {
            if (!string.IsNullOrEmpty(_currentImage.StoragePath) && System.IO.File.Exists(_currentImage.StoragePath))
                System.IO.File.Delete(_currentImage.StoragePath);
        }
        catch
        {
            // If file deletion fails, still proceed with DB removal
        }

        // Delete from database
        await _imageRepository.DeleteAsync(_currentImageId);

        // Invalidate search cache after data change
        _searchService.InvalidateCache();

        // Close preview and notify
        Close();
        ImageDeletedCallback?.Invoke();
    }

    /// <summary>
    /// AddTag command - accepts a tag name string, creates or retrieves the tag,
    /// associates it with the current image, and refreshes the tags list.
    /// (Requirement: 5.1)
    /// </summary>
    [RelayCommand]
    private async Task AddTagAsync(string? tagName)
    {
        if (string.IsNullOrWhiteSpace(tagName) || _tagRepository == null || _currentImageId == 0)
            return;

        var tag = await _tagRepository.GetOrCreateAsync(tagName.Trim());
        await _tagRepository.AddImageTagAsync(_currentImageId, tag.Id);

        // Invalidate search cache after data change
        _searchService.InvalidateCache();

        await RefreshTagsAsync();
    }

    /// <summary>
    /// RemoveTag command - accepts a Tag, removes the association with the current image,
    /// and refreshes the tags list.
    /// (Requirement: 5.2)
    /// </summary>
    [RelayCommand]
    private async Task RemoveTagAsync(Tag? tag)
    {
        if (tag == null || _tagRepository == null || _currentImageId == 0)
            return;

        await _tagRepository.RemoveImageTagAsync(_currentImageId, tag.Id);

        // Invalidate search cache after data change
        _searchService.InvalidateCache();

        await RefreshTagsAsync();
    }

    /// <summary>
    /// Loads available categories and sets the current image's category as selected.
    /// </summary>
    private async Task LoadCategoriesAsync()
    {
        if (_categoryRepository == null) return;

        var categories = await _categoryRepository.GetAllAsync();
        AvailableCategories = new ObservableCollection<Category>(categories);

        _isLoadingCategory = true;
        SelectedCategory = _currentImage?.CategoryId != null
            ? categories.FirstOrDefault(c => c.Id == _currentImage.CategoryId)
            : null;
        _isLoadingCategory = false;
    }

    /// <summary>
    /// When the user changes the selected category, update the image's CategoryId in the database.
    /// </summary>
    partial void OnSelectedCategoryChanged(Category? value)
    {
        if (_isLoadingCategory || _imageRepository == null || _currentImage == null)
            return;

        _currentImage.CategoryId = value?.Id;
        _ = _imageRepository.UpdateAsync(_currentImage);

        // Invalidate search cache after category change
        _searchService.InvalidateCache();
    }

    /// <summary>
    /// Refreshes the ImageTags collection from the repository for the current image.
    /// </summary>
    private async Task RefreshTagsAsync()
    {
        if (_tagRepository == null || _currentImageId == 0)
        {
            ImageTags = new ObservableCollection<Tag>();
            return;
        }

        var tags = await _tagRepository.GetTagsByImageAsync(_currentImageId);
        ImageTags = new ObservableCollection<Tag>(tags);
    }

    /// <summary>
    /// Loads the full-size preview image from the file path on a background thread.
    /// Uses BitmapImage with CacheOption.OnLoad and Freeze() for cross-thread access.
    /// </summary>
    private async Task LoadPreviewImageAsync(string filePath)
    {
        try
        {
            var bitmap = await Task.Run(() =>
            {
                if (!File.Exists(filePath))
                    return null;

                var bitmapImage = new BitmapImage();
                bitmapImage.BeginInit();
                bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
                bitmapImage.UriSource = new Uri(filePath, UriKind.Absolute);
                bitmapImage.EndInit();
                bitmapImage.Freeze(); // Enable cross-thread access
                return bitmapImage;
            });

            PreviewImage = bitmap;
        }
        catch
        {
            // If image loading fails, leave PreviewImage as null
            // (Error handling: show error prompt, allow user to close preview)
            PreviewImage = null;
        }
    }

    /// <summary>
    /// Formats a file size in bytes to a human-readable string.
    /// Examples: "1.5 MB", "256 KB", "2.3 GB"
    /// </summary>
    public static string FormatFileSize(long bytes)
    {
        if (bytes < 0) return "0 B";

        string[] suffixes = ["B", "KB", "MB", "GB", "TB"];
        int suffixIndex = 0;
        double size = bytes;

        while (size >= 1024 && suffixIndex < suffixes.Length - 1)
        {
            size /= 1024;
            suffixIndex++;
        }

        return suffixIndex == 0
            ? $"{size:F0} {suffixes[suffixIndex]}"
            : $"{size:F1} {suffixes[suffixIndex]}";
    }
}
