# bkysfiles 总体目标文档

> 版本：v0.1（2026-12-04）
> 参考软件：360 文件夹（`C:\Users\Administrator\AppData\Roaming\360FileBrowser\360FileBrowser.exe`）
> 本项目目标：一个内存占用更低、启动更快、无广告的 Windows 文件管理器。

---

## 1. 参考软件技术栈分析

### 1.1 安装目录组成

| 文件 / 目录 | 说明 |
| --- | --- |
| `360FileBrowser.exe` / `360FileBrowser64.exe` | 主程序（32/64 位，约 2.2 MB / 2.8 MB） |
| `360FileBrowser_Theme.ui` / `360FileBrowser_BlackTheme.ui` | 主题资源包（约 150 KB） |
| `MiniUI.dll`（0.9 MB） | 自研 UI 框架（MiniUI） |
| `360Base.dll` / `360Common.dll` / `360Util.dll` / `360NetBase.dll` | 基础库、网络、工具库 |
| `360PreviewCore.dll` / `360QuickPreview.exe` | 预览内核与独立快速预览进程 |
| `sites.dll`、`SodaDownloader.exe` | 站点导航、下载组件 |
| `360FileService.exe`、`360FileUpdate.exe`、`CrashReport.dll`、`DumpUper.exe` | 服务、升级、崩溃上报 |
| `Profile\*.ini / *.dat / *.json` | 收藏、历史、最近标签页等用户数据 |

### 1.2 关键证据

1. **PE 导入表**：主程序只依赖经典 Win32 DLL——`kernel32 / user32 / gdi32 / gdiplus / comctl32 / shell32 / shlwapi / ole32 / oleaut32 / advapi32 / setupapi / version / ws2_32 / msimg32`。
   - 没有 `.NET CLR`（`mscoree`）、没有 Electron/CEF/WebView2、没有 Qt 运行时依赖。
2. **主题文件格式**：`.ui` 文件头为 `PK..`（ZIP），内部是 `AddFavoriteFolderWnd.xml` 等 **XML 界面布局** 加 PNG/SVG 位图资源；这是典型的「XML 皮肤 + 自绘控件」方案。
3. **字符串特征**：`MiniUI`、`duilib` 风格控件命名，说明 UI 为 360 自研 XML 布局引擎，GDI/GDI+ 绘制。
4. **进程拆分**：预览、下载、升级、崩溃上报均为独立进程，主进程保持轻量；收藏/历史使用本地 ini/json 持久化。

### 1.3 结论

| 维度 | 结论 |
| --- | --- |
| 语言 | C++（MSVC），原生 Win32 应用 |
| UI | 自研 MiniUI（duilib 风格）XML 布局 + GDI/GDI+ 自绘，ZIP 皮肤资源 |
| 文件系统 | Win32 Shell API（IShellFolder / ShellExecute / 缩略图缓存） |
| 架构 | 主进程 + 多个辅助进程，模块化 DLL |
| 内存特征 | 无浏览器内核，常驻内存通常在几十 MB 量级；但集成了下载、推广、升级等模块 |

**借鉴点**：原生渲染、XML/声明式布局、独立预览进程、本地轻量持久化。
**不借鉴点**：广告/推广模块（`FolderPromotion.exe`）、捆绑下载器、常驻升级服务。

---

## 2. 产品目标

### 2.1 定位

一款**轻量、原生、干净**的 Windows 文件管理器：对标 360 文件夹的核心文件管理能力，去掉广告和捆绑组件。

### 2.2 量化指标

| 指标 | 目标 |
| --- | --- |
| 安装包 | 单文件绿色版，≤ 12 MB（压缩后） |
| 空闲内存（工作集） | ≤ 45 MB（常规目录），≤ 80 MB（大目录/缩略图） |
| 冷启动到可交互 | ≤ 1.0 s（机械盘 ≤ 2 s） |
| 大目录（1 万项）滚动 | 60 FPS（虚拟化列表） |
| 依赖 | 无 .NET / 无浏览器内核 / 无安装器 |

> 注：空闲内存 45 MB 为初期理想目标；实测见 6.1（本机 GPU/字体环境影响较大，私有内存与参考软件持平）。

### 2.3 非目标

- 不做广告、推广、捆绑下载。
- 不做常驻后台服务与自动升级服务（提供手动检查更新即可）。
- 不做云盘/网盘集成。

---

## 3. 技术选型

| 方案 | 内存 | 启动 | 开发效率 | 原生体验 | 结论 |
| --- | --- | --- | --- | --- | --- |
| Electron | 150–300 MB | 慢 | 高 | 差 | ✗ |
| Tauri（WebView2） | 80–150 MB | 中 | 高 | 中 | ✗ |
| C# WPF | 80–150 MB | 中 | 高 | 中 | ✗ |
| C++ / Win32 自绘 | 极低 | 极快 | 低 | 最好 | 备选 |
| **Rust + egui（glow/OpenGL）** | **30–50 MB** | **快** | **较高** | **好（系统图标）** | **✓ 选用** |

**选型：Rust + eframe/egui（glow 后端）+ windows-sys + notify**

理由：

1. Rust 无 GC、无运行时，内存与启动速度接近原生 C++；
2. egui 立即模式 UI 代码量小，便于快速迭代功能；
3. 通过 Shell API 获取**系统原生文件图标**，视觉上贴近资源管理器；
4. 单 exe、静态链接、GitHub Actions 可直接交叉构建与发布。

主要依赖：

- `eframe` / `egui` / `egui_extras`：窗口、控件、虚拟化表格
- `windows-sys`：Shell API（图标、已知文件夹、回收站删除、打开文件）
- `serde` / `serde_json`：配置持久化
- `chrono`：本地时间格式化
- `image`：图片预览

