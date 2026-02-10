using FluentAssertions;
using ImageManager.Data;
using ImageManager.Models;
using ImageManager.Services;
using ImageManager.ViewModels;
using NSubstitute;

namespace ImageManager.Tests.ViewModels;

public class MainViewModelTests
{
    private readonly IImageImportService _imageImportService;
    private readonly ISearchService _searchService;
    private readonly IImageRepository _imageRepository;
    private readonly IFileDialogService _fileDialogService;
    private readonly IDialogService _dialogService;
    private readonly SidebarViewModel _sidebar;
    private readonly ThumbnailGridViewModel _thumbnailGrid;
    private readonly ImagePreviewViewModel _imagePreview;

    public MainViewModelTests()
    {
        _imageImportService = Substitute.For<IImageImportService>();
        _searchService = Substitute.For<ISearchService>();
        _imageRepository = Substitute.For<IImageRepository>();
        _fileDialogService = Substitute.For<IFileDialogService>();
        _dialogService = Substitute.For<IDialogService>();
        _sidebar = new SidebarViewModel(
            Substitute.For<ICategoryRepository>(),
            Substitute.For<ITagRepository>(),
            Substitute.For<IDialogService>(),
            Substitute.For<ISearchService>());
        _thumbnailGrid = new ThumbnailGridViewModel(
            Substitute.For<IThumbnailService>(),
            Substitute.For<IDialogService>(),
            Substitute.For<IImageRepository>(),
            Substitute.For<ISearchService>(),
            Substitute.For<ICategoryRepository>(),
            Substitute.For<ITagRepository>());
        _imagePreview = new ImagePreviewViewModel(
            Substitute.For<ITagRepository>(),
            Substitute.For<IImageRepository>(),
            Substitute.For<ICategoryRepository>(),
            Substitute.For<IDialogService>(),
            Substitute.For<ISearchService>());
    }

    private MainViewModel CreateViewModel()
    {
        return new MainViewModel(
            _sidebar,
            _thumbnailGrid,
            _imagePreview,
            _imageImportService,
            _searchService,
            _imageRepository,
            _fileDialogService,
            _dialogService);
    }

    #region Constructor Tests

    [Fact]
    public void Constructor_SetsSubViewModels()
    {
        var vm = CreateViewModel();

        vm.Sidebar.Should().BeSameAs(_sidebar);
        vm.ThumbnailGrid.Should().BeSameAs(_thumbnailGrid);
        vm.ImagePreview.Should().BeSameAs(_imagePreview);
    }

    [Fact]
    public void Constructor_InitializesDefaultValues()
    {
        var vm = CreateViewModel();

        vm.SearchText.Should().BeEmpty();
        vm.IsPreviewOpen.Should().BeFalse();
    }

    #endregion

    #region ImportFiles Command Tests

    [Fact]
    public async Task ImportFilesCommand_WhenUserSelectsFiles_CallsImportService()
    {
        // Arrange
        var selectedFiles = new[] { @"C:\photos\image1.jpg", @"C:\photos\image2.png" };
        _fileDialogService.ShowOpenFileDialog(Arg.Any<string>(), Arg.Any<string>())
            .Returns(selectedFiles);

        var importResult = new ImportResult(
            new List<ImageInfo>
            {
                new() { Id = 1, FileName = "image1.jpg", FilePath = @"C:\photos\image1.jpg" },
                new() { Id = 2, FileName = "image2.png", FilePath = @"C:\photos\image2.png" }
            },
            new List<string>(),
            new List<string>());
        _imageImportService.ImportFilesAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<ImportMode>(), Arg.Any<IProgress<ImportProgress>?>(), Arg.Any<CancellationToken>())
            .Returns(importResult);

        _imageRepository.GetAllAsync().Returns(new List<ImageInfo>
        {
            new() { Id = 1, FileName = "image1.jpg" },
            new() { Id = 2, FileName = "image2.png" }
        });

        var vm = CreateViewModel();
        _dialogService.ShowImportModeDialogAsync().Returns(Task.FromResult<ImportMode?>(ImportMode.Copy));

        // Act
        await vm.ImportFilesCommand.ExecuteAsync(null);

