# 实现计划: Image Manager 优化

## 概述

基于设计文档，将优化分为增量式任务。每个任务构建在前一个任务之上，确保代码始终可编译运行。优先实现架构改进和性能优化，再实现功能扩展。

## 任务

- [x] 1. IDialogService 接口与 FluentInputDialog 组件
  - [x] 1.1 创建 IDialogService 接口和 DialogService 实现
    - 在 `src/ImageManager/Services/` 下创建 `IDialogService.cs` 接口，包含 `ShowImportModeDialogAsync`、`ShowConfirmDeleteDialogAsync`、`ShowImportResultDialog`、`ShowInputDialogAsync` 四个方法
    - 创建 `DialogService.cs` 实现类，将 MainWindow.xaml.cs 中的弹窗逻辑迁移到此服务中
    - 在 `App.xaml.cs` 中注册 IDialogService 到 DI 容器
    - _Requirements: 9.1, 9.3_

  - [x] 1.2 创建 FluentInputDialog 弹窗组件
    - 在 `src/ImageManager/Views/` 下创建 `FluentInputDialog.xaml` 和 `FluentInputDialog.xaml.cs`
    - 使用 wpfui 的 FluentWindow 基类，支持 title、prompt、defaultValue 三个参数
    - 在 DialogService.ShowInputDialogAsync 中使用此组件
    - _Requirements: 1.1, 1.2, 1.3_

  - [x] 1.3 重构 MainWindow.xaml.cs 和 ViewModel 层移除回调委托
    - 从 MainViewModel 中移除 `AskImportMode`、`ShowImportResult` 回调属性，改为注入 IDialogService
    - 从 ImagePreviewViewModel 中移除 `ConfirmDeleteCallback` 回调属性，改为注入 IDialogService
    - 更新 MainWindow.xaml.cs 的 Loaded 事件处理，移除回调设置逻辑
    - 更新 SidebarViewModel 的重命名分类功能，使用 IDialogService.ShowInputDialogAsync
    - _Requirements: 9.2_

  - [x] 1.4 编写 FluentInputDialog 参数存储属性测试
    - **Property 1: FluentInputDialog 参数存储正确性**
    - **Validates: Requirements 1.3**

- [x] 2. ImagePreviewViewModel 构造函数简化
  - [x] 2.1 合并 ImagePreviewViewModel 为单一构造函数
    - 移除无参构造函数和部分参数构造函数，仅保留接受 ITagRepository、IImageRepository、ICategoryRepository、IDialogService 的完整构造函数
    - 更新 `App.xaml.cs` 中的 DI 注册
    - _Requirements: 10.1, 10.2_

  - [x] 2.2 更新所有引用 ImagePreviewViewModel 的测试文件
    - 更新 `tests/ImageManager.Tests/ViewModels/ImagePreviewViewModelTests.cs` 使用 Mock 提供所有依赖
    - 更新其他引用该 ViewModel 的测试文件
    - _Requirements: 10.3_

- [x] 3. 检查点 - 确保所有测试通过
  - 确保所有测试通过，如有问题请询问用户。

- [x] 4. 缩略图并发加载与磁盘缓存
  - [x] 4.1 实现缩略图磁盘缓存
    - 修改 `src/ImageManager/Services/ThumbnailService.cs`，新增磁盘缓存逻辑
    - 添加 `SetDiskCachePath` 和 `CleanupDiskCacheAsync` 方法到 IThumbnailService 接口
    - 实现缓存查找顺序：内存 LRU → 磁盘文件 → 生成新缩略图
    - 缓存文件命名：`{fileHash}_{size}.jpg`，存储在 thumbnails/ 目录
    - 在 `App.xaml.cs` 中初始化磁盘缓存路径
    - _Requirements: 5.1, 5.2, 5.3_

  - [x] 4.2 编写磁盘缓存往返一致性属性测试
    - **Property 7: 磁盘缓存往返一致性**
    - **Validates: Requirements 5.4**

  - [x] 4.3 编写磁盘缓存文件创建属性测试
    - **Property 6: 磁盘缓存文件创建**
    - **Validates: Requirements 5.1, 5.3**

  - [x] 4.4 编写磁盘缓存清理属性测试
    - **Property 8: 磁盘缓存清理**
    - **Validates: Requirements 5.5**

  - [x] 4.5 实现缩略图并发加载
    - 修改 `src/ImageManager/ViewModels/ThumbnailGridViewModel.cs` 中的 `LoadThumbnailsAsync` 方法
    - 将 foreach + await 串行加载改为 SemaphoreSlim(5) + Task.WhenAll 并发加载
    - 保持错误处理：单张失败不影响其余加载
    - _Requirements: 2.1, 2.2, 2.4_

  - [x] 4.6 编写并发加载数量不变性属性测试
    - **Property 2: 并发缩略图加载数量不变性**
    - **Validates: Requirements 2.3**

