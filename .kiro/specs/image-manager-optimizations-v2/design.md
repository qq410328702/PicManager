# 设计文档

## 概述

本设计文档描述对现有 WPF 图片管理应用的第二轮优化方案。优化分为五个方面：

1. **UI 渲染性能**：VirtualizingWrapPanel 替换、BitmapScalingMode 优化、缩略图内存按需释放
2. **集合更新优化**：增量更新替代全量重建
3. **IO 效率**：磁盘缓存哈希计算去重、导入并发化
4. **内存管理**：搜索缓存 LRU 容量限制
5. **架构清理**：DI 生命周期统一、移除无参构造函数、DeleteAsync 优化

所有优化基于现有 MVVM 架构，不改变整体分层结构。

## 架构

优化后的架构变更点：

```mermaid
graph TB
    subgraph View层
        ThumbnailGridView["ThumbnailGridView<br/>(VirtualizingWrapPanel)"]
    end

    subgraph ViewModel层
        ThumbnailGridViewModel["ThumbnailGridViewModel<br/>(增量更新 + 单构造函数)"]
        SidebarViewModel["SidebarViewModel<br/>(单构造函数)"]
    end

    subgraph Service层
        ThumbnailService["ThumbnailService<br/>(哈希计算优化)"]
        SearchService["SearchService<br/>(LRU 缓存)"]
        ImageImportService["ImageImportService<br/>(并发导入)"]
    end

    subgraph Data层
        ImageRepository["ImageRepository<br/>(ExecuteDeleteAsync + Singleton)"]
    end

    View层 --> ViewModel层
    ViewModel层 --> Service层
    ViewModel层 --> Data层
```

### 关键设计决策

| 决策 | 方案 | 理由 |
|------|------|------|
| VirtualizingWrapPanel | 自定义实现继承 VirtualizingPanel | 避免引入第三方依赖，WPF 提供了 VirtualizingPanel 基类可以扩展 |
| BitmapScalingMode | Fant | 在缩略图尺寸下视觉质量与 HighQuality 几乎无差异，但渲染开销更低 |
| 集合更新 | 排序时就地重排，切换时 Clear+Add | 排序不改变数据源，就地重排避免重建；切换时数据完全不同，Clear+Add 比 new 更高效 |
| 哈希计算 | 入口处计算一次，参数传递 | 消除重复 IO，大文件场景下性能提升显著 |
| 搜索缓存 | LRU Dictionary，上限 100 | 与 ThumbnailService 的 LRU 缓存模式一致，100 条足够覆盖常用搜索 |
| 导入并发 | SemaphoreSlim(5) + 串行写数据库 | 哈希计算和文件复制是 IO 密集型可并发，数据库写入串行避免并发冲突 |
| 缩略图内存释放 | 配合 VirtualizingWrapPanel 的容器回收机制 | 虚拟化面板回收容器时清空 Thumbnail 引用，重新可见时重新加载 |

## 组件与接口

### 1. VirtualizingWrapPanel（新增）

```csharp
// src/ImageManager/Controls/VirtualizingWrapPanel.cs
public class VirtualizingWrapPanel : VirtualizingPanel, IScrollInfo
{
    // 子项固定尺寸（简化布局计算）
    public double ItemWidth { get; set; } = 200;
    public double ItemHeight { get; set; } = 230;

    // IScrollInfo 实现
    public ScrollViewer? ScrollOwner { get; set; }
    public bool CanHorizontallyScroll { get; set; }
    public bool CanVerticallyScroll { get; set; }
    public double ExtentWidth { get; }
    public double ExtentHeight { get; }
    public double ViewportWidth { get; }
    public double ViewportHeight { get; }
    public double HorizontalOffset { get; }
    public double VerticalOffset { get; }

    // 核心虚拟化方法
    protected override Size MeasureOverride(Size availableSize)
    {
        // 1. 计算每行可容纳的项数
        // 2. 计算可见行范围
        // 3. 仅为可见范围内的项生成/回收容器
        // 4. 测量可见容器
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        // 按网格布局排列可见容器
    }

    // 容器回收时清空缩略图引用（需求 10）
    protected override void OnCleanUpVirtualizedItem(CleanUpVirtualizedItemEventArgs e)
    {
        if (e.Value is ThumbnailItem item)
        {
            item.Thumbnail = null; // 释放 BitmapImage 内存
        }
    }
}
```

### 2. ThumbnailService（改造）

