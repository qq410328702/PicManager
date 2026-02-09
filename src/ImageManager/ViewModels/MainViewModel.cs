using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ImageManager.Data;
using ImageManager.Models;
using ImageManager.Services;
using Microsoft.Win32;

namespace ImageManager.ViewModels;

/// <summary>
/// Main ViewModel that coordinates sub-ViewModels and manages search text, preview state,
/// import files command, and search command.
/// </summary>
public partial class MainViewModel : ObservableObject
{
    private readonly IImageImportService _imageImportService;
    private readonly ISearchService _searchService;
    private readonly IImageRepository _imageRepository;
    private readonly IFileDialogService _fileDialogService;
    private readonly IDialogService _dialogService;
    private CancellationTokenSource? _searchCts;

    [ObservableProperty]
    private SidebarViewModel sidebar;

    [ObservableProperty]
    private ThumbnailGridViewModel thumbnailGrid;

    [ObservableProperty]
    private ImagePreviewViewModel imagePreview;

    [ObservableProperty]
    private string searchText = string.Empty;

    [ObservableProperty]
    private bool isPreviewOpen;

    public MainViewModel(
        SidebarViewModel sidebar,
        ThumbnailGridViewModel thumbnailGrid,
        ImagePreviewViewModel imagePreview,
        IImageImportService imageImportService,
        ISearchService searchService,
        IImageRepository imageRepository,
        IFileDialogService fileDialogService,
        IDialogService dialogService)
    {
        Sidebar = sidebar;
        ThumbnailGrid = thumbnailGrid;
        ImagePreview = imagePreview;
        _imageImportService = imageImportService;
        _searchService = searchService;
        _imageRepository = imageRepository;
        _fileDialogService = fileDialogService;
        _dialogService = dialogService;

        // Wire up sidebar selection changes to refresh the thumbnail grid
        // when the user picks a category or tag (Requirements 4.4, 5.3)
        Sidebar.SelectionChanged = () => _ = RefreshThumbnailGridAsync();

        // Wire up thumbnail click to open preview (Requirement 2.1)
        ThumbnailGrid.ImageSelectedCallback = (imageId) => _ = OpenPreviewAsync(imageId);

        // Wire up preview close to hide the overlay (Requirement 2.2)
        ImagePreview.CloseCallback = () =>
        {
            IsPreviewOpen = false;
            // Refresh sidebar tags and thumbnail grid in case data changed during preview
            _ = OnPreviewClosedAsync();
        };

        // Wire up image deletion to close preview and refresh grid
        ImagePreview.ImageDeletedCallback = () =>
        {
            IsPreviewOpen = false;
            _ = RefreshThumbnailGridAsync();
        };
    }

    /// <summary>
    /// Refreshes sidebar and thumbnail grid after preview is closed.
    /// </summary>
    private async Task OnPreviewClosedAsync()
    {
        await Sidebar.LoadTagsAsync();
        await RefreshThumbnailGridAsync();
    }

    /// <summary>
    /// Opens the image preview for the given image ID.
    /// Loads the image from the repository, sets the image list for navigation,
    /// and shows the preview overlay.
    /// (Requirements: 2.1, 3.3, 3.4)
    /// </summary>
    private async Task OpenPreviewAsync(int imageId)
    {
        var allImages = ThumbnailGrid.Images;
        var image = allImages.FirstOrDefault(i => i.Id == imageId);
        if (image == null) return;

        // Set the image list and starting index for prev/next navigation (Requirements 3.3, 3.4)
        var imageList = allImages.ToList().AsReadOnly();
        var startIndex = imageList.IndexOf(image);
        if (startIndex < 0) startIndex = 0;
        ImagePreview.SetImageList(imageList, startIndex);

        await ImagePreview.LoadImageAsync(image);
        IsPreviewOpen = true;
    }

    /// <summary>
    /// Initializes the ViewModel by loading sidebar data and all images.
    /// Should be called once after construction (e.g., from MainWindow.Loaded).
    /// </summary>
    public async Task InitializeAsync()
    {
        await Sidebar.LoadCategoriesAsync();
        await Sidebar.LoadTagsAsync();
        await RestoreFullImageListAsync();
    }

    /// <summary>
    /// Called when SearchText changes. Implements debounce for search input.
    /// When search text is cleared, restores the full image list immediately (Requirement 4.3).
    /// When search text is entered, debounces for 300ms before executing search (Requirement 4.1, 4.2).
    /// </summary>
    partial void OnSearchTextChanged(string value)
    {
        // Cancel any pending debounced search
        _searchCts?.Cancel();
        _searchCts?.Dispose();

        if (string.IsNullOrEmpty(value))
        {
            // When search text is cleared, restore immediately without debounce (Requirement 4.3)
            _searchCts = null;
            _ = RefreshThumbnailGridAsync();
        }
        else
        {
            // Debounce: wait 300ms before executing search (Requirement 4.1, 4.2)
            _searchCts = new CancellationTokenSource();
            _ = DebouncedSearchAsync(_searchCts.Token);
        }
    }

