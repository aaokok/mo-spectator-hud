# MO Spectator HUD V2

《红色警戒2：尤里的复仇》大型 Mod《心灵终结 3.3.6》(Mental Omega 3.3.6) 新一代实时观战 HUD 与导播控制系统。

## 技术栈与核心特性
- **单一 C# (.NET 8) 原生宿主**：集成 Win32 只读内存采集器（帧变更触发、零写盘延迟）、ASP.NET Core SSE/REST 实时网关、WPF 透明点击穿透浮层窗与按需释放型控制台窗。
- **统一 React + TypeScript 前端**：`npm workspaces` Monorepo，桌面透明浮层与 OBS 浏览器源共用同一套 React 渲染核；支持插件化单位图标特效（GPU CSS 合成层）与多布局皮肤切换。
- **双模式零门槛调试**：内置 **Real（实机 `gamemd.exe`）**、**Mock（动态 1v1~3v3 模拟对局）**、**File（外部 JSON 回放）** 三种数据源，无游戏也能开发调试。

## 目录结构
```text
MO-HUD-V2/
├── CHANGELOG.md        # V2 版本更新内容说明
├── docs/               # 现行技术文档与 V2 扩展指南
├── reference/reports/  # 历史内存逆向与机制调研报告
├── tools/              # 离线元数据同步、图标构建与偏移探测工具
├── assets/             # Cameo 图标、阵营旗帜、静态词典 JSON、默认计数规则
├── host/               # C# (.NET 8) 解决方案 (Contracts / Memory / Server / Desktop + Tests)
├── web/                # React + TS Monorepo (packages/shared + apps/overlay + apps/console)
└── scripts/            # 一键构建与开发脚本
```

## V2 更新概要
- **架构升级**：重构为单一 C# (.NET 8) 原生宿主 + 单连接多路复用 SSE + React 19 / TypeScript 统一渲染核，零写盘中转。
- **多套布局热切换**：内置「现代赛事翼形」「轻透清晰悬浮」「经典通栏」三套半透明布局方案（预留自定义布局入口），控制台默认亮色并支持亮/暗切换。
- **观战体验打磨**：自适应排位稳定器（平时 0.8s / 战斗 2s 冷却 + 超车门槛）、数字连跳轻防抖、支援技能去遮罩倒计时、0.75s 英雄快速阵亡残影、生产队列「车」渗透标识。
- **稳定性修复**：完善 Per-Monitor DPI V2 与 1K/2K 窗口化对齐，修复托盘退出进程残留与单实例锁死问题。
- 详细变更见 [CHANGELOG.md](CHANGELOG.md)。

## 快速构建与测试
```powershell
# 一键构建前端与后端并同步运行资产
.\scripts\build_all.ps1

# 仅跑后端测试
cd host && dotnet test MoHud.sln

# 仅跑前端类型检查与单测
cd web && npm run typecheck && npm run test
```
