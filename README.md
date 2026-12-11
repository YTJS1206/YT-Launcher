# YT Launcher

一个自己写的 Minecraft Java 版启动器：C# / .NET 10 / WPF。

> 本项目从零实现，不包含 PCL / PCL-CE 的任何代码或素材，仅在交互习惯上参考同类产品。

## AI 参与说明

本项目的代码和界面主要由 AI 编程助手生成（DeepSeek Harness，使用 DeepSeek 模型），由项目维护者（YTSJ1206）提出需求、审核修改、编译并在真机上测试验证。

- 代码由 AI 生成，人不逐行手写，但发布前会实际编译、启动和截图验证
- 仓库里的发行版 exe 都是真实构建产物，不是模板或演示
- 如果你想基于本项目二次开发，请自行评估 AI 生成代码的质量

## 许可证

本项目以 MIT 许可证发布，版权归 YTSJ1206 所有，全文见 [LICENSE](LICENSE)。

启动器里也能查看：设置 → 关于 → 「许可与版权声明」，或点左侧底部的同名链接。

## 当前进度（v0.2）

已经能跑通的链路：

- 拉取 Mojang 版本清单（925+ 版本，支持快照）
- 下载原版客户端：jar、libraries、assets、natives 解压
- SHA1 校验、断点续传（HTTP Range）、8 并发、连接池复用、BMCLAPI 镜像
- 微软账号设备码登录（OAuth → Xbox Live → XSTS → Minecraft）
- 自动查找 Java 并匹配版本要求
- 拼装启动参数（1.13+ `arguments` 与老版 `minecraftArguments` 都支持）
- 启动游戏、转发日志、显示退出码
- **文件自检**：SHA1 校验库和客户端、比对资源大小，缺文件可自动补
- **崩溃分析**：识别 13 类常见错误（内存不足、Java 版本不符、模组冲突、驱动问题…），直接给建议
- **Java 自动下载**：缺 Java 时从 Adoptium 拉 JRE（Windows zip / Linux·macOS tar.gz），解压后自动使用
- **游戏设置**：窗口尺寸、全屏、额外 JVM 参数、额外游戏参数、内存上限
- **实例隔离**：每个版本独立的 `instances/<id>` 目录
- **Fabric 安装**：查最新稳定 loader，自动装原版再合并 `inheritsFrom`
- **实例管理**：独立实例页，每个实例有自己的内存/窗口/JVM 参数（`instance.json`）
- **资源包 / 光影 / 存档**：实例页里直接启停、备份/恢复存档、把整个实例导出成 zip
- **主题**：6 种强调色 + 亮/暗模式，切换即时生效并记住
- **背景图**：设置里选一张图做背景（默认关闭，可随时清除）
- **服务器列表**：添加后自动 ping，显示 MOTD/人数/延迟，可一键带 `--server` 启动
- **整合包**：解析 + 下载 + 解压 overrides（实测 51 个覆盖文件）
- **本地模组管理**：扫描 `mods/`，读 jar 元数据，一键启停/删除，重复 modId 会标出来
- **下载源**：Modrinth（免 key）+ CurseForge（需在设置填 API Key）
- **Modrinth 搜索下载**：模组 / 资源包 / 光影三类，按当前版本和加载器过滤
- **整合包导入**：把 `.mrpack` 拖进窗口即可，自动装加载器、下载全部文件

界面：版本列表、搜索、安装状态、进度、日志、设置页，带页面切换/卡片入场/按钮按压/进度平滑动画。

## 跨语言契约

`contract/` 里是 C# 侧生成的「标准答案」（规则求值、Maven 路径、占位符替换、版本合并、启动参数）。
将来 Android 端用 Kotlin 实现同一套逻辑时，直接拿这些文件做断言，避免两端行为分叉。

```bash
dotnet run --project tools/YTLauncher.Contract -- contract
```

## 目录结构

```
YTLauncher/
├── src/
│   ├── YTLauncher.Core/          核心库（无 UI，可在 Linux 上编译测试）
│   │   ├── Models/               版本清单、版本 json、资源索引
│   │   └── Services/             下载、安装、Java 检测、参数拼装、登录、进程
│   └── YTLauncher.App/           WPF 界面
│       ├── Assets/               图标（亲测生成的 ico / png）
│       ├── Themes/Dark.xaml      配色与控件样式（含动画）
│       ├── UI/Animations.cs      动画工具
│       └── ViewModels/           MVVM
├── tools/YTLauncher.Probe/       命令行自检：验证清单/解析/参数拼装
└── FEATURES.md                   功能对照表与开发阶段计划
```

