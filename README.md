# Image Manager 图片管理器

基于 WPF (.NET 8) 的本地图片管理桌面应用，采用 Fluent Design 风格。

![.NET 8](https://img.shields.io/badge/.NET-8.0-purple)
![WPF](https://img.shields.io/badge/WPF-Desktop-blue)
![License](https://img.shields.io/badge/License-MIT-green)

## 功能特性

- **缩略图浏览** — 网格布局展示图片缩略图，支持虚拟化滚动和自适应列数
- **大图预览** — 点击缩略图查看完整大图，显示文件名、分辨率、文件大小等元数据
- **图片导入** — 支持文件选择对话框和拖拽导入，可选复制或移动模式
- **重复检测** — 基于文件哈希自动跳过重复图片
- **分类管理** — 创建/重命名/删除分类文件夹，在预览中修改图片所属分类
- **标签管理** — 为图片添加/移除标签，按标签筛选图片
- **搜索** — 按文件名和标签名模糊搜索
- **图片删除** — 支持删除图片，带二次确认弹窗
- **格式支持** — JPEG、PNG、BMP、GIF、WebP、TIFF

## 技术栈

| 组件 | 技术 |
|------|------|
| 框架 | .NET 8 / WPF |
| UI 库 | [WPF UI (wpfui)](https://github.com/lepoco/wpfui) 4.2 |
| MVVM | CommunityToolkit.Mvvm 8.4 |
| 数据库 | SQLite (EF Core 8) |
| DI | Microsoft.Extensions.DependencyInjection |

## 项目结构

```
src/ImageManager/
├── Data/           # 数据层 - DbContext、Repository 接口与实现
├── Helpers/        # 工具类 - 文件哈希、图片格式判断
├── Migrations/     # EF Core 数据库迁移
├── Models/         # 数据模型 - ImageInfo、Category、Tag、ImageTag
├── Services/       # 服务层 - 导入、搜索、缩略图、文件对话框
├── ViewModels/     # MVVM ViewModel
└── Views/          # XAML 视图

tests/ImageManager.Tests/   # 单元测试与属性测试
```

## 快速开始

### 环境要求

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- Windows 10/11

### 编译运行

```bash
dotnet build src\ImageManager\ImageManager.csproj
```

```bash
# 或直接使用脚本
run.bat
```

### 运行测试

```bash
dotnet test tests\ImageManager.Tests\ImageManager.Tests.csproj
```

## 界面布局

```
┌─────────────────────────────────────────────────┐
│  Image Manager                                  │
├──────────┬──────────────────────────────────────┤
│ 分类文件夹 │  🔍 搜索图片...          [导入图片] │
│ ▣ 全部图片 ├──────────────────────────────────────┤
│ 📁 分类1   │                                      │
│ 📁 分类2   │    ┌─────┐ ┌─────┐ ┌─────┐          │
│            │    │ img │ │ img │ │ img │          │
│ + 新建分类  │    └─────┘ └─────┘ └─────┘          │
│            │    ┌─────┐ ┌─────┐                  │
│ 标签       │    │ img │ │ img │                  │
│ ● tag1     │    └─────┘ └─────┘                  │
│ ● tag2     │                                      │
└──────────┴──────────────────────────────────────┘
```

## License

MIT