- [x] 5. 搜索优化（防抖 + 缓存）
  - [x] 5.1 实现搜索内存缓存
    - 修改 `src/ImageManager/Services/SearchService.cs`，添加 Dictionary 缓存层
    - 添加 `InvalidateCache` 方法到 ISearchService 接口
    - 在数据变更点（导入、删除、修改分类/标签）调用 InvalidateCache
    - _Requirements: 6.1, 6.2_

  - [x] 5.2 编写搜索缓存一致性属性测试
    - **Property 9: 搜索缓存与数据库一致性**
    - **Validates: Requirements 6.1, 6.3**

  - [x] 5.3 编写搜索缓存失效属性测试
    - **Property 10: 搜索缓存失效正确性**
    - **Validates: Requirements 6.2**

  - [x] 5.4 实现搜索防抖
    - 修改 `src/ImageManager/ViewModels/MainViewModel.cs` 中的 `OnSearchTextChanged`
    - 使用 CancellationTokenSource + Task.Delay(300) 实现防抖
    - 每次新输入取消前一次未完成的搜索
    - _Requirements: 4.1, 4.2, 4.3_

  - [x] 5.5 编写防抖取消属性测试
    - **Property 5: 搜索防抖取消正确性**
    - **Validates: Requirements 4.2**

- [x] 6. 数据层优化与修复
  - [x] 6.1 优化 ImageRepository.DeleteAsync
    - 修改 `src/ImageManager/Data/ImageRepository.cs` 的 `DeleteAsync` 方法
    - 将 FindAsync + Remove 改为 ExecuteDeleteAsync 单次操作
    - 确保删除不存在的记录时不抛出异常
    - _Requirements: 7.1, 7.2_

  - [x] 6.2 修复 CategoryRepository 和 TagRepository 删除逻辑
    - 检查并修复 `src/ImageManager/Data/CategoryRepository.cs` 的 DeleteAsync 级联逻辑
    - 检查并修复 `src/ImageManager/Data/TagRepository.cs` 的 DeleteAsync 级联逻辑
    - 确保现有 4 个失败的 Data 层测试用例通过
    - _Requirements: 8.1, 8.2, 8.3_

  - [x] 6.3 编写分类删除级联属性测试
    - **Property 11: 分类删除级联正确性**
    - **Validates: Requirements 8.1, 8.3**

  - [x] 6.4 编写标签删除级联属性测试
    - **Property 12: 标签删除级联正确性**
    - **Validates: Requirements 8.2, 8.3**

- [x] 7. 检查点 - 确保所有测试通过
  - 确保所有测试通过，如有问题请询问用户。

