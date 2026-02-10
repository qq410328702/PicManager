# 实现计划: Image Manager 优化 V2

## 概述

基于设计文档，将第二轮优化分为增量式任务。优先实现架构清理和性能优化（影响面小、风险低），再实现 UI 层改动（VirtualizingWrapPanel）。每个任务确保代码始终可编译运行。

## 任务

- [x] 1. 架构清理：DI 生命周期统一与无参构造函数移除
  - [x] 1.1 将 Repository 注册改为 Singleton
    - 修改 `src/ImageManager/App.xaml.cs` 中的 DI 配置
    - 将 `IImageRepository`、`ICategoryRepository`、`ITagRepository` 的注册从 `AddTransient` 改为 `AddSingleton`
    - _Requirements: 7.1, 7.2_

  - [x] 1.2 移除 ThumbnailGridViewModel 的无参和单参数构造函数
    - 修改 `src/ImageManager/ViewModels/ThumbnailGridViewModel.cs`，移除无参构造函数和仅接受 IThumbnailService 的构造函数
    - 将所有依赖字段从 nullable（`IThumbnailService?`）改为非空（`IThumbnailService`）
    - 移除所有 `if (_xxx == null) return` 守卫代码
    - _Requirements: 9.2, 9.3_

  - [x] 1.3 移除 SidebarViewModel 的无参构造函数
    - 修改 `src/ImageManager/ViewModels/SidebarViewModel.cs`，移除无参构造函数
    - 将所有依赖字段从 nullable 改为非空
    - 移除所有 null 检查守卫代码
    - _Requirements: 9.1, 9.3_

  - [x] 1.4 更新所有受影响的测试文件
    - 更新 `tests/` 下所有使用无参构造函数创建 ThumbnailGridViewModel 和 SidebarViewModel 的测试
    - 改为通过 NSubstitute Mock 提供所有依赖参数
    - _Requirements: 9.4_

- [x] 2. ImageRepository.DeleteAsync 优化
  - [x] 2.1 将 DeleteAsync 改为 ExecuteDeleteAsync
    - 修改 `src/ImageManager/Data/ImageRepository.cs` 的 `DeleteAsync` 方法
    - 将 `FindAsync` + `Remove` + `SaveChangesAsync` 改为 `ExecuteDeleteAsync` 单次操作
    - 确保删除不存在的记录时不抛出异常
    - _Requirements: 6.1, 6.2_

- [x] 3. 磁盘缓存哈希计算优化
  - [x] 3.1 重构 ThumbnailService 消除重复哈希计算
    - 修改 `src/ImageManager/Services/ThumbnailService.cs` 的 `GetThumbnailAsync` 方法
    - 在入口处计算一次文件哈希，将哈希值传递给 `TryLoadFromDiskCache` 和 `TryWriteToDiskCache`
    - 将 `GetDiskCacheFilePathAsync` 改为同步方法 `GetDiskCacheFilePath(string fileHash, int size)`，不再内部计算哈希
    - 将 `TryLoadFromDiskCacheAsync` 和 `TryWriteToDiskCacheAsync` 的签名改为接受 `string fileHash` 参数
    - _Requirements: 4.1, 4.2_

  - [x] 3.2 编写哈希计算次数属性测试
    - **Property 6: 磁盘缓存哈希计算次数上限**
    - 使用可计数的包装器或 Mock 验证 ComputeHashAsync 调用次数
    - **Validates: Requirements 4.1, 4.3**

- [x] 4. 搜索缓存 LRU 容量限制
  - [x] 4.1 将 SearchService 缓存改为 LRU 实现
    - 修改 `src/ImageManager/Services/SearchService.cs`
    - 将 `Dictionary<string, List<ImageInfo>>` 替换为 LRU 缓存（Dictionary + LinkedList 模式）
    - 添加 `maxCacheSize` 构造函数参数，默认值 100
    - 更新 `App.xaml.cs` 中的 SearchService 注册，传入 maxCacheSize
    - _Requirements: 5.1, 5.2_

  - [x] 4.2 编写搜索缓存容量上限属性测试
    - **Property 3: 搜索缓存容量上限不变量**
    - **Validates: Requirements 5.1, 5.3**

  - [x] 4.3 编写搜索缓存 LRU 淘汰属性测试
    - **Property 4: 搜索缓存 LRU 淘汰正确性**
    - **Validates: Requirements 5.2**

- [x] 5. 检查点 - 确保所有测试通过
  - 运行全部测试，确保架构清理和性能优化未引入回归。如有问题请询问用户。

