# 实现计划: 本地图片管理应用 (Image Manager)

## 概述

基于 .NET 8 WPF + WPF UI (wpfui) + SQLite + EF Core + CommunityToolkit.Mvvm 实现本地图片管理桌面应用。按照数据层 → 服务层 → ViewModel 层 → View 层的顺序逐步构建，每步集成测试验证。

## 任务

- [x] 1. 项目初始化与基础结构搭建
  - [x] 1.1 创建解决方案和项目结构
    - 创建 `ImageManager.sln` 解决方案
    - 创建 `src/ImageManager` WPF 项目（.NET 8），安装 NuGet 包：WPF-UI、Microsoft.EntityFrameworkCore.Sqlite、CommunityToolkit.Mvvm
    - 创建 `tests/ImageManager.Tests` xUnit 测试项目，安装 NuGet 包：FsCheck、FsCheck.Xunit、FluentAssertions、NSubstitute、Microsoft.EntityFrameworkCore.Sqlite（内存测试）
    - _Requirements: 8.3_
  - [x] 1.2 创建数据模型（Models）
    - 创建 `ImageInfo.cs`、`Category.cs`、`Tag.cs`、`ImageTag.cs` 实体类，按设计文档中的数据模型定义
    - _Requirements: 6.1_
  - [x] 1.3 创建数据库上下文和迁移
    - 创建 `AppDbContext.cs`，配置 DbSet、复合主键、索引（FileHash、FileName、CategoryId、Tag.Name）
    - 生成初始 EF Core 迁移
    - _Requirements: 6.1, 6.5_

- [x] 2. 数据仓储层实现
  - [x] 2.1 实现 ImageRepository
    - 创建 `IImageRepository` 接口和 `ImageRepository` 实现
    - 包含 GetAllAsync、GetByCategoryAsync、GetByTagAsync、SearchAsync、GetByHashAsync、AddAsync、DeleteAsync
    - _Requirements: 6.1, 6.2, 6.3_
  - [x] 2.2 实现 CategoryRepository
    - 创建 `ICategoryRepository` 接口和 `CategoryRepository` 实现
    - 包含 GetAllAsync、AddAsync、UpdateAsync、DeleteAsync（删除时将关联图片的 CategoryId 设为 null）
    - _Requirements: 4.1, 4.2, 4.3_
  - [x] 2.3 实现 TagRepository
    - 创建 `ITagRepository` 接口和 `TagRepository` 实现
    - 包含 GetAllAsync、GetOrCreateAsync、DeleteAsync、AddImageTagAsync、RemoveImageTagAsync、GetTagsByImageAsync
    - _Requirements: 5.1, 5.2, 5.4, 5.5_
  - [x] 2.4 编写元数据往返一致性属性测试
    - **Property 13: 元数据往返一致性**
    - 使用 FsCheck 生成随机 ImageInfo，写入 SQLite 内存数据库后读取，验证字段等价
    - **Validates: Requirements 6.4**
  - [x] 2.5 编写分类 CRUD 属性测试
    - **Property 8: 分类 CRUD 持久化**
    - **Validates: Requirements 4.1, 4.2, 4.5**
  - [x] 2.6 编写删除分类保留图片属性测试
    - **Property 9: 删除分类保留图片**
    - **Validates: Requirements 4.3**
  - [x] 2.7 编写标签添加和移除属性测试
    - **Property 10: 标签添加持久化**
    - **Property 11: 标签移除保留标签**
    - **Validates: Requirements 5.1, 5.2, 5.5**

- [x] 3. 检查点 - 数据层验证
  - Ensure all tests pass, ask the user if questions arise.

- [x] 4. 服务层实现
  - [x] 4.1 实现辅助工具类
    - 创建 `FileHashHelper.cs`（SHA256 文件哈希计算）
    - 创建 `ImageFormatHelper.cs`（支持格式判断：JPEG、PNG、BMP、GIF、WebP、TIFF）
    - _Requirements: 3.5, 3.8_
  - [x] 4.2 实现 ImageImportService
    - 创建 `IImageImportService` 接口和 `ImageImportService` 实现
    - 实现文件复制到存储目录、元数据提取（文件名、大小、分辨率、哈希）、格式过滤、重复检测、进度报告
    - 异步执行，返回 ImportResult（ImportedImages、SkippedFiles、DuplicateFiles）
    - _Requirements: 3.1, 3.3, 3.4, 3.5, 3.7, 3.8_
  - [x] 4.3 实现 ThumbnailService
    - 创建 `IThumbnailService` 接口和 `ThumbnailService` 实现
    - 实现缩略图生成（指定尺寸缩放）、内存缓存（LRU 策略）、异步加载
    - _Requirements: 1.2, 1.5, 1.6_
  - [x] 4.4 实现 SearchService
    - 创建 `ISearchService` 接口和 `SearchService` 实现
    - 实现按文件名和标签名模糊匹配搜索，支持分类和标签组合筛选
    - _Requirements: 7.1, 7.3_
  - [x] 4.5 编写格式过滤属性测试
    - **Property 6: 格式过滤正确性**
    - 使用 FsCheck 生成混合格式文件列表，验证 ImportedImages 和 SkippedFiles 的分类正确性
    - **Validates: Requirements 3.4, 3.8**
  - [x] 4.6 编写重复文件检测属性测试
    - **Property 7: 重复文件检测**
    - **Validates: Requirements 3.5**
  - [x] 4.7 编写导入进度报告属性测试
    - **Property 5: 导入进度报告正确性**
    - **Validates: Requirements 3.3**
  - [x] 4.8 编写搜索结果正确性属性测试
    - **Property 14: 搜索结果正确性**
    - 使用 FsCheck 生成随机图片/标签数据集和关键词，验证搜索结果的完整性和正确性
    - **Validates: Requirements 7.1**
  - [x] 4.9 编写筛选正确性属性测试
    - **Property 15: 筛选正确性**
    - **Validates: Requirements 4.4, 5.3, 7.3**

