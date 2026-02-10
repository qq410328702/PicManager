using FluentAssertions;
using ImageManager.Data;
using ImageManager.Models;
using ImageManager.Tests;
using Microsoft.EntityFrameworkCore;

namespace ImageManager.Tests.Data;

public class ImageRepositoryTests : IDisposable
{
    private readonly TestDbContextFactory _factory;
    private readonly AppDbContext _context;
    private readonly ImageRepository _repository;

    public ImageRepositoryTests()
    {
        _factory = new TestDbContextFactory();
        _context = _factory.CreateContextForSeeding();
        _repository = new ImageRepository(_factory);
    }

    public void Dispose()
    {
        _context.Dispose();
        _factory.Dispose();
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

    [Fact]
    public async Task AddAsync_ShouldPersistImageAndReturnWithId()
    {
        var image = CreateTestImage();

        var result = await _repository.AddAsync(image);

        result.Id.Should().BeGreaterThan(0);
        result.FileName.Should().Be("test.jpg");

        var fromDb = await _context.Images.FindAsync(result.Id);
        fromDb.Should().NotBeNull();
        fromDb!.FileName.Should().Be("test.jpg");
    }

    [Fact]
    public async Task GetAllAsync_ShouldReturnAllImages()
    {
        await _repository.AddAsync(CreateTestImage("img1.jpg", "hash1"));
        await _repository.AddAsync(CreateTestImage("img2.jpg", "hash2"));
        await _repository.AddAsync(CreateTestImage("img3.jpg", "hash3"));

        var result = await _repository.GetAllAsync();

        result.Should().HaveCount(3);
    }

    [Fact]
    public async Task GetAllAsync_ShouldReturnOrderedByImportedAtDescending()
    {
        var img1 = CreateTestImage("old.jpg", "hash1");
        img1.ImportedAt = DateTime.UtcNow.AddDays(-2);
        var img2 = CreateTestImage("new.jpg", "hash2");
        img2.ImportedAt = DateTime.UtcNow;

        await _repository.AddAsync(img1);
        await _repository.AddAsync(img2);

        var result = await _repository.GetAllAsync();

        result[0].FileName.Should().Be("new.jpg");
        result[1].FileName.Should().Be("old.jpg");
    }

    [Fact]
    public async Task GetByCategoryAsync_ShouldReturnOnlyImagesInCategory()
    {
        var category = new Category { Name = "Nature", CreatedAt = DateTime.UtcNow };
        _context.Categories.Add(category);
        await _context.SaveChangesAsync();

        await _repository.AddAsync(CreateTestImage("nature1.jpg", "hash1", category.Id));
        await _repository.AddAsync(CreateTestImage("nature2.jpg", "hash2", category.Id));
        await _repository.AddAsync(CreateTestImage("other.jpg", "hash3"));

        var result = await _repository.GetByCategoryAsync(category.Id);

        result.Should().HaveCount(2);
        result.Should().AllSatisfy(i => i.CategoryId.Should().Be(category.Id));
    }

    [Fact]
    public async Task GetByTagAsync_ShouldReturnOnlyImagesWithTag()
    {
        var tag = new Tag { Name = "sunset", CreatedAt = DateTime.UtcNow };
        _context.Tags.Add(tag);
        await _context.SaveChangesAsync();

        var img1 = CreateTestImage("sunset1.jpg", "hash1");
        var img2 = CreateTestImage("other.jpg", "hash2");
        await _repository.AddAsync(img1);
        await _repository.AddAsync(img2);

        _context.ImageTags.Add(new ImageTag { ImageId = img1.Id, TagId = tag.Id });
        await _context.SaveChangesAsync();

        var result = await _repository.GetByTagAsync(tag.Id);

        result.Should().HaveCount(1);
        result[0].FileName.Should().Be("sunset1.jpg");
    }

    [Fact]
    public async Task SearchAsync_ShouldMatchByFileName()
    {
        await _repository.AddAsync(CreateTestImage("beach_sunset.jpg", "hash1"));
        await _repository.AddAsync(CreateTestImage("mountain.jpg", "hash2"));

        var result = await _repository.SearchAsync("beach", null, null);

        result.Should().HaveCount(1);
        result[0].FileName.Should().Be("beach_sunset.jpg");
    }

    [Fact]
    public async Task SearchAsync_ShouldMatchByTagName()
    {
        var tag = new Tag { Name = "vacation", CreatedAt = DateTime.UtcNow };
        _context.Tags.Add(tag);
        await _context.SaveChangesAsync();

        var img = CreateTestImage("img001.jpg", "hash1");
        await _repository.AddAsync(img);

        _context.ImageTags.Add(new ImageTag { ImageId = img.Id, TagId = tag.Id });
        await _context.SaveChangesAsync();

        var result = await _repository.SearchAsync("vacation", null, null);

        result.Should().HaveCount(1);
        result[0].FileName.Should().Be("img001.jpg");
    }

    [Fact]
    public async Task SearchAsync_WithCategoryFilter_ShouldFilterByCategory()
    {
        var category = new Category { Name = "Travel", CreatedAt = DateTime.UtcNow };
        _context.Categories.Add(category);
        await _context.SaveChangesAsync();

        await _repository.AddAsync(CreateTestImage("travel1.jpg", "hash1", category.Id));
        await _repository.AddAsync(CreateTestImage("travel2.jpg", "hash2"));

        var result = await _repository.SearchAsync("travel", category.Id, null);

        result.Should().HaveCount(1);
        result[0].FileName.Should().Be("travel1.jpg");
    }

    [Fact]
    public async Task SearchAsync_WithTagFilter_ShouldFilterByTag()
    {
        var tag = new Tag { Name = "nature", CreatedAt = DateTime.UtcNow };
        _context.Tags.Add(tag);
        await _context.SaveChangesAsync();

        var img1 = CreateTestImage("img1.jpg", "hash1");
        var img2 = CreateTestImage("img2.jpg", "hash2");
        await _repository.AddAsync(img1);
        await _repository.AddAsync(img2);

        _context.ImageTags.Add(new ImageTag { ImageId = img1.Id, TagId = tag.Id });
        await _context.SaveChangesAsync();

        var result = await _repository.SearchAsync("", null, tag.Id);

        result.Should().HaveCount(1);
        result[0].FileName.Should().Be("img1.jpg");
    }

    [Fact]
    public async Task SearchAsync_WithEmptyKeyword_ShouldReturnAllMatchingFilters()
    {
        var category = new Category { Name = "Cat1", CreatedAt = DateTime.UtcNow };
        _context.Categories.Add(category);
        await _context.SaveChangesAsync();

        await _repository.AddAsync(CreateTestImage("a.jpg", "hash1", category.Id));
        await _repository.AddAsync(CreateTestImage("b.jpg", "hash2", category.Id));
        await _repository.AddAsync(CreateTestImage("c.jpg", "hash3"));

        var result = await _repository.SearchAsync("", category.Id, null);

        result.Should().HaveCount(2);
    }

    [Fact]
    public async Task GetByHashAsync_ShouldReturnMatchingImage()
    {
        await _repository.AddAsync(CreateTestImage("test.jpg", "unique_hash_123"));

        var result = await _repository.GetByHashAsync("unique_hash_123");

        result.Should().NotBeNull();
        result!.FileName.Should().Be("test.jpg");
    }

    [Fact]
    public async Task GetByHashAsync_ShouldReturnNullWhenNotFound()
    {
        var result = await _repository.GetByHashAsync("nonexistent_hash");

        result.Should().BeNull();
    }

    [Fact]
    public async Task DeleteAsync_ShouldRemoveImage()
    {
        var image = await _repository.AddAsync(CreateTestImage());

        await _repository.DeleteAsync(image.Id);

        // ExecuteDeleteAsync bypasses the change tracker, so we must query the database directly
        // using AsNoTracking to avoid returning cached entities.
        var fromDb = await _context.Images.AsNoTracking().FirstOrDefaultAsync(i => i.Id == image.Id);
        fromDb.Should().BeNull();
    }

    [Fact]
    public async Task DeleteAsync_ShouldNotThrowWhenImageNotFound()
    {
        var act = () => _repository.DeleteAsync(999);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task GetCountAsync_ShouldReturnCorrectCount()
    {
        await _repository.AddAsync(CreateTestImage("a.jpg", "hash1"));
        await _repository.AddAsync(CreateTestImage("b.jpg", "hash2"));

        var count = await _repository.GetCountAsync();

        count.Should().Be(2);
    }

    [Fact]
    public async Task GetCountAsync_ShouldReturnZeroForEmptyDatabase()
    {
        var count = await _repository.GetCountAsync();

        count.Should().Be(0);
    }
}
