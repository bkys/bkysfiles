# bkysfiles 总体目标文档

> 版本：v0.3（2026-12-08）
> 参考软件：OneCommander / 360 文件夹
> 定位：一款**轻量、原生、干净**的 Windows 文件管理器，双栏 + 多标签，界面简洁，响应迅速。

---

## 1. 产品目标

### 1.1 定位

对标 OneCommander 的双栏工作流与 360 文件夹的轻量体验，去掉广告、推广与捆绑组件。

### 1.2 量化指标

| 指标 | 目标 | 当前 |
| --- | --- | --- |
| 发布形式 | 绿色单文件，解压即用 | 自包含单文件 exe，无需安装 .NET |
| 冷启动到可交互 | ≤ 1.5 s | 本机约 1.6 s（含 .NET / Avalonia 初始化） |
| 空闲内存（私有） | ≤ 150 MB | 约 145 MB |
| 大目录滚动 | 虚拟化列表，无明显卡顿 | DataGrid 虚拟化 |
| 依赖 | 无浏览器内核 / 无安装器 / 无后台服务 | ✓ |

### 1.3 非目标

- 不做广告、推广、捆绑下载。
- 不做常驻后台服务与自动升级服务。
- 不做云盘/网盘集成。
- 不做完整缩略图墙（图标视图使用系统大图标，不生成图片缩略图）。

---

## 2. 技术选型

| 方案 | 内存 | 启动 | 开发效率 | 原生体验 | 结论 |
| --- | --- | --- | --- | --- | --- |
| Electron | 150–300 MB | 慢 | 高 | 差 | ✗ |
| Tauri（WebView2） | 80–150 MB | 中 | 高 | 中 | ✗ |
| C++ / Win32 自绘 | 极低 | 极快 | 低 | 最好 | 备选 |
| **Avalonia 11 + .NET 10** | **约 145 MB 私有** | **约 1.6 s** | **高** | **好（系统图标、原生菜单）** | **✓ 选用** |

**选型：Avalonia 11（Fluent 主题）+ .NET 10 + CommunityToolkit.Mvvm**

理由：

1. 跨平台原生渲染，Windows 下使用 Skia/Direct3D，避免浏览器内核；
2. XAML 声明式布局 + 样式/主题系统，便于做出精致、统一的界面；
3. 与 Win32 Shell API 直接互操作，保留系统原生图标、回收站、属性对话框；
4. `dotnet publish` 可输出自包含单文件 exe，GitHub Actions 直接构建发布。

主要依赖：

- `Avalonia` / `Avalonia.Desktop` / `Avalonia.Themes.Fluent`：窗口、控件、主题
- `Avalonia.Controls.DataGrid`：文件列表（虚拟化、列排序、多选）
- `CommunityToolkit.Mvvm`：属性通知与命令

---

## 3. 软件架构

```
bkysfiles/
├─ src/BkysFiles/
│  ├─ Program.cs / App.axaml(.cs)   # 入口、主题、窗口装配
│  ├─ Models/                       # FileItem / SidebarItem / AppSettings 等
│  ├─ Services/
│  │  ├─ FileSystemService.cs       # 目录枚举、驱动器、快速访问
│  │  ├─ ShellIconService.cs        # SHGetFileInfo / SHGetImageList 原生图标 + 位图缓存
│  │  ├─ FileOperations.cs          # 复制/粘贴/删除、重名副本
│  │  ├─ FileDragDrop.cs            # 应用内文件拖拽数据格式
│  │  ├─ ShortcutService.cs         # 快捷键定义、录制、解析与匹配
│  │  ├─ ShellService.cs            # 打开、打开方式、回收站、属性
│  │  ├─ SettingsService.cs         # %APPDATA%\bkysfiles\settings.json
│  │  └─ ThemeService.cs            # 明暗主题
│  ├─ ViewModels/
│  │  ├─ MainWindowViewModel.cs     # 双栏、预览、侧边栏、状态、自动刷新
│  │  ├─ PaneViewModel.cs           # 单栏标签页集合
│  │  ├─ DirectoryViewModel.cs      # 导航/历史/排序/筛选/视图模式/文件操作
│  │  ├─ ShortcutEntryViewModel.cs  # 快捷键录制条目
│  │  └─ PreviewViewModel.cs        # 图标/图片/文本预览
│  └─ Views/                        # MainWindow、PaneView、SettingsPanel、对话框
├─ docs/GOAL.md
├─ .github/workflows/build.yml
└─ README.md
```

数据流：

`UI 事件 → ViewModel 命令 → 后台线程枚举/文件操作 → 回到 UI 线程更新集合 → 视图绑定刷新`

关键实现细节：

