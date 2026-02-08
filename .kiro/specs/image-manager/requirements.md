# 需求文档

## 简介

本项目是一个基于 WPF (.NET 8) 的本地图片管理桌面应用。应用采用现代 Fluent Design 风格（使用 WPF UI 库），支持图片浏览、导入、分类管理和标签管理等核心功能。数据存储使用 SQLite 存储图片元数据，图片文件保存在本地文件系统中。架构采用 MVVM 模式，使用 CommunityToolkit.Mvvm 实现。

## 术语表

- **Application**: 本地图片管理桌面应用程序
- **Thumbnail_Grid**: 以网格形式展示图片缩略图的主浏览区域
- **Image_Preview**: 大图预览模式，用于查看图片的完整尺寸
- **Image_Importer**: 负责将图片文件从文件系统导入到应用中的模块
- **Category_Folder**: 用于对图片进行分类组织的虚拟文件夹
- **Tag_Manager**: 负责标签的创建、删除和图片标签关联管理的模块
- **Metadata_Store**: 基于 SQLite 的图片元数据存储层
- **Sidebar**: 左侧边栏，包含分类文件夹树和标签列表
- **Toolbar**: 顶部搜索和筛选工具栏

## 需求

### 需求 1：图片缩略图浏览

**用户故事：** 作为用户，我希望以缩略图网格的形式浏览所有已导入的图片，以便快速查找和定位目标图片。

#### 验收标准

1. WHEN Application 启动并加载完成, THE Thumbnail_Grid SHALL 以网格布局展示所有已导入图片的缩略图
2. WHEN 用户滚动 Thumbnail_Grid, THE Thumbnail_Grid SHALL 使用虚拟化技术按需加载缩略图，保持滚动流畅
3. WHEN 用户调整窗口大小, THE Thumbnail_Grid SHALL 自适应调整每行显示的缩略图数量
4. THE Thumbnail_Grid SHALL 为每张缩略图显示图片文件名
5. WHILE 图片库包含上万张图片, THE Thumbnail_Grid SHALL 通过缩略图缓存和 UI 虚拟化保持流畅的滚动和响应体验
6. THE Application SHALL 在后台线程异步生成和加载缩略图，避免阻塞 UI 线程

### 需求 2：图片大图预览

**用户故事：** 作为用户，我希望点击缩略图后能查看图片的完整大图，以便仔细查看图片细节。

#### 验收标准

1. WHEN 用户点击 Thumbnail_Grid 中的某张缩略图, THE Image_Preview SHALL 展示该图片的完整尺寸视图
2. WHEN Image_Preview 处于打开状态, THE Image_Preview SHALL 提供关闭预览并返回 Thumbnail_Grid 的操作
3. WHEN Image_Preview 处于打开状态, THE Image_Preview SHALL 显示当前图片的文件名、分辨率和文件大小信息

### 需求 3：图片导入

**用户故事：** 作为用户，我希望能从文件系统导入图片到应用中，以便集中管理我的图片资源。

#### 验收标准

1. WHEN 用户通过文件选择对话框选择一张或多张图片文件, THE Image_Importer SHALL 将选中的图片文件复制到应用管理的本地存储目录，并在 Metadata_Store 中创建对应的元数据记录
2. WHEN 用户将图片文件拖拽到 Application 窗口, THE Image_Importer SHALL 识别拖入的图片文件并执行导入操作
3. WHEN Image_Importer 正在执行批量导入操作, THE Application SHALL 显示导入进度信息，包括已完成数量和总数量
4. IF 用户尝试导入非图片格式的文件, THEN THE Image_Importer SHALL 跳过该文件并在导入完成后报告被跳过的文件列表
5. IF 用户尝试导入已存在于 Metadata_Store 中的图片文件, THEN THE Image_Importer SHALL 通过文件哈希值检测重复，跳过该重复文件并通知用户
6. WHEN 导入操作成功完成, THE Thumbnail_Grid SHALL 立即显示新导入的图片缩略图
7. THE Image_Importer SHALL 在后台线程异步执行导入操作，避免阻塞 UI 线程
8. THE Image_Importer SHALL 支持 JPEG、PNG、BMP、GIF、WebP 和 TIFF 格式的图片文件

