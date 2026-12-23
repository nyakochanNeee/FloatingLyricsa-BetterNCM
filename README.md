# SHUD

**SHUD**（SonicHUD）—— 网易云音乐**桌面氛围与歌词魔法座舱** BetterNCM 单插件。

从任务栏歌词一路进化而来：单文件 `.plugin` 内置轻量化桌面渲染端，随网易云音乐自动启停，无需手动打开外部程序。

## 核心特性

- **单插件自动启停**：只安装一个 `floating_lyrics.plugin`，启动网易云自动拉起 **SHUD**，退出时自动关闭。
- **60fps 本地时间轴引擎**：切歌时一次性同步整首歌歌词、逐字时间戳、封面与时长，网易云最小化到托盘也完全不卡顿。
- **5 套 UI 布局**：经典卡片 / IDE、旋转黑胶唱片、灵动岛胶囊、赛博机甲 HUD、纯净漂浮。
- **10 套主题配色**：5 套代码/终端风格（Tokyo Cyber、Matrix、Dracula、Amber、VS Code Dark+）+ 5 套极简/氛围风格（Apple Glass、NetEase 黑胶红、Sakura、Aurora、Sunset）。
- **变色龙封面取色 (Chameleon)**：切歌自动提取专辑封面主色，全局实时联动染色。
- **双侧漂浮卫星副窗**：
  - **左侧歌曲信息舱**：专辑封面 + 歌名 + 歌手 + 点封面/切歌下拉菜单 + `⏮` `▶/❚❚` `⏭` 迷你控制条；
  - **右侧进度圆环舱**：整首歌真实播放进度圆环（满环即结束）+ 当前时间/总时长。
- **双环六芒星歌词魔法阵 (Orbit Lyrics)**：围绕鼠标指针反向旋转的主/副歌词（中文翻译）双环 + 六芒星阵心 + 音频呼吸脉冲。
- **可爱矢量 Bongo Cat 桌宠**：趴在主窗右下角随真实音频鼓点晃头敲拍子，暂停打瞌睡冒 `zZ`，切歌弹跳冒 `♪`。
- **酷炫可选氛围组件**（全部支持托盘独立开关）：
  - 真实系统音频驱动频谱柱（Core Audio）
  - 屏幕四边氛围光（Ambilight）
  - 鼠标节奏跟随光环（Cursor Glow）
  - 背景星尘粒子 / 下雪 / 下雨 / 鼠标流光轨迹 / 点击波纹星芒
  - 暂停自动收起（灵动岛模式）、3D 景深三行歌词、RGB 流光边框
- **6 种逐字高亮 + 4 种出场特效**：歌词跳跃（Bounce）、波浪律动、霓虹扫光、上浮渐变、缩放脉冲、静态；乱码解密（Glitch）、打字机、滑入淡出、无特效。
- **一键定位**：顶部 `[↑]` / `[↓]` 或托盘菜单一键屏幕最上方/最下方居中。

## 开发者构建

```powershell
# 1. 构建 WPF 端
dotnet build .\app\FloatingLyrics.csproj -c Release -o .\release\app

# 2. 构建 BetterNCM 插件 JS
cd .\plugin
npm install
npm run build

# 3. 打包单文件 floating_lyrics.plugin（自动内置 app/）
cd ..
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\pack-plugin.ps1
```

## 致谢

歌词解析与 BetterNCM 播放监听逻辑最初改编自 [GZHback/TaskbarLyrics-BetterNCM](https://github.com/GZHback/TaskbarLyrics-BetterNCM)（MIT License）。
