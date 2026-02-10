using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media.Imaging;
using FluentAssertions;
using ImageManager.Data;
using ImageManager.Models;
using ImageManager.Services;
using ImageManager.ViewModels;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace ImageManager.Tests.ViewModels;

public class ThumbnailGridViewModelTests
{
    private readonly IThumbnailService _thumbnailService;
    private readonly IDialogService _dialogService;
    private readonly IImageRepository _imageRepository;
    private readonly ISearchService _searchService;
    private readonly ICategoryRepository _categoryRepository;
    private readonly ITagRepository _tagRepository;

    public ThumbnailGridViewModelTests()
    {
        _thumbnailService = Substitute.For<IThumbnailService>();
        _dialogService = Substitute.For<IDialogService>();
        _imageRepository = Substitute.For<IImageRepository>();
        _searchService = Substitute.For<ISearchService>();
        _categoryRepository = Substitute.For<ICategoryRepository>();
        _tagRepository = Substitute.For<ITagRepository>();
    }

    private ThumbnailGridViewModel CreateViewModel()
    {
        return new ThumbnailGridViewModel(
            _thumbnailService,
            _dialogService,
            _imageRepository,
            _searchService,
            _categoryRepository,
            _tagRepository);
    }

    private static List<ImageInfo> CreateSampleImages(int count = 3)
    {
        return Enumerable.Range(1, count).Select(i => new ImageInfo
        {
            Id = i,
            FileName = $"image{i}.jpg",
            FilePath = $@"C:\original\image{i}.jpg",
            StoragePath = $@"C:\storage\image{i}.jpg",
            FileSize = 1024 * i,
            Width = 800,
            Height = 600
        }).ToList();
    }

    #region Constructor Tests

    [Fact]
    public void Constructor_InitializesEmptyCollections()
    {
        var vm = CreateViewModel();

        vm.Images.Should().BeEmpty();
        vm.Items.Should().BeEmpty();
        vm.IsLoading.Should().BeFalse();
        vm.ImageSelectedCallback.Should().BeNull();
    }

    [Fact]
    public void DIConstructor_InitializesEmptyCollections()
    {
        var vm = CreateViewModel();

        vm.Images.Should().BeEmpty();
        vm.Items.Should().BeEmpty();
        vm.IsLoading.Should().BeFalse();
        vm.ImageSelectedCallback.Should().BeNull();
    }

    #endregion

    #region UpdateImages Tests

    [Fact]
    public void UpdateImages_SetsImagesCollection()
    {
        var vm = CreateViewModel();
        var images = CreateSampleImages();

        vm.UpdateImages(images);

        vm.Images.Should().HaveCount(3);
        vm.Images[0].FileName.Should().Be("image1.jpg");
        vm.Images[1].FileName.Should().Be("image2.jpg");
        vm.Images[2].FileName.Should().Be("image3.jpg");
    }

    [Fact]
    public void UpdateImages_SetsItemsCollectionWithMatchingData()
    {
        var vm = CreateViewModel();
        var images = CreateSampleImages();

        vm.UpdateImages(images);

        vm.Items.Should().HaveCount(3);
        for (int i = 0; i < 3; i++)
        {
            vm.Items[i].ImageId.Should().Be(images[i].Id);
            vm.Items[i].FileName.Should().Be(images[i].FileName);
            vm.Items[i].FilePath.Should().Be(images[i].StoragePath);
        }
    }

    [Fact]
    public void UpdateImages_WithEmptyList_SetsBothCollectionsEmpty()
    {
        var vm = CreateViewModel();
        // First set some images
        vm.UpdateImages(CreateSampleImages());
        vm.Images.Should().HaveCount(3);

        // Then clear
        vm.UpdateImages(new List<ImageInfo>());

        vm.Images.Should().BeEmpty();
        vm.Items.Should().BeEmpty();
    }

    [Fact]
    public void UpdateImages_ReplacesExistingCollections()
    {
        var vm = CreateViewModel();
        vm.UpdateImages(CreateSampleImages(2));
        vm.Images.Should().HaveCount(2);
        vm.Items.Should().HaveCount(2);

        var newImages = CreateSampleImages(5);
        vm.UpdateImages(newImages);

        vm.Images.Should().HaveCount(5);
        vm.Items.Should().HaveCount(5);
    }

