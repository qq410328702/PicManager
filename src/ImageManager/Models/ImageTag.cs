namespace ImageManager.Models;

// 多对多关联表
public class ImageTag
{
    public int ImageId { get; set; }
    public ImageInfo Image { get; set; } = null!;
    public int TagId { get; set; }
    public Tag Tag { get; set; } = null!;
}
