# 需求文档

## 简介

本文档描述对现有 WPF 图片管理应用的一系列优化需求，涵盖体验优化、性能优化、架构/代码质量改进和功能扩展四个方面。目标是提升应用的响应速度、用户操作效率、代码可维护性，并增加批量操作、排序和右键菜单等实用功能。

## 术语表

- **Application**: 本地图片管理桌面应用程序
- **Thumbnail_Grid**: 以网格形式展示图片缩略图的主浏览区域
- **Image_Preview**: 大图预览模式，用于查看图片的完整尺寸
- **Sidebar**: 左侧边栏，包含分类文件夹树和标签列表
- **Toolbar**: 顶部搜索和筛选工具栏
- **Fluent_Input_Dialog**: 统一的 Fluent Design 风格输入弹窗组件
- **Thumbnail_Loader**: 负责并发加载缩略图的模块
- **Disk_Cache**: 基于文件系统的缩略图磁盘缓存层
- **Search_Engine**: 负责搜索查询的模块，包含内存缓存和防抖逻辑
- **Dialog_Service**: 统一管理所有弹窗交互的服务接口
- **Context_Menu**: 缩略图上的右键快捷操作菜单
- **Metadata_Store**: 基于 SQLite 的图片元数据存储层

## 需求

### 需求 1：统一 Fluent 风格输入弹窗

**用户故事：** 作为用户，我希望所有输入弹窗都采用统一的 Fluent Design 风格，以便获得一致的视觉体验。

#### 验收标准

1. THE Fluent_Input_Dialog SHALL 采用 WPF UI (wpfui) 的 Fluent Design 样式，与现有弹窗（ConfirmDeleteDialog、ImportModeDialog 等）保持视觉一致
2. WHEN 用户执行需要文本输入的操作（如重命名分类）, THE Application SHALL 使用 Fluent_Input_Dialog 替代原生 Window 样式的输入弹窗
3. THE Fluent_Input_Dialog SHALL 支持自定义标题、提示文本和默认输入值三个参数

### 需求 2：缩略图并发加载

**用户故事：** 作为用户，我希望缩略图能快速加载完成，以便在打开应用或切换分类时尽快看到所有图片。

#### 验收标准

1. WHEN Thumbnail_Grid 需要加载一批缩略图, THE Thumbnail_Loader SHALL 使用并发方式加载缩略图，而非逐个串行加载
2. THE Thumbnail_Loader SHALL 通过信号量控制并发数量，默认最大并发数为 5
3. WHILE 并发加载缩略图, THE Thumbnail_Loader SHALL 保证加载完成后 Thumbnail_Grid 中的缩略图项数量与请求加载的图片数量一致
4. IF 某张缩略图加载失败, THEN THE Thumbnail_Loader SHALL 跳过该缩略图并继续加载其余缩略图，不影响整体加载流程

### 需求 3：图片预览左右切换

**用户故事：** 作为用户，我希望在大图预览模式下能直接切换到上一张或下一张图片，以便连续浏览图片而无需关闭再重新打开。

#### 验收标准

1. WHEN Image_Preview 处于打开状态且当前图片不是列表中的最后一张, THE Image_Preview SHALL 提供"下一张"切换操作
2. WHEN Image_Preview 处于打开状态且当前图片不是列表中的第一张, THE Image_Preview SHALL 提供"上一张"切换操作
3. WHEN 用户按下键盘右箭头键或点击"下一张"按钮, THE Image_Preview SHALL 加载并显示当前列表中的下一张图片
4. WHEN 用户按下键盘左箭头键或点击"上一张"按钮, THE Image_Preview SHALL 加载并显示当前列表中的上一张图片
5. WHEN 当前图片是列表中的第一张, THE Image_Preview SHALL 禁用"上一张"操作
6. WHEN 当前图片是列表中的最后一张, THE Image_Preview SHALL 禁用"下一张"操作

### 需求 4：搜索防抖实时搜索

**用户故事：** 作为用户，我希望在搜索框中输入时能实时看到搜索结果，以便更快地找到目标图片。

#### 验收标准

1. WHEN 用户在 Toolbar 搜索框中输入文本, THE Search_Engine SHALL 在用户停止输入 300 毫秒后自动执行搜索
2. WHILE 用户持续输入文本, THE Search_Engine SHALL 取消前一次未执行的搜索请求，仅执行最新的搜索请求
3. WHEN 搜索框文本被清空, THE Thumbnail_Grid SHALL 恢复显示当前分类或全部图片

### 需求 5：缩略图磁盘缓存

**用户故事：** 作为用户，我希望应用重启后不需要重新生成所有缩略图，以便加快启动速度。

#### 验收标准

1. WHEN 缩略图首次生成, THE Disk_Cache SHALL 将缩略图文件保存到本地 thumbnails/ 目录中
2. WHEN 请求某张图片的缩略图, THE Thumbnail_Loader SHALL 优先从 Disk_Cache 读取，仅在缓存未命中时生成新缩略图
3. THE Disk_Cache SHALL 使用图片文件哈希值和缩略图尺寸作为缓存文件名，确保缓存键的唯一性
4. FOR ALL 有效的缩略图，写入 Disk_Cache 后再读取 SHALL 产生与原始缩略图视觉等价的图片（往返一致性）
5. WHEN 源图片文件被删除, THE Disk_Cache SHALL 清除对应的缓存文件