```csharp
public class ThumbnailService : IThumbnailService
{
    public async Task<BitmapImage> GetThumbnailAsync(string imagePath, int size = 200)
    {
        var cacheKey = BuildCacheKey(imagePath, size);

        // 1. 检查内存 LRU 缓存（不需要哈希）
        // ...

        // 2. 计算哈希（仅一次）
        var fileHash = await FileHashHelper.ComputeHashAsync(imagePath);

        // 3. 检查磁盘缓存（传入已计算的哈希）
        var diskCached = TryLoadFromDiskCache(fileHash, size);
        if (diskCached != null) { /* 加入内存缓存并返回 */ }

        // 4. 生成新缩略图
        var thumbnail = await Task.Run(() => GenerateThumbnail(imagePath, size));

        // 5. 写入磁盘缓存（传入已计算的哈希）
        TryWriteToDiskCache(fileHash, size, thumbnail);

        // 6. 加入内存缓存
        AddToMemoryCache(cacheKey, thumbnail);
        return thumbnail;
    }

    // 改造：接受预计算的哈希值，不再内部计算
    private string GetDiskCacheFilePath(string fileHash, int size)
    {
        return Path.Combine(_diskCachePath!, $"{fileHash}_{size}.jpg");
    }

    private BitmapImage? TryLoadFromDiskCache(string fileHash, int size) { /* ... */ }
    private void TryWriteToDiskCache(string fileHash, int size, BitmapImage thumbnail) { /* ... */ }
}
```

### 3. SearchService（改造）

```csharp
public class SearchService : ISearchService
{
    private readonly IImageRepository _imageRepository;
    private readonly int _maxCacheSize;
    private readonly Dictionary<string, LinkedListNode<SearchCacheEntry>> _cacheMap;
    private readonly LinkedList<SearchCacheEntry> _cacheList;
    private readonly object _cacheLock = new();

    private record SearchCacheEntry(string Key, List<ImageInfo> Results);

    public SearchService(IImageRepository imageRepository, int maxCacheSize = 100)
    {
        _imageRepository = imageRepository;
        _maxCacheSize = maxCacheSize;
        _cacheMap = new Dictionary<string, LinkedListNode<SearchCacheEntry>>(maxCacheSize);
        _cacheList = new LinkedList<SearchCacheEntry>();
    }

    public async Task<List<ImageInfo>> SearchAsync(string keyword, int? categoryId, int? tagId)
    {
        var cacheKey = $"{keyword}|{categoryId}|{tagId}";

        lock (_cacheLock)
        {
            if (_cacheMap.TryGetValue(cacheKey, out var node))
            {
                _cacheList.Remove(node);
                _cacheList.AddFirst(node);
                return node.Value.Results;
            }
        }

        var results = await _imageRepository.SearchAsync(keyword, categoryId, tagId);

        lock (_cacheLock)
        {
            if (_cacheMap.Count >= _maxCacheSize)
            {
                var lru = _cacheList.Last!;
                _cacheList.RemoveLast();
                _cacheMap.Remove(lru.Value.Key);
            }
            var entry = new SearchCacheEntry(cacheKey, results);
            var newNode = _cacheList.AddFirst(entry);
            _cacheMap[cacheKey] = newNode;
        }

        return results;
    }

    public void InvalidateCache()
    {
        lock (_cacheLock)
        {
            _cacheMap.Clear();
            _cacheList.Clear();
        }
    }
}
```

### 4. ThumbnailGridViewModel（改造）

```csharp
public partial class ThumbnailGridViewModel : ObservableObject
{
    // 移除无参构造函数和单参数构造函数
    // 所有依赖字段改为非空
    private readonly IThumbnailService _thumbnailService;
    private readonly IDialogService _dialogService;
    private readonly IImageRepository _imageRepository;
    private readonly ISearchService _searchService;
    private readonly ICategoryRepository _categoryRepository;
    private readonly ITagRepository _tagRepository;

    // 唯一构造函数
    public ThumbnailGridViewModel(
        IThumbnailService thumbnailService,
        IDialogService dialogService,
        IImageRepository imageRepository,
        ISearchService searchService,
        ICategoryRepository categoryRepository,
        ITagRepository tagRepository)
    {
        _thumbnailService = thumbnailService;
        _dialogService = dialogService;
        _imageRepository = imageRepository;
        _searchService = searchService;
        _categoryRepository = categoryRepository;
        _tagRepository = tagRepository;
    }

    // 改造：增量更新
    public void UpdateImages(IEnumerable<ImageInfo> newImages)
    {
        var imageList = newImages.ToList();
        Images = new ObservableCollection<ImageInfo>(imageList);

        // 使用 Clear + Add 而非 new ObservableCollection
        Items.Clear();
        foreach (var img in imageList)
        {
            Items.Add(new ThumbnailItem
            {
                ImageId = img.Id,
                FileName = img.FileName,
                FilePath = img.StoragePath,
                FileSize = img.FileSize,
                ImportedAt = img.ImportedAt
            });
        }

        SyncSelectedItems();
        _lastSelectedIndex = -1;
        ApplySort();
        _ = LoadThumbnailsAsync(Items.ToList());
    }

    // 改造：排序时就地重排
    private void ApplySort()
    {
        if (Items.Count == 0) return;

        var sorted = /* ... 排序逻辑不变 ... */;
        var sortedList = sorted.ToList();

        // 就地重排：移动项到正确位置
        for (int i = 0; i < sortedList.Count; i++)
        {
            var currentIndex = Items.IndexOf(sortedList[i]);
            if (currentIndex != i)
            {
                Items.Move(currentIndex, i);
            }
        }
    }
}
```

