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
/// **Feature: image-manager-optimizations, Property 11: 分类删除级联正确性**
/// **Validates: Requirements 8.1, 8.3**
///
/// For any category with images, after deleting the category:
/// 1. The category record should no longer exist in the database
/// 2. All images that belonged to the category should still exist (not deleted)
/// 3. Those images' CategoryId should be null
/// 4. No foreign key constraints violated
/// </summary>
public class CategoryDeleteCascadePropertyTests
{
    /// <summary>
    /// Input record for the property test: a category name and a list of image descriptors.
    /// </summary>
    public record CategoryDeleteCascadeInput(string CategoryName, List<ImageDescriptor> Images);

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
    /// Custom Arbitrary that generates valid inputs for the category delete cascade property test.
    /// Generates a non-empty category name and 1-10 valid image descriptors with unique file hashes.
    /// </summary>
    public static Arbitrary<CategoryDeleteCascadeInput> CategoryDeleteCascadeInputArbitrary()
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
            from categoryName in ArbMap.Default.GeneratorFor<NonEmptyString>()
            from imageCount in Gen.Choose(1, 10)
            from images in imageDescriptorGen.ListOf(imageCount)
            select new CategoryDeleteCascadeInput(categoryName.Get, images.ToList());

        return gen.ToArbitrary();
    }

    /// <summary>
    /// **Feature: image-manager-optimizations, Property 11: 分类删除级联正确性**
    /// **Validates: Requirements 8.1, 8.3**
    ///
    /// For any category with images, after deleting the category:
    /// 1. The category record should no longer exist in the database
    /// 2. All images that belonged to the category should still exist (not deleted)
    /// 3. Those images' CategoryId should be null
    /// 4. No foreign key constraints violated
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(CategoryDeleteCascadePropertyTests) })]
    public void DeleteCategory_ShouldCascadeCorrectly_CategoryRemovedAndImagesRetainedWithNullCategoryId(
        CategoryDeleteCascadeInput input)
    {
        using var factory = new TestDbContextFactory();
        var context = factory.CreateContextForSeeding();
        var categoryRepo = new CategoryRepository(factory);

        // --- Arrange: Create a category ---
        var category = new Category
        {
            Name = input.CategoryName,
            CreatedAt = DateTime.UtcNow
        };
        var createdCategory = categoryRepo.AddAsync(category).GetAwaiter().GetResult();
        var categoryId = createdCategory.Id;

        // --- Arrange: Add images assigned to this category ---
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
                ImportedAt = desc.ImportedAt,
                CategoryId = categoryId
            };
            context.Images.Add(image);
            context.SaveChanges();
            savedImageIds.Add(image.Id);
        }

        // Verify precondition: all images are assigned to the category
        var imagesBeforeDelete = context.Images
            .Where(i => i.CategoryId == categoryId)
            .ToList();
        imagesBeforeDelete.Should().HaveCount(input.Images.Count,
            "all images should be assigned to the category before deletion");

        // --- Act: Delete the category ---
        // This should not throw any foreign key constraint violations
        var deleteAction = () => categoryRepo.DeleteAsync(categoryId).GetAwaiter().GetResult();
        deleteAction.Should().NotThrow("deleting a category with images should not violate foreign key constraints");

        // --- Assert 1: The category record should no longer exist in the database ---
        var deletedCategory = context.Categories.Find(categoryId);
        deletedCategory.Should().BeNull(
            "the category should be removed from the database after deletion");

        // --- Assert 2: All images that belonged to the category should still exist ---
        foreach (var imageId in savedImageIds)
        {
            var image = context.Images.Find(imageId);
            image.Should().NotBeNull(
                $"image with Id {imageId} should still exist after category deletion");
        }

        // --- Assert 3: Those images' CategoryId should be null ---
        var retainedImages = context.Images
            .Where(i => savedImageIds.Contains(i.Id))
            .ToList();
        retainedImages.Should().HaveCount(savedImageIds.Count,
            "all originally assigned images should be retained");
        retainedImages.Should().AllSatisfy(img =>
        {
            img.CategoryId.Should().BeNull(
                $"image '{img.FileName}' (Id={img.Id}) should have CategoryId set to null after category deletion");
        });

        // --- Assert 4: No foreign key constraints violated ---
        // If we got here without exceptions, FK constraints are intact.
        // Additionally verify we can still query the database without errors.
        var allImagesAction = () => context.Images.ToList();
        allImagesAction.Should().NotThrow(
            "querying images after category deletion should not cause any foreign key errors");
    }
}
