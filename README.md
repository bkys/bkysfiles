# bkysfiles

轻量、原生、无广告的 Windows 文件管理器，使用 Rust + egui 构建。

> 目标：对标 360 文件夹的核心文件管理体验，但内存占用更低、启动更快、保持干净。

## 特性

- 原生渲染（OpenGL / egui），无浏览器内核、无 .NET 运行时，单 exe 绿色运行
- 360 文件夹风格界面：标签栏、收藏栏、操作工具栏、面包屑地址栏、预览面板、状态栏
- 多标签页（单击切换 / 中键或 × 关闭 / 双击空白新建）、前进 / 后退 / 上一级历史导航
- 快速访问（桌面、下载、文档、图片、音乐、视频）、驱动器与收藏夹
- 详细信息 / 大图标 / 列表三种视图，文件夹优先排序，点击表头排序
- 系统原生文件图标
- 面包屑可点击跳转，双击地址栏切换为可编辑路径；内嵌快速搜索框
- 图片与文本预览面板；图标视图异步加载图片缩略图
- 新建文件夹、重命名、复制 / 剪切 / 粘贴、删除到回收站、属性、打开方式
- 当前文件夹筛选、递归搜索子文件夹（可随时退出）
- 右键菜单（空白区 / 文件项）、深色模式
- 目录变化自动刷新（约 2 秒轮询，无额外后台进程）
- 设置与标签页状态自动保存

## 界面预览

![详细信息视图](docs/screenshots/details.png)

![大图标视图](docs/screenshots/icons.png)

## 快捷键

| 快捷键 | 功能 |
| --- | --- |
| `Enter` | 打开选中项 |
| `Backspace` / `Alt+↑` | 上一级 |
| `Alt+←` / `Alt+→` | 后退 / 前进 |
| `F2` | 重命名 |
| `F5` | 刷新 |
| `Delete` | 删除到回收站（`Shift+Delete` 永久删除） |
| `Ctrl+C` / `Ctrl+X` / `Ctrl+V` | 复制 / 剪切 / 粘贴 |
| `Ctrl+A` | 全选 |
| `Ctrl+T` / `Ctrl+W` | 新建 / 关闭标签页 |
| `Ctrl+F` | 定位到筛选框 |
| `Ctrl+Shift+F` | 递归搜索子文件夹 |

## 构建

需要 Rust stable（MSVC 工具链）与 Windows SDK。

```powershell
cargo build --release
# 产物：target\release\bkysfiles.exe
```

## 发布

推送 `v*` 形式的 tag 会触发 GitHub Actions 自动构建并创建 Release：

```powershell
git tag v0.1.0
git push origin v0.1.0
```

## 文档

总体目标、技术选型与里程碑见 [docs/GOAL.md](docs/GOAL.md)。

## License

MIT