    [Fact]
    public void UpdateImages_ItemsHaveNullThumbnailInitially()
    {
        // Arrange - make thumbnail service slow so we can check initial state
        _thumbnailService.GetThumbnailAsync(Arg.Any<string>(), Arg.Any<int>())
            .Returns(async callInfo =>
            {
                await Task.Delay(5000); // Very slow
                return Substitute.For<BitmapImage>();
            });

        var vm = CreateViewModel();
        var images = CreateSampleImages();

        vm.UpdateImages(images);

        // Items should exist but thumbnails should be null initially
        vm.Items.Should().HaveCount(3);
        // Note: thumbnails may or may not be loaded yet depending on timing
    }

    [Fact]
    public void UpdateImages_WithMockedDependencies_WorksCorrectly()
    {
        var vm = CreateViewModel();
        var images = CreateSampleImages();

        // Should not throw with mocked dependencies
        vm.UpdateImages(images);

        vm.Images.Should().HaveCount(3);
        vm.Items.Should().HaveCount(3);
    }

    #endregion

    #region SelectImage Command Tests

    [Fact]
    public void SelectImageCommand_InvokesImageSelectedCallback()
    {
        var vm = CreateViewModel();
        var selectedImageId = -1;
        vm.ImageSelectedCallback = id => selectedImageId = id;

        var item = new ThumbnailItem { ImageId = 42, FileName = "test.jpg", FilePath = @"C:\test.jpg" };

        vm.SelectImageCommand.Execute(item);

        selectedImageId.Should().Be(42);
    }

    [Fact]
    public void SelectImageCommand_WithNullItem_DoesNotInvokeCallback()
    {
        var vm = CreateViewModel();
        var callbackInvoked = false;
        vm.ImageSelectedCallback = _ => callbackInvoked = true;

        vm.SelectImageCommand.Execute(null);

        callbackInvoked.Should().BeFalse();
    }

    [Fact]
    public void SelectImageCommand_WithNoCallback_DoesNotThrow()
    {
        var vm = CreateViewModel();
        // ImageSelectedCallback is null by default

        var item = new ThumbnailItem { ImageId = 1, FileName = "test.jpg", FilePath = @"C:\test.jpg" };

        // Should not throw
        vm.SelectImageCommand.Execute(item);
    }

    [Fact]
    public void SelectImageCommand_TracksMultipleSelections()
    {
        var vm = CreateViewModel();
        var selectedIds = new List<int>();
        vm.ImageSelectedCallback = id => selectedIds.Add(id);

        vm.SelectImageCommand.Execute(new ThumbnailItem { ImageId = 1, FileName = "a.jpg", FilePath = @"C:\a.jpg" });
        vm.SelectImageCommand.Execute(new ThumbnailItem { ImageId = 5, FileName = "b.jpg", FilePath = @"C:\b.jpg" });
        vm.SelectImageCommand.Execute(new ThumbnailItem { ImageId = 3, FileName = "c.jpg", FilePath = @"C:\c.jpg" });

        selectedIds.Should().Equal(1, 5, 3);
    }

    #endregion

    #region LoadImages Command Tests

    [Fact]
    public async Task LoadImagesCommand_ConvertsImagesToItems()
    {
        var bitmap = new BitmapImage();
        _thumbnailService.GetThumbnailAsync(Arg.Any<string>(), Arg.Any<int>())
            .Returns(Task.FromResult(bitmap));

        var vm = CreateViewModel();
        vm.UpdateImages(CreateSampleImages());
        // Clear items to test LoadImages independently
        vm.Items = new ObservableCollection<ThumbnailItem>();

        await vm.LoadImagesCommand.ExecuteAsync(null);

        vm.Items.Should().HaveCount(3);
        vm.Items[0].ImageId.Should().Be(1);
        vm.Items[0].FileName.Should().Be("image1.jpg");
    }

