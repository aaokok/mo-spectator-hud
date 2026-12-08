# 更新日志 (Changelog)

## v1.0.1（两栖水陆态归并修复 & MO 3.3.6 单位资料归档）

### 采集与显示修复
- **两栖水陆转换态统一归并**：在 `UnitFilterRules.DefaultMorphToCanonical` 补充全部 10 组 Ares `Convert.Water` / `Convert.Land` 水陆转换映射（`BOREKW→BOREK`、`ARMAW→ARMA`、`GHTNKW→GHTNK`、`ROBOW→ROBO`、`REAPL→REAP`、`UMINW→UMIN`、`MARAW→MARA`、`COYOW→COYO`、`MSAW→MSA`、`ARCHW→ARCH`），彻底消除两栖载具下水/上岸时的拆格抖动、无图降级文字块、`ROBOW`/`REAPL` 跨类筛选失效与置顶/隐藏失配问题。
- **离线单测覆盖**：补充 `UnitFilterRulesTests` 全量两栖归并校验与 `MemoryCollectorsTests` 陆/水双态同桶聚合（数量、血量与最高老兵星级）验证。

### 文档与资料
- **内置《心灵终结 3.3.6》全量 ID 对照表**：新增 [docs/04-MO336单位与支援技能ID对照表.md](docs/04-MO336单位与支援技能ID对照表.md) 及 `docs/data/`（1,721 个单位/建筑 + 135 个支援技能的中英文名称、护甲与 HUD 图标覆盖标记 JSON/CSV）。

## v1.0.0（全新 .NET 8 + React 19 架构正式版）

### 架构与实时链路重构
- **单一 C# (.NET 8) 原生宿主**：整合 Win32 只读内存采集（`ReadProcessMemory`）、ASP.NET Core 实时网关与 WPF 桌面双窗，告别多进程与磁盘 JSON 中转。
- **单连接多路复用 SSE（`/api/stream`）**：合并快照、配置、光标与心跳推送；为全部 `/api/*` 写接口增加回环 `Host`/`Origin` 与随机 `X-MoHud-Write-Token` 安全防护。
- **统一 React 19 + TypeScript 前端**：桌面透明浮层与 OBS 浏览器源共用同一渲染核；导播控制台支持缩至托盘释放 WebView2 内存，支持亮/暗色主题切换（默认亮色）及「检查更新」。
- **多数据源与便携分发**：支持 Real（实机 `gamemd.exe`）、Mock（1v1~3v3 模拟对局）与 File（JSON 回放）切换；提供独立便携版（免 .NET 8 运行时，推荐）与轻量便携版双形态发布脚本。

### 观战视觉与交互体验
- **多套可热切换 HUD 布局**：内置「现代赛事翼形（默认）」「轻透清晰悬浮」「经典通栏」三套半透明皮肤。
- **自适应排位与流畅动效**：
  - 独立 `unitOrderStabilizer` 按玩家区分平时发育（0.8s 冷却）与交火（2s 冷却 + 领先 ≥2 才超车），缓解大团战图标洗牌；
  - 左右侧栏单位图标采用 WAAPI 合成层 FLIP 位移动画，图标本体不抖动，仅数量角标轻防抖变化；
  - 英雄雅金细框与 0.75s 阵亡残影；支援技能去黑遮罩并保留灰显、进度条与倒计时；建造队列「车」渗透标识、完工轻扫光与低电斜纹条；
  - 默认开启「鼠标指针指示器」（仅面板遮挡时显示白点），不影响战斗区与 OBS 输出。

### 快照诊断与稳定性
- **快照诊断录制框架**：基于观察者模式与有界异步通道，支持事件触发（开局/阵容/阶段/几何/异常阵营/周期）与全量录制、控制台诊断卡片、一键抓帧导出 `data/replays/` 回放文件及文件数/单文件/总容量/天数自动轮转清理。
- **采集与宿主可靠性**：修正 `HouseType` 国家/阵营字段优先级并取消加载期缓存；完善 Per-Monitor DPI V2 窗口贴位、SPA `no-store` 防缓存与托盘彻底退出释放单实例锁。
