using ImageManager.Models;
using Microsoft.EntityFrameworkCore;

namespace ImageManager.Data;

public class CategoryRepository : ICategoryRepository
{
    private readonly IDbContextFactory<AppDbContext> _contextFactory;

    public CategoryRepository(IDbContextFactory<AppDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    public async Task<List<Category>> GetAllAsync()
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        return await context.Categories
            .AsNoTracking()
            .OrderBy(c => c.Name)
            .ToListAsync();
    }

    public async Task<Category> AddAsync(Category category)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        context.Categories.Add(category);
        await context.SaveChangesAsync();
        return category;
    }

    public async Task UpdateAsync(Category category)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        context.Categories.Update(category);
        await context.SaveChangesAsync();
    }

    public async Task DeleteAsync(int categoryId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        // First, set CategoryId to null for all images in this category
        var images = await context.Images
            .Where(i => i.CategoryId == categoryId)
            .ToListAsync();

        foreach (var image in images)
        {
            image.CategoryId = null;
        }

        // Then delete the category record
        var category = await context.Categories.FindAsync(categoryId);
        if (category != null)
        {
            context.Categories.Remove(category);
        }

        await context.SaveChangesAsync();
    }
}
