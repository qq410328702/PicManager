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
/// **Feature: image-manager, Property 8: 分类 CRUD 持久化**
/// **Validates: Requirements 4.1, 4.2, 4.5**
///
/// For any category name, after creating a category it should exist in the database;
/// after renaming, the name should be updated; after assigning an image to a category,
/// the image's CategoryId should equal the target category's Id.
/// </summary>
public class CategoryCrudPropertyTests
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
    /// Input record for the property test: two distinct category names and an image.
    /// </summary>
    public record CategoryCrudInput(string OriginalName, string RenamedName, ImageInfo Image);

    /// <summary>
    /// Custom Arbitrary that generates valid inputs for the category CRUD property test.
    /// Generates two distinct non-empty category names and a valid ImageInfo.
    /// </summary>
    public static Arbitrary<CategoryCrudInput> CategoryCrudInputArbitrary()
    {
        var gen = from originalName in ArbMap.Default.GeneratorFor<NonEmptyString>()
                  from renamedName in ArbMap.Default.GeneratorFor<NonEmptyString>()
                  where originalName.Get != renamedName.Get
                  from fileName in ArbMap.Default.GeneratorFor<NonEmptyString>()
                  from filePath in ArbMap.Default.GeneratorFor<NonEmptyString>()
                  from storagePath in ArbMap.Default.GeneratorFor<NonEmptyString>()
                  from fileSize in Gen.Choose(1, int.MaxValue).Select(x => (long)x)
                  from width in Gen.Choose(1, 10000)
                  from height in Gen.Choose(1, 10000)
                  from fileHash in ArbMap.Default.GeneratorFor<NonEmptyString>()
                  from dayOffset in Gen.Choose(0, 3650)
                  from secondOffset in Gen.Choose(0, 86399)
                  select new CategoryCrudInput(
                      originalName.Get,
                      renamedName.Get,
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
    /// **Property 8: 分类 CRUD 持久化**
    /// **Validates: Requirements 4.1, 4.2, 4.5**
    ///
    /// For any category name, after creating a category it should exist in the database;
    /// after renaming, the name should be updated; after assigning an image to a category,
    /// the image's CategoryId should equal the target category's Id.
    /// </summary>
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(CategoryCrudPropertyTests) })]
    public void CategoryCrud_ShouldPersistCreateRenameAndAssign(CategoryCrudInput input)
    {
        var (context, categoryRepo, imageRepo) = CreateInMemoryDb();

        try
        {
            // --- Part 1: Create category (Requirement 4.1) ---
            var category = new Category
            {
                Name = input.OriginalName,
                CreatedAt = DateTime.UtcNow
            };

            var created = categoryRepo.AddAsync(category).GetAwaiter().GetResult();

            // Verify: category should exist in the database with the correct name
            created.Id.Should().BeGreaterThan(0, "created category should have an auto-generated Id");

            var allCategories = categoryRepo.GetAllAsync().GetAwaiter().GetResult();
            allCategories.Should().ContainSingle(c => c.Id == created.Id,
                "the created category should exist in the database");
            allCategories.Single(c => c.Id == created.Id).Name
                .Should().Be(input.OriginalName, "the category name should match the original name");

            // --- Part 2: Rename category (Requirement 4.2) ---
            // Detach the tracked entity so Update will reattach it cleanly
            context.Entry(created).State = EntityState.Detached;

            var toUpdate = new Category
            {
                Id = created.Id,
                Name = input.RenamedName,
                CreatedAt = created.CreatedAt
            };

            categoryRepo.UpdateAsync(toUpdate).GetAwaiter().GetResult();

            // Verify: the category name should be updated in the database
            var afterRename = categoryRepo.GetAllAsync().GetAwaiter().GetResult();
            afterRename.Should().ContainSingle(c => c.Id == created.Id,
                "the category should still exist after rename");
            afterRename.Single(c => c.Id == created.Id).Name
                .Should().Be(input.RenamedName, "the category name should be updated to the new name");

            // --- Part 3: Assign image to category (Requirement 4.5) ---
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
                CategoryId = created.Id
            };

            var savedImage = imageRepo.AddAsync(image).GetAwaiter().GetResult();

            // Verify: the image's CategoryId should equal the target category's Id
            var retrievedImages = imageRepo.GetAllAsync().GetAwaiter().GetResult();
            retrievedImages.Should().ContainSingle(i => i.Id == savedImage.Id,
                "the saved image should exist in the database");
            retrievedImages.Single(i => i.Id == savedImage.Id).CategoryId
                .Should().Be(created.Id, "the image's CategoryId should equal the target category's Id");
        }
        finally
        {
            context.Database.CloseConnection();
            context.Dispose();
        }
    }
}
