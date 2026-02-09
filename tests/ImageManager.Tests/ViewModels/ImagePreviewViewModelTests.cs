using System.Collections.ObjectModel;
using FluentAssertions;
using ImageManager.Data;
using ImageManager.Models;
using ImageManager.Services;
using ImageManager.ViewModels;
using NSubstitute;

namespace ImageManager.Tests.ViewModels;

public class ImagePreviewViewModelTests
{
    private readonly ITagRepository _tagRepository;
    private readonly IImageRepository _imageRepository;
    private readonly ICategoryRepository _categoryRepository;
    private readonly IDialogService _dialogService;

    public ImagePreviewViewModelTests()
    {
        _tagRepository = Substitute.For<ITagRepository>();
        _imageRepository = Substitute.For<IImageRepository>();
        _categoryRepository = Substitute.For<ICategoryRepository>();
        _categoryRepository.GetAllAsync().Returns(new List<Category>());
        _dialogService = Substitute.For<IDialogService>();
    }

    private ImagePreviewViewModel CreateViewModel()
    {
        return new ImagePreviewViewModel(_tagRepository, _imageRepository, _categoryRepository, _dialogService, Substitute.For<ISearchService>());
    }

    private static ImageInfo CreateTestImage(int id = 1)
    {
        return new ImageInfo
        {
            Id = id,
            FileName = "test_image.jpg",
            FilePath = @"C:\images\test_image.jpg",
            StoragePath = @"C:\storage\test_image.jpg",
            FileSize = 2621440, // 2.5 MB
            Width = 1920,
            Height = 1080,
            FileHash = "abc123",
            ImportedAt = DateTime.UtcNow
        };
    }

    #region Constructor Tests

    [Fact]
    public void Constructor_InitializesDefaults()
    {
        var vm = CreateViewModel();

        vm.FileName.Should().BeEmpty();
        vm.Resolution.Should().BeEmpty();
        vm.FileSize.Should().BeEmpty();
        vm.PreviewImage.Should().BeNull();
        vm.ImageTags.Should().NotBeNull().And.BeEmpty();
    }

    #endregion

    #region LoadImage Tests

    [Fact]
    public async Task LoadImageAsync_SetsFileName()
    {
        var vm = CreateViewModel();
        var image = CreateTestImage();
        _tagRepository.GetTagsByImageAsync(image.Id).Returns(new List<Tag>());

        await vm.LoadImageAsync(image);

        vm.FileName.Should().Be("test_image.jpg");
    }

    [Fact]
    public async Task LoadImageAsync_SetsResolution()
    {
        var vm = CreateViewModel();
        var image = CreateTestImage();
        _tagRepository.GetTagsByImageAsync(image.Id).Returns(new List<Tag>());

        await vm.LoadImageAsync(image);

        vm.Resolution.Should().Be("1920 x 1080");
    }

    [Fact]
    public async Task LoadImageAsync_SetsFormattedFileSize()
    {
        var vm = CreateViewModel();
        var image = CreateTestImage();
        _tagRepository.GetTagsByImageAsync(image.Id).Returns(new List<Tag>());

        await vm.LoadImageAsync(image);

        vm.FileSize.Should().Be("2.5 MB");
    }

    [Fact]
    public async Task LoadImageAsync_SetsCurrentImageId()
    {
        var vm = CreateViewModel();
        var image = CreateTestImage(42);
        _tagRepository.GetTagsByImageAsync(42).Returns(new List<Tag>());

        await vm.LoadImageAsync(image);

        vm.CurrentImageId.Should().Be(42);
    }

    [Fact]
    public async Task LoadImageAsync_LoadsTagsForImage()
    {
        var vm = CreateViewModel();
        var image = CreateTestImage(5);
        var tags = new List<Tag>
        {
            new() { Id = 1, Name = "Nature" },
            new() { Id = 2, Name = "Landscape" }
        };
        _tagRepository.GetTagsByImageAsync(5).Returns(tags);

        await vm.LoadImageAsync(image);

        vm.ImageTags.Should().HaveCount(2);
        vm.ImageTags.Select(t => t.Name).Should().Contain(new[] { "Nature", "Landscape" });
    }

