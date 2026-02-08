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

    /// <summary>
    /// Callback to ask the user which import mode to use (Copy or Move).
    /// Returns null if the user cancels. Set by the View layer.
    /// </summary>
    public Func<Task<ImportMode?>>? AskImportMode { get; set; }

    /// <summary>
    /// Callback to show import result feedback to the user.
    /// Set by the View layer.
    /// </summary>
    public Action<ImportResult>? ShowImportResult { get; set; }

    public MainViewModel(
        SidebarViewModel sidebar,
        ThumbnailGridViewModel thumbnailGrid,
        ImagePreviewViewModel imagePreview,
        IImageImportService imageImportService,
        ISearchService searchService,
        IImageRepository imageRepository,
        IFileDialogService fileDialogService)
    {
        Sidebar = sidebar;
        ThumbnailGrid = thumbnailGrid;
        ImagePreview = imagePreview;
        _imageImportService = imageImportService;
        _searchService = searchService;
        _imageRepository = imageRepository;
        _fileDialogService = fileDialogService;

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
    /// Loads the image from the repository and shows the preview overlay.
    /// (Requirement 2.1)
    /// </summary>
    private async Task OpenPreviewAsync(int imageId)
    {
        var allImages = ThumbnailGrid.Images;
        var image = allImages.FirstOrDefault(i => i.Id == imageId);
        if (image == null) return;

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
    /// Called when SearchText changes. When search text is cleared,
    /// restores the full image list (Requirement 7.2).
    /// </summary>
    partial void OnSearchTextChanged(string value)
    {
        // Trigger search/restore on every text change (Requirement 7.1, 7.2)
        _ = RefreshThumbnailGridAsync();
    }

    /// <summary>
    /// Opens a file dialog to select image files, then imports them using IImageImportService.
    /// After import, refreshes the thumbnail grid. (Requirement 3.1)
    /// </summary>
    [RelayCommand]
    private async Task ImportFilesAsync()
    {
        var filePaths = _fileDialogService.ShowOpenFileDialog(
            "选择图片文件",
            "图片文件|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.webp;*.tiff;*.tif|所有文件|*.*");

        if (filePaths == null || filePaths.Length == 0)
            return;

        // Ask user for import mode
        var mode = AskImportMode != null ? await AskImportMode() : null;
        if (mode == null) return;

        var result = await _imageImportService.ImportFilesAsync(filePaths, mode.Value);

        // Show feedback if there were duplicates or skipped files
        ShowImportResult?.Invoke(result);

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
    /// (Requirement 3.2)
    /// </summary>
    public async Task ImportDroppedFilesAsync(IEnumerable<string> filePaths)
    {
        var imageFiles = filePaths.Where(f => _imageImportService.IsSupportedFormat(f)).ToList();

        if (imageFiles.Count == 0)
            return;

        // Ask user for import mode
        var mode = AskImportMode != null ? await AskImportMode() : null;
        if (mode == null) return;

        var result = await _imageImportService.ImportFilesAsync(imageFiles, mode.Value);
        ShowImportResult?.Invoke(result);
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
