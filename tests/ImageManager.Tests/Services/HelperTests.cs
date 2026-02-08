using System.IO;
using FluentAssertions;
using ImageManager.Helpers;

namespace ImageManager.Tests.Services;

public class FileHashHelperTests : IDisposable
{
    private readonly List<string> _tempFiles = new();

    public void Dispose()
    {
        foreach (var file in _tempFiles)
        {
            if (File.Exists(file))
                File.Delete(file);
        }
    }

    private string CreateTempFile(string content)
    {
        var path = Path.GetTempFileName();
        File.WriteAllText(path, content);
        _tempFiles.Add(path);
        return path;
    }

    [Fact]
    public async Task ComputeHashAsync_ShouldReturnValidHexString()
    {
        var filePath = CreateTempFile("hello world");

        var hash = await FileHashHelper.ComputeHashAsync(filePath);

        hash.Should().NotBeNullOrEmpty();
        hash.Should().MatchRegex("^[0-9a-f]{64}$", "SHA256 produces a 64-character lowercase hex string");
    }

    [Fact]
    public async Task ComputeHashAsync_ShouldReturnConsistentHash()
    {
        var filePath = CreateTempFile("consistent content");

        var hash1 = await FileHashHelper.ComputeHashAsync(filePath);
        var hash2 = await FileHashHelper.ComputeHashAsync(filePath);

        hash1.Should().Be(hash2);
    }

    [Fact]
    public async Task ComputeHashAsync_ShouldReturnDifferentHashForDifferentContent()
    {
        var file1 = CreateTempFile("content A");
        var file2 = CreateTempFile("content B");

        var hash1 = await FileHashHelper.ComputeHashAsync(file1);
        var hash2 = await FileHashHelper.ComputeHashAsync(file2);

        hash1.Should().NotBe(hash2);
    }

    [Fact]
    public async Task ComputeHashAsync_ShouldReturnLowercaseHex()
    {
        var filePath = CreateTempFile("test data");

        var hash = await FileHashHelper.ComputeHashAsync(filePath);

        hash.Should().Be(hash.ToLowerInvariant(), "hash should already be lowercase");
    }

    [Fact]
    public async Task ComputeHashAsync_ShouldHandleEmptyFile()
    {
        var filePath = CreateTempFile("");

        var hash = await FileHashHelper.ComputeHashAsync(filePath);

        hash.Should().MatchRegex("^[0-9a-f]{64}$");
    }
}

public class ImageFormatHelperTests
{
    [Theory]
    [InlineData("photo.jpg")]
    [InlineData("photo.jpeg")]
    [InlineData("photo.png")]
    [InlineData("photo.bmp")]
    [InlineData("photo.gif")]
    [InlineData("photo.webp")]
    [InlineData("photo.tiff")]
    [InlineData("photo.tif")]
    public void IsSupportedFormat_ShouldReturnTrueForSupportedFormats(string filePath)
    {
        ImageFormatHelper.IsSupportedFormat(filePath).Should().BeTrue();
    }

    [Theory]
    [InlineData("document.pdf")]
    [InlineData("video.mp4")]
    [InlineData("archive.zip")]
    [InlineData("text.txt")]
    [InlineData("script.exe")]
    public void IsSupportedFormat_ShouldReturnFalseForUnsupportedFormats(string filePath)
    {
        ImageFormatHelper.IsSupportedFormat(filePath).Should().BeFalse();
    }

    [Theory]
    [InlineData("photo.JPG")]
    [InlineData("photo.Jpeg")]
    [InlineData("photo.PNG")]
    [InlineData("photo.Bmp")]
    [InlineData("photo.GIF")]
    [InlineData("photo.WEBP")]
    [InlineData("photo.TIFF")]
    [InlineData("photo.TIF")]
    public void IsSupportedFormat_ShouldBeCaseInsensitive(string filePath)
    {
        ImageFormatHelper.IsSupportedFormat(filePath).Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("noextension")]
    public void IsSupportedFormat_ShouldReturnFalseForNoExtension(string filePath)
    {
        ImageFormatHelper.IsSupportedFormat(filePath).Should().BeFalse();
    }

    [Fact]
    public void IsSupportedFormat_ShouldHandlePathsWithDirectories()
    {
        ImageFormatHelper.IsSupportedFormat("/some/path/to/photo.png").Should().BeTrue();
        ImageFormatHelper.IsSupportedFormat("C:\\Users\\test\\photo.jpg").Should().BeTrue();
    }

    [Fact]
    public void SupportedExtensions_ShouldContainAllExpectedFormats()
    {
        ImageFormatHelper.SupportedExtensions.Should().Contain(".jpg");
        ImageFormatHelper.SupportedExtensions.Should().Contain(".jpeg");
        ImageFormatHelper.SupportedExtensions.Should().Contain(".png");
        ImageFormatHelper.SupportedExtensions.Should().Contain(".bmp");
        ImageFormatHelper.SupportedExtensions.Should().Contain(".gif");
        ImageFormatHelper.SupportedExtensions.Should().Contain(".webp");
        ImageFormatHelper.SupportedExtensions.Should().Contain(".tiff");
        ImageFormatHelper.SupportedExtensions.Should().Contain(".tif");
    }

    [Fact]
    public void SupportedExtensions_ShouldHaveExactlyEightEntries()
    {
        ImageFormatHelper.SupportedExtensions.Should().HaveCount(8);
    }
}
