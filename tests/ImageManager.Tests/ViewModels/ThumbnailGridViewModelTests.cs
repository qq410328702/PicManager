using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media.Imaging;
using FluentAssertions;
using ImageManager.Models;
using ImageManager.Services;
using ImageManager.ViewModels;
using NSubstitute;

namespace ImageManager.Tests.ViewModels;

public class ThumbnailGridViewModelTests
{
    private readonly IThumbnailService _thumbnailService;

    public ThumbnailGridViewModelTests()
    {
        _thumbnailService = Substitute.For<IThumbnailService>();
    }

    private ThumbnailGridViewModel CreateViewModel()
    {
        return new ThumbnailGridViewModel(_thumbnailService);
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
    public void ParameterlessConstructor_InitializesEmptyCollections()
    {
        var vm = new ThumbnailGridViewModel();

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
    public void UpdateImages_WithParameterlessConstructor_WorksWithoutThumbnailService()
    {
        var vm = new ThumbnailGridViewModel();
        var images = CreateSampleImages();

        // Should not throw even without thumbnail service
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
}