## 下载（已编译）

| 文件 | 大小 | 说明 |
|---|---|---|
| `YTLauncher-v0.5.0-beta.13-win-x64.exe` | 1.9 MB | **推荐**。单 exe，首次运行按需下载 .NET 到同目录 `runtime/` |
| `YTLauncher-v0.5.0-beta.13-win-arm64.exe` | 1.9 MB | 同上，ARM64 |
| `YTLauncher-v0.5.0-beta.13-win-x64-full.exe` | 65 MB | 自包含，不下载任何东西，双击即用 |
| `YTLauncher-v0.5.0-beta.13-win-arm64-full.exe` | 61 MB | 同上，ARM64 |

**单 exe 的工作方式**：里面嵌了启动器本体和 3 张内置背景（约 1 MB）。
首次运行如果系统没有 .NET 10 桌面运行时，会弹窗询问并把运行时下载到 exe 同目录的 `runtime/`
（约 70 MB，不装进系统、不写注册表、不需要管理员权限）；目录不可写时改放 `%LOCALAPPDATA%\YTLauncher\runtime`。

> ARM64 版说明：Windows on ARM 没有 Java 8 的原生产物，且多数游戏版本没有 arm64 natives，
> 启动器统一按 x64 兼容栈下载 Java 和库，由系统仿真执行。

## 跨语言契约

`contract/` 里是 C# 侧生成的「标准答案」（规则求值、Maven 路径、占位符替换、版本合并、启动参数）。
将来 Android 端用 Kotlin 实现同一套逻辑时，直接拿这些文件做断言，避免两端行为分叉。

```bash
dotnet run --project tools/YTLauncher.Contract -- contract
```

## 目录结构

```
YTLauncher/
├── src/
│   ├── YTLauncher.Core/          核心库（无 UI，可在 Linux 上编译测试）
│   │   ├── Models/               版本清单、版本 json、资源索引
│   │   └── Services/             下载、安装、Java 检测、参数拼装、登录、进程
│   └── YTLauncher.App/           WPF 界面
│       ├── Assets/               图标（亲测生成的 ico / png）
│       ├── Themes/Dark.xaml      配色与控件样式（含动画）
│       ├── UI/Animations.cs      动画工具
│       └── ViewModels/           MVVM
├── tools/YTLauncher.Probe/       命令行自检：验证清单/解析/参数拼装
└── FEATURES.md                   功能对照表与开发阶段计划
```

## 下载（已编译）

| 平台 | 文件 | 大小 |
|---|---|---|
| Windows x64 | `YTLauncher-v0.5.0-beta.13-win-x64.exe` | 919 KB |
| Windows ARM64 | `YTLauncher-v0.5.0-beta.13-win-arm64.exe` | 903 KB |

**单个 exe，双击即用。** 里面嵌了启动器本体，首次运行会自动处理 .NET：

1. 系统里已有 .NET 10 桌面运行时 → 直接用
2. 没有 → **自动下载** .NET 10 桌面运行时（约 40 MB），进度窗口里可以取消
   到 **exe 同目录的 `runtime/`**，不装进系统、不写注册表、不需要管理员权限
3. 下载时显示**百分比和已下载/总大小**
4. 解压后**校验完整性**（`hostfxr.dll` + `PresentationFramework.dll`），
   缺文件就丢弃重来，不会留下半个 runtime 导致下次启动崩溃
5. 失败会提示原因，并可以一键打开微软官方下载页手动安装
6. 想走镜像：设置环境变量 `YT_DOTNET_URL` 指向任意直链 zip 即可

> ARM64 版说明：Windows on ARM 没有 Java 8 的原生产物，且多数游戏版本没有 arm64 natives，
> 启动器统一按 x64 兼容栈下载 Java 和库，由系统仿真执行。

## 跨语言契约

`contract/` 里是 C# 侧生成的「标准答案」（规则求值、Maven 路径、占位符替换、版本合并、启动参数）。
将来 Android 端用 Kotlin 实现同一套逻辑时，直接拿这些文件做断言，避免两端行为分叉。

```bash
dotnet run --project tools/YTLauncher.Contract -- contract
```

## 目录结构

