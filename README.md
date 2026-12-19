<div align="center">

# MO Spectator HUD
### 《心灵终结 3.3.6》实时观战 HUD 与赛事导播系统

[![Release](https://img.shields.io/badge/Release-v1.0.1-0EA5E9?style=flat-square)](https://github.com/aaokok/mo-spectator-hud/releases)
[![Platform](https://img.shields.io/badge/Platform-Windows%20x64-0078D6?style=flat-square&logo=windows&logoColor=white)](https://github.com/aaokok/mo-spectator-hud)
[![Game](https://img.shields.io/badge/Game-Mental%20Omega%203.3.6-E63946?style=flat-square)](https://mentalomega.com)
[![Stack](https://img.shields.io/badge/Stack-.NET%208%20%2B%20React%2019-512BD4?style=flat-square)](https://dotnet.microsoft.com)
[![License](https://img.shields.io/badge/License-MIT-22C55E?style=flat-square)](LICENSE)

**专为《红色警戒2：尤里的复仇》大型 Mod《心灵终结 3.3.6》(Mental Omega 3.3.6) 打造的高性能观战 HUD 与直播浮层系统。**  
同一个 HUD 支持原版引擎和 VERA20K Rust 引擎，提供 **桌面透明穿透浮层** 与 **OBS 浏览器源推流**。

[核心亮点](#核心亮点) • [快速上手](#快速上手) • [OBS 推流接入](#obs-推流接入) • [常见问题](#常见问题) • [源码构建](#源码构建) • [免责声明](#免责声明)

<br/>

![MO Spectator HUD 满状态效果预览](docs/images/hud_preview.png)

</div>

> [!IMPORTANT]
> **双引擎开发分支** · 下方的 v1.0.1 发布包仅支持原版。请按[源码构建](#源码构建)编译本分支。
>
> 实机模式自动识别原版 `gamemd.exe` 和 Rust `vera20k.exe`。退出当前游戏和启动器后，打开另一个入口即可，HUD 可常驻托盘。模拟和回放模式需手动切回实机。
>
> Rust 入口用于本地遭遇战和观战，需要启用 `telemetry-dashboard` 并提供 HUD 扩展的 VERA20K 构建。HUD 通过本机 WebSocket 读取遥测协议 v32，使用 `houses[].hud`、`session.menu_open` 和 `session.hud_layout` 显示单位、支援技能、菜单状态和生产队列。此仓库不包含修改后的 Rust 引擎或游戏文件。

> [!WARNING]
> **前言与合规风险提示**
> - 本项目为业余爱好者开源作品，开发中大量借助 AI 协助完成。
> - 原版通过 Win32 只读接口（`ReadProcessMemory`）采集，Rust 通过本机遥测采集。HUD **不修改游戏内存、不注入 DLL、不挂 Hook**。原版的跨进程读取行为仍可能被部分杀毒软件或对战平台误判。**请在使用前自行了解并遵守相关赛事与平台规定**，使用风险由使用者自行承担。

---

## 核心亮点

| 维度 | 特性说明 |
|---|---|
| **零写盘低延迟** | 单一 C# (.NET 8) 进程集成只读内存采集与本地实时网关（`127.0.0.1:8770`），通过单连接多路复用 SSE 毫秒级同步对局快照、控制配置与光标状态。 |
| **全维度战况数据** | 实时呈现 12 国阵营旗帜、资金/支出、电力（产出/消耗/低电告警）、自动分队、在场单位聚合（含星级/血量/自定义计数过滤）、支援技能无遮罩倒计时、6 通道建造队列、老兵渗透（「车」/「兵」）与 Ares 四阵营偷科技三态进度。 |
| **克制流畅的观战视觉** | 内置「现代赛事翼形（默认）」「轻透清晰悬浮」「经典通栏」三套半透明布局热切换；配备自适应排位稳定器 + 合成层 FLIP 切换动画缓解团战洗牌；默认开启遮挡区域鼠标白点指示，不干扰战斗区与 OBS 画面。 |
| **赛事导播控制台** | 支持亮/暗色主题切换、实时浮层预览、比分/队名/单位与超武精细定制、一键「检查更新」、关闭窗口自动缩至托盘释放浏览器内存。 |
| **多数据源与快照诊断** | 支持 **Real（实机）** / **Mock（1v1~3v3 模拟演示）** / **File（JSON 回放）** 自由切换；内置自动轮转上限的快照诊断录制器，支持一键抓帧并直接回放定位问题。 |

---

## 快速上手

### 1. 运行先决条件
- **系统环境**：Windows 10 / 11（64 位），已安装 Microsoft Edge WebView2 Runtime（Win11 自带，Win10 绝大多数系统已内置）。
- **游戏设置（桌面浮层必需）**：在《心灵终结》客户端中将显示模式设为**窗口化**或**无边框窗口化**（推荐 `CnC-DDraw`），全屏独占模式无法叠加透明浮层。

![游戏窗口化设置示例](docs/images/windowed-mode.png)

### 2. 下载原版引擎便携版
前往 [GitHub Releases](https://github.com/aaokok/mo-spectator-hud/releases) 下载 `v1.0.1` 压缩包（已采用单文件打包，解压后根目录仅有唯一主程序 `MoHud.Desktop.exe`）：

| 版本 | 压缩包名称 | 约计体积 | 说明 |
|---|---|---|---|
| **独立便携版（推荐）** | `MO-Spectator-HUD-v1.0.1-win-x64-standalone.zip` | ~74 MB | **免装 .NET 8 运行时**，解压即用，适合绝大多数玩家与主播 |
| 轻量便携版 | `MO-Spectator-HUD-v1.0.1-win-x64-framework.zip` | ~5.5 MB | 需系统已安装 [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/8.0)，适合已有环境或后续轻量更新 |

### 3. 启动使用
1. 解压压缩包至任意非系统保护目录（建议避开 `Program Files`），双击根目录唯一的 **`MoHud.Desktop.exe`**；
2. 导播控制台打开后，启动《心灵终结 3.3.6》进入观战或遭遇战，透明浮层会自动贴合游戏窗口；
3. 无游戏时可在控制台左下角切换至**「模拟演示（Mock 1v1~3v3）」**直接预览与调样式（或命令行执行 `MoHud.Desktop.exe --mock`）；
4. 关闭控制台窗口会缩至右下角系统托盘并释放浏览器内存，右键托盘图标可随时恢复、切换显隐或彻底退出。

![导播控制台界面预览](docs/images/console_preview.png)

---

## OBS 推流接入

桌面透明浮层与 OBS 共用同一套 React 渲染核，控制台内调整比分、布局或过滤规则会实时同步至直播间：

1. 在控制台右上角点击**「复制 OBS 地址」**（默认 `http://127.0.0.1:8770/overlay`）；
2. 在 OBS Studio 中添加**「浏览器」**来源并粘贴该地址；
3. 将宽高设为 `1920 × 1080`；
4. OBS 源在未开局时默认全透明，且自动隐藏桌面遮挡光标白点。

---

## 常见问题

- **为什么搜索 `ARCHW` 会显示 `ARCH`？**
  同一单位的部署、水陆形态共用一套隐藏、优先和换图设置。搜索任一形态 ID 即可找到主形态。换图时仍可选用 `ARCHW` 等已有图标。首次迁移旧配置时会备份至 `data/control.json.pre-unit-identity.bak`，已有备份会保留。原来仅对次形态设置的隐藏会应用于整个单位。
- **如何修改实机单位计数规则？**
  将 `assets/config/unit_count_rules.default.ini` 复制到 `data/unit_count_rules.ini` 后编辑。用户文件整表生效，删除后恢复模板。设置 `BOREK=exclude_all` 会同时排除 `BOREKW`。若想保留水上形态，可再写一行 `BOREKW=normal`。详见[计数规则与配置迁移](docs/01-架构与接口契约.md#单位形态身份与计数规则)。

- **进入游戏后浮层没有显示？**
  1. 确认游戏已开启**窗口化 / 无边框窗口化**；
  2. 打开控制台「环境与日志」查看 `gamemd.exe` 是否已附加；若游戏以管理员权限启动，请同样以管理员权限运行 `MoHud.Desktop.exe`。
- **单机测试 AI 对战时，为什么右侧生产队列一直是空的？**
  游戏引擎中电脑 AI 并不走人类玩家的标准 `FactoryClass` 建造队列，因此生产队列与建造进度仅在人类玩家对局（联机观战 / 玩家自建）或 Mock 模拟模式下显示，属于引擎机制正常现象。
- **遇到国旗、单位或数据异常如何反馈排查？**
  打开控制台「环境与日志」→「快照诊断与录制」卡片，点击**「立即抓取快照」**并打开诊断目录，将对应的 `.jsonl` 或 `data/logs/mo_hud.log` 附在 Issue 中即可直接回放复现。
- **如何在外部浏览器独立预览浮层？**
  软件运行期间访问 `http://127.0.0.1:8770/overlay?local=1`（追加 `&bg=dark` 可在浏览器中附带深色背景便于查看半透效果）。

---

## 源码构建

> 开发环境需求：**.NET 8 SDK** + **Node.js 20+**

```powershell
# 1. 安装前端依赖（首次）
cd web && npm install && cd ..

# 2. 一键运行前后端类型检查、单元测试、编译并同步运行资产
.\scripts\build_all.ps1

# 3. 可选，按运行时依赖打包两种 HUD 便携版（输出至 release/）
.\scripts\pack_release.ps1                  # 同时构建 standalone（推荐）+ framework
.\scripts\pack_release.ps1 -Mode standalone # 仅构建免 .NET 独立版
```

### 可选：构建双引擎安装包

单独编译 HUD 无需 Rust 源码。制作完整安装包时，将配套的 `vera20k-MO` 源码目录放在本仓库旁边，供脚本读取遥测前端和许可文件。准备好支持上述 HUD 扩展和 `MOHUD_DISPLAY_MODE` 的引擎后，在仓库根目录用 PowerShell 7 运行以下命令，将示例路径换成实际路径。

```powershell
.\tools\dual\build.ps1 -Engine "C:\build\vera20k.exe"
```

产物为 `release\dual\MO336-Dual-Setup.exe`。安装时从本机的心灵终结 3.3.6 复制资源，在游戏目录新增 `MODual` 和两个快捷方式。详见[安装、切换与卸载说明](tools/dual/使用说明.txt)。

<details>
<summary>📂 项目结构与技术文档</summary>

```text
mo-spectator-hud/
├── CHANGELOG.md        # 版本变更记录
├── docs/               # 架构与接口契约、内存偏移速查、扩展指南与配图
├── reference/          # YR 1.001 引擎头文件说明（YRpp 按需自备）
├── tools/              # 离线元数据同步、图标构建与 MSVC offsetof 探针
├── assets/             # Cameo 图标、12 国阵营旗帜、静态词典 JSON、默认计数规则
├── host/               # C# (.NET 8) 解决方案 (Contracts / Memory / Server / Desktop + Tests)
├── web/                # React 19 + TS Monorepo (packages/shared + apps/overlay + apps/console)
└── scripts/            # build_all.ps1 / dev.ps1 / pack_release.ps1
```

- [01 · 架构与接口契约](docs/01-架构与接口契约.md)
- [02 · 逆向地址与内存布局速查](docs/02-逆向地址与内存布局速查.md)
- [03 · 解耦规范与扩展指南](docs/03-V2解耦规范与扩展指南.md)
- [04 · MO 3.3.6 单位与支援技能 ID 对照表](docs/04-MO336单位与支援技能ID对照表.md)
- [更新日志 (CHANGELOG.md)](CHANGELOG.md)

</details>

---

## 免责声明

1. 本项目为非官方开源工具，仅供《心灵终结 3.3.6》赛事观战、解说直播与复盘学习交流使用。
2. 底层仅执行只读内存采集，不修改游戏任何内存或文件；但跨进程读取仍存在被杀软或对战平台误报的可能，请先确认符合平台/赛事规则，使用者须自行承担相关风险。
3. 《心灵终结》(Mental Omega) 及其相关游戏图形、音频与美术资产版权归原制作团队所有。

## 开源协议

本项目基于 [MIT 许可证](LICENSE) 开源。