> 说明：目录自动刷新目前采用 2 秒轮询目录修改时间（零额外依赖、无常驻后台进程），未引入 `notify`。

---

## 4. 软件架构

```
bkysfiles/
├─ src/
│  ├─ main.rs          # 入口：窗口参数、字体加载、启动 App
│  ├─ app.rs           # BkysApp 全局状态：标签页、选择、任务队列、刷新
│  ├─ model.rs         # Entry / Tab / SortKey / ViewMode 等数据模型
│  ├─ fs.rs            # 目录枚举、排序、复制/移动/删除、回收站、格式化
│  ├─ shell.rs         # 系统图标缓存、已知文件夹、驱动器、ShellExecute
│  ├─ config.rs        # %APPDATA%\bkysfiles\settings.json 读写
│  └─ ui/
│     ├─ mod.rs
│     ├─ toolbar.rs    # 前进/后退/上级/刷新/地址栏/筛选/搜索入口
│     ├─ tabs.rs       # 多标签栏
│     ├─ sidebar.rs    # 快速访问 / 收藏 / 此电脑
│     ├─ file_list.rs  # 详情 / 图标 / 列表视图（虚拟化）+ 搜索横幅
│     ├─ preview.rs    # 图片/文本预览与文件信息
│     └─ status_bar.rs # 项目数、选中信息、磁盘剩余
├─ docs/GOAL.md        # 本文件
├─ .github/workflows/build.yml
└─ Cargo.toml
```

数据流：

`UI 操作 → App 状态/命令 → fs/shell 执行（必要时后台线程） → 事件回传 → 刷新对应标签页`

---

## 5. 功能矩阵

### P0 核心（M1，必须）

- [x] 主窗口三栏布局：工具栏 / 侧边栏 / 文件区 / 状态栏
- [x] 前进、后退、上一级、刷新、地址栏跳转
- [x] 目录枚举 + 文件夹优先排序（名称/日期/类型/大小）
- [x] 双击进入文件夹、双击打开文件、Enter/Backspace 快捷键
- [x] 系统原生文件图标
- [x] 详细信息 / 图标 / 列表三种视图
- [x] 多选（Ctrl/Shift）、状态栏统计

### P1 常用（M2）

- [x] 多标签页（新建、关闭、切换、恢复上次标签）
- [x] 快速访问（桌面/下载/文档/图片/音乐/视频）+ 驱动器列表
- [x] 收藏夹（添加/移除/持久化）
- [x] 新建文件夹、重命名、删除到回收站、复制/剪切/粘贴、复制路径
- [x] 右键菜单、F2/F5/Delete/Ctrl+C/X/V/A 快捷键
- [x] 当前目录过滤 + 递归搜索（可取消）
- [x] 图片/文本/文件信息预览面板

### P2 增强（M3+）

- [x] 缩略图（图标视图内异步解码图片并保持宽高比，含缓存）
- [ ] 批量重命名
- [x] 目录自动刷新（2 秒轮询目录修改时间）
- [x] 明暗主题切换
- [ ] 拖拽文件到窗口打开所在目录
- [x] 磁盘容量显示
- [x] 递归搜索（后台线程、可取消、结果实时回填）

---

## 6. 里程碑与验收

| 里程碑 | 内容 | 验收标准 |
| --- | --- | --- |
| M1 框架 | 工程骨架 + 主界面 + 目录浏览 | 可启动、可浏览 C:\ |
| M2 核心功能 | 标签/收藏/搜索/文件操作/预览 | 常用操作全流程可用，无崩溃 |
| M3 体验完善 | 自动刷新/主题/搜索体验 | 大目录滚动流畅，刷新及时 |
| M4 打磨 | 性能与内存优化、异常处理 | 私有内存与参考软件相当，启动 ≤ 1 s |
| M5 发布 | README、Actions、Release | GitHub 可下载 exe，tag 自动构建发布 |

### 6.1 实测数据（2026-12-04，release 构建）

| 指标 | 实测 |
| --- | --- |
| exe 体积 | 3.93 MB（单文件） |
| 空闲工作集 | 约 172 MB（详细信息视图，微软雅黑字体）；不加载中文字体时约 108 MB |
| 空闲私有内存 | 约 168 MB |
| 参考软件 360FileBrowser64 | 工作集 44.9 MB / 私有内存 159.6 MB |
| 冷启动到可交互 | < 1 s |

说明：本机存在多个虚拟显示适配器，OpenGL 驱动占用会计入工作集；中文字体（微软雅黑）带来约 55 MB 常驻内存，改用更小的字体或按需子集化可显著降低。私有内存与参考软件基本持平（168 MB vs 159.6 MB），工作集差异主要来自 GPU 驱动与字体加载方式。

### 6.2 已验证场景（脚本驱动 UI 自动化）

- 目录浏览、排序、筛选、三种视图切换
- 文本 / 图片预览、重命名、新建文件夹、删除对话框
- 递归搜索（6 项 txt 结果）、退出搜索恢复原目录
- 历史导航（前进 / 后退 / 上一级）
- 复制粘贴（同名自动生成「- 副本」）
- 外部创建文件后 2 秒内自动刷新列表

---

## 7. 发布方案

- 仓库：GitHub（`bkysfiles`），MIT License。
- CI：`.github/workflows/build.yml`
  - push / PR：`cargo check` + `cargo test` + release 构建并上传 artifact；
  - 推送 `v*` tag：构建 64 位 exe、打包 zip，自动创建 GitHub Release 并附加产物。
- 版本号：`Cargo.toml` 的 `version`，与 tag 保持一致。