- 目录枚举在 `Task.Run` 中执行，使用 `CancellationToken` 取消上一次导航；
- 文件图标按「扩展名 + 尺寸」或「完整路径」缓存，异步分批加载，避免阻塞 UI；
- 目录自动刷新采用 2 秒轮询目录修改时间，无常驻后台进程；
- 排序使用 `DataGridCollectionView` + 自定义比较器（文件夹优先）；
- 图标视图使用 `WrapPanel` + 48/256px Shell 图像列表图标，图标加载带取消；
- 拖拽使用自定义数据格式 `bkysfiles/files`，目标栏或文件夹行接收，Ctrl 切换复制/移动；
- 设置面板为窗口内浮层，点击空白处或 `Esc` 关闭；快捷键录制后写入 `AppSettings.Shortcuts`；
- 弹出层主题：窗口显式固定 `RequestedThemeVariant`，使 Flyout / 菜单跟随应用主题。

---

## 4. 功能矩阵

### P0 核心（已完成）

- [x] 双栏布局（可切换单栏）+ 每栏多标签页
- [x] 前进 / 后退 / 上一级 / 刷新 / 面包屑 / 路径编辑
- [x] 目录枚举、文件夹优先、名称/日期/类型/大小排序
- [x] 双击进入文件夹、双击打开文件、Enter / Backspace 快捷键
- [x] 系统原生文件图标
- [x] 多选（Ctrl/Shift）、状态栏统计

### P1 常用（已完成）

- [x] 当前目录名称筛选（`Ctrl+F`）
- [x] 快速访问、收藏夹（增删持久化）、驱动器容量
- [x] 新建文件夹、重命名、复制 / 剪切 / 粘贴、复制路径
- [x] 删除到回收站 / 永久删除、属性、打开方式
- [x] 右键菜单、常用快捷键
- [x] 预览面板：图标 / 图片 / 文本 / 文件信息

### P2 增强（已完成）

- [x] 明暗主题切换（弹出层同步），支持跟随系统
- [x] 目录自动刷新（2 秒轮询）
- [x] 窗口位置尺寸、标签页、双栏/预览/视图/快捷键状态持久化
- [x] 列宽自适应（窄栏自动隐藏类型/大小列）
- [x] 视图模式：详细列表 / 中等图标 / 大图标，图标信息显示开关
- [x] 文件夹大小列点击「计算大小」，递归统计文件夹内所有文件总大小
- [x] `Ctrl+滚轮`切换视图模式，并按文件夹独立记忆（再次进入该文件夹自动恢复）
- [x] 设置面板：主题、隐藏文件、自动刷新、默认视图、快捷键自定义
- [x] 文件拖拽：左右栏互拖、拖入文件夹、收藏夹接收文件夹
- [x] 点击空白处清除选择 / 关闭设置面板
- [x] 双击空白处返回上一级（默认开启，可在设置关闭）
- [x] 文件/文件夹打开方式可选单击或双击（默认双击）
- [x] 关闭标签自动切换到相邻标签；新建标签默认打开「我的电脑」（驱动器列表）
- [x] 点击地址栏空白处切换为文本路径编辑，点击其他位置恢复面包屑
- [x] 双击标签页关闭标签
- [x] 点击侧边栏收藏夹在新标签页打开
- [x] 地址栏上方收藏栏（带图标，点击新标签打开，可拖入文件夹添加）
- [x] 驱动器以硬盘图标与容量条展示；列表模式下磁盘行单独增高，容量不足时容量条变红
- [x] 递归搜索当前文件夹及所有子目录（去抖 + 可取消）
- [x] 系统集成：注册为默认文件管理器 / 注册 Win+E（开机自启 + 键盘钩子）/ “在 bkysfiles 中打开”右键菜单
- [ ] 批量重命名
- [ ] 标签页拖拽重排

---

## 5. 里程碑

| 里程碑 | 内容 | 状态 |
| --- | --- | --- |
| M1 框架 | Avalonia 工程、双栏主界面、目录浏览 | ✓ |
| M2 核心功能 | 标签/收藏/筛选/文件操作/预览 | ✓ |
| M3 体验完善 | 自动刷新、主题、弹出层主题、列自适应 | ✓ |
| M4 打磨 | 启动焦点、图标缓存、视图模式、设置面板、拖拽 | ✓ |
| M5 发布 | README、Actions、Release | ✓ |

---

## 6. 实测数据（2026-12-07，Release 自包含单文件）

| 指标 | 实测 |
| --- | --- |
| exe 体积 | 94.1 MB（自包含单文件，含 .NET 10 运行时与 Avalonia 原生库） |
| 冷启动到窗口出现 | 约 1.6 s |
| 空闲工作集 | 约 209 MB |
| 空闲私有内存 | 约 145 MB |
| 目录项数 | C:\Windows 109 项 / 用户目录 83 项（默认隐藏隐藏与系统文件） |

说明：工作集包含 GPU/字体等共享内存；私有内存更能反映应用自身占用。如需更小体积，可改用「框架依赖」发布（需用户安装 .NET 10 Desktop Runtime）。

---

## 7. 发布方案

- 仓库：GitHub（`bkysfiles`），MIT License。
- CI：`.github/workflows/build.yml`
  - push / PR：安装 .NET 10 SDK，restore + build；
  - publish：`win-x64` 自包含单文件，打包 zip 并上传 artifact；
  - 推送 `v*` tag：自动创建 GitHub Release 并附加 zip。
- 版本号：`src/BkysFiles/BkysFiles.csproj` 的 `<Version>`，与 tag 保持一致。