- [x] 6. 集合增量更新优化
  - [x] 6.1 改造 UpdateImages 使用 Clear+Add 替代 new ObservableCollection
    - 修改 `src/ImageManager/ViewModels/ThumbnailGridViewModel.cs` 的 `UpdateImages` 方法
    - 将 `Items = new ObservableCollection<ThumbnailItem>(...)` 改为 `Items.Clear()` + 逐项 `Items.Add()`
    - 同样改造 `LoadImagesAsync` 方法
    - _Requirements: 3.2_

  - [x] 6.2 改造 ApplySort 使用 Move 就地重排
    - 修改 `src/ImageManager/ViewModels/ThumbnailGridViewModel.cs` 的 `ApplySort` 方法
    - 将 `Items.Clear()` + 逐项 `Items.Add()` 改为 `Items.Move(currentIndex, targetIndex)` 就地重排
    - _Requirements: 3.1_

  - [x] 6.3 编写集合更新内容一致性属性测试
    - **Property 1: 集合更新后内容一致性**
    - **Validates: Requirements 3.3**

  - [x] 6.4 编写排序后集合引用不变性属性测试
    - **Property 2: 排序后集合引用不变性**
    - **Validates: Requirements 3.1**

- [x] 7. 图片导入并发化
  - [x] 7.1 重构 ImportFilesAsync 实现并发哈希计算
    - 修改 `src/ImageManager/Services/ImageImportService.cs` 的 `ImportFilesAsync` 方法
    - 阶段 1：使用 SemaphoreSlim(5) + Task.WhenAll 并发执行文件哈希计算和重复检测
    - 阶段 2：串行执行文件复制和数据库写入
    - 保持进度报告和取消操作支持
    - _Requirements: 8.1, 8.2, 8.4_

  - [x] 7.2 编写并发导入结果一致性属性测试
    - **Property 5: 并发导入结果一致性**
    - **Validates: Requirements 8.3**

- [x] 8. 缩略图渲染优化
  - [x] 8.1 修改 BitmapScalingMode 为 Fant
    - 修改 `src/ImageManager/Views/ThumbnailGridView.xaml` 中缩略图 Image 控件的 `RenderOptions.BitmapScalingMode` 从 `HighQuality` 改为 `Fant`
    - _Requirements: 2.1, 2.2_

- [x] 9. VirtualizingWrapPanel 实现
  - [x] 9.1 创建 VirtualizingWrapPanel 控件
    - 在 `src/ImageManager/Controls/` 下创建 `VirtualizingWrapPanel.cs`
    - 继承 `VirtualizingPanel` 并实现 `IScrollInfo`
    - 实现 `MeasureOverride` 和 `ArrangeOverride`，仅为可见范围内的项生成容器
    - 支持 `ItemWidth` 和 `ItemHeight` 依赖属性
    - 支持像素级平滑滚动（ScrollUnit=Pixel）
    - _Requirements: 1.1, 1.2, 1.3, 1.4_

  - [x] 9.2 替换 ThumbnailGridView 的 ItemsPanel
    - 修改 `src/ImageManager/Views/ThumbnailGridView.xaml`
    - 将 ItemsPanelTemplate 中的 `WrapPanel` 替换为 `VirtualizingWrapPanel`
    - 设置 `ItemWidth="200"` 和 `ItemHeight="230"` 与现有尺寸一致
    - 移除 ListBox 上不再需要的 `VirtualizingPanel.IsVirtualizing` 等附加属性（由 VirtualizingWrapPanel 内部管理）
    - _Requirements: 1.1, 1.3_

- [x] 10. 缩略图内存按需释放
  - [x] 10.1 在 VirtualizingWrapPanel 容器回收时清空缩略图
    - 在 `VirtualizingWrapPanel` 的 `OnCleanUpVirtualizedItem` 中将 `ThumbnailItem.Thumbnail` 设为 null
    - _Requirements: 10.1_

  - [x] 10.2 实现缩略图重新加载机制
    - 修改 `src/ImageManager/ViewModels/ThumbnailItem.cs`，在 `Thumbnail` 属性被设为 null 后，当重新进入视口时触发重新加载
    - 可通过 DataTemplate 的 Loaded 事件或 VirtualizingWrapPanel 的容器准备回调实现
    - 确保重新加载走缓存路径（内存 LRU → 磁盘缓存），不重新生成缩略图
    - _Requirements: 10.2, 10.3_

- [x] 11. 最终检查点 - 确保所有测试通过
  - 运行全部测试，确保所有优化未引入回归。如有问题请询问用户。

## 备注

- 任务 1-4 为低风险架构清理和性能优化，优先实施
- 任务 9-10 为高复杂度 UI 层改动（VirtualizingWrapPanel），放在最后实施
- 每个任务引用了具体的需求编号，确保可追溯性
- 检查点任务确保增量验证
- 属性测试验证通用正确性属性，单元测试验证具体示例和边界条件
