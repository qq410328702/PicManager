using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ImageManager.Data;
using ImageManager.Models;
using ImageManager.Services;

namespace ImageManager.ViewModels;

/// <summary>
/// SidebarViewModel - manages category list and tag list in the sidebar.
/// Supports category CRUD operations and selection changes that trigger thumbnail grid refresh.
/// </summary>
public partial class SidebarViewModel : ObservableObject
{
    private readonly ICategoryRepository? _categoryRepository;
    private readonly ITagRepository? _tagRepository;
    private readonly IDialogService? _dialogService;
    private readonly ISearchService? _searchService;

    [ObservableProperty]
    private ObservableCollection<Category> categories = new();

    [ObservableProperty]
    private ObservableCollection<Tag> tags = new();

    [ObservableProperty]
    private Category? selectedCategory;

    [ObservableProperty]
    private Tag? selectedTag;

    /// <summary>
    /// Event raised when SelectedCategory or SelectedTag changes,
    /// so that MainViewModel can refresh the thumbnail grid.
    /// </summary>
    public Action? SelectionChanged { get; set; }

    /// <summary>
    /// Parameterless constructor for backward compatibility (used in tests and design-time).
    /// </summary>
    public SidebarViewModel()
    {
    }

    /// <summary>
    /// DI constructor that accepts repository dependencies and IDialogService.
    /// </summary>
    public SidebarViewModel(ICategoryRepository categoryRepository, ITagRepository tagRepository, IDialogService? dialogService = null, ISearchService? searchService = null)
    {
        _categoryRepository = categoryRepository;
        _tagRepository = tagRepository;
        _dialogService = dialogService;
        _searchService = searchService;
    }

    /// <summary>
    /// Called when SelectedCategory changes. Invokes SelectionChanged callback
    /// so MainViewModel can refresh the thumbnail grid (Requirement 4.4).
    /// When SelectedCategory is null, it means "all images" (Requirement 4.6).
    /// </summary>
    partial void OnSelectedCategoryChanged(Category? value)
    {
        SelectionChanged?.Invoke();
    }

    /// <summary>
    /// Called when SelectedTag changes. Invokes SelectionChanged callback
    /// so MainViewModel can refresh the thumbnail grid (Requirement 5.3).
    /// </summary>
    partial void OnSelectedTagChanged(Tag? value)
    {
        SelectionChanged?.Invoke();
    }

    /// <summary>
    /// Loads all categories from the repository into the Categories collection.
    /// </summary>
    public async Task LoadCategoriesAsync()
    {
        if (_categoryRepository == null) return;

        var categoryList = await _categoryRepository.GetAllAsync();
        Categories = new ObservableCollection<Category>(categoryList);
    }

    /// <summary>
    /// Loads all tags from the repository into the Tags collection.
    /// </summary>
    public async Task LoadTagsAsync()
    {
        if (_tagRepository == null) return;

        var tagList = await _tagRepository.GetAllAsync();
        Tags = new ObservableCollection<Tag>(tagList);
    }

    /// <summary>
    /// Creates a new category with a default name ("新建分类"), adds it to the repository,
    /// and refreshes the category list (Requirement 4.1).
    /// </summary>
    [RelayCommand]
    private async Task AddCategoryAsync()
    {
        if (_categoryRepository == null) return;

        var newCategory = new Category
        {
            Name = "新建分类",
            CreatedAt = DateTime.Now
        };

        await _categoryRepository.AddAsync(newCategory);

        // Invalidate search cache after data change
        _searchService?.InvalidateCache();

        await LoadCategoriesAsync();
    }

    /// <summary>
    /// Prompts the user for a new category name using IDialogService and updates
    /// the category in the repository (Requirement 4.2, 9.2).
    /// </summary>
    [RelayCommand]
    private async Task RenameCategoryAsync(Category category)
    {
        if (_categoryRepository == null || category == null) return;

        if (_dialogService != null)
        {
            var newName = await _dialogService.ShowInputDialogAsync("重命名分类", "请输入新的分类名称：", category.Name);
            if (string.IsNullOrWhiteSpace(newName)) return;
            category.Name = newName.Trim();
        }

        await _categoryRepository.UpdateAsync(category);

        // Invalidate search cache after data change
        _searchService?.InvalidateCache();

        await LoadCategoriesAsync();
    }

    /// <summary>
    /// Deletes a category from the repository (which sets images' CategoryId to null)
    /// and refreshes the category list (Requirement 4.3).
    /// If the deleted category was selected, clears the selection.
    /// </summary>
    [RelayCommand]
    private async Task DeleteCategoryAsync(Category category)
    {
        if (_categoryRepository == null || category == null) return;

        var wasSelected = SelectedCategory?.Id == category.Id;

        await _categoryRepository.DeleteAsync(category.Id);

        // Invalidate search cache after data change
        _searchService?.InvalidateCache();

        await LoadCategoriesAsync();

        if (wasSelected)
        {
            SelectedCategory = null;
        }
    }
}