    [Fact]
    public async Task LoadImageAsync_WithNonExistentFile_PreviewImageIsNull()
    {
        var vm = CreateViewModel();
        var image = CreateTestImage();
        image.StoragePath = @"C:\nonexistent\path\image.jpg";
        _tagRepository.GetTagsByImageAsync(image.Id).Returns(new List<Tag>());

        await vm.LoadImageAsync(image);

        // File doesn't exist, so PreviewImage should be null
        vm.PreviewImage.Should().BeNull();
    }

    #endregion

    #region Close Command Tests

    [Fact]
    public async Task CloseCommand_ClearsAllProperties()
    {
        var vm = CreateViewModel();
        var image = CreateTestImage();
        _tagRepository.GetTagsByImageAsync(image.Id).Returns(new List<Tag>
        {
            new() { Id = 1, Name = "Tag1" }
        });
        await vm.LoadImageAsync(image);

        vm.CloseCommand.Execute(null);

        vm.FileName.Should().BeEmpty();
        vm.Resolution.Should().BeEmpty();
        vm.FileSize.Should().BeEmpty();
        vm.PreviewImage.Should().BeNull();
        vm.ImageTags.Should().BeEmpty();
        vm.CurrentImageId.Should().Be(0);
    }

    [Fact]
    public async Task CloseCommand_InvokesCloseCallback()
    {
        var vm = CreateViewModel();
        var image = CreateTestImage();
        _tagRepository.GetTagsByImageAsync(image.Id).Returns(new List<Tag>());
        await vm.LoadImageAsync(image);

        bool callbackInvoked = false;
        vm.CloseCallback = () => callbackInvoked = true;

        vm.CloseCommand.Execute(null);

        callbackInvoked.Should().BeTrue();
    }

    [Fact]
    public void CloseCommand_WithNoCallback_DoesNotThrow()
    {
        var vm = CreateViewModel();
        vm.CloseCallback = null;

        var act = () => vm.CloseCommand.Execute(null);

        act.Should().NotThrow();
    }

    #endregion

    #region AddTag Command Tests

    [Fact]
    public async Task AddTagCommand_CreatesAndAssociatesTag()
    {
        var vm = CreateViewModel();
        var image = CreateTestImage(10);
        _tagRepository.GetTagsByImageAsync(10).Returns(new List<Tag>());
        await vm.LoadImageAsync(image);

        var newTag = new Tag { Id = 5, Name = "Sunset" };
        _tagRepository.GetOrCreateAsync("Sunset").Returns(newTag);
        _tagRepository.GetTagsByImageAsync(10).Returns(new List<Tag> { newTag });

        await vm.AddTagCommand.ExecuteAsync("Sunset");

        await _tagRepository.Received(1).GetOrCreateAsync("Sunset");
        await _tagRepository.Received(1).AddImageTagAsync(10, 5);
        vm.ImageTags.Should().HaveCount(1);
        vm.ImageTags[0].Name.Should().Be("Sunset");
    }

    [Fact]
    public async Task AddTagCommand_TrimsWhitespace()
    {
        var vm = CreateViewModel();
        var image = CreateTestImage(10);
        _tagRepository.GetTagsByImageAsync(10).Returns(new List<Tag>());
        await vm.LoadImageAsync(image);

        var newTag = new Tag { Id = 5, Name = "Sunset" };
        _tagRepository.GetOrCreateAsync("Sunset").Returns(newTag);
        _tagRepository.GetTagsByImageAsync(10).Returns(new List<Tag> { newTag });

        await vm.AddTagCommand.ExecuteAsync("  Sunset  ");

        await _tagRepository.Received(1).GetOrCreateAsync("Sunset");
    }

    [Fact]
    public async Task AddTagCommand_WithNullTagName_DoesNothing()
    {
        var vm = CreateViewModel();
        var image = CreateTestImage(10);
        _tagRepository.GetTagsByImageAsync(10).Returns(new List<Tag>());
        await vm.LoadImageAsync(image);

        await vm.AddTagCommand.ExecuteAsync(null);

        await _tagRepository.DidNotReceive().GetOrCreateAsync(Arg.Any<string>());
    }

