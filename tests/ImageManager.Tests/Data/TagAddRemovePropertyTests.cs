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
/// **Feature: image-manager, Property 10: 标签添加持久化 &amp; Property 11: 标签移除保留标签**
/// **Validates: Requirements 5.1, 5.2, 5.5**
///
/// Property 10: For any image and tag name, after adding a tag, the tag should exist
/// in the database and the ImageTag association should exist.
///
/// Property 11: For any image and associated tag, after removing the tag association,
/// the ImageTag record should be deleted but the Tag record itself should still exist
/// in the database (even if no images are associated with it).
/// </summary>
public class TagAddRemovePropertyTests
{
    /// <summary>
    /// Creates a fresh in-memory SQLite context with repositories for each test iteration.
    /// </summary>
    private static (AppDbContext context, TagRepository tagRepo, ImageRepository imageRepo) CreateInMemoryDb()
    {
        var factory = new TestDbContextFactory();
        var context = factory.CreateContextForSeeding();
        var tagRepo = new TagRepository(factory);
        var imageRepo = new ImageRepository(factory);
        return (context, tagRepo, imageRepo);
    }

    /// <summary>
    /// Input record for the tag add property test: a tag name and an image.
    /// </summary>
    public record TagAddInput(string TagName, ImageInfo Image);

    /// <summary>
    /// Custom Arbitrary that generates valid inputs for the tag add property test.
    /// Generates a non-empty tag name and a valid ImageInfo.
    /// </summary>
    public static Arbitrary<TagAddInput> TagAddInputArbitrary()
    {
        var gen = from tagName in ArbMap.Default.GeneratorFor<NonEmptyString>()
                  from fileName in ArbMap.Default.GeneratorFor<NonEmptyString>()
                  from filePath in ArbMap.Default.GeneratorFor<NonEmptyString>()
                  from storagePath in ArbMap.Default.GeneratorFor<NonEmptyString>()
                  from fileSize in Gen.Choose(1, int.MaxValue).Select(x => (long)x)
                  from width in Gen.Choose(1, 10000)
                  from height in Gen.Choose(1, 10000)
                  from fileHash in ArbMap.Default.GeneratorFor<NonEmptyString>()
                  from dayOffset in Gen.Choose(0, 3650)
                  from secondOffset in Gen.Choose(0, 86399)
                  select new TagAddInput(
                      tagName.Get,
                      new ImageInfo
                      {
                          FileName = fileName.Get,
                          FilePath = filePath.Get,
                          StoragePath = storagePath.Get,
                          FileSize = fileSize,
                          Width = width,
                          Height = height,
                          FileHash = fileHash.Get,
                          ImportedAt = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                              .AddDays(dayOffset)
                              .AddSeconds(secondOffset),
                          CategoryId = null,
                          Category = null,
                          ImageTags = new List<ImageTag>()
                      });

        return gen.ToArbitrary();
    }

    /// <summary>
    /// **Property 10: 标签添加持久化**
    /// **Validates: Requirements 5.1**
    ///
    /// For any image and tag name, after adding a tag, the tag should exist
    /// in the database and the ImageTag association should exist.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(TagAddRemovePropertyTests) })]
    public void TagAdd_ShouldPersistTagAndAssociation(TagAddInput input)
    {
        var (context, tagRepo, imageRepo) = CreateInMemoryDb();

        try
        {
            // Arrange: Create an image in the database
            var image = new ImageInfo
            {
                FileName = input.Image.FileName,
                FilePath = input.Image.FilePath,
                StoragePath = input.Image.StoragePath,
                FileSize = input.Image.FileSize,
                Width = input.Image.Width,
                Height = input.Image.Height,
                FileHash = input.Image.FileHash,
                ImportedAt = input.Image.ImportedAt,
                CategoryId = null,
                ImageTags = new List<ImageTag>()
            };
            var savedImage = imageRepo.AddAsync(image).GetAwaiter().GetResult();

            // Act: Create or get the tag, then add the image-tag association
            var tag = tagRepo.GetOrCreateAsync(input.TagName).GetAwaiter().GetResult();
            tagRepo.AddImageTagAsync(savedImage.Id, tag.Id).GetAwaiter().GetResult();

            // Assert 1: The tag should exist in the database
            var allTags = tagRepo.GetAllAsync().GetAwaiter().GetResult();
            allTags.Should().Contain(t => t.Id == tag.Id,
                "the tag should exist in the database after adding");
            allTags.Single(t => t.Id == tag.Id).Name
                .Should().Be(input.TagName, "the tag name should match the input tag name");

            // Assert 2: The ImageTag association should exist in the database
            var imageTagExists = context.ImageTags
                .Any(it => it.ImageId == savedImage.Id && it.TagId == tag.Id);
            imageTagExists.Should().BeTrue(
                "the ImageTag association should exist after adding the tag to the image");

            // Assert 3: GetTagsByImageAsync should return the tag
            var imageTags = tagRepo.GetTagsByImageAsync(savedImage.Id).GetAwaiter().GetResult();
            imageTags.Should().ContainSingle(t => t.Id == tag.Id,
                "GetTagsByImageAsync should return the associated tag");
        }
        finally
        {
            context.Database.CloseConnection();
            context.Dispose();
        }
    }