### 需求 6：搜索性能优化

**用户故事：** 作为用户，我希望搜索操作能快速返回结果，以便在频繁输入搜索关键词时获得流畅的体验。

#### 验收标准

1. THE Search_Engine SHALL 维护一层内存缓存，对相同的搜索参数（关键词、分类 ID、标签 ID）直接返回缓存结果
2. WHEN 图片数据发生变更（导入、删除、修改分类或标签）, THE Search_Engine SHALL 清除内存缓存以保证结果的准确性
3. FOR ALL 搜索参数组合，缓存命中返回的结果 SHALL 与直接查询数据库返回的结果一致

### 需求 7：图片删除查询优化

**用户故事：** 作为开发者，我希望图片删除操作减少不必要的数据库查询，以便提升删除操作的执行效率。

#### 验收标准

1. WHEN 删除一张图片, THE Metadata_Store SHALL 使用单次数据库操作完成删除，而非先查询再删除
2. WHEN 删除一张不存在的图片, THE Metadata_Store SHALL 正常完成操作而不抛出异常

### 需求 8：数据层删除逻辑修复

**用户故事：** 作为开发者，我希望 CategoryRepository 和 TagRepository 的级联删除逻辑正确无误，以便所有数据层测试用例通过。

#### 验收标准

1. WHEN 删除一个 Category, THE Metadata_Store SHALL 先将该分类下所有图片的 CategoryId 设为 null，再删除该分类记录
2. WHEN 删除一个 Tag, THE Metadata_Store SHALL 先删除所有关联的 ImageTag 记录，再删除该标签记录
3. FOR ALL 删除操作，数据库中的外键约束 SHALL 不被违反

### 需求 9：统一弹窗服务（IDialogService）

**用户故事：** 作为开发者，我希望所有弹窗交互通过统一的服务接口管理，以便减少 MainWindow.xaml.cs 中的回调设置并提高可测试性。

#### 验收标准

1. THE Dialog_Service SHALL 提供统一的接口方法，涵盖导入模式选择、删除确认、导入结果展示和文本输入四种弹窗类型
2. WHEN ViewModel 需要显示弹窗, THE ViewModel SHALL 通过 Dialog_Service 接口调用，而非通过回调委托
3. THE Dialog_Service SHALL 通过依赖注入注册，使 ViewModel 层可以在不依赖 View 层的情况下进行单元测试

### 需求 10：ImagePreviewViewModel 构造函数简化

**用户故事：** 作为开发者，我希望 ImagePreviewViewModel 只有一个构造函数，以便通过 DI 容器统一管理依赖注入。

#### 验收标准

1. THE ImagePreviewViewModel SHALL 仅保留一个接受所有依赖的构造函数
2. THE ImagePreviewViewModel SHALL 通过 DI 容器注入 ITagRepository、IImageRepository 和 ICategoryRepository 三个依赖
3. WHEN 单元测试需要创建 ImagePreviewViewModel 实例, THE 测试代码 SHALL 通过 Mock 对象提供所有依赖参数

### 需求 11：批量操作

**用户故事：** 作为用户，我希望能多选图片后进行批量操作，以便高效地管理大量图片。

#### 验收标准

1. WHEN 用户在 Thumbnail_Grid 中多选图片, THE Thumbnail_Grid SHALL 高亮显示所有已选中的图片并显示选中数量
2. WHEN 用户对多选图片执行批量删除, THE Application SHALL 删除所有选中图片的元数据记录和存储文件
3. WHEN 用户对多选图片执行批量修改分类, THE Application SHALL 将所有选中图片的 CategoryId 更新为目标分类
4. WHEN 用户对多选图片执行批量打标签, THE Application SHALL 为所有选中图片添加指定标签的关联
5. IF 批量操作中某张图片处理失败, THEN THE Application SHALL 继续处理其余图片并在操作完成后报告失败的图片列表

### 需求 12：图片排序

**用户故事：** 作为用户，我希望能按不同条件对图片进行排序，以便根据需要快速定位目标图片。

#### 验收标准

1. THE Toolbar SHALL 提供排序选项，支持按导入时间、文件名和文件大小三种排序方式
2. WHEN 用户选择排序方式, THE Thumbnail_Grid SHALL 按照选定的排序条件重新排列图片
3. THE Application SHALL 默认按导入时间降序排列图片
4. FOR ALL 排序操作，排序后的图片列表 SHALL 包含与排序前相同的图片集合（排序不改变图片数量）

### 需求 13：右键菜单

**用户故事：** 作为用户，我希望在缩略图上右键能快速执行常用操作，以便无需进入预览即可管理图片。

#### 验收标准

1. WHEN 用户在 Thumbnail_Grid 中右键点击某张缩略图, THE Context_Menu SHALL 显示包含"修改分类"、"打标签"和"删除"三个选项的菜单
2. WHEN 用户通过 Context_Menu 选择"修改分类", THE Application SHALL 显示分类选择弹窗并更新该图片的分类
3. WHEN 用户通过 Context_Menu 选择"打标签", THE Application SHALL 显示标签输入弹窗并为该图片添加标签
4. WHEN 用户通过 Context_Menu 选择"删除", THE Application SHALL 显示删除确认弹窗，确认后删除该图片
5. WHEN 用户多选图片后右键点击, THE Context_Menu SHALL 对所有选中的图片执行所选操作