- [x] 8. 图片预览左右切换
  - [x] 8.1 实现 ImagePreviewViewModel 导航逻辑
    - 添加 `_imageList`、`_currentIndex`、`CanGoNext`、`CanGoPrevious` 属性
    - 添加 `SetImageList` 方法，接受图片列表和起始索引
    - 实现 `GoNextCommand` 和 `GoPreviousCommand`
    - 实现 `UpdateNavigationState` 方法
    - _Requirements: 3.1, 3.2, 3.3, 3.4, 3.5, 3.6_

  - [x] 8.2 更新 MainViewModel 和 ImagePreviewView
    - 修改 MainViewModel 的 `OpenPreviewAsync`，调用 `SetImageList` 传入当前图片列表
    - 更新 `src/ImageManager/Views/ImagePreviewView.xaml`，添加上一张/下一张按钮
    - 添加键盘左右箭头快捷键绑定
    - _Requirements: 3.3, 3.4_

  - [x] 8.3 编写预览导航状态属性测试
    - **Property 3: 预览导航状态正确性**
    - **Validates: Requirements 3.1, 3.2, 3.5, 3.6**

  - [x] 8.4 编写预览导航切换属性测试
    - **Property 4: 预览导航切换正确性**
    - **Validates: Requirements 3.3, 3.4**

- [x] 9. 图片排序
  - [x] 9.1 实现排序逻辑
    - 在 `src/ImageManager/ViewModels/` 下创建 `SortMode.cs` 枚举
    - 扩展 ThumbnailItem 添加 `FileSize` 和 `ImportedAt` 属性
    - 在 ThumbnailGridViewModel 中添加 `CurrentSortMode` 属性和 `SortCommand`
    - 实现按导入时间、文件名、文件大小的升序/降序排序
    - _Requirements: 12.2, 12.3_

  - [x] 9.2 更新 ToolbarView 添加排序 UI
    - 修改 `src/ImageManager/Views/ToolbarView.xaml`，添加排序下拉菜单
    - 绑定到 ThumbnailGridViewModel 的 SortCommand
    - _Requirements: 12.1_

  - [x] 9.3 编写排序正确性属性测试
    - **Property 16: 排序正确性与集合不变性**
    - **Validates: Requirements 12.2, 12.4**

- [x] 10. 批量操作与多选
  - [x] 10.1 实现多选功能
    - 扩展 ThumbnailItem 添加 `IsSelected` 属性
    - 在 ThumbnailGridViewModel 中添加 `SelectedItems` 集合和 `IsMultiSelectMode` 属性
    - 更新 `src/ImageManager/Views/ThumbnailGridView.xaml` 支持多选交互（Ctrl+点击、Shift+点击）
    - _Requirements: 11.1_

  - [x] 10.2 实现批量删除
    - 在 ThumbnailGridViewModel 中添加 `BatchDeleteCommand`
    - 通过 IDialogService 确认后删除所有选中图片的数据库记录和存储文件
    - 处理部分失败场景，汇总报告
    - _Requirements: 11.2, 11.5_

  - [x] 10.3 实现批量修改分类和批量打标签
    - 在 ThumbnailGridViewModel 中添加 `BatchChangeCategoryCommand` 和 `BatchAddTagCommand`
    - 通过 IDialogService 获取目标分类或标签名称
    - 遍历选中图片执行更新操作
    - _Requirements: 11.3, 11.4_

  - [x] 10.4 编写批量删除属性测试
    - **Property 13: 批量删除完整性**
    - **Validates: Requirements 11.2**

  - [x] 10.5 编写批量分类更新属性测试
    - **Property 14: 批量分类更新一致性**
    - **Validates: Requirements 11.3**

  - [x] 10.6 编写批量标签添加属性测试
    - **Property 15: 批量标签添加一致性**
    - **Validates: Requirements 11.4**

- [x] 11. 右键菜单
  - [x] 11.1 实现缩略图右键菜单
    - 修改 `src/ImageManager/Views/ThumbnailGridView.xaml`，为缩略图项添加 ContextMenu
    - 包含"修改分类"、"打标签"、"删除"三个菜单项
    - 绑定到 ThumbnailGridViewModel 的对应命令
    - 多选时右键菜单操作应用于所有选中项
    - _Requirements: 13.1, 13.2, 13.3, 13.4, 13.5_

- [x] 12. 最终检查点 - 确保所有测试通过
  - 确保所有测试通过，如有问题请询问用户。

## 备注

- 标记 `*` 的子任务为可选项，可跳过以加快 MVP 进度
- 每个任务引用了具体的需求编号，确保可追溯性
- 检查点任务确保增量验证
- 属性测试验证通用正确性属性，单元测试验证具体示例和边界条件