    /// <summary>
    /// **Property 11: 标签移除保留标签**
    /// **Validates: Requirements 5.2, 5.5**
    ///
    /// For any image and associated tag, after removing the tag association,
    /// the ImageTag record should be deleted but the Tag record itself should
    /// still exist in the database (even if no images are associated with it).
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(TagAddRemovePropertyTests) })]
    public void TagRemove_ShouldDeleteAssociationButRetainTag(TagAddInput input)
    {
        var (context, tagRepo, imageRepo) = CreateInMemoryDb();

        try
        {
            // Arrange: Create an image in the database
            var image = new ImageInfo
            {
                FileName = input.Image.FileName,
                FilePath = input.Image.FilePath,
                StoragePath = input.Image.StoragePath,
                FileSize = input.Image.FileSize,
                Width = input.Image.Width,
                Height = input.Image.Height,
                FileHash = input.Image.FileHash,
                ImportedAt = input.Image.ImportedAt,
                CategoryId = null,
                ImageTags = new List<ImageTag>()
            };
            var savedImage = imageRepo.AddAsync(image).GetAwaiter().GetResult();

            // Arrange: Create the tag and add the association
            var tag = tagRepo.GetOrCreateAsync(input.TagName).GetAwaiter().GetResult();
            tagRepo.AddImageTagAsync(savedImage.Id, tag.Id).GetAwaiter().GetResult();

            // Verify precondition: the association exists
            var associationExists = context.ImageTags
                .Any(it => it.ImageId == savedImage.Id && it.TagId == tag.Id);
            associationExists.Should().BeTrue("precondition: the ImageTag association should exist before removal");

            // Act: Remove the image-tag association
            tagRepo.RemoveImageTagAsync(savedImage.Id, tag.Id).GetAwaiter().GetResult();

            // Assert 1: The ImageTag association should be deleted
            var associationAfterRemoval = context.ImageTags
                .Any(it => it.ImageId == savedImage.Id && it.TagId == tag.Id);
            associationAfterRemoval.Should().BeFalse(
                "the ImageTag association should be deleted after removal");

            // Assert 2: The Tag record itself should still exist in the database
            var allTags = tagRepo.GetAllAsync().GetAwaiter().GetResult();
            allTags.Should().Contain(t => t.Id == tag.Id,
                "the Tag record should still exist in the database after removing the association");
            allTags.Single(t => t.Id == tag.Id).Name
                .Should().Be(input.TagName, "the tag name should be preserved");

            // Assert 3: GetTagsByImageAsync should return empty (no tags associated with the image)
            var imageTags = tagRepo.GetTagsByImageAsync(savedImage.Id).GetAwaiter().GetResult();
            imageTags.Should().BeEmpty(
                "the image should have no associated tags after removal");

            // Assert 4: The tag should still exist even though no images are associated with it
            // This validates Requirement 5.5: tags without associations are preserved
            var tagStillExists = context.Tags.Any(t => t.Id == tag.Id);
            tagStillExists.Should().BeTrue(
                "the tag should be preserved even when no images are associated with it (Requirement 5.5)");
        }
        finally
        {
            context.Database.CloseConnection();
            context.Dispose();
        }
    }
}
