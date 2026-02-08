using FluentAssertions;
using ImageManager.Data;
using ImageManager.Models;
using ImageManager.Tests;
using Microsoft.EntityFrameworkCore;

namespace ImageManager.Tests.Data;

public class TagRepositoryTests : IDisposable
{
    private readonly TestDbContextFactory _factory;
    private readonly AppDbContext _context;
    private readonly TagRepository _repository;

    public TagRepositoryTests()
    {
        _factory = new TestDbContextFactory();
        _context = _factory.CreateContextForSeeding();
        _repository = new TagRepository(_factory);
    }

    public void Dispose()
    {
        _context.Dispose();
        _factory.Dispose();
    }

    private Tag CreateTestTag(string name = "TestTag")
    {
        return new Tag
        {
            Name = name,
            CreatedAt = DateTime.UtcNow
        };
    }

    private ImageInfo CreateTestImage(string fileName = "test.jpg", string fileHash = "abc123")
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
            ImportedAt = DateTime.UtcNow
        };
    }

    // --- GetAllAsync Tests ---

    [Fact]
    public async Task GetAllAsync_ShouldReturnEmptyListWhenNoTags()
    {
        var result = await _repository.GetAllAsync();

        result.Should().BeEmpty();
    }

    [Fact]
    public async Task GetAllAsync_ShouldReturnAllTags()
    {
        _context.Tags.AddRange(
            CreateTestTag("Nature"),
            CreateTestTag("Travel"),
            CreateTestTag("Food"));
        await _context.SaveChangesAsync();

        var result = await _repository.GetAllAsync();

        result.Should().HaveCount(3);
    }

    [Fact]
    public async Task GetAllAsync_ShouldReturnTagsOrderedByName()
    {
        _context.Tags.AddRange(
            CreateTestTag("Zebra"),
            CreateTestTag("Apple"),
            CreateTestTag("Mango"));
        await _context.SaveChangesAsync();

        var result = await _repository.GetAllAsync();

        result[0].Name.Should().Be("Apple");
        result[1].Name.Should().Be("Mango");
        result[2].Name.Should().Be("Zebra");
    }

    // --- GetOrCreateAsync Tests ---

    [Fact]
    public async Task GetOrCreateAsync_ShouldCreateNewTagWhenNotExists()
    {
        var result = await _repository.GetOrCreateAsync("NewTag");

        result.Should().NotBeNull();
        result.Id.Should().BeGreaterThan(0);
        result.Name.Should().Be("NewTag");

        var fromDb = await _context.Tags.FindAsync(result.Id);
        fromDb.Should().NotBeNull();
        fromDb!.Name.Should().Be("NewTag");
    }

    [Fact]
    public async Task GetOrCreateAsync_ShouldReturnExistingTagWhenExists()
    {
        var existingTag = CreateTestTag("ExistingTag");
        _context.Tags.Add(existingTag);
        await _context.SaveChangesAsync();

        var result = await _repository.GetOrCreateAsync("ExistingTag");

        result.Id.Should().Be(existingTag.Id);
        result.Name.Should().Be("ExistingTag");

        // Should not create a duplicate
        var allTags = await _context.Tags.Where(t => t.Name == "ExistingTag").ToListAsync();
        allTags.Should().HaveCount(1);
    }

    [Fact]
    public async Task GetOrCreateAsync_ShouldSetCreatedAtForNewTag()
    {
        var before = DateTime.UtcNow;

        var result = await _repository.GetOrCreateAsync("TimedTag");

        result.CreatedAt.Should().BeOnOrAfter(before);
    }

    // --- DeleteAsync Tests ---

    [Fact]
    public async Task DeleteAsync_ShouldRemoveTag()
    {
        var tag = CreateTestTag("ToDelete");
        _context.Tags.Add(tag);
        await _context.SaveChangesAsync();

        await _repository.DeleteAsync(tag.Id);

        var fromDb = await _context.Tags.FindAsync(tag.Id);
        fromDb.Should().BeNull();
    }

    [Fact]
    public async Task DeleteAsync_ShouldNotThrowWhenTagNotFound()
    {
        var act = () => _repository.DeleteAsync(999);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task DeleteAsync_ShouldRemoveAllImageTagAssociations()
    {
        var tag = CreateTestTag("TagWithImages");
        _context.Tags.Add(tag);
        await _context.SaveChangesAsync();

        var img1 = CreateTestImage("img1.jpg", "hash1");
        var img2 = CreateTestImage("img2.jpg", "hash2");
        _context.Images.AddRange(img1, img2);
        await _context.SaveChangesAsync();

        _context.ImageTags.AddRange(
            new ImageTag { ImageId = img1.Id, TagId = tag.Id },
            new ImageTag { ImageId = img2.Id, TagId = tag.Id });
        await _context.SaveChangesAsync();

        await _repository.DeleteAsync(tag.Id);

        // Tag should be gone
        var deletedTag = await _context.Tags.FindAsync(tag.Id);
        deletedTag.Should().BeNull();

        // ImageTag associations should be gone
        var remainingImageTags = await _context.ImageTags
            .Where(it => it.TagId == tag.Id)
            .ToListAsync();
        remainingImageTags.Should().BeEmpty();

        // Images themselves should still exist
        var allImages = await _context.Images.ToListAsync();
        allImages.Should().HaveCount(2);
    }

    // --- AddImageTagAsync Tests ---

    [Fact]
    public async Task AddImageTagAsync_ShouldCreateAssociation()
    {
        var tag = CreateTestTag("Sunset");
        _context.Tags.Add(tag);
        var image = CreateTestImage("sunset.jpg", "hash1");
        _context.Images.Add(image);
        await _context.SaveChangesAsync();

        await _repository.AddImageTagAsync(image.Id, tag.Id);

        var imageTag = await _context.ImageTags
            .FirstOrDefaultAsync(it => it.ImageId == image.Id && it.TagId == tag.Id);
        imageTag.Should().NotBeNull();
    }

    [Fact]
    public async Task AddImageTagAsync_ShouldNotDuplicateExistingAssociation()
    {
        var tag = CreateTestTag("Sunset");
        _context.Tags.Add(tag);
        var image = CreateTestImage("sunset.jpg", "hash1");
        _context.Images.Add(image);
        await _context.SaveChangesAsync();

        await _repository.AddImageTagAsync(image.Id, tag.Id);
        await _repository.AddImageTagAsync(image.Id, tag.Id); // duplicate call

        var count = await _context.ImageTags
            .CountAsync(it => it.ImageId == image.Id && it.TagId == tag.Id);
        count.Should().Be(1);
    }

    // --- RemoveImageTagAsync Tests ---

    [Fact]
    public async Task RemoveImageTagAsync_ShouldRemoveAssociation()
    {
        var tag = CreateTestTag("Beach");
        _context.Tags.Add(tag);
        var image = CreateTestImage("beach.jpg", "hash1");
        _context.Images.Add(image);
        await _context.SaveChangesAsync();

        _context.ImageTags.Add(new ImageTag { ImageId = image.Id, TagId = tag.Id });
        await _context.SaveChangesAsync();

        await _repository.RemoveImageTagAsync(image.Id, tag.Id);

        var imageTag = await _context.ImageTags
            .FirstOrDefaultAsync(it => it.ImageId == image.Id && it.TagId == tag.Id);
        imageTag.Should().BeNull();
    }

    [Fact]
    public async Task RemoveImageTagAsync_ShouldPreserveTag()
    {
        // Requirement 5.2, 5.5: removing image-tag association should NOT delete the tag
        var tag = CreateTestTag("Preserved");
        _context.Tags.Add(tag);
        var image = CreateTestImage("img.jpg", "hash1");
        _context.Images.Add(image);
        await _context.SaveChangesAsync();

        _context.ImageTags.Add(new ImageTag { ImageId = image.Id, TagId = tag.Id });
        await _context.SaveChangesAsync();

        await _repository.RemoveImageTagAsync(image.Id, tag.Id);

        // Tag should still exist
        var tagFromDb = await _context.Tags.FindAsync(tag.Id);
        tagFromDb.Should().NotBeNull();
        tagFromDb!.Name.Should().Be("Preserved");
    }

    [Fact]
    public async Task RemoveImageTagAsync_ShouldPreserveTagEvenWhenNoImagesReferenceIt()
    {
        // Requirement 5.5: tag preserved even when no images reference it
        var tag = CreateTestTag("Lonely");
        _context.Tags.Add(tag);
        var image = CreateTestImage("only.jpg", "hash1");
        _context.Images.Add(image);
        await _context.SaveChangesAsync();

        _context.ImageTags.Add(new ImageTag { ImageId = image.Id, TagId = tag.Id });
        await _context.SaveChangesAsync();

        // Remove the only association
        await _repository.RemoveImageTagAsync(image.Id, tag.Id);

        // Tag should still exist with zero associations
        var tagFromDb = await _context.Tags.FindAsync(tag.Id);
        tagFromDb.Should().NotBeNull();

        var associationCount = await _context.ImageTags
            .CountAsync(it => it.TagId == tag.Id);
        associationCount.Should().Be(0);
    }

    [Fact]
    public async Task RemoveImageTagAsync_ShouldNotThrowWhenAssociationNotFound()
    {
        var act = () => _repository.RemoveImageTagAsync(999, 999);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task RemoveImageTagAsync_ShouldNotAffectOtherAssociations()
    {
        var tag1 = CreateTestTag("Tag1");
        var tag2 = CreateTestTag("Tag2");
        _context.Tags.AddRange(tag1, tag2);
        var image = CreateTestImage("multi.jpg", "hash1");
        _context.Images.Add(image);
        await _context.SaveChangesAsync();

        _context.ImageTags.AddRange(
            new ImageTag { ImageId = image.Id, TagId = tag1.Id },
            new ImageTag { ImageId = image.Id, TagId = tag2.Id });
        await _context.SaveChangesAsync();

        // Remove only tag1 association
        await _repository.RemoveImageTagAsync(image.Id, tag1.Id);

        // tag2 association should remain
        var remaining = await _context.ImageTags
            .Where(it => it.ImageId == image.Id)
            .ToListAsync();
        remaining.Should().HaveCount(1);
        remaining[0].TagId.Should().Be(tag2.Id);
    }

    // --- GetTagsByImageAsync Tests ---

    [Fact]
    public async Task GetTagsByImageAsync_ShouldReturnEmptyWhenNoTags()
    {
        var image = CreateTestImage("notags.jpg", "hash1");
        _context.Images.Add(image);
        await _context.SaveChangesAsync();

        var result = await _repository.GetTagsByImageAsync(image.Id);

        result.Should().BeEmpty();
    }

    [Fact]
    public async Task GetTagsByImageAsync_ShouldReturnAllTagsForImage()
    {
        var tag1 = CreateTestTag("Sunset");
        var tag2 = CreateTestTag("Beach");
        var tag3 = CreateTestTag("Vacation");
        _context.Tags.AddRange(tag1, tag2, tag3);
        var image = CreateTestImage("beach_sunset.jpg", "hash1");
        _context.Images.Add(image);
        await _context.SaveChangesAsync();

        _context.ImageTags.AddRange(
            new ImageTag { ImageId = image.Id, TagId = tag1.Id },
            new ImageTag { ImageId = image.Id, TagId = tag2.Id },
            new ImageTag { ImageId = image.Id, TagId = tag3.Id });
        await _context.SaveChangesAsync();

        var result = await _repository.GetTagsByImageAsync(image.Id);

        result.Should().HaveCount(3);
        result.Select(t => t.Name).Should().Contain(new[] { "Sunset", "Beach", "Vacation" });
    }

    [Fact]
    public async Task GetTagsByImageAsync_ShouldReturnTagsOrderedByName()
    {
        var tag1 = CreateTestTag("Zebra");
        var tag2 = CreateTestTag("Apple");
        var tag3 = CreateTestTag("Mango");
        _context.Tags.AddRange(tag1, tag2, tag3);
        var image = CreateTestImage("img.jpg", "hash1");
        _context.Images.Add(image);
        await _context.SaveChangesAsync();

        _context.ImageTags.AddRange(
            new ImageTag { ImageId = image.Id, TagId = tag1.Id },
            new ImageTag { ImageId = image.Id, TagId = tag2.Id },
            new ImageTag { ImageId = image.Id, TagId = tag3.Id });
        await _context.SaveChangesAsync();

        var result = await _repository.GetTagsByImageAsync(image.Id);

        result[0].Name.Should().Be("Apple");
        result[1].Name.Should().Be("Mango");
        result[2].Name.Should().Be("Zebra");
    }

    [Fact]
    public async Task GetTagsByImageAsync_ShouldNotReturnTagsFromOtherImages()
    {
        var tag1 = CreateTestTag("SharedTag");
        var tag2 = CreateTestTag("OtherTag");
        _context.Tags.AddRange(tag1, tag2);
        var image1 = CreateTestImage("img1.jpg", "hash1");
        var image2 = CreateTestImage("img2.jpg", "hash2");
        _context.Images.AddRange(image1, image2);
        await _context.SaveChangesAsync();

        _context.ImageTags.AddRange(
            new ImageTag { ImageId = image1.Id, TagId = tag1.Id },
            new ImageTag { ImageId = image2.Id, TagId = tag2.Id });
        await _context.SaveChangesAsync();

        var result = await _repository.GetTagsByImageAsync(image1.Id);

        result.Should().HaveCount(1);
        result[0].Name.Should().Be("SharedTag");
    }
}
