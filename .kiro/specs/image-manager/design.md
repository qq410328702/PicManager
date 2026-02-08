# 设计文档

## 概述

本设计文档描述一个基于 .NET 8 WPF 的本地图片管理桌面应用的技术架构和实现方案。应用采用 MVVM 架构模式，使用 WPF UI (wpfui) 实现 Fluent Design 风格界面，SQLite + Entity Framework Core 进行数据持久化，支持上万张图片的高效管理。

核心设计目标：
- 大规模图片集合的流畅浏览体验（UI 虚拟化 + 缩略图缓存）
- 异步操作避免 UI 阻塞
- 清晰的 MVVM 分层架构
- 可靠的数据持久化

## 架构

应用采用经典的 MVVM 三层架构，辅以 Service 层处理业务逻辑：

```mermaid
graph TB
    subgraph View层
        MainWindow[MainWindow]
        SidebarView[SidebarView]
        ThumbnailGridView[ThumbnailGridView]
        ImagePreviewView[ImagePreviewView]
        ToolbarView[ToolbarView]
    end

    subgraph ViewModel层
        MainViewModel[MainViewModel]
        SidebarViewModel[SidebarViewModel]
        ThumbnailGridViewModel[ThumbnailGridViewModel]
        ImagePreviewViewModel[ImagePreviewViewModel]
    end

    subgraph Service层
        ImageImportService[ImageImportService]
        ThumbnailService[ThumbnailService]
        SearchService[SearchService]
    end

    subgraph Data层
        AppDbContext[AppDbContext]
        ImageRepository[ImageRepository]
        CategoryRepository[CategoryRepository]
        TagRepository[TagRepository]
    end

    subgraph 外部
        SQLite[(SQLite DB)]
        FileSystem[本地文件系统]
    end

    View层 --> ViewModel层
    ViewModel层 --> Service层
    ViewModel层 --> Data层
    Service层 --> Data层
    Service层 --> FileSystem
    Data层 --> SQLite
    ThumbnailService --> FileSystem
end
```

### 项目结构

```
ImageManager/
├── ImageManager.sln
├── src/
│   └── ImageManager/
│       ├── ImageManager.csproj
│       ├── App.xaml / App.xaml.cs
│       ├── Models/
│       │   ├── ImageInfo.cs
│       │   ├── Category.cs
│       │   ├── Tag.cs
│       │   └── ImageTag.cs
│       ├── Data/
│       │   ├── AppDbContext.cs
│       │   ├── ImageRepository.cs
│       │   ├── CategoryRepository.cs
│       │   └── TagRepository.cs
│       ├── Services/
│       │   ├── ImageImportService.cs
│       │   ├── ThumbnailService.cs
│       │   └── SearchService.cs
│       ├── ViewModels/
│       │   ├── MainViewModel.cs
│       │   ├── SidebarViewModel.cs
│       │   ├── ThumbnailGridViewModel.cs
│       │   └── ImagePreviewViewModel.cs
│       ├── Views/
│       │   ├── MainWindow.xaml
│       │   ├── SidebarView.xaml
│       │   ├── ThumbnailGridView.xaml
│       │   ├── ImagePreviewView.xaml
│       │   └── ToolbarView.xaml
│       ├── Converters/
│       │   └── BoolToVisibilityConverter.cs
│       └── Helpers/
│           ├── FileHashHelper.cs
│           └── ImageFormatHelper.cs
└── tests/
    └── ImageManager.Tests/
        ├── ImageManager.Tests.csproj
        ├── Services/
        ├── Data/
        └── ViewModels/
```

## 组件与接口

### 1. 数据仓储层 (Repository)

