# bkysfiles

轻量、干净、原生渲染的 Windows 文件管理器，使用 **Avalonia 11 + .NET 10** 构建。

> 界面与交互参考 OneCommander / 360 文件夹：双栏 + 多标签、系统原生图标、快速预览，保持简洁与低内存占用。

## 界面预览

![双栏深色主题](docs/screenshots/dark.png)

![浅色主题](docs/screenshots/light.png)

## 特性

- **双栏 + 多标签**：每栏独立标签页、历史记录、独立路径与筛选状态；关闭标签自动切换到相邻标签，双击标签直接关闭，新建标签默认打开「我的电脑」
- **原生系统图标**：通过 Windows Shell API 提取文件/文件夹图标，按扩展名与尺寸缓存，图标视图使用 256px Jumbo 图标
- **视图模式**：详细列表 / 中等图标 / 大图标，`Ctrl+滚轮`快速切换；每个文件夹独立记忆自己的视图模式，互不影响；可设置图标视图显示文件大小与修改日期
- **鼠标操作**：双击空白处返回上一级（可关闭）；打开方式可选单击 / 双击（默认双击）
- **列表与排序**：名称 / 修改日期 / 类型 / 大小排序，文件夹优先；文件夹大小列可点击「计算大小」递归统计内部所有文件总大小
- **快速导航**：前进 / 后退 / 上一级、可点击面包屑、点击地址栏空白处切换为文字路径（点击其他位置恢复面包屑），`Ctrl+L` 直接编辑路径
- **即时筛选**：`Ctrl+F` 弹出筛选框，按名称实时过滤当前目录
- **递归搜索**：搜索栏实时递归查找当前文件夹及所有子目录中的文件，输入去抖、可随时取消
- **收藏栏**：地址栏上方带图标的收藏栏，点击在新标签页打开收藏目录，也可把文件夹拖入收藏栏添加
- **预览面板**：文件夹与文件图标、图片预览、文本预览、文件信息与路径
- **侧边栏**：快速访问、收藏夹（点击在新标签页打开、可拖入文件夹、增删持久化）、驱动器列表；「我的电脑」中磁盘以硬盘图标与容量条展示，列表模式下磁盘行单独增高，容量不足时容量条显示为红色
- **系统集成**：设置中可注册为默认文件管理器、注册 Win+E（开机自启 + 键盘钩子拦截）、添加“在 bkysfiles 中打开”右键菜单，均写入当前用户注册表、无需管理员权限
- **拖拽**：左右栏之间拖动文件/文件夹（默认移动，按住 Ctrl 复制），可拖到目标文件夹行
- **设置面板**：浅色 / 深色 / 跟随系统主题、显示隐藏文件、自动刷新、默认视图、快捷键自定义与恢复默认
- **文件操作**：新建文件夹、重命名、复制 / 剪切 / 粘贴（重名自动「- 副本」）、删除到回收站、永久删除、复制路径、属性、打开方式
- **状态持久化**：窗口位置尺寸、标签页、收藏夹、主题、视图、快捷键写入 `%APPDATA%\bkysfiles\settings.json`

## 快捷键

| 快捷键 | 功能 |
| --- | --- |
| `Enter` | 打开选中项 |
| `Backspace` / `Alt+↑` | 上一级 |
| `Alt+←` / `Alt+→` | 后退 / 前进 |
| `Ctrl+L` | 编辑当前路径 |
| `Ctrl+F` | 打开筛选框 |
| `Ctrl+滚轮` | 切换视图模式（详细列表 / 中等图标 / 大图标） |
| `Ctrl+T` / `Ctrl+W` | 新建 / 关闭标签页 |
| `Ctrl+Tab` / `Ctrl+Shift+Tab` | 下一个 / 上一个标签页 |
| `Ctrl+D` | 切换双栏 / 单栏 |
| `Ctrl+P` | 显示 / 隐藏预览面板 |
| `Ctrl+1` / `Ctrl+2` | 激活左栏 / 右栏 |
| `Ctrl+Shift+N` | 新建文件夹 |
| `F2` | 重命名 |
| `F5` | 刷新 |
| `Delete` / `Shift+Delete` | 删除到回收站 / 永久删除 |
| `Ctrl+C` / `X` / `V` / `A` | 复制 / 剪切 / 粘贴 / 全选 |
| `Ctrl+,` | 打开设置面板 |
| `Ctrl+Shift+L` | 切换明暗主题 |
| `Esc` | 关闭设置面板 / 取消快捷键录制 |
| `Win+E` | 打开 bkysfiles（需在设置中注册，应用常驻后台时生效） |

以上快捷键均可在设置面板中点击后重新录制，并自动保存到配置文件。

## 构建

需要 .NET 10 SDK。

```powershell
dotnet build src/BkysFiles/BkysFiles.csproj -c Release
# 产物：src/BkysFiles/bin/Release/net10.0-windows/bkysfiles.exe
```

## 发布

```powershell
dotnet publish src/BkysFiles/BkysFiles.csproj -c Release -r win-x64 `
  --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -o publish
# 产物：publish/bkysfiles.exe（自包含单文件，无需安装 .NET 运行时）
```

推送 `v*` 形式的 tag 会触发 GitHub Actions 自动构建并创建 Release：

```powershell
git tag v0.4.0
git push origin v0.4.0
```

## 技术栈

- Avalonia 11.3（Fluent 主题，Compact 密度）+ Avalonia.Controls.DataGrid
- .NET 10 / C# 13
- CommunityToolkit.Mvvm
- Windows Shell（`SHGetFileInfo`、`SHFileOperation`、`ShellExecuteEx`）实现原生图标、回收站与属性对话框

## 文档

架构、技术选型与里程碑见 [docs/GOAL.md](docs/GOAL.md)。

## License

MIT
