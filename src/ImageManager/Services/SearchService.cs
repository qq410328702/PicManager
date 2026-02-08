using ImageManager.Data;
using ImageManager.Models;

namespace ImageManager.Services;

public class SearchService : ISearchService
{
    private readonly IImageRepository _imageRepository;

    public SearchService(IImageRepository imageRepository)
    {
        _imageRepository = imageRepository;
    }

    public async Task<List<ImageInfo>> SearchAsync(string keyword, int? categoryId, int? tagId)
    {
        return await _imageRepository.SearchAsync(keyword, categoryId, tagId);
    }
}