```
YTLauncher/
├── src/
│   ├── YTLauncher.Core/          核心库（无 UI，可在 Linux 上编译测试）
│   │   ├── Models/               版本清单、版本 json、资源索引
│   │   └── Services/             下载、安装、Java 检测、参数拼装、登录、进程
│   └── YTLauncher.App/           WPF 界面
│       ├── Assets/               图标（亲测生成的 ico / png）
│       ├── Themes/Dark.xaml      配色与控件样式（含动画）
│       ├── UI/Animations.cs      动画工具
│       └── ViewModels/           MVVM
├── tools/YTLauncher.Probe/       命令行自检：验证清单/解析/参数拼装
└── FEATURES.md                   功能对照表与开发阶段计划
```

## 下载（已编译）

| 平台 | 文件 | 解压后 |
|---|---|---|
| Windows x64 | `YTLauncher-v0.5.0-beta.13-win-x64.zip` | `YTLauncher.exe`（引导）+ `YTLauncher.App.exe` |
| Windows ARM64 | `YTLauncher-v0.5.0-beta.13-win-arm64.zip` | 同上 |

**首次运行流程**（不需要管理员权限）：

1. 解压后双击 `YTLauncher.exe`
2. 系统里已有 .NET 10 桌面运行时 → 直接启动
3. 没有 → 弹窗询问，点「是」后下载 .NET 桌面运行时（约 70 MB，解压后约 200 MB）
   到程序目录的 `runtime/` 下，**不装进系统、不写注册表**
4. 下载完自动启动；失败会给出微软官方下载地址

> ARM64 版说明：Windows on ARM 没有 Java 8 的原生产物，且多数游戏版本没有 arm64 natives，
> 启动器统一按 x64 兼容栈下载 Java 和库，由系统仿真执行。

## 跨语言契约

`contract/` 里是 C# 侧生成的「标准答案」（规则求值、Maven 路径、占位符替换、版本合并、启动参数）。
将来 Android 端用 Kotlin 实现同一套逻辑时，直接拿这些文件做断言，避免两端行为分叉。

```bash
dotnet run --project tools/YTLauncher.Contract -- contract
```

## 目录结构

```
YTLauncher/
├── src/
│   ├── YTLauncher.Core/          核心库（无 UI，可在 Linux 上编译测试）
│   │   ├── Models/               版本清单、版本 json、资源索引
│   │   └── Services/             下载、安装、Java 检测、参数拼装、登录、进程
│   └── YTLauncher.App/           WPF 界面
│       ├── Assets/               图标（亲测生成的 ico / png）
│       ├── Themes/Dark.xaml      配色与控件样式（含动画）
│       ├── UI/Animations.cs      动画工具
│       └── ViewModels/           MVVM
├── tools/YTLauncher.Probe/       命令行自检：验证清单/解析/参数拼装
└── FEATURES.md                   功能对照表与开发阶段计划
```

## 下载（已编译）

| 平台 | 文件 | 大小 |
|---|---|---|
| Windows x64（绝大多数电脑） | `YTLauncher-v0.5.0-beta.13-win-x64.exe` | 851 KB |
| Windows ARM64（骁龙本、Surface Pro X 等） | `YTLauncher-v0.5.0-beta.13-win-arm64.exe` | 835 KB |

> **必须先装 .NET 10 桌面运行时（.NET 8 / 9 都不够）**，Windows 10/11 默认不带：
> <https://dotnet.microsoft.com/download/dotnet/8.0> → 选 **Desktop Runtime 8.0.x → Windows x64 / Arm64**。
> 没装的话双击 exe 会提示 “You must install .NET Desktop Runtime”。

> ARM64 版说明：Windows on ARM 没有 Java 8 的原生产物，且多数游戏版本没有 arm64 natives，
> 启动器统一按 x64 兼容栈下载 Java 和库，由系统仿真执行。

## 跨语言契约

`contract/` 里是 C# 侧生成的「标准答案」（规则求值、Maven 路径、占位符替换、版本合并、启动参数）。
将来 Android 端用 Kotlin 实现同一套逻辑时，直接拿这些文件做断言，避免两端行为分叉。

```bash
dotnet run --project tools/YTLauncher.Contract -- contract
```

## 目录结构

