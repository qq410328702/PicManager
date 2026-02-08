using ImageManager.Models;

namespace ImageManager.Data;

public interface IImageRepository
{
    Task<List<ImageInfo>> GetAllAsync();
    Task<List<ImageInfo>> GetByCategoryAsync(int categoryId);
    Task<List<ImageInfo>> GetByTagAsync(int tagId);
    Task<List<ImageInfo>> SearchAsync(string keyword, int? categoryId, int? tagId);
    Task<ImageInfo?> GetByHashAsync(string fileHash);
    Task<ImageInfo> AddAsync(ImageInfo image);
    Task DeleteAsync(int imageId);
    Task<int> GetCountAsync();
    Task UpdateAsync(ImageInfo image);
}
