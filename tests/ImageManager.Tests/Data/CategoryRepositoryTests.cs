using FluentAssertions;
using ImageManager.Data;
using ImageManager.Models;
using ImageManager.Tests;
using Microsoft.EntityFrameworkCore;

namespace ImageManager.Tests.Data;

public class CategoryRepositoryTests : IDisposable
{
    private readonly TestDbContextFactory _factory;
    private readonly AppDbContext _context;
    private readonly CategoryRepository _repository;

    public CategoryRepositoryTests()
    {
        _factory = new TestDbContextFactory();
        _context = _factory.CreateContextForSeeding();
        _repository = new CategoryRepository(_factory);
    }

    public void Dispose()
    {
        _context.Dispose();
        _factory.Dispose();
    }

    private Category CreateTestCategory(string name = "Test Category")
    {
        return new Category
        {
            Name = name,
            CreatedAt = DateTime.UtcNow
        };
    }

    private ImageInfo CreateTestImage(string fileName = "test.jpg", string fileHash = "abc123",
        int? categoryId = null)
    {
        return new ImageInfo
        {
            FileName = fileName,
            FilePath = $"/original/{fileName}",
            StoragePath = $"/storage/{fileName}",
            FileSize = 1024,
            Width = 800,
            Height = 600,
            FileHash = fileHash,
            ImportedAt = DateTime.UtcNow,
            CategoryId = categoryId
        };
    }

    // --- GetAllAsync Tests ---

    [Fact]
    public async Task GetAllAsync_ShouldReturnEmptyListWhenNoCategories()
    {
        var result = await _repository.GetAllAsync();

        result.Should().BeEmpty();
    }

    [Fact]
    public async Task GetAllAsync_ShouldReturnAllCategories()
    {
        await _repository.AddAsync(CreateTestCategory("Nature"));
        await _repository.AddAsync(CreateTestCategory("Travel"));
        await _repository.AddAsync(CreateTestCategory("Food"));

        var result = await _repository.GetAllAsync();

        result.Should().HaveCount(3);
    }

    [Fact]
    public async Task GetAllAsync_ShouldReturnCategoriesOrderedByName()
    {
        await _repository.AddAsync(CreateTestCategory("Zebra"));
        await _repository.AddAsync(CreateTestCategory("Apple"));
        await _repository.AddAsync(CreateTestCategory("Mango"));

        var result = await _repository.GetAllAsync();

        result[0].Name.Should().Be("Apple");
        result[1].Name.Should().Be("Mango");
        result[2].Name.Should().Be("Zebra");
    }

    // --- AddAsync Tests ---

    [Fact]
    public async Task AddAsync_ShouldPersistCategoryAndReturnWithId()
    {
        var category = CreateTestCategory("Nature");

        var result = await _repository.AddAsync(category);

        result.Id.Should().BeGreaterThan(0);
        result.Name.Should().Be("Nature");

        var fromDb = await _context.Categories.FindAsync(result.Id);
        fromDb.Should().NotBeNull();
        fromDb!.Name.Should().Be("Nature");
    }

    [Fact]
    public async Task AddAsync_ShouldPreserveCreatedAt()
    {
        var category = CreateTestCategory("Test");
        var createdAt = new DateTime(2024, 1, 15, 10, 30, 0, DateTimeKind.Utc);
        category.CreatedAt = createdAt;

        var result = await _repository.AddAsync(category);

        var fromDb = await _context.Categories.FindAsync(result.Id);
        fromDb!.CreatedAt.Should().Be(createdAt);
    }

    // --- UpdateAsync Tests ---

    [Fact]
    public async Task UpdateAsync_ShouldUpdateCategoryName()
    {
        var category = CreateTestCategory("Old Name");
        await _repository.AddAsync(category);

        // Detach the entity so Update will reattach it
        _context.Entry(category).State = EntityState.Detached;

        category.Name = "New Name";
        await _repository.UpdateAsync(category);

        var fromDb = await _context.Categories.FindAsync(category.Id);
        fromDb!.Name.Should().Be("New Name");
    }

    // --- DeleteAsync Tests ---

    [Fact]
    public async Task DeleteAsync_ShouldRemoveCategory()
    {
        var category = await _repository.AddAsync(CreateTestCategory("ToDelete"));

        await _repository.DeleteAsync(category.Id);

        var fromDb = await _context.Categories.FindAsync(category.Id);
        fromDb.Should().BeNull();
    }

    [Fact]
    public async Task DeleteAsync_ShouldNotThrowWhenCategoryNotFound()
    {
        var act = () => _repository.DeleteAsync(999);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task DeleteAsync_ShouldSetCategoryIdToNullForAssociatedImages()
    {
        // Arrange: create a category with images
        var category = await _repository.AddAsync(CreateTestCategory("Nature"));

        var img1 = CreateTestImage("img1.jpg", "hash1", category.Id);
        var img2 = CreateTestImage("img2.jpg", "hash2", category.Id);
        var img3 = CreateTestImage("img3.jpg", "hash3"); // no category

        _context.Images.AddRange(img1, img2, img3);
        await _context.SaveChangesAsync();

        // Act: delete the category
        await _repository.DeleteAsync(category.Id);

        // Assert: category is gone
        var deletedCategory = await _context.Categories.FindAsync(category.Id);
        deletedCategory.Should().BeNull();

        // Assert: images still exist but CategoryId is null
        var allImages = await _context.Images.ToListAsync();
        allImages.Should().HaveCount(3);

        var image1 = await _context.Images.FindAsync(img1.Id);
        image1.Should().NotBeNull();
        image1!.CategoryId.Should().BeNull();

        var image2 = await _context.Images.FindAsync(img2.Id);
        image2.Should().NotBeNull();
        image2!.CategoryId.Should().BeNull();

        // Image without category should remain unchanged
        var image3 = await _context.Images.FindAsync(img3.Id);
        image3.Should().NotBeNull();
        image3!.CategoryId.Should().BeNull();
    }

    [Fact]
    public async Task DeleteAsync_ShouldPreserveImagesInOtherCategories()
    {
        // Arrange: two categories with images
        var cat1 = await _repository.AddAsync(CreateTestCategory("Category1"));
        var cat2 = await _repository.AddAsync(CreateTestCategory("Category2"));

        var img1 = CreateTestImage("img1.jpg", "hash1", cat1.Id);
        var img2 = CreateTestImage("img2.jpg", "hash2", cat2.Id);

        _context.Images.AddRange(img1, img2);
        await _context.SaveChangesAsync();

        // Act: delete only cat1
        await _repository.DeleteAsync(cat1.Id);

        // Assert: img1's CategoryId is null, img2's CategoryId is still cat2
        var image1 = await _context.Images.FindAsync(img1.Id);
        image1!.CategoryId.Should().BeNull();

        var image2 = await _context.Images.FindAsync(img2.Id);
        image2!.CategoryId.Should().Be(cat2.Id);
    }

    [Fact]
    public async Task DeleteAsync_WithNoAssociatedImages_ShouldJustRemoveCategory()
    {
        var category = await _repository.AddAsync(CreateTestCategory("Empty"));

        await _repository.DeleteAsync(category.Id);

        var fromDb = await _context.Categories.FindAsync(category.Id);
        fromDb.Should().BeNull();
    }
}
