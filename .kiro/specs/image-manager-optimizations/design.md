# 设计文档

## 概述

本设计文档描述对现有 WPF 图片管理应用的优化方案。优化分为四个方面：

1. **体验优化**：统一 Fluent 弹窗、并发缩略图加载、预览左右切换、防抖实时搜索
2. **性能优化**：缩略图磁盘缓存、搜索内存缓存、删除查询优化
3. **架构改进**：IDialogService 统一弹窗管理、构造函数简化、数据层修复
4. **功能扩展**：批量操作、图片排序、右键菜单

所有优化基于现有 MVVM 架构，不改变整体分层结构。

## 架构

优化后的架构在现有基础上新增 IDialogService 接口和 Disk Cache 层：

```mermaid
graph TB
    subgraph View层
        MainWindow[MainWindow]
        SidebarView[SidebarView]
        ThumbnailGridView[ThumbnailGridView]
        ImagePreviewView[ImagePreviewView]
        ToolbarView[ToolbarView]
        FluentInputDialog[FluentInputDialog]
    end

    subgraph ViewModel层
        MainViewModel[MainViewModel]
        SidebarViewModel[SidebarViewModel]
        ThumbnailGridViewModel[ThumbnailGridViewModel]
        ImagePreviewViewModel[ImagePreviewViewModel]
    end

    subgraph Service层
        DialogService[DialogService : IDialogService]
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

    subgraph 缓存层
        MemoryCache[LRU 内存缓存]
        DiskCache[磁盘缓存 thumbnails/]
        SearchCache[搜索内存缓存]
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
    ThumbnailService --> MemoryCache
    ThumbnailService --> DiskCache
    DiskCache --> FileSystem
    SearchService --> SearchCache
    DialogService --> FluentInputDialog
end
```

### 关键设计决策

| 决策 | 方案 | 理由 |
|------|------|------|
| 并发控制 | SemaphoreSlim(5) | 避免同时打开过多文件句柄，5 是 IO 密集型任务的合理并发数 |
| 磁盘缓存键 | `{fileHash}_{size}.jpg` | 哈希值保证唯一性，尺寸参数支持多分辨率缓存 |
| 搜索防抖 | CancellationTokenSource + Task.Delay | .NET 原生方案，无需额外依赖 |
| 搜索缓存 | Dictionary + 数据变更时清除 | 简单有效，避免过期策略的复杂性 |
| 删除优化 | ExecuteDeleteAsync | EF Core 7+ 原生支持，单次 SQL 操作 |
| 弹窗服务 | IDialogService 接口 | 解耦 View 和 ViewModel，提高可测试性 |

## 组件与接口

### 1. IDialogService（新增）

```csharp
public interface IDialogService
{
    Task<ImportMode?> ShowImportModeDialogAsync();
    Task<bool> ShowConfirmDeleteDialogAsync(string fileName);
    void ShowImportResultDialog(ImportResult result);
    Task<string?> ShowInputDialogAsync(string title, string prompt, string defaultValue = "");
}

public class DialogService : IDialogService
{
    private readonly Window _owner;

    public DialogService(Window owner) => _owner = owner;

    public Task<ImportMode?> ShowImportModeDialogAsync()
    {
        var dialog = new ImportModeDialog { Owner = _owner };
        dialog.ShowDialog();
        return Task.FromResult(dialog.SelectedMode);
    }

    public Task<bool> ShowConfirmDeleteDialogAsync(string fileName)
    {
        var dialog = new ConfirmDeleteDialog(fileName) { Owner = _owner };
        dialog.ShowDialog();
        return Task.FromResult(dialog.Confirmed);
    }

    public void ShowImportResultDialog(ImportResult result) { /* ... */ }

    public Task<string?> ShowInputDialogAsync(string title, string prompt, string defaultValue = "")
    {
        var dialog = new FluentInputDialog(title, prompt, defaultValue) { Owner = _owner };
        dialog.ShowDialog();
        return Task.FromResult(dialog.ResultText);
    }
}
```

### 2. FluentInputDialog（新增）