    [Fact]
    public async Task AddTagCommand_WithEmptyTagName_DoesNothing()
    {
        var vm = CreateViewModel();
        var image = CreateTestImage(10);
        _tagRepository.GetTagsByImageAsync(10).Returns(new List<Tag>());
        await vm.LoadImageAsync(image);

        await vm.AddTagCommand.ExecuteAsync("   ");

        await _tagRepository.DidNotReceive().GetOrCreateAsync(Arg.Any<string>());
    }

    [Fact]
    public async Task AddTagCommand_WithNoImageLoaded_DoesNothing()
    {
        var vm = CreateViewModel();

        await vm.AddTagCommand.ExecuteAsync("SomeTag");

        await _tagRepository.DidNotReceive().GetOrCreateAsync(Arg.Any<string>());
    }

    #endregion

    #region RemoveTag Command Tests

    [Fact]
    public async Task RemoveTagCommand_RemovesTagAssociation()
    {
        var vm = CreateViewModel();
        var image = CreateTestImage(10);
        var tag = new Tag { Id = 3, Name = "OldTag" };
        _tagRepository.GetTagsByImageAsync(10).Returns(new List<Tag> { tag });
        await vm.LoadImageAsync(image);

        _tagRepository.GetTagsByImageAsync(10).Returns(new List<Tag>());

        await vm.RemoveTagCommand.ExecuteAsync(tag);

        await _tagRepository.Received(1).RemoveImageTagAsync(10, 3);
        vm.ImageTags.Should().BeEmpty();
    }

    [Fact]
    public async Task RemoveTagCommand_WithNullTag_DoesNothing()
    {
        var vm = CreateViewModel();
        var image = CreateTestImage(10);
        _tagRepository.GetTagsByImageAsync(10).Returns(new List<Tag>());
        await vm.LoadImageAsync(image);

        await vm.RemoveTagCommand.ExecuteAsync(null);

        await _tagRepository.DidNotReceive().RemoveImageTagAsync(Arg.Any<int>(), Arg.Any<int>());
    }

    [Fact]
    public async Task RemoveTagCommand_WithNoImageLoaded_DoesNothing()
    {
        var vm = CreateViewModel();
        var tag = new Tag { Id = 3, Name = "SomeTag" };

        await vm.RemoveTagCommand.ExecuteAsync(tag);

        await _tagRepository.DidNotReceive().RemoveImageTagAsync(Arg.Any<int>(), Arg.Any<int>());
    }

    #endregion