    /// <summary>
    /// Executes a debounced search after a 300ms delay.
    /// If cancelled by a new input, the TaskCanceledException is caught and ignored.
    /// </summary>
    private async Task DebouncedSearchAsync(CancellationToken ct)
    {
        try
        {
            await Task.Delay(300, ct);
            if (!ct.IsCancellationRequested)
            {
                await RefreshThumbnailGridAsync();
            }
        }
        catch (TaskCanceledException)
        {
            // Expected when cancelled by new input, ignore
        }
    }

    /// <summary>
    /// Cancels any pending debounced search. Useful for testing.
    /// </summary>
    public void CancelPendingSearch()
    {
        _searchCts?.Cancel();
        _searchCts?.Dispose();
        _searchCts = null;
    }

    /// <summary>
    /// Opens a file dialog to select image files, then imports them using IImageImportService.
    /// After import, refreshes the thumbnail grid. (Requirement 3.1)
    /// Uses IDialogService for import mode selection and result display (Requirement 9.2).
    /// </summary>
    [RelayCommand]
    private async Task ImportFilesAsync()
    {
        var filePaths = _fileDialogService.ShowOpenFileDialog(
            "选择图片文件",
            "图片文件|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.webp;*.tiff;*.tif|所有文件|*.*");

        if (filePaths == null || filePaths.Length == 0)
            return;

        // Ask user for import mode via IDialogService
        var mode = await _dialogService.ShowImportModeDialogAsync();
        if (mode == null) return;

        var result = await _imageImportService.ImportFilesAsync(filePaths, mode.Value);

        // Show feedback via IDialogService
        _dialogService.ShowImportResultDialog(result);

        // Invalidate search cache after data change
        _searchService.InvalidateCache();

        // After import, refresh the thumbnail grid to show newly imported images
        await RefreshThumbnailGridAsync();
    }

    /// <summary>
    /// Searches images by the current search text and any active filters from SidebarViewModel.
    /// Updates ThumbnailGridViewModel with results. (Requirement 7.1)
    /// </summary>
    [RelayCommand]
    private async Task SearchAsync()
    {
        int? categoryId = Sidebar.SelectedCategory?.Id;
        int? tagId = Sidebar.SelectedTag?.Id;

        var results = await _searchService.SearchAsync(SearchText, categoryId, tagId);
        ThumbnailGrid.UpdateImages(results);
    }

    /// <summary>
    /// Restores the full image list when search text is cleared (Requirement 7.2).
    /// Respects any active category/tag filters from the sidebar.
    /// </summary>
    private async Task RestoreFullImageListAsync()
    {
        int? categoryId = Sidebar.SelectedCategory?.Id;
        int? tagId = Sidebar.SelectedTag?.Id;

        if (categoryId.HasValue || tagId.HasValue)
        {
            // If filters are active, search with empty keyword to get filtered results
            var results = await _searchService.SearchAsync(string.Empty, categoryId, tagId);
            ThumbnailGrid.UpdateImages(results);
        }
        else
        {
            // No filters active, show all images
            var allImages = await _imageRepository.GetAllAsync();
            ThumbnailGrid.UpdateImages(allImages);
        }
    }

    /// <summary>
    /// Imports image files from the given file paths (e.g., from drag-and-drop).
    /// Filters for supported image formats, imports them, and refreshes the thumbnail grid.
    /// Uses IDialogService for import mode selection and result display (Requirement 9.2).
    /// (Requirement 3.2)
    /// </summary>
    public async Task ImportDroppedFilesAsync(IEnumerable<string> filePaths)
    {
        var imageFiles = filePaths.Where(f => _imageImportService.IsSupportedFormat(f)).ToList();

        if (imageFiles.Count == 0)
            return;

        // Ask user for import mode via IDialogService
        var mode = await _dialogService.ShowImportModeDialogAsync();
        if (mode == null) return;

        var result = await _imageImportService.ImportFilesAsync(imageFiles, mode.Value);
        _dialogService.ShowImportResultDialog(result);

        // Invalidate search cache after data change
        _searchService.InvalidateCache();

        await RefreshThumbnailGridAsync();
    }

    /// <summary>
    /// Refreshes the thumbnail grid based on current search text and filters.
    /// </summary>
    private async Task RefreshThumbnailGridAsync()
    {
        if (!string.IsNullOrEmpty(SearchText))
        {
            await SearchAsync();
        }
        else
        {
            await RestoreFullImageListAsync();
        }
    }
}