```xml
<!-- FluentInputDialog.xaml - 使用 wpfui 的 FluentWindow 基类 -->
<ui:FluentWindow>
    <StackPanel Margin="24">
        <TextBlock x:Name="TitleText" Style="{StaticResource SubtitleTextBlockStyle}" />
        <TextBlock x:Name="PromptText" Margin="0,8,0,0" />
        <ui:TextBox x:Name="InputBox" Margin="0,12,0,0" />
        <StackPanel Orientation="Horizontal" HorizontalAlignment="Right" Margin="0,16,0,0">
            <ui:Button Content="取消" Click="CancelButton_Click" />
            <ui:Button Content="确定" Appearance="Primary" Click="ConfirmButton_Click" Margin="8,0,0,0" />
        </StackPanel>
    </StackPanel>
</ui:FluentWindow>
```

```csharp
public partial class FluentInputDialog : FluentWindow
{
    public string? ResultText { get; private set; }

    public FluentInputDialog(string title, string prompt, string defaultValue = "")
    {
        InitializeComponent();
        TitleText.Text = title;
        PromptText.Text = prompt;
        InputBox.Text = defaultValue;
    }

    private void ConfirmButton_Click(object sender, RoutedEventArgs e)
    {
        ResultText = InputBox.Text;
        Close();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        ResultText = null;
        Close();
    }
}
```

### 3. IThumbnailService（扩展）

```csharp
public interface IThumbnailService
{
    // 现有方法
    Task<BitmapImage> GetThumbnailAsync(string imagePath, int size = 200);
    void ClearCache();
    void EvictFromCache(string imagePath);

    // 新增：磁盘缓存相关
    void SetDiskCachePath(string path);
    Task CleanupDiskCacheAsync(string imagePath);
}
```

ThumbnailService 内部改造：

```csharp
public class ThumbnailService : IThumbnailService
{
    private string? _diskCachePath;
    private readonly SemaphoreSlim _concurrencySemaphore = new(5, 5);

    // 查找顺序：内存缓存 → 磁盘缓存 → 生成新缩略图
    public async Task<BitmapImage> GetThumbnailAsync(string imagePath, int size = 200)
    {
        // 1. 检查内存 LRU 缓存
        // 2. 检查磁盘缓存（thumbnails/{hash}_{size}.jpg）
        // 3. 生成缩略图，写入磁盘缓存，加入内存缓存
    }
}
```

### 4. ThumbnailGridViewModel（扩展）

```csharp
public partial class ThumbnailGridViewModel : ObservableObject
{
    // 新增：多选支持
    [ObservableProperty]
    private ObservableCollection<ThumbnailItem> selectedItems = new();

    [ObservableProperty]
    private bool isMultiSelectMode;

    // 新增：排序
    [ObservableProperty]
    private SortMode currentSortMode = SortMode.ImportTimeDesc;

    // 新增：并发加载（替换原有串行 foreach）
    private async Task LoadThumbnailsConcurrentlyAsync(List<ThumbnailItem> items)
    {
        var semaphore = new SemaphoreSlim(5, 5);
        var tasks = items.Select(async item =>
        {
            await semaphore.WaitAsync();
            try
            {
                item.Thumbnail = await _thumbnailService.GetThumbnailAsync(item.FilePath);
            }
            catch { /* 跳过失败项 */ }
            finally { semaphore.Release(); }
        });
        await Task.WhenAll(tasks);
    }

    // 新增：排序
    [RelayCommand]
    private void Sort(SortMode mode) { /* 对 Items 重新排序 */ }

    // 新增：批量操作
    [RelayCommand]
    private Task BatchDeleteAsync() { /* 批量删除选中项 */ }

    [RelayCommand]
    private Task BatchChangeCategoryAsync(Category category) { /* 批量修改分类 */ }

    [RelayCommand]
    private Task BatchAddTagAsync(string tagName) { /* 批量打标签 */ }
}

public enum SortMode
{
    ImportTimeDesc,
    ImportTimeAsc,
    FileNameAsc,
    FileNameDesc,
    FileSizeAsc,
    FileSizeDesc
}
```