    #region FormatFileSize Tests

    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(512, "512 B")]
    [InlineData(1023, "1023 B")]
    [InlineData(1024, "1.0 KB")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(1048576, "1.0 MB")]
    [InlineData(2621440, "2.5 MB")]
    [InlineData(1073741824, "1.0 GB")]
    [InlineData(-1, "0 B")]
    public void FormatFileSize_ReturnsExpectedFormat(long bytes, string expected)
    {
        ImagePreviewViewModel.FormatFileSize(bytes).Should().Be(expected);
    }

    #endregion

    #region SetImageList Tests

    [Fact]
    public void SetImageList_SetsNavigationState_FirstIndex()
    {
        var vm = CreateViewModel();
        var images = new List<ImageInfo>
        {
            CreateTestImage(1),
            CreateTestImage(2),
            CreateTestImage(3)
        };

        vm.SetImageList(images, 0);

        vm.CanGoPrevious.Should().BeFalse();
        vm.CanGoNext.Should().BeTrue();
        vm.CurrentIndex.Should().Be(0);
    }

    [Fact]
    public void SetImageList_SetsNavigationState_MiddleIndex()
    {
        var vm = CreateViewModel();
        var images = new List<ImageInfo>
        {
            CreateTestImage(1),
            CreateTestImage(2),
            CreateTestImage(3)
        };

        vm.SetImageList(images, 1);

        vm.CanGoPrevious.Should().BeTrue();
        vm.CanGoNext.Should().BeTrue();
        vm.CurrentIndex.Should().Be(1);
    }

    [Fact]
    public void SetImageList_SetsNavigationState_LastIndex()
    {
        var vm = CreateViewModel();
        var images = new List<ImageInfo>
        {
            CreateTestImage(1),
            CreateTestImage(2),
            CreateTestImage(3)
        };

        vm.SetImageList(images, 2);

        vm.CanGoPrevious.Should().BeTrue();
        vm.CanGoNext.Should().BeFalse();
        vm.CurrentIndex.Should().Be(2);
    }

    [Fact]
    public void SetImageList_SingleImage_BothDisabled()
    {
        var vm = CreateViewModel();
        var images = new List<ImageInfo> { CreateTestImage(1) };

        vm.SetImageList(images, 0);

        vm.CanGoPrevious.Should().BeFalse();
        vm.CanGoNext.Should().BeFalse();
        vm.CurrentIndex.Should().Be(0);
    }

    [Fact]
    public void SetImageList_EmptyList_BothDisabled()
    {
        var vm = CreateViewModel();

        vm.SetImageList(new List<ImageInfo>(), 0);

        vm.CanGoPrevious.Should().BeFalse();
        vm.CanGoNext.Should().BeFalse();
    }

    [Fact]
    public void SetImageList_ClampsNegativeIndex()
    {
        var vm = CreateViewModel();
        var images = new List<ImageInfo>
        {
            CreateTestImage(1),
            CreateTestImage(2)
        };

        vm.SetImageList(images, -5);

        vm.CurrentIndex.Should().Be(0);
    }

    [Fact]
    public void SetImageList_ClampsOverflowIndex()
    {
        var vm = CreateViewModel();
        var images = new List<ImageInfo>
        {
            CreateTestImage(1),
            CreateTestImage(2)
        };

        vm.SetImageList(images, 100);

        vm.CurrentIndex.Should().Be(1);
    }

    [Fact]
    public void SetImageList_NullImages_TreatedAsEmpty()
    {
        var vm = CreateViewModel();

        vm.SetImageList(null!, 0);

        vm.CanGoPrevious.Should().BeFalse();
        vm.CanGoNext.Should().BeFalse();
        vm.ImageList.Should().BeEmpty();
    }

    #endregion

    #region GoNext Command Tests

    [Fact]
    public async Task GoNextCommand_MovesToNextImage()
    {
        var vm = CreateViewModel();
        var images = new List<ImageInfo>
        {
            CreateTestImage(1),
            CreateTestImage(2),
            CreateTestImage(3)
        };
        _tagRepository.GetTagsByImageAsync(Arg.Any<int>()).Returns(new List<Tag>());

        vm.SetImageList(images, 0);

        await vm.GoNextCommand.ExecuteAsync(null);

        vm.CurrentIndex.Should().Be(1);
        vm.CurrentImageId.Should().Be(2);
    }

    [Fact]
    public async Task GoNextCommand_UpdatesNavigationState()
    {
        var vm = CreateViewModel();
        var images = new List<ImageInfo>
        {
            CreateTestImage(1),
            CreateTestImage(2),
            CreateTestImage(3)
        };
        _tagRepository.GetTagsByImageAsync(Arg.Any<int>()).Returns(new List<Tag>());

        vm.SetImageList(images, 0);

        await vm.GoNextCommand.ExecuteAsync(null);

        vm.CanGoPrevious.Should().BeTrue();
        vm.CanGoNext.Should().BeTrue();
    }

    [Fact]
    public async Task GoNextCommand_AtLastImage_DoesNothing()
    {
        var vm = CreateViewModel();
        var images = new List<ImageInfo>
        {
            CreateTestImage(1),
            CreateTestImage(2)
        };
        _tagRepository.GetTagsByImageAsync(Arg.Any<int>()).Returns(new List<Tag>());

        vm.SetImageList(images, 1);

        await vm.GoNextCommand.ExecuteAsync(null);

        vm.CurrentIndex.Should().Be(1);
        vm.CanGoNext.Should().BeFalse();
    }

    [Fact]
    public async Task GoNextCommand_LoadsImageMetadata()
    {
        var vm = CreateViewModel();
        var image1 = CreateTestImage(1);
        image1.FileName = "first.jpg";
        var image2 = CreateTestImage(2);
        image2.FileName = "second.jpg";
        image2.Width = 3840;
        image2.Height = 2160;
        image2.FileSize = 5242880;
        _tagRepository.GetTagsByImageAsync(Arg.Any<int>()).Returns(new List<Tag>());

        vm.SetImageList(new List<ImageInfo> { image1, image2 }, 0);

        await vm.GoNextCommand.ExecuteAsync(null);

        vm.FileName.Should().Be("second.jpg");
        vm.Resolution.Should().Be("3840 x 2160");
        vm.FileSize.Should().Be("5.0 MB");
    }

    #endregion

    #region GoPrevious Command Tests

    [Fact]
    public async Task GoPreviousCommand_MovesToPreviousImage()
    {
        var vm = CreateViewModel();
        var images = new List<ImageInfo>
        {
            CreateTestImage(1),
            CreateTestImage(2),
            CreateTestImage(3)
        };
        _tagRepository.GetTagsByImageAsync(Arg.Any<int>()).Returns(new List<Tag>());

        vm.SetImageList(images, 2);

        await vm.GoPreviousCommand.ExecuteAsync(null);

        vm.CurrentIndex.Should().Be(1);
        vm.CurrentImageId.Should().Be(2);
    }

    [Fact]
    public async Task GoPreviousCommand_UpdatesNavigationState()
    {
        var vm = CreateViewModel();
        var images = new List<ImageInfo>
        {
            CreateTestImage(1),
            CreateTestImage(2),
            CreateTestImage(3)
        };
        _tagRepository.GetTagsByImageAsync(Arg.Any<int>()).Returns(new List<Tag>());

        vm.SetImageList(images, 2);

        await vm.GoPreviousCommand.ExecuteAsync(null);

        vm.CanGoPrevious.Should().BeTrue();
        vm.CanGoNext.Should().BeTrue();
    }

    [Fact]
    public async Task GoPreviousCommand_AtFirstImage_DoesNothing()
    {
        var vm = CreateViewModel();
        var images = new List<ImageInfo>
        {
            CreateTestImage(1),
            CreateTestImage(2)
        };
        _tagRepository.GetTagsByImageAsync(Arg.Any<int>()).Returns(new List<Tag>());

        vm.SetImageList(images, 0);

        await vm.GoPreviousCommand.ExecuteAsync(null);

        vm.CurrentIndex.Should().Be(0);
        vm.CanGoPrevious.Should().BeFalse();
    }

    [Fact]
    public async Task GoPreviousCommand_LoadsImageMetadata()
    {
        var vm = CreateViewModel();
        var image1 = CreateTestImage(1);
        image1.FileName = "first.jpg";
        image1.Width = 800;
        image1.Height = 600;
        image1.FileSize = 102400;
        var image2 = CreateTestImage(2);
        image2.FileName = "second.jpg";
        _tagRepository.GetTagsByImageAsync(Arg.Any<int>()).Returns(new List<Tag>());

        vm.SetImageList(new List<ImageInfo> { image1, image2 }, 1);

        await vm.GoPreviousCommand.ExecuteAsync(null);

        vm.FileName.Should().Be("first.jpg");
        vm.Resolution.Should().Be("800 x 600");
        vm.FileSize.Should().Be("100.0 KB");
    }

    #endregion

    #region Close Command Resets Navigation Tests

    [Fact]
    public void CloseCommand_ResetsNavigationState()
    {
        var vm = CreateViewModel();
        var images = new List<ImageInfo>
        {
            CreateTestImage(1),
            CreateTestImage(2),
            CreateTestImage(3)
        };

        vm.SetImageList(images, 1);
        vm.CanGoNext.Should().BeTrue();
        vm.CanGoPrevious.Should().BeTrue();

        vm.CloseCommand.Execute(null);

        vm.CanGoNext.Should().BeFalse();
        vm.CanGoPrevious.Should().BeFalse();
        vm.ImageList.Should().BeEmpty();
        vm.CurrentIndex.Should().Be(0);
    }

    #endregion
}
