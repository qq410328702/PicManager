namespace ImageManager.Models;

public class ImageInfo
{
    public int Id { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public string StoragePath { get; set; } = string.Empty;
    public long FileSize { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public string FileHash { get; set; } = string.Empty;
    public DateTime ImportedAt { get; set; }

    // 导航属性
    public int? CategoryId { get; set; }
    public Category? Category { get; set; }
    public List<ImageTag> ImageTags { get; set; } = new();
}