### 5. ThumbnailItem（扩展）

```csharp
public partial class ThumbnailItem : ObservableObject
{
    public int ImageId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public long FileSize { get; set; }
    public DateTime ImportedAt { get; set; }

    [ObservableProperty]
    private BitmapImage? thumbnail;

    [ObservableProperty]
    private bool isSelected;
}
```

### 6. ImagePreviewViewModel（改造）

```csharp
public partial class ImagePreviewViewModel : ObservableObject
{
    private readonly ITagRepository _tagRepository;
    private readonly IImageRepository _imageRepository;
    private readonly ICategoryRepository _categoryRepository;
    private readonly IDialogService _dialogService;

    // 新增：图片列表和当前索引，支持左右切换
    private IReadOnlyList<ImageInfo> _imageList = Array.Empty<ImageInfo>();
    private int _currentIndex;

    [ObservableProperty]
    private bool canGoNext;

    [ObservableProperty]
    private bool canGoPrevious;

    // 唯一构造函数
    public ImagePreviewViewModel(
        ITagRepository tagRepository,
        IImageRepository imageRepository,
        ICategoryRepository categoryRepository,
        IDialogService dialogService)
    {
        _tagRepository = tagRepository;
        _imageRepository = imageRepository;
        _categoryRepository = categoryRepository;
        _dialogService = dialogService;
    }

    public void SetImageList(IReadOnlyList<ImageInfo> images, int startIndex)
    {
        _imageList = images;
        _currentIndex = startIndex;
        UpdateNavigationState();
    }

    [RelayCommand]
    private async Task GoNextAsync()
    {
        if (_currentIndex < _imageList.Count - 1)
        {
            _currentIndex++;
            await LoadImageAsync(_imageList[_currentIndex]);
            UpdateNavigationState();
        }
    }

    [RelayCommand]
    private async Task GoPreviousAsync()
    {
        if (_currentIndex > 0)
        {
            _currentIndex--;
            await LoadImageAsync(_imageList[_currentIndex]);
            UpdateNavigationState();
        }
    }

    private void UpdateNavigationState()
    {
        CanGoNext = _currentIndex < _imageList.Count - 1;
        CanGoPrevious = _currentIndex > 0;
    }
}
```

### 7. SearchService（改造）

```csharp
public class SearchService : ISearchService
{
    private readonly IImageRepository _imageRepository;
    private readonly Dictionary<string, List<ImageInfo>> _cache = new();

    public async Task<List<ImageInfo>> SearchAsync(string keyword, int? categoryId, int? tagId)
    {
        var cacheKey = $"{keyword}|{categoryId}|{tagId}";
        if (_cache.TryGetValue(cacheKey, out var cached))
            return cached;

        var results = await _imageRepository.SearchAsync(keyword, categoryId, tagId);
        _cache[cacheKey] = results;
        return results;
    }

    public void InvalidateCache() => _cache.Clear();
}
```

### 8. ImageRepository.DeleteAsync（优化）

```csharp
public async Task DeleteAsync(int imageId)
{
    await using var context = await _contextFactory.CreateDbContextAsync();
    await context.Images.Where(i => i.Id == imageId).ExecuteDeleteAsync();
}
```

### 9. MainViewModel（改造）

```csharp
public partial class MainViewModel : ObservableObject
{
    private readonly IDialogService _dialogService;
    private CancellationTokenSource? _searchCts;

    // 移除所有回调委托（AskImportMode、ShowImportResult 等）
    // 改为通过 IDialogService 调用

    // 防抖搜索
    partial void OnSearchTextChanged(string value)
    {
        _searchCts?.Cancel();
        _searchCts = new CancellationTokenSource();
        _ = DebouncedSearchAsync(_searchCts.Token);
    }

    private async Task DebouncedSearchAsync(CancellationToken ct)
    {
        try
        {
            await Task.Delay(300, ct);
            if (!ct.IsCancellationRequested)
                await RefreshThumbnailGridAsync();
        }
        catch (TaskCanceledException) { /* 被新输入取消，忽略 */ }
    }
}
```

