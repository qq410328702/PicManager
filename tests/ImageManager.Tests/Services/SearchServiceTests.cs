using FluentAssertions;
using ImageManager.Data;
using ImageManager.Models;
using ImageManager.Services;
using NSubstitute;

namespace ImageManager.Tests.Services;

public class SearchServiceTests
{
    private readonly IImageRepository _mockRepository;
    private readonly SearchService _service;

    public SearchServiceTests()
    {
        _mockRepository = Substitute.For<IImageRepository>();
        _service = new SearchService(_mockRepository);
    }

    // --- Delegation Tests ---

    [Fact]
    public async Task SearchAsync_ShouldDelegateToRepository()
    {
        var expectedImages = new List<ImageInfo>
        {
            new() { Id = 1, FileName = "sunset.jpg" },
            new() { Id = 2, FileName = "sunrise.jpg" }
        };
        _mockRepository.SearchAsync("sun", null, null).Returns(expectedImages);

        var result = await _service.SearchAsync("sun", null, null);

        result.Should().BeEquivalentTo(expectedImages);
        await _mockRepository.Received(1).SearchAsync("sun", null, null);
    }

    [Fact]
    public async Task SearchAsync_WithCategoryId_ShouldPassCategoryIdToRepository()
    {
        var expectedImages = new List<ImageInfo>
        {
            new() { Id = 1, FileName = "photo.png", CategoryId = 5 }
        };
        _mockRepository.SearchAsync("photo", 5, null).Returns(expectedImages);

        var result = await _service.SearchAsync("photo", 5, null);

        result.Should().BeEquivalentTo(expectedImages);
        await _mockRepository.Received(1).SearchAsync("photo", 5, null);
    }

    [Fact]
    public async Task SearchAsync_WithTagId_ShouldPassTagIdToRepository()
    {
        var expectedImages = new List<ImageInfo>
        {
            new() { Id = 1, FileName = "beach.jpg" }
        };
        _mockRepository.SearchAsync("beach", null, 3).Returns(expectedImages);

        var result = await _service.SearchAsync("beach", null, 3);

        result.Should().BeEquivalentTo(expectedImages);
        await _mockRepository.Received(1).SearchAsync("beach", null, 3);
    }

    [Fact]
    public async Task SearchAsync_WithCategoryAndTag_ShouldPassBothToRepository()
    {
        var expectedImages = new List<ImageInfo>
        {
            new() { Id = 1, FileName = "vacation.jpg", CategoryId = 2 }
        };
        _mockRepository.SearchAsync("vacation", 2, 7).Returns(expectedImages);

        var result = await _service.SearchAsync("vacation", 2, 7);

        result.Should().BeEquivalentTo(expectedImages);
        await _mockRepository.Received(1).SearchAsync("vacation", 2, 7);
    }

    // --- Empty/Null Keyword Tests ---

    [Fact]
    public async Task SearchAsync_WithEmptyKeyword_ShouldDelegateToRepository()
    {
        var expectedImages = new List<ImageInfo>
        {
            new() { Id = 1, FileName = "any.jpg" }
        };
        _mockRepository.SearchAsync("", null, null).Returns(expectedImages);

        var result = await _service.SearchAsync("", null, null);

        result.Should().BeEquivalentTo(expectedImages);
        await _mockRepository.Received(1).SearchAsync("", null, null);
    }

    [Fact]
    public async Task SearchAsync_WithEmptyKeywordAndCategoryId_ShouldDelegateToRepository()
    {
        var expectedImages = new List<ImageInfo>
        {
            new() { Id = 1, FileName = "cat_photo.jpg", CategoryId = 4 }
        };
        _mockRepository.SearchAsync("", 4, null).Returns(expectedImages);

        var result = await _service.SearchAsync("", 4, null);

        result.Should().BeEquivalentTo(expectedImages);
        await _mockRepository.Received(1).SearchAsync("", 4, null);
    }

    // --- Empty Result Tests ---

    [Fact]
    public async Task SearchAsync_WhenNoMatches_ShouldReturnEmptyList()
    {
        _mockRepository.SearchAsync("nonexistent", null, null).Returns(new List<ImageInfo>());

        var result = await _service.SearchAsync("nonexistent", null, null);

        result.Should().BeEmpty();
        await _mockRepository.Received(1).SearchAsync("nonexistent", null, null);
    }

    // --- Return Value Tests ---

    [Fact]
    public async Task SearchAsync_ShouldReturnExactListFromRepository()
    {
        var expectedImages = new List<ImageInfo>
        {
            new() { Id = 1, FileName = "a.jpg", FileHash = "hash1" },
            new() { Id = 2, FileName = "b.png", FileHash = "hash2" },
            new() { Id = 3, FileName = "c.bmp", FileHash = "hash3" }
        };
        _mockRepository.SearchAsync("", null, null).Returns(expectedImages);

        var result = await _service.SearchAsync("", null, null);

        result.Should().BeSameAs(expectedImages);
    }
}
