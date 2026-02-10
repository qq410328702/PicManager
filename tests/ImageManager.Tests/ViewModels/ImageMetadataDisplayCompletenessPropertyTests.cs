using FluentAssertions;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using ImageManager.Data;
using ImageManager.Models;
using ImageManager.Services;
using ImageManager.ViewModels;
using NSubstitute;

namespace ImageManager.Tests.ViewModels;

/// <summary>
/// **Feature: image-manager, Property 2: 图片元数据展示完整性**
/// **Validates: Requirements 1.4, 2.3**
///
/// For any ImageInfo object, when mapped to the display layer,
/// ThumbnailItem should contain a non-empty FileName, and
/// ImagePreviewViewModel should contain the correct filename,
/// resolution (Width x Height), and file size.
/// </summary>
public class ImageMetadataDisplayCompletenessPropertyTests
{
    /// <summary>
    /// Represents a generated ImageInfo for property testing.
    /// All fields are constrained to valid, non-empty values.
    /// </summary>
    public record ImageData(
        int Id,
        string FileName,
        string FilePath,
        string StoragePath,
        long FileSize,
        int Width,
        int Height,
        string FileHash);

    /// <summary>
    /// FsCheck Arbitrary for generating random ImageData with non-empty file names
    /// and valid dimensions/sizes.
    /// </summary>
    public static Arbitrary<ImageData> ImageDataArbitrary()
    {
        var charGen = Gen.Elements(
            'a', 'b', 'c', 'd', 'e', 'f', 'g', 'h', 'i', 'j',
            'k', 'l', 'm', 'n', 'o', 'p', 'q', 'r', 's', 't',
            'u', 'v', 'w', 'x', 'y', 'z', '0', '1', '2', '3',
            '4', '5', '6', '7', '8', '9', '_', '-');

        var gen =
            from suffix in Gen.Elements(".jpg", ".png", ".bmp", ".gif", ".webp", ".tiff")
            from nameLength in Gen.Choose(1, 50)
            from nameChars in charGen.ListOf(nameLength)
            from fileSize in Gen.Choose(1, 10_000_000).Select(x => (long)x)
            from width in Gen.Choose(1, 8000)
            from height in Gen.Choose(1, 8000)
            let uid = Guid.NewGuid().ToString("N")
            let fileName = new string(nameChars.ToArray()) + suffix
            select new ImageData(
                1,
                fileName,
                $"/images/{fileName}",
                $"/storage/{fileName}",
                fileSize,
                width,
                height,
                $"hash_{uid}");

        return gen.ToArbitrary();
    }

    /// <summary>
    /// Converts generated ImageData to an ImageInfo model object.
    /// </summary>
    private static ImageInfo ToImageInfo(ImageData data)
    {
        return new ImageInfo
        {
            Id = data.Id,
            FileName = data.FileName,
            FilePath = data.FilePath,
            StoragePath = data.StoragePath,
            FileSize = data.FileSize,
            Width = data.Width,
            Height = data.Height,
            FileHash = data.FileHash,
            ImportedAt = DateTime.UtcNow
        };
    }

    /// <summary>
    /// **Property 2: 图片元数据展示完整性 — ThumbnailItem FileName completeness**
    /// **Validates: Requirements 1.4**
    ///
    /// For any ImageInfo with a non-empty FileName, when mapped via
    /// ThumbnailGridViewModel.UpdateImages, the resulting ThumbnailItem
    /// should have a non-empty FileName matching the original ImageInfo.FileName.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(ImageMetadataDisplayCompletenessPropertyTests) })]
    public void ThumbnailItem_ShouldContainNonEmptyFileName_MatchingImageInfo(ImageData imageData)
    {
        // Arrange
        var thumbnailService = Substitute.For<IThumbnailService>();
        var vm = new ThumbnailGridViewModel(
            thumbnailService,
            Substitute.For<IDialogService>(),
            Substitute.For<IImageRepository>(),
            Substitute.For<ISearchService>(),
            Substitute.For<ICategoryRepository>(),
            Substitute.For<ITagRepository>());
        var imageInfo = ToImageInfo(imageData);

        // Act
        vm.UpdateImages(new[] { imageInfo });

        // Assert — ThumbnailItem should have a non-empty FileName matching the source
        vm.Items.Should().ContainSingle();
        var item = vm.Items.First();
        item.FileName.Should().NotBeNullOrEmpty(
            "ThumbnailItem FileName should be non-empty (Requirement 1.4)");
        item.FileName.Should().Be(imageData.FileName,
            "ThumbnailItem FileName should match the original ImageInfo.FileName");
    }