```csharp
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
}

public interface ICategoryRepository
{
    Task<List<Category>> GetAllAsync();
    Task<Category> AddAsync(Category category);
    Task UpdateAsync(Category category);
    Task DeleteAsync(int categoryId);
}

public interface ITagRepository
{
    Task<List<Tag>> GetAllAsync();
    Task<Tag> GetOrCreateAsync(string tagName);
    Task DeleteAsync(int tagId);
    Task AddImageTagAsync(int imageId, int tagId);
    Task RemoveImageTagAsync(int imageId, int tagId);
    Task<List<Tag>> GetTagsByImageAsync(int imageId);
}
```

### 2. 服务层 (Service)

```csharp
public interface IImageImportService
{
    Task<ImportResult> ImportFilesAsync(
        IEnumerable<string> filePaths,
        IProgress<ImportProgress>? progress = null,
        CancellationToken cancellationToken = default);
    bool IsSupportedFormat(string filePath);
}

public record ImportProgress(int Completed, int Total, string CurrentFile);
public record ImportResult(
    List<ImageInfo> ImportedImages,
    List<string> SkippedFiles,
    List<string> DuplicateFiles);

public interface IThumbnailService
{
    Task<BitmapImage> GetThumbnailAsync(string imagePath, int size = 200);
    void ClearCache();
    void EvictFromCache(string imagePath);
}

public interface ISearchService
{
    Task<List<ImageInfo>> SearchAsync(string keyword, int? categoryId, int? tagId);
}
```

### 3. ViewModel 层

```csharp
// MainViewModel - 协调各子 ViewModel
public partial class MainViewModel : ObservableObject
{
    [ObservableProperty] private SidebarViewModel sidebar;
    [ObservableProperty] private ThumbnailGridViewModel thumbnailGrid;
    [ObservableProperty] private ImagePreviewViewModel imagePreview;
    [ObservableProperty] private string searchText;
    [ObservableProperty] private bool isPreviewOpen;

    [RelayCommand] private Task ImportFiles();
    [RelayCommand] private Task Search();
}

// ThumbnailGridViewModel - 缩略图网格
public partial class ThumbnailGridViewModel : ObservableObject
{
    [ObservableProperty] private ObservableCollection<ThumbnailItem> items;
    [ObservableProperty] private bool isLoading;

    [RelayCommand] private Task LoadImages();
    [RelayCommand] private void SelectImage(ThumbnailItem item);
}

// ThumbnailItem - 缩略图数据项
public class ThumbnailItem : ObservableObject
{
    public int ImageId { get; set; }
    public string FileName { get; set; }
    public string FilePath { get; set; }
    public BitmapImage? Thumbnail { get; set; }
}

// SidebarViewModel - 侧边栏
public partial class SidebarViewModel : ObservableObject
{
    [ObservableProperty] private ObservableCollection<Category> categories;
    [ObservableProperty] private ObservableCollection<Tag> tags;
    [ObservableProperty] private Category? selectedCategory;
    [ObservableProperty] private Tag? selectedTag;

    [RelayCommand] private Task AddCategory();
    [RelayCommand] private Task RenameCategory(Category category);
    [RelayCommand] private Task DeleteCategory(Category category);
}

// ImagePreviewViewModel - 大图预览
public partial class ImagePreviewViewModel : ObservableObject
{
    [ObservableProperty] private BitmapImage? previewImage;
    [ObservableProperty] private string fileName;
    [ObservableProperty] private string resolution;
    [ObservableProperty] private string fileSize;
    [ObservableProperty] private ObservableCollection<Tag> imageTags;

    [RelayCommand] private void Close();
    [RelayCommand] private Task AddTag(string tagName);
    [RelayCommand] private Task RemoveTag(Tag tag);
}
```

## 数据模型

### Entity Framework Core 实体

```csharp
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

public class Category
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }

    public List<ImageInfo> Images { get; set; } = new();
}

public class Tag
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }

    public List<ImageTag> ImageTags { get; set; } = new();
}

// 多对多关联表
public class ImageTag
{
    public int ImageId { get; set; }
    public ImageInfo Image { get; set; } = null!;
    public int TagId { get; set; }
    public Tag Tag { get; set; } = null!;
}
```

