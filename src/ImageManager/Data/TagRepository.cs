using ImageManager.Models;
using Microsoft.EntityFrameworkCore;

namespace ImageManager.Data;

public class TagRepository : ITagRepository
{
    private readonly IDbContextFactory<AppDbContext> _contextFactory;

    public TagRepository(IDbContextFactory<AppDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    public async Task<List<Tag>> GetAllAsync()
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        return await context.Tags
            .AsNoTracking()
            .OrderBy(t => t.Name)
            .ToListAsync();
    }

    public async Task<Tag> GetOrCreateAsync(string tagName)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var existingTag = await context.Tags
            .FirstOrDefaultAsync(t => t.Name == tagName);

        if (existingTag != null)
        {
            return existingTag;
        }

        var newTag = new Tag
        {
            Name = tagName,
            CreatedAt = DateTime.UtcNow
        };

        context.Tags.Add(newTag);
        await context.SaveChangesAsync();

        return newTag;
    }

    public async Task DeleteAsync(int tagId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        // First, remove all ImageTag associations for this tag
        var imageTags = await context.ImageTags
            .Where(it => it.TagId == tagId)
            .ToListAsync();

        context.ImageTags.RemoveRange(imageTags);

        // Then delete the tag record
        var tag = await context.Tags.FindAsync(tagId);
        if (tag != null)
        {
            context.Tags.Remove(tag);
        }

        await context.SaveChangesAsync();
    }

    public async Task AddImageTagAsync(int imageId, int tagId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var exists = await context.ImageTags
            .AnyAsync(it => it.ImageId == imageId && it.TagId == tagId);

        if (!exists)
        {
            context.ImageTags.Add(new ImageTag
            {
                ImageId = imageId,
                TagId = tagId
            });
            await context.SaveChangesAsync();
        }
    }

    public async Task RemoveImageTagAsync(int imageId, int tagId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var imageTag = await context.ImageTags
            .FirstOrDefaultAsync(it => it.ImageId == imageId && it.TagId == tagId);

        if (imageTag != null)
        {
            context.ImageTags.Remove(imageTag);
            await context.SaveChangesAsync();
        }
    }

    public async Task<List<Tag>> GetTagsByImageAsync(int imageId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        return await context.ImageTags
            .Where(it => it.ImageId == imageId)
            .Select(it => it.Tag)
            .AsNoTracking()
            .OrderBy(t => t.Name)
            .ToListAsync();
    }
}