    /// <summary>
    /// **Property 2: 图片元数据展示完整性 — ImagePreviewViewModel metadata correctness**
    /// **Validates: Requirements 2.3**
    ///
    /// For any ImageInfo, when loaded into ImagePreviewViewModel via LoadImageAsync,
    /// the ViewModel should display the correct filename, resolution (Width x Height),
    /// and file size.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(ImageMetadataDisplayCompletenessPropertyTests) })]
    public void ImagePreviewViewModel_ShouldDisplayCorrectMetadata(ImageData imageData)
    {
        // Arrange
        var tagRepository = Substitute.For<ITagRepository>();
        tagRepository.GetTagsByImageAsync(Arg.Any<int>())
            .Returns(Task.FromResult(new List<Tag>()));

        var imageRepository = Substitute.For<IImageRepository>();
        var categoryRepository = Substitute.For<ICategoryRepository>();
        categoryRepository.GetAllAsync().Returns(new List<Category>());
        var dialogService = Substitute.For<IDialogService>();
        var vm = new ImagePreviewViewModel(tagRepository, imageRepository, categoryRepository, dialogService, Substitute.For<ISearchService>());
        var imageInfo = ToImageInfo(imageData);

        // Act — LoadImageAsync sets metadata properties; we await it synchronously
        // Note: The preview image loading will fail (no real file), but metadata is set before that
        vm.LoadImageAsync(imageInfo).GetAwaiter().GetResult();

        // Assert — FileName should match
        vm.FileName.Should().NotBeNullOrEmpty(
            "ImagePreviewViewModel FileName should be non-empty (Requirement 2.3)");
        vm.FileName.Should().Be(imageData.FileName,
            "ImagePreviewViewModel FileName should match the original ImageInfo.FileName");

        // Assert — Resolution should be "Width x Height"
        var expectedResolution = $"{imageData.Width} x {imageData.Height}";
        vm.Resolution.Should().Be(expectedResolution,
            $"ImagePreviewViewModel Resolution should be '{expectedResolution}' (Requirement 2.3)");

        // Assert — FileSize should be the formatted version of the original file size
        var expectedFileSize = ImagePreviewViewModel.FormatFileSize(imageData.FileSize);
        vm.FileSize.Should().Be(expectedFileSize,
            "ImagePreviewViewModel FileSize should match the formatted file size (Requirement 2.3)");
        vm.FileSize.Should().NotBeNullOrEmpty(
            "ImagePreviewViewModel FileSize should be non-empty");
    }

    /// <summary>
    /// **Property 2: 图片元数据展示完整性 — Combined ThumbnailItem and Preview consistency**
    /// **Validates: Requirements 1.4, 2.3**
    ///
    /// For any ImageInfo, the FileName displayed in ThumbnailItem and
    /// ImagePreviewViewModel should be consistent (both derived from the same source).
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(ImageMetadataDisplayCompletenessPropertyTests) })]
    public void ThumbnailAndPreview_ShouldShowConsistentFileName(ImageData imageData)
    {
        // Arrange
        var thumbnailService = Substitute.For<IThumbnailService>();
        var gridVm = new ThumbnailGridViewModel(
            thumbnailService,
            Substitute.For<IDialogService>(),
            Substitute.For<IImageRepository>(),
            Substitute.For<ISearchService>(),
            Substitute.For<ICategoryRepository>(),
            Substitute.For<ITagRepository>());

        var tagRepository = Substitute.For<ITagRepository>();
        tagRepository.GetTagsByImageAsync(Arg.Any<int>())
            .Returns(Task.FromResult(new List<Tag>()));
        var categoryRepository = Substitute.For<ICategoryRepository>();
        categoryRepository.GetAllAsync().Returns(new List<Category>());
        var previewVm = new ImagePreviewViewModel(
            tagRepository,
            Substitute.For<IImageRepository>(),
            categoryRepository,
            Substitute.For<IDialogService>(),
            Substitute.For<ISearchService>());

        var imageInfo = ToImageInfo(imageData);

        // Act
        gridVm.UpdateImages(new[] { imageInfo });
        previewVm.LoadImageAsync(imageInfo).GetAwaiter().GetResult();

        // Assert — Both should show the same FileName
        var thumbnailFileName = gridVm.Items.First().FileName;
        thumbnailFileName.Should().Be(previewVm.FileName,
            "ThumbnailItem and ImagePreviewViewModel should display the same FileName for the same ImageInfo");
    }
}