### 5. SidebarViewModel（改造）

```csharp
public partial class SidebarViewModel : ObservableObject
{
    // 移除无参构造函数，所有字段改为非空
    private readonly ICategoryRepository _categoryRepository;
    private readonly ITagRepository _tagRepository;
    private readonly IDialogService _dialogService;
    private readonly ISearchService _searchService;

    public SidebarViewModel(
        ICategoryRepository categoryRepository,
        ITagRepository tagRepository,
        IDialogService dialogService,
        ISearchService searchService)
    {
        _categoryRepository = categoryRepository;
        _tagRepository = tagRepository;
        _dialogService = dialogService;
        _searchService = searchService;
    }

    // 移除所有 if (_repo == null) return 守卫
}
```

### 6. ImageRepository.DeleteAsync（改造）

```csharp
public async Task DeleteAsync(int imageId)
{
    await using var context = await _contextFactory.CreateDbContextAsync();
    await context.Images.Where(i => i.Id == imageId).ExecuteDeleteAsync();
    // ExecuteDeleteAsync 对不存在的记录返回 0 affected rows，不抛异常
}
```

### 7. ImageImportService（改造）

```csharp
public class ImageImportService : IImageImportService
{
    public async Task<ImportResult> ImportFilesAsync(
        IEnumerable<string> filePaths,
        ImportMode mode = ImportMode.Copy,
        IProgress<ImportProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var fileList = filePaths.ToList();
        var total = fileList.Count;
        var completed = 0;

        // 阶段 1：并发计算哈希 + 检查重复
        var semaphore = new SemaphoreSlim(5, 5);
        var prepResults = await Task.WhenAll(fileList.Select(async filePath =>
        {
            await semaphore.WaitAsync(cancellationToken);
            try
            {
                if (!File.Exists(filePath) || !IsSupportedFormat(filePath))
                    return (filePath, Hash: (string?)null, Status: "skipped");

                var hash = await FileHashHelper.ComputeHashAsync(filePath);
                var existing = await _imageRepository.GetByHashAsync(hash);
                if (existing != null)
                    return (filePath, Hash: hash, Status: "duplicate");

                return (filePath, Hash: hash, Status: "ready");
            }
            finally { semaphore.Release(); }
        }));

        // 阶段 2：串行写入数据库（避免并发冲突）+ 并发文件复制
        var importedImages = new List<ImageInfo>();
        var skippedFiles = prepResults.Where(r => r.Status == "skipped").Select(r => r.filePath).ToList();
        var duplicateFiles = prepResults.Where(r => r.Status == "duplicate").Select(r => r.filePath).ToList();

        foreach (var prep in prepResults.Where(r => r.Status == "ready"))
        {
            cancellationToken.ThrowIfCancellationRequested();
            Interlocked.Increment(ref completed);
            progress?.Report(new ImportProgress(completed, total, Path.GetFileName(prep.filePath)));

            // 文件复制 + 数据库写入（串行）
            // ... 现有逻辑 ...
        }

        return new ImportResult(importedImages, skippedFiles, duplicateFiles);
    }
}
```

### 8. App.xaml.cs DI 配置（改造）