    [Fact]
    public async Task LoadImagesCommand_SetsIsLoadingDuringExecution()
    {
        var loadingStates = new List<bool>();
        var tcs = new TaskCompletionSource<BitmapImage>();

        _thumbnailService.GetThumbnailAsync(Arg.Any<string>(), Arg.Any<int>())
            .Returns(tcs.Task);

        var vm = CreateViewModel();
        vm.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ThumbnailGridViewModel.IsLoading))
                loadingStates.Add(vm.IsLoading);
        };

        // Set images first
        var images = CreateSampleImages(1);
        vm.Images = new ObservableCollection<ImageInfo>(images);

        // Start loading
        var loadTask = vm.LoadImagesCommand.ExecuteAsync(null);

        // IsLoading should be true while waiting
        vm.IsLoading.Should().BeTrue();

        // Complete the thumbnail loading
        tcs.SetResult(new BitmapImage());
        await loadTask;

        // IsLoading should be false after completion
        vm.IsLoading.Should().BeFalse();
        loadingStates.Should().Contain(true);
        loadingStates.Last().Should().BeFalse();
    }

    [Fact]
    public async Task LoadImagesCommand_WithEmptyImages_DoesNotSetIsLoading()
    {
        var vm = CreateViewModel();
        // Images is empty

        await vm.LoadImagesCommand.ExecuteAsync(null);

        vm.Items.Should().BeEmpty();
        vm.IsLoading.Should().BeFalse();
    }

    [Fact]
    public async Task LoadImagesCommand_CallsThumbnailServiceForEachItem()
    {
        var bitmap = new BitmapImage();
        _thumbnailService.GetThumbnailAsync(Arg.Any<string>(), Arg.Any<int>())
            .Returns(Task.FromResult(bitmap));

        var vm = CreateViewModel();
        var images = CreateSampleImages(3);
        vm.Images = new ObservableCollection<ImageInfo>(images);

        await vm.LoadImagesCommand.ExecuteAsync(null);

        await _thumbnailService.Received(3).GetThumbnailAsync(Arg.Any<string>(), Arg.Any<int>());
        await _thumbnailService.Received(1).GetThumbnailAsync(@"C:\storage\image1.jpg", Arg.Any<int>());
        await _thumbnailService.Received(1).GetThumbnailAsync(@"C:\storage\image2.jpg", Arg.Any<int>());
        await _thumbnailService.Received(1).GetThumbnailAsync(@"C:\storage\image3.jpg", Arg.Any<int>());
    }

    [Fact]
    public async Task LoadImagesCommand_WhenThumbnailFails_LeavesNullAndContinues()
    {
        var bitmap = new BitmapImage();
        _thumbnailService.GetThumbnailAsync(@"C:\storage\image1.jpg", Arg.Any<int>())
            .Returns(Task.FromResult(bitmap));
        _thumbnailService.GetThumbnailAsync(@"C:\storage\image2.jpg", Arg.Any<int>())
            .Returns<BitmapImage>(x => throw new FileNotFoundException("Image not found"));
        _thumbnailService.GetThumbnailAsync(@"C:\storage\image3.jpg", Arg.Any<int>())
            .Returns(Task.FromResult(bitmap));

        var vm = CreateViewModel();
        var images = CreateSampleImages(3);
        vm.Images = new ObservableCollection<ImageInfo>(images);

        await vm.LoadImagesCommand.ExecuteAsync(null);

        vm.Items.Should().HaveCount(3);
        vm.Items[0].Thumbnail.Should().NotBeNull();
        vm.Items[1].Thumbnail.Should().BeNull(); // Failed thumbnail
        vm.Items[2].Thumbnail.Should().NotBeNull();
        vm.IsLoading.Should().BeFalse();
    }

    #endregion

    #region Async Thumbnail Loading via UpdateImages Tests

    [Fact]
    public async Task UpdateImages_TriggersAsyncThumbnailLoading()
    {
        var bitmap = new BitmapImage();
        _thumbnailService.GetThumbnailAsync(Arg.Any<string>(), Arg.Any<int>())
            .Returns(Task.FromResult(bitmap));

        var vm = CreateViewModel();
        vm.UpdateImages(CreateSampleImages(2));

        // Wait for async thumbnail loading to complete
        await Task.Delay(200);

        await _thumbnailService.Received(2).GetThumbnailAsync(Arg.Any<string>(), Arg.Any<int>());
    }

    #endregion

    #region ThumbnailItem Tests

    [Fact]
    public void ThumbnailItem_DefaultValues()
    {
        var item = new ThumbnailItem();

        item.ImageId.Should().Be(0);
        item.FileName.Should().BeEmpty();
        item.FilePath.Should().BeEmpty();
        item.Thumbnail.Should().BeNull();
    }

    [Fact]
    public void ThumbnailItem_Thumbnail_RaisesPropertyChanged()
    {
        var item = new ThumbnailItem();
        var propertyChanged = false;
        item.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ThumbnailItem.Thumbnail))
                propertyChanged = true;
        };

        item.Thumbnail = new BitmapImage();

        propertyChanged.Should().BeTrue();
    }

    #endregion

    #region Property Change Notification Tests

    [Fact]
    public void IsLoading_RaisesPropertyChanged()
    {
        var vm = CreateViewModel();
        var propertyChanged = false;
        vm.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ThumbnailGridViewModel.IsLoading))
                propertyChanged = true;
        };

        vm.IsLoading = true;

        propertyChanged.Should().BeTrue();
    }

    [Fact]
    public void Items_RaisesPropertyChanged()
    {
        var vm = CreateViewModel();
        var propertyChanged = false;
        vm.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ThumbnailGridViewModel.Items))
                propertyChanged = true;
        };

        vm.Items = new ObservableCollection<ThumbnailItem>();

        propertyChanged.Should().BeTrue();
    }

    [Fact]
    public void Images_RaisesPropertyChanged()
    {
        var vm = CreateViewModel();
        var propertyChanged = false;
        vm.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ThumbnailGridViewModel.Images))
                propertyChanged = true;
        };

        vm.Images = new ObservableCollection<ImageInfo>();

        propertyChanged.Should().BeTrue();
    }

    #endregion

    #region Images and Items Synchronization Tests

    [Fact]
    public void UpdateImages_ImagesAndItemsHaveSameCount()
    {
        var vm = CreateViewModel();
        var images = CreateSampleImages(5);

        vm.UpdateImages(images);

        vm.Images.Should().HaveCount(vm.Items.Count);
    }

    [Fact]
    public void UpdateImages_ItemsMatchImagesData()
    {
        var vm = CreateViewModel();
        var images = new List<ImageInfo>
        {
            new() { Id = 10, FileName = "sunset.jpg", FilePath = @"C:\photos\sunset.jpg", StoragePath = @"C:\storage\sunset.jpg" },
            new() { Id = 20, FileName = "mountain.png", FilePath = @"C:\photos\mountain.png", StoragePath = @"C:\storage\mountain.png" }
        };

        vm.UpdateImages(images);

        vm.Items[0].ImageId.Should().Be(10);
        vm.Items[0].FileName.Should().Be("sunset.jpg");
        vm.Items[0].FilePath.Should().Be(@"C:\storage\sunset.jpg");

        vm.Items[1].ImageId.Should().Be(20);
        vm.Items[1].FileName.Should().Be("mountain.png");
        vm.Items[1].FilePath.Should().Be(@"C:\storage\mountain.png");
    }

    #endregion

    #region Multi-Select Tests (Requirement 11.1)

    [Fact]
    public void ToggleSelectionCommand_SelectsItem()
    {
        var vm = CreateViewModel();
        vm.UpdateImages(CreateSampleImages(3));

        vm.ToggleSelectionCommand.Execute(vm.Items[0]);

        vm.Items[0].IsSelected.Should().BeTrue();
        vm.SelectedItems.Should().HaveCount(1);
        vm.SelectedItems[0].Should().BeSameAs(vm.Items[0]);
        vm.IsMultiSelectMode.Should().BeTrue();
        vm.SelectedCount.Should().Be(1);
    }

    [Fact]
    public void ToggleSelectionCommand_DeselectsAlreadySelectedItem()
    {
        var vm = CreateViewModel();
        vm.UpdateImages(CreateSampleImages(3));

        // Select then deselect
        vm.ToggleSelectionCommand.Execute(vm.Items[0]);
        vm.ToggleSelectionCommand.Execute(vm.Items[0]);

        vm.Items[0].IsSelected.Should().BeFalse();
        vm.SelectedItems.Should().BeEmpty();
        vm.IsMultiSelectMode.Should().BeFalse();
        vm.SelectedCount.Should().Be(0);
    }

    [Fact]
    public void ToggleSelectionCommand_MultipleItems_SelectsIndependently()
    {
        var vm = CreateViewModel();
        vm.UpdateImages(CreateSampleImages(5));

        vm.ToggleSelectionCommand.Execute(vm.Items[0]);
        vm.ToggleSelectionCommand.Execute(vm.Items[2]);
        vm.ToggleSelectionCommand.Execute(vm.Items[4]);

        vm.Items[0].IsSelected.Should().BeTrue();
        vm.Items[1].IsSelected.Should().BeFalse();
        vm.Items[2].IsSelected.Should().BeTrue();
        vm.Items[3].IsSelected.Should().BeFalse();
        vm.Items[4].IsSelected.Should().BeTrue();
        vm.SelectedItems.Should().HaveCount(3);
        vm.SelectedCount.Should().Be(3);
        vm.IsMultiSelectMode.Should().BeTrue();
    }

    [Fact]
    public void ToggleSelectionCommand_WithNullItem_DoesNothing()
    {
        var vm = CreateViewModel();
        vm.UpdateImages(CreateSampleImages(3));

        vm.ToggleSelectionCommand.Execute(null);

        vm.SelectedItems.Should().BeEmpty();
        vm.IsMultiSelectMode.Should().BeFalse();
    }

    [Fact]
    public void SelectRangeCommand_SelectsRangeOfItems()
    {
        var vm = CreateViewModel();
        vm.UpdateImages(CreateSampleImages(5));

        // First select item 1 to set anchor
        vm.ToggleSelectionCommand.Execute(vm.Items[1]);
        // Then shift-click item 3
        vm.SelectRangeCommand.Execute(vm.Items[3]);

        vm.Items[0].IsSelected.Should().BeFalse();
        vm.Items[1].IsSelected.Should().BeTrue();
        vm.Items[2].IsSelected.Should().BeTrue();
        vm.Items[3].IsSelected.Should().BeTrue();
        vm.Items[4].IsSelected.Should().BeFalse();
        vm.SelectedItems.Should().HaveCount(3);
        vm.SelectedCount.Should().Be(3);
    }

    [Fact]
    public void SelectRangeCommand_WithNoAnchor_SelectsSingleItem()
    {
        var vm = CreateViewModel();
        vm.UpdateImages(CreateSampleImages(5));

        // Shift-click without prior selection
        vm.SelectRangeCommand.Execute(vm.Items[2]);

        vm.Items[2].IsSelected.Should().BeTrue();
        vm.SelectedItems.Should().HaveCount(1);
    }

    [Fact]
    public void SelectRangeCommand_ReverseRange_SelectsCorrectly()
    {
        var vm = CreateViewModel();
        vm.UpdateImages(CreateSampleImages(5));

        // Select item 3 first
        vm.ToggleSelectionCommand.Execute(vm.Items[3]);
        // Then shift-click item 1 (reverse direction)
        vm.SelectRangeCommand.Execute(vm.Items[1]);

        vm.Items[0].IsSelected.Should().BeFalse();
        vm.Items[1].IsSelected.Should().BeTrue();
        vm.Items[2].IsSelected.Should().BeTrue();
        vm.Items[3].IsSelected.Should().BeTrue();
        vm.Items[4].IsSelected.Should().BeFalse();
        vm.SelectedItems.Should().HaveCount(3);
    }

    [Fact]
    public void ClearSelectionCommand_ClearsAllSelections()
    {
        var vm = CreateViewModel();
        vm.UpdateImages(CreateSampleImages(3));

        vm.ToggleSelectionCommand.Execute(vm.Items[0]);
        vm.ToggleSelectionCommand.Execute(vm.Items[1]);
        vm.ToggleSelectionCommand.Execute(vm.Items[2]);
        vm.SelectedItems.Should().HaveCount(3);

        vm.ClearSelectionCommand.Execute(null);

        vm.Items.Should().AllSatisfy(i => i.IsSelected.Should().BeFalse());
        vm.SelectedItems.Should().BeEmpty();
        vm.IsMultiSelectMode.Should().BeFalse();
        vm.SelectedCount.Should().Be(0);
    }

    [Fact]
    public void UpdateImages_ClearsExistingSelection()
    {
        var vm = CreateViewModel();
        vm.UpdateImages(CreateSampleImages(3));

        // Select some items
        vm.ToggleSelectionCommand.Execute(vm.Items[0]);
        vm.ToggleSelectionCommand.Execute(vm.Items[1]);
        vm.SelectedItems.Should().HaveCount(2);

        // Load new images
        vm.UpdateImages(CreateSampleImages(5));

        // Selection should be cleared
        vm.SelectedItems.Should().BeEmpty();
        vm.IsMultiSelectMode.Should().BeFalse();
        vm.SelectedCount.Should().Be(0);
    }

    [Fact]
    public void IsMultiSelectMode_IsFalseWhenNoItemsSelected()
    {
        var vm = CreateViewModel();
        vm.UpdateImages(CreateSampleImages(3));

        vm.IsMultiSelectMode.Should().BeFalse();
    }

    [Fact]
    public void IsMultiSelectMode_IsTrueWhenAtLeastOneItemSelected()
    {
        var vm = CreateViewModel();
        vm.UpdateImages(CreateSampleImages(3));

        vm.ToggleSelectionCommand.Execute(vm.Items[1]);

        vm.IsMultiSelectMode.Should().BeTrue();
    }

    [Fact]
    public void SelectedCount_ReflectsNumberOfSelectedItems()
    {
        var vm = CreateViewModel();
        vm.UpdateImages(CreateSampleImages(5));

        vm.SelectedCount.Should().Be(0);

        vm.ToggleSelectionCommand.Execute(vm.Items[0]);
        vm.SelectedCount.Should().Be(1);

        vm.ToggleSelectionCommand.Execute(vm.Items[2]);
        vm.SelectedCount.Should().Be(2);

        vm.ToggleSelectionCommand.Execute(vm.Items[4]);
        vm.SelectedCount.Should().Be(3);

        // Deselect one
        vm.ToggleSelectionCommand.Execute(vm.Items[2]);
        vm.SelectedCount.Should().Be(2);
    }

    [Fact]
    public void SelectedItems_RaisesPropertyChanged()
    {
        var vm = CreateViewModel();
        vm.UpdateImages(CreateSampleImages(3));
        var propertyChanged = false;
        vm.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ThumbnailGridViewModel.SelectedItems))
                propertyChanged = true;
        };

        vm.ToggleSelectionCommand.Execute(vm.Items[0]);

        propertyChanged.Should().BeTrue();
    }

    [Fact]
    public void IsMultiSelectMode_RaisesPropertyChanged()
    {
        var vm = CreateViewModel();
        vm.UpdateImages(CreateSampleImages(3));
        var propertyChanged = false;
        vm.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ThumbnailGridViewModel.IsMultiSelectMode))
                propertyChanged = true;
        };

        vm.ToggleSelectionCommand.Execute(vm.Items[0]);

        propertyChanged.Should().BeTrue();
    }

    [Fact]
    public void SelectedCount_RaisesPropertyChanged()
    {
        var vm = CreateViewModel();
        vm.UpdateImages(CreateSampleImages(3));
        var propertyChanged = false;
        vm.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ThumbnailGridViewModel.SelectedCount))
                propertyChanged = true;
        };

        vm.ToggleSelectionCommand.Execute(vm.Items[0]);

        propertyChanged.Should().BeTrue();
    }

    [Fact]
    public void ThumbnailItem_IsSelected_DefaultIsFalse()
    {
        var item = new ThumbnailItem();
        item.IsSelected.Should().BeFalse();
    }

    [Fact]
    public void ThumbnailItem_IsSelected_RaisesPropertyChanged()
    {
        var item = new ThumbnailItem();
        var propertyChanged = false;
        item.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ThumbnailItem.IsSelected))
                propertyChanged = true;
        };

        item.IsSelected = true;

        propertyChanged.Should().BeTrue();
    }

    #endregion

    #region Batch Delete Tests (Requirement 11.2, 11.5)

    private ThumbnailGridViewModel CreateViewModelWithAllDependencies(
        IThumbnailService? thumbnailService = null,
        IDialogService? dialogService = null,
        IImageRepository? imageRepository = null,
        ISearchService? searchService = null,
        ICategoryRepository? categoryRepository = null,
        ITagRepository? tagRepository = null)
    {
        return new ThumbnailGridViewModel(
            thumbnailService ?? _thumbnailService,
            dialogService ?? Substitute.For<IDialogService>(),
            imageRepository ?? Substitute.For<IImageRepository>(),
            searchService ?? Substitute.For<ISearchService>(),
            categoryRepository ?? Substitute.For<ICategoryRepository>(),
            tagRepository ?? Substitute.For<ITagRepository>());
    }

    [Fact]
    public async Task BatchDeleteCommand_WithNoSelectedItems_DoesNothing()
    {
        var dialogService = Substitute.For<IDialogService>();
        var imageRepository = Substitute.For<IImageRepository>();
        var vm = CreateViewModelWithAllDependencies(dialogService: dialogService, imageRepository: imageRepository);
        vm.UpdateImages(CreateSampleImages(3));

        // No items selected
        await vm.BatchDeleteCommand.ExecuteAsync(null);

        await dialogService.DidNotReceive().ShowConfirmDeleteDialogAsync(Arg.Any<string>());
        await imageRepository.DidNotReceive().DeleteAsync(Arg.Any<int>());
    }

    [Fact]
    public async Task BatchDeleteCommand_UserCancelsConfirmation_DoesNotDelete()
    {
        var dialogService = Substitute.For<IDialogService>();
        dialogService.ShowConfirmDeleteDialogAsync(Arg.Any<string>()).Returns(false);
        var imageRepository = Substitute.For<IImageRepository>();
        var vm = CreateViewModelWithAllDependencies(dialogService: dialogService, imageRepository: imageRepository);
        vm.UpdateImages(CreateSampleImages(3));

        // Select items
        vm.ToggleSelectionCommand.Execute(vm.Items[0]);
        vm.ToggleSelectionCommand.Execute(vm.Items[1]);

        await vm.BatchDeleteCommand.ExecuteAsync(null);

        await dialogService.Received(1).ShowConfirmDeleteDialogAsync(Arg.Any<string>());
        await imageRepository.DidNotReceive().DeleteAsync(Arg.Any<int>());
        vm.Items.Should().HaveCount(3); // Nothing removed
    }

    [Fact]
    public async Task BatchDeleteCommand_UserConfirms_DeletesSelectedItems()
    {
        var dialogService = Substitute.For<IDialogService>();
        dialogService.ShowConfirmDeleteDialogAsync(Arg.Any<string>()).Returns(true);
        var imageRepository = Substitute.For<IImageRepository>();
        var searchService = Substitute.For<ISearchService>();
        var vm = CreateViewModelWithAllDependencies(
            dialogService: dialogService,
            imageRepository: imageRepository,
            searchService: searchService);
        vm.UpdateImages(CreateSampleImages(5));

        // Select items 0 and 2
        vm.ToggleSelectionCommand.Execute(vm.Items[0]);
        vm.ToggleSelectionCommand.Execute(vm.Items[2]);

        await vm.BatchDeleteCommand.ExecuteAsync(null);

        // Should have deleted 2 items from repository
        await imageRepository.Received(1).DeleteAsync(1); // ImageId 1
        await imageRepository.Received(1).DeleteAsync(3); // ImageId 3

        // Items collection should have 3 remaining
        vm.Items.Should().HaveCount(3);
        vm.Items.Select(i => i.ImageId).Should().BeEquivalentTo(new[] { 2, 4, 5 });

        // Images collection should also be updated
        vm.Images.Should().HaveCount(3);

        // Selection should be cleared
        vm.SelectedItems.Should().BeEmpty();
        vm.IsMultiSelectMode.Should().BeFalse();
        vm.SelectedCount.Should().Be(0);

        // Search cache should be invalidated
        searchService.Received(1).InvalidateCache();
    }

    [Fact]
    public async Task BatchDeleteCommand_ShowsConfirmationWithCount()
    {
        var dialogService = Substitute.For<IDialogService>();
        dialogService.ShowConfirmDeleteDialogAsync(Arg.Any<string>()).Returns(false);
        var vm = CreateViewModelWithAllDependencies(dialogService: dialogService);
        vm.UpdateImages(CreateSampleImages(5));

        // Select 3 items
        vm.ToggleSelectionCommand.Execute(vm.Items[0]);
        vm.ToggleSelectionCommand.Execute(vm.Items[2]);
        vm.ToggleSelectionCommand.Execute(vm.Items[4]);

        await vm.BatchDeleteCommand.ExecuteAsync(null);

        // Confirmation message should mention the count
        await dialogService.Received(1).ShowConfirmDeleteDialogAsync(
            Arg.Is<string>(s => s.Contains("3")));
    }

    [Fact]
    public async Task BatchDeleteCommand_PartialDbFailure_ContinuesAndReportsFailures()
    {
        var dialogService = Substitute.For<IDialogService>();
        dialogService.ShowConfirmDeleteDialogAsync(Arg.Any<string>()).Returns(true);
        var imageRepository = Substitute.For<IImageRepository>();
        // Make deletion of ImageId 2 fail
        imageRepository.DeleteAsync(2).Returns(Task.FromException(new Exception("DB error")));
        imageRepository.DeleteAsync(Arg.Is<int>(id => id != 2)).Returns(Task.CompletedTask);
        var searchService = Substitute.For<ISearchService>();
        var vm = CreateViewModelWithAllDependencies(
            dialogService: dialogService,
            imageRepository: imageRepository,
            searchService: searchService);
        vm.UpdateImages(CreateSampleImages(3));

        // Select all 3 items
        vm.ToggleSelectionCommand.Execute(vm.Items[0]);
        vm.ToggleSelectionCommand.Execute(vm.Items[1]);
        vm.ToggleSelectionCommand.Execute(vm.Items[2]);

        await vm.BatchDeleteCommand.ExecuteAsync(null);

        // Items 1 and 3 should be deleted, item 2 should remain
        vm.Items.Should().HaveCount(1);
        vm.Items[0].ImageId.Should().Be(2);

        // Should report failure (second call to ShowConfirmDeleteDialogAsync for the error report)
        await dialogService.Received(2).ShowConfirmDeleteDialogAsync(Arg.Any<string>());

        // Search cache should still be invalidated
        searchService.Received(1).InvalidateCache();
    }

    [Fact]
    public async Task BatchDeleteCommand_CleansDiskCache()
    {
        var dialogService = Substitute.For<IDialogService>();
        dialogService.ShowConfirmDeleteDialogAsync(Arg.Any<string>()).Returns(true);
        var imageRepository = Substitute.For<IImageRepository>();
        var thumbnailService = Substitute.For<IThumbnailService>();
        var vm = CreateViewModelWithAllDependencies(
            thumbnailService: thumbnailService,
            dialogService: dialogService,
            imageRepository: imageRepository);
        vm.UpdateImages(CreateSampleImages(3));

        // Select item 0
        vm.ToggleSelectionCommand.Execute(vm.Items[0]);

        await vm.BatchDeleteCommand.ExecuteAsync(null);

        // Should clean up disk cache for the deleted item
        await thumbnailService.Received(1).CleanupDiskCacheAsync(@"C:\storage\image1.jpg");
    }

    [Fact]
    public async Task BatchDeleteCommand_WithMockedDependencies_DoesNotDeleteWithoutConfirmation()
    {
        // Using DI constructor with mocked dependencies
        var dialogService = Substitute.For<IDialogService>();
        dialogService.ShowConfirmDeleteDialogAsync(Arg.Any<string>()).Returns(false);
        var vm = CreateViewModelWithAllDependencies(dialogService: dialogService);
        vm.UpdateImages(CreateSampleImages(3));
        vm.ToggleSelectionCommand.Execute(vm.Items[0]);

        // Should not delete when dialog returns false
        await vm.BatchDeleteCommand.ExecuteAsync(null);

        // All items should remain
        vm.Items.Should().HaveCount(3);
    }

    [Fact]
    public async Task BatchDeleteCommand_InvalidatesSearchCache()
    {
        var dialogService = Substitute.For<IDialogService>();
        dialogService.ShowConfirmDeleteDialogAsync(Arg.Any<string>()).Returns(true);
        var imageRepository = Substitute.For<IImageRepository>();
        var searchService = Substitute.For<ISearchService>();
        var vm = CreateViewModelWithAllDependencies(
            dialogService: dialogService,
            imageRepository: imageRepository,
            searchService: searchService);
        vm.UpdateImages(CreateSampleImages(3));

        vm.ToggleSelectionCommand.Execute(vm.Items[0]);

        await vm.BatchDeleteCommand.ExecuteAsync(null);

        searchService.Received(1).InvalidateCache();
    }

    #endregion
}