        // Assert
        await _imageImportService.Received(1).ImportFilesAsync(
            Arg.Is<IEnumerable<string>>(paths => paths.SequenceEqual(selectedFiles)),
            ImportMode.Copy,
            Arg.Any<IProgress<ImportProgress>?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ImportFilesCommand_WhenUserCancelsDialog_DoesNotCallImportService()
    {
        // Arrange
        _fileDialogService.ShowOpenFileDialog(Arg.Any<string>(), Arg.Any<string>())
            .Returns((string[]?)null);

        var vm = CreateViewModel();
        _dialogService.ShowImportModeDialogAsync().Returns(Task.FromResult<ImportMode?>(ImportMode.Copy));

        // Act
        await vm.ImportFilesCommand.ExecuteAsync(null);

        // Assert
        await _imageImportService.DidNotReceive().ImportFilesAsync(
            Arg.Any<IEnumerable<string>>(),
            Arg.Any<ImportMode>(),
            Arg.Any<IProgress<ImportProgress>?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ImportFilesCommand_WhenUserSelectsEmptyArray_DoesNotCallImportService()
    {
        // Arrange
        _fileDialogService.ShowOpenFileDialog(Arg.Any<string>(), Arg.Any<string>())
            .Returns(Array.Empty<string>());

        var vm = CreateViewModel();
        _dialogService.ShowImportModeDialogAsync().Returns(Task.FromResult<ImportMode?>(ImportMode.Copy));

        // Act
        await vm.ImportFilesCommand.ExecuteAsync(null);

        // Assert
        await _imageImportService.DidNotReceive().ImportFilesAsync(
            Arg.Any<IEnumerable<string>>(),
            Arg.Any<ImportMode>(),
            Arg.Any<IProgress<ImportProgress>?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ImportFilesCommand_AfterImport_RefreshesThumbnailGrid()
    {
        // Arrange
        var selectedFiles = new[] { @"C:\photos\image1.jpg" };
        _fileDialogService.ShowOpenFileDialog(Arg.Any<string>(), Arg.Any<string>())
            .Returns(selectedFiles);

        var importedImage = new ImageInfo { Id = 1, FileName = "image1.jpg", FilePath = @"C:\storage\image1.jpg" };
        _imageImportService.ImportFilesAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<ImportMode>(), Arg.Any<IProgress<ImportProgress>?>(), Arg.Any<CancellationToken>())
            .Returns(new ImportResult(new List<ImageInfo> { importedImage }, new List<string>(), new List<string>()));

        var allImages = new List<ImageInfo> { importedImage };
        _imageRepository.GetAllAsync().Returns(allImages);

        var vm = CreateViewModel();
        _dialogService.ShowImportModeDialogAsync().Returns(Task.FromResult<ImportMode?>(ImportMode.Copy));

        // Act
        await vm.ImportFilesCommand.ExecuteAsync(null);

        // Assert - thumbnail grid should be refreshed with all images
        vm.ThumbnailGrid.Images.Should().HaveCount(1);
        vm.ThumbnailGrid.Images[0].FileName.Should().Be("image1.jpg");
    }

    [Fact]
    public async Task ImportFilesCommand_WithActiveSearch_RefreshesUsingSearch()
    {
        // Arrange
        var selectedFiles = new[] { @"C:\photos\sunset.jpg" };
        _fileDialogService.ShowOpenFileDialog(Arg.Any<string>(), Arg.Any<string>())
            .Returns(selectedFiles);

        _imageImportService.ImportFilesAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<ImportMode>(), Arg.Any<IProgress<ImportProgress>?>(), Arg.Any<CancellationToken>())
            .Returns(new ImportResult(new List<ImageInfo>(), new List<string>(), new List<string>()));

        var searchResults = new List<ImageInfo>
        {
            new() { Id = 1, FileName = "sunset.jpg" }
        };
        _searchService.SearchAsync("sunset", null, null).Returns(searchResults);

        var vm = CreateViewModel();
        _dialogService.ShowImportModeDialogAsync().Returns(Task.FromResult<ImportMode?>(ImportMode.Copy));
        // Set search text without triggering the OnSearchTextChanged auto-restore
        // by setting it before the import
        vm.SearchText = "sunset";

        // Act
        await vm.ImportFilesCommand.ExecuteAsync(null);

        // Assert - should have called search service to refresh with current search
        await _searchService.Received().SearchAsync("sunset", null, null);
    }

    #endregion

    #region Search Command Tests

    [Fact]
    public async Task SearchCommand_WithKeyword_CallsSearchServiceAndUpdatesGrid()
    {
        // Arrange
        var searchResults = new List<ImageInfo>
        {
            new() { Id = 1, FileName = "sunset.jpg" },
            new() { Id = 2, FileName = "sunset_beach.jpg" }
        };
        _searchService.SearchAsync("sunset", null, null).Returns(searchResults);

        var vm = CreateViewModel();
        vm.SearchText = "sunset";

        // Act
        await vm.SearchCommand.ExecuteAsync(null);

        // Assert
        await _searchService.Received().SearchAsync("sunset", null, null);
        vm.ThumbnailGrid.Images.Should().HaveCount(2);
        vm.ThumbnailGrid.Images.Select(i => i.FileName).Should().Contain("sunset.jpg");
    }

    [Fact]
    public async Task SearchCommand_WithCategoryFilter_PassesCategoryIdToSearchService()
    {
        // Arrange
        var category = new Category { Id = 5, Name = "Landscapes" };
        _sidebar.SelectedCategory = category;

        var searchResults = new List<ImageInfo>
        {
            new() { Id = 1, FileName = "mountain.jpg", CategoryId = 5 }
        };
        _searchService.SearchAsync("mountain", 5, null).Returns(searchResults);

        var vm = CreateViewModel();
        vm.SearchText = "mountain";

        // Act
        await vm.SearchCommand.ExecuteAsync(null);

        // Assert
        await _searchService.Received().SearchAsync("mountain", 5, null);
        vm.ThumbnailGrid.Images.Should().HaveCount(1);
    }

    [Fact]
    public async Task SearchCommand_WithTagFilter_PassesTagIdToSearchService()
    {
        // Arrange
        var tag = new Tag { Id = 3, Name = "nature" };
        _sidebar.SelectedTag = tag;

        var searchResults = new List<ImageInfo>
        {
            new() { Id = 1, FileName = "forest.jpg" }
        };
        _searchService.SearchAsync("forest", null, 3).Returns(searchResults);

        var vm = CreateViewModel();
        vm.SearchText = "forest";

        // Act
        await vm.SearchCommand.ExecuteAsync(null);

        // Assert
        await _searchService.Received().SearchAsync("forest", null, 3);
    }

    [Fact]
    public async Task SearchCommand_WithBothFilters_PassesBothToSearchService()
    {
        // Arrange
        var category = new Category { Id = 2, Name = "Travel" };
        var tag = new Tag { Id = 7, Name = "beach" };
        _sidebar.SelectedCategory = category;
        _sidebar.SelectedTag = tag;

        var searchResults = new List<ImageInfo>
        {
            new() { Id = 1, FileName = "beach_trip.jpg", CategoryId = 2 }
        };
        _searchService.SearchAsync("beach", 2, 7).Returns(searchResults);

        var vm = CreateViewModel();
        vm.SearchText = "beach";

        // Act
        await vm.SearchCommand.ExecuteAsync(null);

        // Assert
        await _searchService.Received().SearchAsync("beach", 2, 7);
        vm.ThumbnailGrid.Images.Should().HaveCount(1);
    }

    [Fact]
    public async Task SearchCommand_WithEmptyKeyword_CallsSearchServiceWithEmptyString()
    {
        // Arrange
        var searchResults = new List<ImageInfo>
        {
            new() { Id = 1, FileName = "image1.jpg" },
            new() { Id = 2, FileName = "image2.jpg" }
        };
        _searchService.SearchAsync("", null, null).Returns(searchResults);

        var vm = CreateViewModel();
        vm.SearchText = "";

        // Act
        await vm.SearchCommand.ExecuteAsync(null);

        // Assert
        await _searchService.Received().SearchAsync("", null, null);
    }

    [Fact]
    public async Task SearchCommand_NoResults_UpdatesGridWithEmptyCollection()
    {
        // Arrange
        _searchService.SearchAsync("nonexistent", null, null).Returns(new List<ImageInfo>());

        var vm = CreateViewModel();
        vm.SearchText = "nonexistent";

        // Act
        await vm.SearchCommand.ExecuteAsync(null);

        // Assert
        vm.ThumbnailGrid.Images.Should().BeEmpty();
    }

    #endregion

    #region SearchText Changed - Auto Restore Tests (Requirement 7.2)

    [Fact]
    public async Task SearchTextCleared_WithNoFilters_RestoresAllImages()
    {
        // Arrange
        var allImages = new List<ImageInfo>
        {
            new() { Id = 1, FileName = "image1.jpg" },
            new() { Id = 2, FileName = "image2.jpg" },
            new() { Id = 3, FileName = "image3.jpg" }
        };
        _imageRepository.GetAllAsync().Returns(allImages);

        var vm = CreateViewModel();
        vm.SearchText = "something"; // Set a search first

        // Act - clear the search text
        vm.SearchText = "";

        // Allow async operation to complete
        await Task.Delay(100);

        // Assert
        await _imageRepository.Received().GetAllAsync();
        vm.ThumbnailGrid.Images.Should().HaveCount(3);
    }

    [Fact]
    public async Task SearchTextCleared_WithCategoryFilter_RestoresFilteredImages()
    {
        // Arrange
        var category = new Category { Id = 2, Name = "Nature" };
        _sidebar.SelectedCategory = category;

        var filteredImages = new List<ImageInfo>
        {
            new() { Id = 1, FileName = "nature1.jpg", CategoryId = 2 }
        };
        _searchService.SearchAsync("", 2, null).Returns(filteredImages);

        var vm = CreateViewModel();
        vm.SearchText = "something";

        // Act
        vm.SearchText = "";

        // Allow async operation to complete
        await Task.Delay(100);

        // Assert - should use search service with empty keyword but active category filter
        await _searchService.Received().SearchAsync("", 2, null);
    }

    [Fact]
    public async Task SearchTextCleared_WithTagFilter_RestoresFilteredImages()
    {
        // Arrange
        var tag = new Tag { Id = 3, Name = "sunset" };
        _sidebar.SelectedTag = tag;

        var filteredImages = new List<ImageInfo>
        {
            new() { Id = 1, FileName = "sunset1.jpg" }
        };
        _searchService.SearchAsync("", null, 3).Returns(filteredImages);

        var vm = CreateViewModel();
        vm.SearchText = "something";

        // Act
        vm.SearchText = "";

        // Allow async operation to complete
        await Task.Delay(100);

        // Assert
        await _searchService.Received().SearchAsync("", null, 3);
    }

    [Fact]
    public async Task SearchTextChanged_ToNonEmpty_TriggersSearch()
    {
        // Arrange
        var searchResults = new List<ImageInfo>
        {
            new() { Id = 1, FileName = "test.jpg" }
        };
        _searchService.SearchAsync(Arg.Any<string>(), Arg.Any<int?>(), Arg.Any<int?>())
            .Returns(searchResults);

        var vm = CreateViewModel();

        // Act - change search text to a non-empty value
        vm.SearchText = "test";

        // Allow async operation to complete (debounce delay is 300ms + buffer for thread pool scheduling)
        await Task.Delay(1000);

        // Assert - OnSearchTextChanged triggers debounced RefreshThumbnailGridAsync which calls SearchAsync
        await _searchService.Received().SearchAsync("test", null, null);
    }

    #endregion

    #region Property Change Notification Tests

    [Fact]
    public void SearchText_RaisesPropertyChanged()
    {
        var vm = CreateViewModel();
        var propertyChanged = false;
        vm.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(MainViewModel.SearchText))
                propertyChanged = true;
        };

        vm.SearchText = "test";

        propertyChanged.Should().BeTrue();
    }

    [Fact]
    public void IsPreviewOpen_RaisesPropertyChanged()
    {
        var vm = CreateViewModel();
        var propertyChanged = false;
        vm.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(MainViewModel.IsPreviewOpen))
                propertyChanged = true;
        };

        vm.IsPreviewOpen = true;

        propertyChanged.Should().BeTrue();
    }

    #endregion
}
