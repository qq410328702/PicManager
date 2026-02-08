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
/// **Feature: image-manager, Property 9: 删除分类保留图片**
/// **Validates: Requirements 4.3**
///
/// For any category that contains images, after deleting that category,
/// the category should no longer exist in the database, but all images
/// that belonged to it should still exist (with CategoryId set to null).
/// </summary>
public class CategoryDeleteRetainsImagesPropertyTests
{
    /// <summary>
    /// Creates a fresh in-memory SQLite context with repositories for each test iteration.
    /// </summary>
    private static (AppDbContext context, CategoryRepository categoryRepo, ImageRepository imageRepo) CreateInMemoryDb()
    {
        var factory = new TestDbContextFactory();
        var context = factory.CreateContextForSeeding();
        var categoryRepo = new CategoryRepository(factory);
        var imageRepo = new ImageRepository(factory);
        return (context, categoryRepo, imageRepo);
    }

    /// <summary>
    /// Input record for the property test: a category name and a non-empty list of images.
    /// </summary>
    public record CategoryDeleteInput(string CategoryName, List<ImageInfo> Images);

    /// <summary>
    /// Custom Arbitrary that generates valid inputs for the category delete property test.
    /// Generates a non-empty category name and 1-5 valid ImageInfo objects with unique file hashes.
    /// </summary>
    public static Arbitrary<CategoryDeleteInput> CategoryDeleteInputArbitrary()
    {
        var imageGen = from fileName in ArbMap.Default.GeneratorFor<NonEmptyString>()
                       from filePath in ArbMap.Default.GeneratorFor<NonEmptyString>()
                       from storagePath in ArbMap.Default.GeneratorFor<NonEmptyString>()
                       from fileSize in Gen.Choose(1, int.MaxValue).Select(x => (long)x)
                       from width in Gen.Choose(1, 10000)
                       from height in Gen.Choose(1, 10000)
                       from fileHash in ArbMap.Default.GeneratorFor<NonEmptyString>()
                       from dayOffset in Gen.Choose(0, 3650)
                       from secondOffset in Gen.Choose(0, 86399)
                       select new ImageInfo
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
                       };

        var gen = from categoryName in ArbMap.Default.GeneratorFor<NonEmptyString>()
                  from imageCount in Gen.Choose(1, 5)
                  from images in imageGen.ListOf(imageCount)
                  select new CategoryDeleteInput(categoryName.Get, images.ToList());

        return gen.ToArbitrary();
    }

    /// <summary>
    /// **Property 9: 删除分类保留图片**
    /// **Validates: Requirements 4.3**
    ///
    /// For any category that contains images, after deleting that category,
    /// the category should no longer exist in the database, but all images
    /// that belonged to it should still exist (with CategoryId set to null).
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(CategoryDeleteRetainsImagesPropertyTests) })]
    public void DeleteCategory_ShouldRemoveCategoryButRetainAllImages(CategoryDeleteInput input)
    {
        var (context, categoryRepo, imageRepo) = CreateInMemoryDb();

        try
        {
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
            foreach (var img in input.Images)
            {
                var toSave = new ImageInfo
                {
                    FileName = img.FileName,
                    FilePath = img.FilePath,
                    StoragePath = img.StoragePath,
                    FileSize = img.FileSize,
                    Width = img.Width,
                    Height = img.Height,
                    FileHash = img.FileHash,
                    ImportedAt = img.ImportedAt,
                    CategoryId = categoryId
                };
                var saved = imageRepo.AddAsync(toSave).GetAwaiter().GetResult();
                savedImageIds.Add(saved.Id);
            }

            // Verify precondition: images are assigned to the category
            var imagesBeforeDelete = imageRepo.GetByCategoryAsync(categoryId).GetAwaiter().GetResult();
            imagesBeforeDelete.Should().HaveCount(input.Images.Count,
                "all images should be assigned to the category before deletion");

            // --- Act: Delete the category ---
            categoryRepo.DeleteAsync(categoryId).GetAwaiter().GetResult();

            // --- Assert 1: Category should no longer exist ---
            var allCategories = categoryRepo.GetAllAsync().GetAwaiter().GetResult();
            allCategories.Should().NotContain(c => c.Id == categoryId,
                "the deleted category should no longer exist in the database");

            // --- Assert 2: All images should still exist ---
            var allImages = imageRepo.GetAllAsync().GetAwaiter().GetResult();
            foreach (var imageId in savedImageIds)
            {
                allImages.Should().Contain(i => i.Id == imageId,
                    $"image with Id {imageId} should still exist after category deletion");
            }

            // --- Assert 3: All images should have CategoryId set to null ---
            var retainedImages = allImages.Where(i => savedImageIds.Contains(i.Id)).ToList();
            retainedImages.Should().HaveCount(savedImageIds.Count,
                "all originally assigned images should be retained");
            retainedImages.Should().AllSatisfy(img =>
            {
                img.CategoryId.Should().BeNull(
                    $"image '{img.FileName}' (Id={img.Id}) should have CategoryId set to null after category deletion");
            });
        }
        finally
        {
            context.Database.CloseConnection();
            context.Dispose();
        }
    }
}
