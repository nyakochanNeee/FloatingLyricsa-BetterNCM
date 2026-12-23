# FloatingLyrics（网易云音乐悬浮窗歌词单插件）

基于 [GZHback/TaskbarLyrics-BetterNCM](https://github.com/GZHback/TaskbarLyrics-BetterNCM) 改造：将任务栏歌词**脱离任务栏**，改为可自由拖动、缩放、置顶、锁定鼠标穿透的桌面悬浮窗。

现已打包为**开箱即用的单文件 BetterNCM 插件**（内置轻量化 `FloatingLyrics.exe`，随网易云音乐自动启停，无需手动打开外部程序）。

## 功能特性

- **单插件自动启停**：只安装一个 `floating_lyrics.plugin`，启动网易云自动拉起悬浮窗，退出网易云自动关闭。
- **60fps 本地时间轴引擎（最小化不卡顿）**：切歌时一次性同步整首歌歌词与逐字时间戳，播放期间所有换句、扫光、光标与进度光条均在本地高精度时钟驱动，不受网易云 Chromium 后台节流影响。
- **10 套可切换主题**：
  - **代码 / 终端风格（5 套）**：Tokyo Cyber、Matrix 黑客终端、Dracula IDE、Amber 复古终端、VS Code Dark+
  - **极简 / 氛围风格（5 套）**：Apple Glass 极简、NetEase 黑胶红、Sakura 樱花粉夜、Aurora 北极光、Sunset 日落蒸汽波
- **4 种出场特效**：乱码解密（Glitch）、打字机（Typewriter）、滑入淡出（Slide）、无特效（Instant）。
- **自由悬浮交互**：未锁定时拖动任意位置移动、右下角缩放尺寸；点击 `[lock]` 或双击系统托盘图标开启/关闭鼠标穿透；位置、大小、主题与特效均自动记住。

## 直接安装

从仓库右侧的 [**Releases**](https://github.com/nyakochanNeee/FloatingLyricsa-BetterNCM/releases) 页面下载 `floating_lyrics.plugin`，放入 BetterNCM 的 `plugins` 目录（通常为 `C:\betterncm\plugins`），重启网易云音乐即可。

## 开发者构建

```powershell
# 1. 构建 WPF 悬浮窗
dotnet build .\app\FloatingLyrics.csproj -c Release -o .\release\app

# 2. 构建 BetterNCM 插件 JS
cd .\plugin
npm install
npm run build

# 3. 打包单文件 floating_lyrics.plugin（自动内置 app/）
cd ..
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\pack-plugin.ps1
```

## 项目结构

```text
FloatingLyrics/
├── app/                     # .NET 7 WPF 悬浮窗（60fps 时间轴、10 套主题、4 种特效、托盘菜单）
├── plugin/                  # BetterNCM 前端插件（歌词抓取、逐字解析、自动启停）
├── scripts/pack-plugin.ps1  # 打包脚本（内置 app/ 生成单文件 .plugin）
└── release/
    ├── floating_lyrics.plugin
    └── app/
```

## 致谢

歌词解析与 BetterNCM 播放监听逻辑改编自 [GZHback/TaskbarLyrics-BetterNCM](https://github.com/GZHback/TaskbarLyrics-BetterNCM)（MIT License）。
