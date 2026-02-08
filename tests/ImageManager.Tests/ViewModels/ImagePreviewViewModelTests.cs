using System.Collections.ObjectModel;
using FluentAssertions;
using ImageManager.Data;
using ImageManager.Models;
using ImageManager.ViewModels;
using NSubstitute;

namespace ImageManager.Tests.ViewModels;

public class ImagePreviewViewModelTests
{
    private readonly ITagRepository _tagRepository;

    public ImagePreviewViewModelTests()
    {
        _tagRepository = Substitute.For<ITagRepository>();
    }

    private ImagePreviewViewModel CreateViewModel()
    {
        return new ImagePreviewViewModel(_tagRepository);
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
    public void ParameterlessConstructor_InitializesDefaults()
    {
        var vm = new ImagePreviewViewModel();

        vm.FileName.Should().BeEmpty();
        vm.Resolution.Should().BeEmpty();
        vm.FileSize.Should().BeEmpty();
        vm.PreviewImage.Should().BeNull();
        vm.ImageTags.Should().NotBeNull().And.BeEmpty();
    }

    [Fact]
    public void DIConstructor_InitializesDefaults()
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

    #region ParameterlessConstructor Backward Compatibility

    [Fact]
    public async Task ParameterlessConstructor_AddTagDoesNotThrow()
    {
        var vm = new ImagePreviewViewModel();

        // Should not throw even without tag repository
        var act = async () => await vm.AddTagCommand.ExecuteAsync("test");

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task ParameterlessConstructor_RemoveTagDoesNotThrow()
    {
        var vm = new ImagePreviewViewModel();
        var tag = new Tag { Id = 1, Name = "test" };

        var act = async () => await vm.RemoveTagCommand.ExecuteAsync(tag);

        await act.Should().NotThrowAsync();
    }

    #endregion
}
