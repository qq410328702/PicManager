using ImageManager.Models;
using Microsoft.EntityFrameworkCore;

namespace ImageManager.Data;

public class ImageRepository : IImageRepository
{
    private readonly IDbContextFactory<AppDbContext> _contextFactory;

    public ImageRepository(IDbContextFactory<AppDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    public async Task<List<ImageInfo>> GetAllAsync()
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        return await context.Images
            .AsNoTracking()
            .OrderByDescending(i => i.ImportedAt)
            .ToListAsync();
    }

    public async Task<List<ImageInfo>> GetByCategoryAsync(int categoryId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        return await context.Images
            .AsNoTracking()
            .Where(i => i.CategoryId == categoryId)
            .OrderByDescending(i => i.ImportedAt)
            .ToListAsync();
    }

    public async Task<List<ImageInfo>> GetByTagAsync(int tagId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        return await context.Images
            .AsNoTracking()
            .Where(i => i.ImageTags.Any(it => it.TagId == tagId))
            .OrderByDescending(i => i.ImportedAt)
            .ToListAsync();
    }

    public async Task<List<ImageInfo>> SearchAsync(string keyword, int? categoryId, int? tagId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var query = context.Images
            .Include(i => i.ImageTags)
                .ThenInclude(it => it.Tag)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            query = query.Where(i =>
                i.FileName.Contains(keyword) ||
                i.ImageTags.Any(it => it.Tag.Name.Contains(keyword)));
        }

        if (categoryId.HasValue)
        {
            query = query.Where(i => i.CategoryId == categoryId.Value);
        }

        if (tagId.HasValue)
        {
            query = query.Where(i => i.ImageTags.Any(it => it.TagId == tagId.Value));
        }

        return await query
            .AsNoTracking()
            .OrderByDescending(i => i.ImportedAt)
            .ToListAsync();
    }

    public async Task<ImageInfo?> GetByHashAsync(string fileHash)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        return await context.Images
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.FileHash == fileHash);
    }

    public async Task<ImageInfo> AddAsync(ImageInfo image)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        context.Images.Add(image);
        await context.SaveChangesAsync();
        return image;
    }

    public async Task DeleteAsync(int imageId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var image = await context.Images.FindAsync(imageId);
        if (image != null)
        {
            context.Images.Remove(image);
            await context.SaveChangesAsync();
        }
    }



    public async Task<int> GetCountAsync()
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        return await context.Images.CountAsync();
    }

    public async Task UpdateAsync(ImageInfo image)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var existing = await context.Images.FindAsync(image.Id);
        if (existing != null)
        {
            existing.FileName = image.FileName;
            existing.CategoryId = image.CategoryId;
            await context.SaveChangesAsync();
        }
    }
}
