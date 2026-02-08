using System.IO;
using ImageManager.Models;
using Microsoft.EntityFrameworkCore;

namespace ImageManager.Data;

public class AppDbContext : DbContext
{
    public DbSet<ImageInfo> Images => Set<ImageInfo>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<ImageTag> ImageTags => Set<ImageTag>();

    public AppDbContext()
    {
    }

    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        if (!optionsBuilder.IsConfigured)
        {
            var dbPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ImageManager", "imagemanager.db");

            // Ensure the directory exists
            var dbDir = Path.GetDirectoryName(dbPath)!;
            Directory.CreateDirectory(dbDir);

            optionsBuilder.UseSqlite($"Data Source={dbPath}");
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // ImageTag 多对多复合主键
        modelBuilder.Entity<ImageTag>()
            .HasKey(it => new { it.ImageId, it.TagId });

        // 索引：文件哈希（去重查询）
        modelBuilder.Entity<ImageInfo>()
            .HasIndex(i => i.FileHash);

        // 索引：文件名（搜索）
        modelBuilder.Entity<ImageInfo>()
            .HasIndex(i => i.FileName);

        // 索引：分类ID（分类筛选）
        modelBuilder.Entity<ImageInfo>()
            .HasIndex(i => i.CategoryId);

        // 索引：标签名称（搜索）
        modelBuilder.Entity<Tag>()
            .HasIndex(t => t.Name);
    }
}