### 数据库上下文

```csharp
public class AppDbContext : DbContext
{
    public DbSet<ImageInfo> Images => Set<ImageInfo>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<ImageTag> ImageTags => Set<ImageTag>();

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        var dbPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ImageManager", "imagemanager.db");
        options.UseSqlite($"Data Source={dbPath}");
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
```

### ER 关系图

```mermaid
erDiagram
    ImageInfo {
        int Id PK
        string FileName
        string FilePath
        string StoragePath
        long FileSize
        int Width
        int Height
        string FileHash
        datetime ImportedAt
        int CategoryId FK
    }

    Category {
        int Id PK
        string Name
        datetime CreatedAt
    }

    Tag {
        int Id PK
        string Name
        datetime CreatedAt
    }

    ImageTag {
        int ImageId PK,FK
        int TagId PK,FK
    }

    Category ||--o{ ImageInfo : "包含"
    ImageInfo ||--o{ ImageTag : "拥有"
    Tag ||--o{ ImageTag : "关联"
```


## 正确性属性

*属性（Property）是一种在系统所有有效执行中都应成立的特征或行为——本质上是对系统应做什么的形式化陈述。属性是人类可读规范与机器可验证正确性保证之间的桥梁。*

### Property 1: 图片加载数量一致性

*For any* 图片数据集，从数据库加载图片后，ViewModel 中的缩略图项数量应等于数据库中的图片记录数量（在给定筛选条件下）。

**Validates: Requirements 1.1, 3.6**

### Property 2: 图片元数据展示完整性

*For any* ImageInfo 对象，映射到展示层后，ThumbnailItem 应包含非空的 FileName，ImagePreviewViewModel 应包含正确的文件名、分辨率（Width x Height）和文件大小。

**Validates: Requirements 1.4, 2.3**

### Property 3: 预览图片匹配

*For any* ThumbnailItem，当用户选中该项时，ImagePreviewViewModel 加载的图片文件路径应与选中项的 FilePath 一致。

**Validates: Requirements 2.1**

### Property 4: 导入创建记录往返

*For any* 有效图片文件列表，导入后数据库中应存在与每个文件对应的元数据记录，且记录的文件路径指向存储目录中的实际文件。

**Validates: Requirements 3.1**

### Property 5: 导入进度报告正确性

*For any* 包含 N 个文件的导入批次，IProgress 回调应被调用 N 次，且 Completed 值从 1 单调递增到 N，Total 始终等于 N。

**Validates: Requirements 3.3**

### Property 6: 格式过滤正确性

*For any* 混合了支持格式（JPEG、PNG、BMP、GIF、WebP、TIFF）和不支持格式文件的列表，导入后 ImportedImages 应仅包含支持格式的文件，SkippedFiles 应仅包含不支持格式的文件，两者的并集等于原始列表。

**Validates: Requirements 3.4, 3.8**

### Property 7: 重复文件检测

*For any* 图片文件，导入两次后数据库中应只存在一条记录，第二次导入的结果中该文件应出现在 DuplicateFiles 列表中。

**Validates: Requirements 3.5**

### Property 8: 分类 CRUD 持久化

*For any* 分类名称，创建分类后数据库中应存在该分类；重命名后数据库中该分类的名称应更新为新名称；将图片分配到分类后，该图片的 CategoryId 应等于目标分类的 Id。

**Validates: Requirements 4.1, 4.2, 4.5**

### Property 9: 删除分类保留图片

*For any* 包含图片的分类，删除该分类后，分类不再存在于数据库中，但原属于该分类的所有图片记录仍然存在（CategoryId 变为 null）。

**Validates: Requirements 4.3**

### Property 10: 标签添加持久化

*For any* 图片和标签名称，添加标签后数据库中应存在该标签，且 ImageTag 关联表中应存在对应的关联记录。

**Validates: Requirements 5.1**