```csharp
private static void ConfigureServices(IServiceCollection services)
{
    // Repository 改为 Singleton（无状态，通过 factory 创建 context）
    services.AddSingleton<IImageRepository, ImageRepository>();
    services.AddSingleton<ICategoryRepository, CategoryRepository>();
    services.AddSingleton<ITagRepository, TagRepository>();

    // Services 保持 Singleton
    services.AddSingleton<IThumbnailService>(sp => new ThumbnailService());
    services.AddSingleton<ISearchService>(sp =>
        new SearchService(sp.GetRequiredService<IImageRepository>(), maxCacheSize: 100));

    // ViewModels 保持 Transient（每次请求新实例）
    // 移除无参构造函数后，DI 自动使用唯一构造函数
}
```

## 数据模型

现有数据模型无需修改。

新增 VirtualizingWrapPanel 控件位于 `src/ImageManager/Controls/` 目录。

## 正确性属性

### Property 1: 集合更新后内容一致性

*For any* 图片列表，调用 UpdateImages 后，Items 集合中的 ImageId 集合应与输入图片列表的 Id 集合完全一致（相同元素、相同数量）。

**Validates: Requirements 3.3**

### Property 2: 排序后集合引用不变性

*For any* 非空图片列表和排序方式，调用 ApplySort 后，Items 集合应为同一个 ObservableCollection 实例（引用不变），且包含与排序前完全相同的元素集合。

**Validates: Requirements 3.1**

### Property 3: 搜索缓存容量上限不变量

*For any* 超过缓存上限数量的不同搜索参数序列，执行搜索后缓存条目数应始终不超过设定的上限值。

**Validates: Requirements 5.1, 5.3**

### Property 4: 搜索缓存 LRU 淘汰正确性

*For any* 恰好填满缓存后再插入一个新条目的场景，最久未访问的条目应被淘汰，而最近访问的条目应保留在缓存中。

**Validates: Requirements 5.2**

### Property 5: 并发导入结果一致性

*For any* 文件路径列表（包含有效文件、无效文件和重复文件的混合），并发导入后的已导入数 + 已跳过数 + 重复数应等于输入文件总数。

**Validates: Requirements 8.3**

### Property 6: 磁盘缓存哈希计算次数上限

*For any* 有效的图片文件路径，调用 GetThumbnailAsync 时，FileHashHelper.ComputeHashAsync 的调用次数应不超过 1 次（内存缓存命中时为 0 次）。

**Validates: Requirements 4.1, 4.3**

## 错误处理

### VirtualizingWrapPanel

| 场景 | 处理方式 |
|------|----------|
| ItemsSource 为空 | 不生成任何容器，显示空状态 |
| 容器回收时 Thumbnail 清空失败 | 忽略，不影响虚拟化流程 |

### 导入并发

| 场景 | 处理方式 |
|------|----------|
| 并发哈希计算中某文件读取失败 | 标记为 skipped，继续处理其余文件 |
| 取消操作 | 通过 CancellationToken 传播，已完成的导入保留 |

### 搜索缓存

| 场景 | 处理方式 |
|------|----------|
| 并发访问缓存 | 通过 lock 保证线程安全 |
| 缓存淘汰时 List<ImageInfo> 仍被引用 | GC 自动回收，无需手动处理 |

## 测试策略

### 测试框架

- **单元测试**: xUnit + FluentAssertions
- **属性测试**: FsCheck
- **Mocking**: NSubstitute

### 属性测试 (Property-Based Testing)

每个正确性属性对应一个属性测试，使用 FsCheck 生成随机输入：

- 每个属性测试至少运行 100 次迭代
- 每个测试用注释标注对应的设计文档属性编号
- 标注格式: **Feature: image-manager-optimizations-v2, Property {number}: {property_text}**

### 单元测试

单元测试聚焦于：
- ImageRepository.DeleteAsync 使用 ExecuteDeleteAsync 的行为验证
- DI 生命周期配置验证
- VirtualizingWrapPanel 的布局计算逻辑（不依赖渲染）
- 边界条件（空列表、单元素列表等）

### 测试分层

| 层级 | 测试类型 | 覆盖范围 |
|------|----------|----------|
| ViewModel | 属性测试 + 单元测试 | 集合更新一致性、排序引用不变性 |
| Service | 属性测试 + 单元测试 | 搜索缓存 LRU、哈希计算次数、并发导入 |
| Repository | 单元测试 | ExecuteDeleteAsync 行为 |

### 测试数据

- 使用 FsCheck 的 Arbitrary 生成器创建随机 ImageInfo 列表
- 使用 SQLite 内存数据库进行 Repository 层测试
- 使用 NSubstitute Mock 服务层依赖进行 ViewModel 测试
- 使用临时文件进行导入并发测试
