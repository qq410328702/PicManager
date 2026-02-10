# 需求文档

## 简介

本文档描述对 WPF 图片管理应用的第二轮优化需求，基于代码审查发现的 10 个性能和架构问题。优化涵盖虚拟化渲染、缓存策略、并发处理、DI 配置和内存管理等方面。目标是解决大量图片场景下的内存占用过高、渲染卡顿、磁盘缓存效率低下等关键问题。

## 术语表

- **Thumbnail_Grid**: 以网格形式展示图片缩略图的主浏览区域，使用 ListBox + WrapPanel 实现
- **VirtualizingWrapPanel**: 支持 UI 虚拟化的自适应换行面板，仅实例化可视区域内的元素
- **Thumbnail_Item**: 缩略图网格中的单个图片项，持有 BitmapImage 缩略图引用
- **Thumbnail_Service**: 负责缩略图生成、内存缓存和磁盘缓存的服务
- **Disk_Cache**: 基于文件系统的缩略图磁盘缓存层，使用文件哈希作为缓存键
- **Search_Cache**: SearchService 中基于 Dictionary 的搜索结果内存缓存
- **Image_Repository**: 图片元数据的数据访问层，使用 EF Core + IDbContextFactory
- **Import_Service**: 负责批量导入图片文件的服务
- **DI_Container**: 基于 Microsoft.Extensions.DependencyInjection 的依赖注入容器
- **LRU_Cache**: 最近最少使用淘汰策略的缓存

## 需求

### 需求 1：WrapPanel 虚拟化支持

**用户故事：** 作为用户，我希望在浏览上万张图片时应用仍然流畅响应，以便高效管理大量图片集合。

#### 验收标准

1. THE Thumbnail_Grid SHALL 使用支持 UI 虚拟化的 VirtualizingWrapPanel 替代原生 WrapPanel 作为 ItemsPanel
2. WHILE 图片数量超过 1000 张, THE Thumbnail_Grid SHALL 仅实例化可视区域及缓冲区内的 Thumbnail_Item 控件
3. WHEN 用户滚动 Thumbnail_Grid, THE VirtualizingWrapPanel SHALL 回收离开可视区域的控件容器并复用于新进入可视区域的项
4. THE VirtualizingWrapPanel SHALL 保持与现有 WrapPanel 相同的自适应换行布局行为

### 需求 2：缩略图 BitmapScalingMode 优化

**用户故事：** 作为用户，我希望缩略图网格的滚动和渲染更加流畅，以便在浏览大量图片时获得更好的体验。

#### 验收标准

1. THE Thumbnail_Grid SHALL 将缩略图 Image 控件的 RenderOptions.BitmapScalingMode 设置为 LowQuality 替代 HighQuality
2. WHEN 缩略图已经以目标尺寸（200px）解码, THE Thumbnail_Grid SHALL 使用低开销的缩放模式渲染，避免不必要的高质量重采样

### 需求 3：UpdateImages 增量更新

**用户故事：** 作为用户，我希望切换分类或刷新图片列表时 UI 闪烁更少，以便获得更平滑的浏览体验。

#### 验收标准

1. WHEN 图片列表需要刷新, THE Thumbnail_Grid SHALL 对现有 Items 集合执行增量更新（Clear + Add），而非创建全新的 ObservableCollection 实例
2. WHEN 执行增量更新后, THE Thumbnail_Grid SHALL 包含与新数据源完全相同的图片集合
3. WHEN 仅排序顺序发生变化, THE Thumbnail_Grid SHALL 重排现有项而非重建所有项