### Property 11: 标签移除保留标签

*For any* 图片和已关联的标签，移除该图片的标签关联后，ImageTag 关联记录应被删除，但 Tag 记录本身应继续存在于数据库中，即使该标签不再关联任何图片。

**Validates: Requirements 5.2, 5.5**

### Property 12: 标签列表完整性

*For any* 数据库中的标签集合，SidebarViewModel 的 tags 列表应包含所有已创建的标签，且数量一致。

**Validates: Requirements 5.4**

### Property 13: 元数据往返一致性

*For any* 有效的 ImageInfo 对象，写入 SQLite 数据库后再读取，应产生与原始对象在所有字段上等价的对象（Id 除外，因为 Id 由数据库自动生成）。

**Validates: Requirements 6.4**

### Property 14: 搜索结果正确性

*For any* 关键词和图片/标签数据集，搜索结果中的每张图片应满足：文件名包含该关键词 OR 至少一个关联标签的名称包含该关键词。且所有满足条件的图片都应出现在结果中。

**Validates: Requirements 7.1**

### Property 15: 筛选正确性

*For any* 分类、标签和图片数据集，当同时指定分类和标签筛选条件时，结果中的每张图片应同时属于该分类且包含该标签。当仅指定分类时，结果应仅包含该分类的图片。当仅指定标签时，结果应仅包含包含该标签的图片。

**Validates: Requirements 4.4, 5.3, 7.3**

## 错误处理

### 文件系统错误

| 场景 | 处理方式 |
|------|----------|
| 源图片文件不存在或无法读取 | 跳过该文件，记录到 SkippedFiles，继续处理其他文件 |
| 存储目录磁盘空间不足 | 中止导入，通知用户已成功导入的文件数量 |
| 缩略图生成失败 | 显示默认占位图，不阻塞其他缩略图加载 |
| 图片文件被外部删除 | 在访问时检测，标记为缺失，显示占位图 |

### 数据库错误

| 场景 | 处理方式 |
|------|----------|
| SQLite 数据库文件损坏 | 启动时检测，提示用户，提供重建选项 |
| 并发写入冲突 | 使用 EF Core 的乐观并发控制，重试失败的操作 |
| 数据库迁移失败 | 记录错误日志，提示用户联系支持 |

### UI 错误

| 场景 | 处理方式 |
|------|----------|
| 大图预览加载失败 | 显示错误提示，允许用户关闭预览 |
| 拖拽导入无有效文件 | 显示提示信息，说明支持的文件格式 |

## 测试策略

### 测试框架

- **单元测试**: xUnit + FluentAssertions
- **属性测试**: FsCheck（.NET 生态中成熟的属性测试库）
- **Mocking**: NSubstitute

### 属性测试 (Property-Based Testing)

每个正确性属性对应一个属性测试，使用 FsCheck 生成随机输入：

- 每个属性测试至少运行 100 次迭代
- 每个测试用注释标注对应的设计文档属性编号
- 标注格式: **Feature: image-manager, Property {number}: {property_text}**
- 每个正确性属性由一个单独的属性测试实现

### 单元测试

单元测试聚焦于：
- 特定示例和边界条件（如空搜索、空分类）
- 组件间集成点
- 错误条件和异常处理

### 测试分层

| 层级 | 测试类型 | 覆盖范围 |
|------|----------|----------|
| Repository | 属性测试 + 单元测试 | 数据持久化往返、CRUD 操作、查询正确性 |
| Service | 属性测试 + 单元测试 | 导入逻辑、格式过滤、去重检测、搜索逻辑 |
| ViewModel | 单元测试 | 状态管理、命令执行、数据映射 |

### 测试数据

- 使用 FsCheck 的 Arbitrary 生成器创建随机 ImageInfo、Category、Tag 对象
- 使用 SQLite 内存数据库进行 Repository 层测试
- 使用 NSubstitute Mock 服务层依赖进行 ViewModel 测试