## 数据模型

现有数据模型无需修改。ThumbnailItem 新增 `IsSelected`、`FileSize`、`ImportedAt` 属性用于多选和排序。

新增排序枚举：

```csharp
public enum SortMode
{
    ImportTimeDesc,  // 导入时间降序（默认）
    ImportTimeAsc,   // 导入时间升序
    FileNameAsc,     // 文件名升序
    FileNameDesc,    // 文件名降序
    FileSizeAsc,     // 文件大小升序
    FileSizeDesc     // 文件大小降序
}
```

磁盘缓存文件命名规则：
- 路径：`{appBaseDir}/thumbnails/{fileHash}_{size}.jpg`
- 示例：`thumbnails/a1b2c3d4e5f6_200.jpg`


## 正确性属性

*属性（Property）是一种在系统所有有效执行中都应成立的特征或行为——本质上是对系统应做什么的形式化陈述。属性是人类可读规范与机器可验证正确性保证之间的桥梁。*

### Property 1: FluentInputDialog 参数存储正确性

*For any* 标题字符串、提示文本字符串和默认值字符串，构造 FluentInputDialog 后，对话框应正确存储并展示这三个参数值。

**Validates: Requirements 1.3**

### Property 2: 并发缩略图加载数量不变性

*For any* 包含 N 张图片的列表，并发加载完成后，Thumbnail_Grid 中的缩略图项总数应等于 N（无论其中有多少张加载成功或失败）。

**Validates: Requirements 2.3**

### Property 3: 预览导航状态正确性

*For any* 包含至少一张图片的列表和任意有效索引 i，当 i > 0 时 CanGoPrevious 应为 true，当 i < 列表长度 - 1 时 CanGoNext 应为 true；当 i == 0 时 CanGoPrevious 应为 false，当 i == 列表长度 - 1 时 CanGoNext 应为 false。

**Validates: Requirements 3.1, 3.2, 3.5, 3.6**

### Property 4: 预览导航切换正确性

*For any* 包含至少两张图片的列表和任意有效索引 i，执行 GoNext 后当前图片应为列表中索引 i+1 的图片；执行 GoPrevious 后当前图片应为列表中索引 i-1 的图片。

**Validates: Requirements 3.3, 3.4**

### Property 5: 搜索防抖取消正确性

*For any* 连续 N 次（N > 1）快速输入的搜索文本序列，仅最后一次输入的搜索请求应被执行，前 N-1 次请求应被取消。

**Validates: Requirements 4.2**

### Property 6: 磁盘缓存文件创建

*For any* 有效的图片文件路径和缩略图尺寸，首次生成缩略图后，thumbnails/ 目录中应存在以该图片哈希值和尺寸命名的缓存文件。

**Validates: Requirements 5.1, 5.3**

### Property 7: 磁盘缓存往返一致性

*For any* 有效的缩略图 BitmapImage，写入磁盘缓存后再读取，生成的 BitmapImage 的像素宽度和像素高度应与原始缩略图一致。

**Validates: Requirements 5.4**

### Property 8: 磁盘缓存清理

*For any* 已缓存的缩略图，当调用清理方法时，对应的磁盘缓存文件应被删除。

**Validates: Requirements 5.5**

### Property 9: 搜索缓存与数据库一致性

*For any* 搜索参数组合（关键词、分类 ID、标签 ID），缓存命中返回的结果集合应与直接查询数据库返回的结果集合在内容上完全一致。

**Validates: Requirements 6.1, 6.3**

### Property 10: 搜索缓存失效正确性

*For any* 已缓存的搜索结果，当调用 InvalidateCache 后，下一次相同参数的搜索应重新查询数据库而非返回旧缓存。

**Validates: Requirements 6.2**

### Property 11: 分类删除级联正确性

*For any* 包含图片的分类，删除该分类后，分类记录不再存在于数据库中，且原属于该分类的所有图片记录仍然存在（CategoryId 变为 null），无外键约束违反。

**Validates: Requirements 8.1, 8.3**

### Property 12: 标签删除级联正确性