```
YTLauncher/
├── src/
│   ├── YTLauncher.Core/          核心库（无 UI，可在 Linux 上编译测试）
│   │   ├── Models/               版本清单、版本 json、资源索引
│   │   └── Services/             下载、安装、Java 检测、参数拼装、登录、进程
│   └── YTLauncher.App/           WPF 界面
│       ├── Assets/               图标（亲测生成的 ico / png）
│       ├── Themes/Dark.xaml      配色与控件样式（含动画）
│       ├── UI/Animations.cs      动画工具
│       └── ViewModels/           MVVM
├── tools/YTLauncher.Probe/       命令行自检：验证清单/解析/参数拼装
└── FEATURES.md                   功能对照表与开发阶段计划
```

## 下载（已编译）

| 平台 | 文件 | 大小 | 说明 |
|---|---|---|---|
| Windows x64 | `YTLauncher-v0.5.0-beta.13-win-x64.exe` | 64 MB | **自包含**，双击即用，不用装任何运行时 |
| Windows x64（轻量） | `YTLauncher-v0.5.0-beta.13-win-x64-lite.exe` | 851 KB | 需要先装 [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) |
| Windows ARM64 | `YTLauncher-v0.5.0-beta.13-win-arm64.exe` | 60 MB | 自包含；游戏栈走 x64 兼容层 |
| Windows ARM64（轻量） | `YTLauncher-v0.5.0-beta.13-win-arm64-lite.exe` | 835 KB | 同上，需 .NET 10 桌面运行时 |

> ARM64 版说明：Windows on ARM 没有 Java 8 的原生产物，且多数游戏版本没有 arm64 natives，
> 所以启动器统一按 x64 兼容栈下载 Java 和库，由系统仿真执行。能跑，但不如原生快。

## 构建

需要 .NET 10 SDK。

```powershell
# Windows 上运行（推荐）
dotnet run --project src/YTLauncher.App

# 发布单文件（用户双击即用）
dotnet publish src/YTLauncher.App -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true
```

Linux / macOS 上也能编译 WPF 工程（已开启 `EnableWindowsTargeting`），但只能生成产物，不能运行。

自检工具（不下载游戏、不启动游戏，只验证对外接口和参数）：

```bash
dotnet run --project tools/YTLauncher.Probe           # 最新正式版
dotnet run --project tools/YTLauncher.Probe 1.20.1    # 指定版本
```

## 首次运行要准备的三件事

1. **Java**：1.16 及以下用 Java 8，1.17～1.20.4 用 Java 17，1.20.5+ 用 Java 21，2026 年的新版本（如 26.x）需要 Java 25。
   启动器会自动扫描 `JAVA_HOME`、`PATH` 和常见安装目录，也可以在设置里手动指定 `java.exe`。
2. **微软账号**：见下节，免费注册一个 Azure 应用即可。
3. **游戏目录**：默认 `%APPDATA%\YTLauncher\game`，可改。

## 3. 注册 Azure 客户端 ID（微软登录用，免费）

启动器不内置任何客户端 ID，需要你自己注册一个（约 5 分钟）：

1. 打开 <https://portal.azure.com>，登录任意微软账号
2. 搜索 **Microsoft Entra ID** → **应用注册** → **新注册**
3. 名称填 `YT Launcher`；
   **受支持的帐户类型** 选 **仅个人 Microsoft 帐户**
4. 注册完成后记下 **应用程序(客户端) ID**，填到启动器「设置 → 微软登录 Client ID」
5. 左侧 **认证** → **添加平台** → **移动和桌面应用程序**
6. 勾选 `https://login.microsoftonline.com/common/oauth2/nativeclient`，
   并在下方打开 **允许公共客户端流**，保存

完成后点「登录微软账号」，浏览器会打开微软登录页，输入界面上显示的一次性代码即可。

> 设备码流程不会接触你的密码，只拿 token；令牌只存在内存里，关掉启动器就失效。

## 合规说明

- 只使用微软正版登录，**不实现离线登录/绕过验证**
- **不打包、不分发** 游戏本体文件，所有文件在用户机器上从官方源下载
- 未使用 PCL / PCL-CE 的代码与美术素材

## 已知限制

- 加载器：Fabric / Quilt 可用；Forge 已跑通（installer → 合并 → 启动验证）；NeoForge 版本映射已验证、流程未跑
- 单实例，暂未做多版本隔离
- 登录状态不持久化（重启需重新登录）
- Windows ARM64 走 x64 兼容栈（性能有损耗）
- 界面只在 Windows 上运行

详细的功能对照和后续计划见 [FEATURES.md](FEATURES.md)。