- [x] 5. 检查点 - 服务层验证
  - Ensure all tests pass, ask the user if questions arise.

- [x] 6. ViewModel 层实现
  - [x] 6.1 实现 MainViewModel
    - 创建 MainViewModel，协调子 ViewModel，管理搜索文本、预览状态
    - 实现 ImportFiles 命令（调用文件选择对话框 + ImageImportService）
    - 实现 Search 命令（调用 SearchService）
    - _Requirements: 3.1, 7.1, 7.2_
  - [x] 6.2 实现 SidebarViewModel
    - 创建 SidebarViewModel，管理分类列表和标签列表
    - 实现 AddCategory、RenameCategory、DeleteCategory 命令
    - 实现分类选择和标签选择，触发 ThumbnailGrid 刷新
    - _Requirements: 4.1, 4.2, 4.3, 4.4, 4.6, 5.3, 5.4_
  - [x] 6.3 实现 ThumbnailGridViewModel
    - 创建 ThumbnailGridViewModel，管理 ThumbnailItem 集合
    - 实现 LoadImages 命令（根据当前筛选条件加载图片）
    - 实现 SelectImage 命令（触发预览）
    - 异步加载缩略图，使用 ThumbnailService
    - _Requirements: 1.1, 1.4, 2.1, 3.6_
  - [x] 6.4 实现 ImagePreviewViewModel
    - 创建 ImagePreviewViewModel，管理预览图片、元数据显示、标签管理
    - 实现 Close、AddTag、RemoveTag 命令
    - _Requirements: 2.1, 2.2, 2.3, 5.1, 5.2_
  - [x] 6.5 编写图片加载数量一致性属性测试
    - **Property 1: 图片加载数量一致性**
    - **Validates: Requirements 1.1, 3.6**
  - [x] 6.6 编写图片元数据展示完整性属性测试
    - **Property 2: 图片元数据展示完整性**
    - **Validates: Requirements 1.4, 2.3**
  - [x] 6.7 编写标签列表完整性属性测试
    - **Property 12: 标签列表完整性**
    - **Validates: Requirements 5.4**

- [x] 7. 检查点 - ViewModel 层验证
  - Ensure all tests pass, ask the user if questions arise.

- [x] 8. View 层实现（XAML）
  - [x] 8.1 实现 MainWindow
    - 创建 MainWindow.xaml，使用 wpfui 的 FluentWindow 作为基类
    - 配置三栏布局：左侧 Sidebar、顶部 Toolbar、主区域 ThumbnailGrid
    - 绑定 MainViewModel
    - _Requirements: 8.1, 8.2, 8.3_
  - [x] 8.2 实现 ToolbarView
    - 创建 ToolbarView.xaml，包含搜索框和导入按钮
    - 绑定搜索文本和命令到 MainViewModel
    - _Requirements: 7.1, 7.2_
  - [x] 8.3 实现 SidebarView
    - 创建 SidebarView.xaml，包含分类文件夹树（TreeView）和标签列表（ListView）
    - 包含"全部图片"选项、分类右键菜单（新建/重命名/删除）
    - 绑定到 SidebarViewModel
    - _Requirements: 4.1, 4.2, 4.3, 4.4, 4.6, 5.3, 5.4, 8.2_
  - [x] 8.4 实现 ThumbnailGridView
    - 创建 ThumbnailGridView.xaml，使用虚拟化的 WrapPanel + ItemsControl 展示缩略图网格
    - 配置 VirtualizingPanel 属性实现 UI 虚拟化
    - 绑定到 ThumbnailGridViewModel
    - _Requirements: 1.1, 1.2, 1.3, 1.4, 1.5_
  - [x] 8.5 实现 ImagePreviewView
    - 创建 ImagePreviewView.xaml，展示大图、文件信息、标签管理
    - 绑定到 ImagePreviewViewModel
    - _Requirements: 2.1, 2.2, 2.3_
  - [x] 8.6 实现拖拽导入功能
    - 在 MainWindow 中处理 DragEnter/Drop 事件
    - 识别拖入的图片文件，调用 ImageImportService
    - _Requirements: 3.2_

- [x] 9. 依赖注入与应用启动配置
  - [x] 9.1 配置 DI 容器和应用启动
    - 在 App.xaml.cs 中配置 Microsoft.Extensions.DependencyInjection
    - 注册所有 Repository、Service、ViewModel
    - 配置 EF Core DbContext
    - 确保启动时自动执行数据库迁移
    - _Requirements: 6.3, 8.3_

- [x] 10. 最终检查点 - 全面验证
  - Ensure all tests pass, ask the user if questions arise.