*For any* 关联了图片的标签，删除该标签后，标签记录和所有关联的 ImageTag 记录均不再存在于数据库中，且原关联的图片记录仍然存在，无外键约束违反。

**Validates: Requirements 8.2, 8.3**

### Property 13: 批量删除完整性

*For any* 选中的图片集合，执行批量删除后，所有选中图片的元数据记录应从数据库中移除。

**Validates: Requirements 11.2**

### Property 14: 批量分类更新一致性

*For any* 选中的图片集合和目标分类，执行批量修改分类后，所有选中图片的 CategoryId 应等于目标分类的 Id。

**Validates: Requirements 11.3**

### Property 15: 批量标签添加一致性

*For any* 选中的图片集合和标签名称，执行批量打标签后，所有选中图片应与该标签存在关联记录。

**Validates: Requirements 11.4**

### Property 16: 排序正确性与集合不变性

*For any* 图片列表和排序方式，排序后的列表应满足：(1) 列表长度与排序前相同；(2) 列表包含与排序前完全相同的图片集合；(3) 相邻元素满足所选排序条件的顺序关系。

**Validates: Requirements 12.2, 12.4**

## 错误处理

### 缩略图加载错误

| 场景 | 处理方式 |
|------|----------|
| 并发加载中某张缩略图生成失败 | 跳过该项（Thumbnail 保持 null），继续加载其余缩略图 |
| 磁盘缓存目录不存在 | 自动创建 thumbnails/ 目录 |
| 磁盘缓存文件损坏 | 删除损坏文件，重新生成缩略图 |
| 磁盘缓存写入失败（权限/空间） | 仅使用内存缓存，不阻塞功能 |

### 搜索错误

| 场景 | 处理方式 |
|------|----------|
| 防抖期间数据库查询失败 | 记录错误，保持当前显示内容不变 |
| 缓存数据与数据库不一致 | 数据变更时主动清除缓存 |

### 批量操作错误

| 场景 | 处理方式 |
|------|----------|
| 批量删除中某张图片文件删除失败 | 继续处理其余图片，操作完成后汇总报告失败项 |
| 批量修改分类时目标分类已被删除 | 中止操作，提示用户刷新分类列表 |

### 预览导航错误

| 场景 | 处理方式 |
|------|----------|
| 切换到下一张时图片文件不存在 | 显示占位图，允许继续切换 |
| 图片列表在预览期间发生变化 | 关闭预览，刷新缩略图网格 |

## 测试策略

### 测试框架

- **单元测试**: xUnit + FluentAssertions
- **属性测试**: FsCheck（.NET 生态中成熟的属性测试库）
- **Mocking**: NSubstitute

### 属性测试 (Property-Based Testing)

每个正确性属性对应一个属性测试，使用 FsCheck 生成随机输入：

- 每个属性测试至少运行 100 次迭代
- 每个测试用注释标注对应的设计文档属性编号
- 标注格式: **Feature: image-manager-optimizations, Property {number}: {property_text}**
- 每个正确性属性由一个单独的属性测试实现

### 单元测试

单元测试聚焦于：
- 特定示例和边界条件（如空列表排序、删除不存在的图片）
- 组件间集成点（如 IDialogService 与 ViewModel 的交互）
- 错误条件和异常处理
- 右键菜单操作的具体示例

### 测试分层

| 层级 | 测试类型 | 覆盖范围 |
|------|----------|----------|
| Repository | 属性测试 + 单元测试 | 删除级联、ExecuteDeleteAsync、批量操作 |
| Service | 属性测试 + 单元测试 | 磁盘缓存往返、搜索缓存一致性、并发加载 |
| ViewModel | 属性测试 + 单元测试 | 导航状态、排序正确性、防抖取消、批量操作 |

### 测试数据

- 使用 FsCheck 的 Arbitrary 生成器创建随机 ImageInfo、Category、Tag 对象
- 使用 SQLite 内存数据库进行 Repository 层测试
- 使用 NSubstitute Mock 服务层依赖进行 ViewModel 测试
- 使用临时目录进行磁盘缓存测试，测试后清理