### 需求 4：分类文件夹管理

**用户故事：** 作为用户，我希望创建分类文件夹来组织图片，以便按主题或用途对图片进行归类。

#### 验收标准

1. WHEN 用户在 Sidebar 中执行创建文件夹操作, THE Application SHALL 创建一个新的 Category_Folder 并将其显示在 Sidebar 的文件夹树中
2. WHEN 用户选择编辑某个 Category_Folder, THE Application SHALL 允许用户修改该文件夹的名称
3. WHEN 用户选择删除某个 Category_Folder, THE Application SHALL 移除该文件夹，但保留该文件夹下所有图片的元数据和文件
4. WHEN 用户选中 Sidebar 中的某个 Category_Folder, THE Thumbnail_Grid SHALL 仅显示属于该文件夹的图片
5. WHEN 用户将图片分配到某个 Category_Folder, THE Metadata_Store SHALL 记录该图片与文件夹的关联关系
6. THE Application SHALL 在 Sidebar 中提供一个"全部图片"选项，选中时 Thumbnail_Grid 显示所有已导入的图片

### 需求 5：标签管理

**用户故事：** 作为用户，我希望给图片添加标签并按标签筛选图片，以便通过关键词快速定位相关图片。

#### 验收标准

1. WHEN 用户为某张图片添加标签, THE Tag_Manager SHALL 在 Metadata_Store 中创建标签（若不存在）并建立图片与标签的关联
2. WHEN 用户从某张图片移除标签, THE Tag_Manager SHALL 删除该图片与标签的关联，但保留标签本身
3. WHEN 用户在 Sidebar 中选择某个标签, THE Thumbnail_Grid SHALL 仅显示包含该标签的图片
4. THE Sidebar SHALL 显示所有已创建的标签列表
5. WHEN 某个标签不再关联任何图片, THE Tag_Manager SHALL 保留该标签在标签列表中，直到用户手动删除

### 需求 6：图片元数据持久化

**用户故事：** 作为用户，我希望图片的元数据（文件路径、分类、标签等）被可靠地持久化存储，以便每次启动应用时数据不会丢失。

#### 验收标准

1. WHEN 图片被导入, THE Metadata_Store SHALL 持久化存储图片的文件路径、文件名、文件大小、分辨率、文件哈希值和导入时间
2. WHEN 分类或标签关联发生变更, THE Metadata_Store SHALL 立即将变更持久化到 SQLite 数据库
3. WHEN Application 启动, THE Metadata_Store SHALL 从 SQLite 数据库加载所有图片元数据
4. FOR ALL 存储在 Metadata_Store 中的图片元数据, 序列化到 SQLite 后再反序列化 SHALL 产生等价的元数据对象（往返一致性）
5. WHILE 数据库包含上万条图片记录, THE Metadata_Store SHALL 通过数据库索引和分页查询保持查询响应速度

### 需求 7：搜索与筛选

**用户故事：** 作为用户，我希望通过搜索和筛选功能快速找到目标图片，以便提高图片查找效率。

#### 验收标准

1. WHEN 用户在 Toolbar 的搜索框中输入关键词, THE Application SHALL 根据图片文件名和标签名称进行模糊匹配，并在 Thumbnail_Grid 中显示匹配结果
2. WHEN 搜索框为空, THE Thumbnail_Grid SHALL 恢复显示当前分类或全部图片
3. WHEN 用户同时选择了 Category_Folder 和标签筛选条件, THE Thumbnail_Grid SHALL 显示同时满足两个条件的图片
4. WHILE 图片库包含上万条记录, THE Application SHALL 通过数据库索引保持搜索响应速度

### 需求 8：用户界面布局

**用户故事：** 作为用户，我希望应用具有清晰直观的界面布局，以便高效地进行图片管理操作。

#### 验收标准

1. THE Application SHALL 采用左侧 Sidebar、顶部 Toolbar、主区域 Thumbnail_Grid 的三栏布局
2. THE Sidebar SHALL 包含分类文件夹树和标签列表两个区域
3. THE Application SHALL 使用 WPF UI (wpfui) 库实现 Fluent Design 风格的界面
