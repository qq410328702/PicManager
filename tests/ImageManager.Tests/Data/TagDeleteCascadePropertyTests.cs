using FluentAssertions;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using ImageManager.Data;
using ImageManager.Models;
using ImageManager.Tests;
using Microsoft.EntityFrameworkCore;

namespace ImageManager.Tests.Data;

/// <summary>
/// **Feature: image-manager-optimizations, Property 12: 标签删除级联正确性**
/// **Validates: Requirements 8.2, 8.3**
///
/// For any tag associated with images, after deleting the tag:
/// 1. The tag record should no longer exist in the database
/// 2. All associated ImageTag records should be deleted
/// 3. The original images should still exist (not deleted)
/// 4. No foreign key constraints violated
/// </summary>
public class TagDeleteCascadePropertyTests
{
    /// <summary>
    /// Input record for the property test: a tag name and a list of image descriptors.
    /// </summary>
    public record TagDeleteCascadeInput(string TagName, List<ImageDescriptor> Images);

    /// <summary>
    /// Lightweight descriptor for generating image data without EF tracking concerns.
    /// </summary>
    public record ImageDescriptor(
        string FileName,
        string FilePath,
        string StoragePath,
        long FileSize,
        int Width,
        int Height,
        string FileHash,
        DateTime ImportedAt
    );

    /// <summary>
    /// Custom Arbitrary that generates valid inputs for the tag delete cascade property test.
    /// Generates a non-empty tag name and 1-10 valid image descriptors with unique file hashes.
    /// </summary>
    public static Arbitrary<TagDeleteCascadeInput> TagDeleteCascadeInputArbitrary()
    {
        var imageDescriptorGen =
            from index in Gen.Choose(0, 999999)
            from fileSize in Gen.Choose(1, 10_000_000).Select(x => (long)x)
            from width in Gen.Choose(1, 10000)
            from height in Gen.Choose(1, 10000)
            from dayOffset in Gen.Choose(0, 3650)
            from secondOffset in Gen.Choose(0, 86399)
            select new ImageDescriptor(
                FileName: $"img_{index}.jpg",
                FilePath: $"/original/img_{index}.jpg",
                StoragePath: $"/storage/img_{index}.jpg",
                FileSize: fileSize,
                Width: width,
                Height: height,
                FileHash: $"hash_{index}_{Guid.NewGuid():N}",
                ImportedAt: new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                    .AddDays(dayOffset)
                    .AddSeconds(secondOffset)
            );

        var gen =
            from tagName in ArbMap.Default.GeneratorFor<NonEmptyString>()
            from imageCount in Gen.Choose(1, 10)
            from images in imageDescriptorGen.ListOf(imageCount)
            select new TagDeleteCascadeInput(tagName.Get, images.ToList());

        return gen.ToArbitrary();
    }

    /// <summary>
    /// **Feature: image-manager-optimizations, Property 12: 标签删除级联正确性**
    /// **Validates: Requirements 8.2, 8.3**
    ///
    /// For any tag associated with images, after deleting the tag:
    /// 1. The tag record should no longer exist in the database
    /// 2. All associated ImageTag records should be deleted
    /// 3. The original images should still exist (not deleted)
    /// 4. No foreign key constraints violated
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(TagDeleteCascadePropertyTests) })]
    public void DeleteTag_ShouldCascadeCorrectly_TagAndImageTagsRemovedAndImagesRetained(
        TagDeleteCascadeInput input)
    {
        using var factory = new TestDbContextFactory();
        var context = factory.CreateContextForSeeding();
        var tagRepo = new TagRepository(factory);

        // --- Arrange: Create a tag ---
        var tag = new Tag
        {
            Name = input.TagName,
            CreatedAt = DateTime.UtcNow
        };
        context.Tags.Add(tag);
        context.SaveChanges();
        var tagId = tag.Id;

        // --- Arrange: Add images and associate them with the tag via ImageTag ---
        var savedImageIds = new List<int>();
        foreach (var desc in input.Images)
        {
            var image = new ImageInfo
            {
                FileName = desc.FileName,
                FilePath = desc.FilePath,
                StoragePath = desc.StoragePath,
                FileSize = desc.FileSize,
                Width = desc.Width,
                Height = desc.Height,
                FileHash = desc.FileHash,
                ImportedAt = desc.ImportedAt
            };
            context.Images.Add(image);
            context.SaveChanges();
            savedImageIds.Add(image.Id);

            // Create the ImageTag association
            var imageTag = new ImageTag
            {
                ImageId = image.Id,
                TagId = tagId
            };
            context.ImageTags.Add(imageTag);
            context.SaveChanges();
        }

        // Verify precondition: all ImageTag associations exist
        var imageTagsBeforeDelete = context.ImageTags
            .Where(it => it.TagId == tagId)
            .ToList();
        imageTagsBeforeDelete.Should().HaveCount(input.Images.Count,
            "all images should be associated with the tag before deletion");

        // --- Act: Delete the tag ---
        // This should not throw any foreign key constraint violations
        var deleteAction = () => tagRepo.DeleteAsync(tagId).GetAwaiter().GetResult();
        deleteAction.Should().NotThrow("deleting a tag with associated images should not violate foreign key constraints");

        // --- Assert 1: The tag record should no longer exist in the database ---
        var deletedTag = context.Tags.Find(tagId);
        deletedTag.Should().BeNull(
            "the tag should be removed from the database after deletion");

        // --- Assert 2: All associated ImageTag records should be deleted ---
        var remainingImageTags = context.ImageTags
            .Where(it => it.TagId == tagId)
            .ToList();
        remainingImageTags.Should().BeEmpty(
            "all ImageTag associations for the deleted tag should be removed");

        // --- Assert 3: The original images should still exist (not deleted) ---
        foreach (var imageId in savedImageIds)
        {
            var image = context.Images.Find(imageId);
            image.Should().NotBeNull(
                $"image with Id {imageId} should still exist after tag deletion");
        }

        // Verify the total count of retained images matches
        var retainedImages = context.Images
            .Where(i => savedImageIds.Contains(i.Id))
            .ToList();
        retainedImages.Should().HaveCount(savedImageIds.Count,
            "all originally associated images should be retained after tag deletion");

        // --- Assert 4: No foreign key constraints violated ---
        // If we got here without exceptions, FK constraints are intact.
        // Additionally verify we can still query the database without errors.
        var allImagesAction = () => context.Images.ToList();
        allImagesAction.Should().NotThrow(
            "querying images after tag deletion should not cause any foreign key errors");

        var allTagsAction = () => context.Tags.ToList();
        allTagsAction.Should().NotThrow(
            "querying tags after tag deletion should not cause any foreign key errors");
    }
}
