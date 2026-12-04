# MO Spectator HUD V2

《红色警戒2：尤里的复仇》大型 Mod《心灵终结 3.3.6》(Mental Omega 3.3.6) 新一代实时观战 HUD 与导播控制系统。

## 核心特性
- **单一 C# (.NET 8) 原生宿主**：集成 Win32 只读内存采集器（帧变更触发、零写盘延迟）、ASP.NET Core SSE/REST 实时网关（回环安全校验 + 写入令牌）、WPF 透明点击穿透浮层窗与按需释放型控制台窗。
- **统一 React 19 + TypeScript 前端**：`npm workspaces` Monorepo，桌面透明浮层与 OBS 浏览器源共用同一套渲染核；内置多套半透明布局热切换、自适应排位稳定器、WAAPI 合成层单位切换动画与插件化单位特效。
- **多数据源与诊断回放**：内置 **Real（实机 `gamemd.exe`）**、**Mock（1v1~3v3 模拟对局）**、**File（JSON 回放）** 三种数据源；自带高内聚低耦合快照诊断录制器（事件/全量录制、一键抓帧导出可回放文件、数量/容量/天数轮转上限）。

## 目录结构
```text
mo-spectator-hud/
├── CHANGELOG.md        # V2 变更记录
├── docs/               # 现行 V2 架构、内存偏移速查与扩展指南
├── reference/YRpp/     # YR 1.001 引擎 C++ 结构体权威头文件
├── tools/              # 离线元数据同步、图标构建与 MSVC offsetof 探测工具
├── assets/             # Cameo 图标、阵营旗帜、静态词典 JSON、默认计数规则
├── host/               # C# (.NET 8) 解决方案 (Contracts / Memory / Server / Desktop + Tests)
├── web/                # React + TS Monorepo (packages/shared + apps/overlay + apps/console)
└── scripts/            # 一键构建与开发脚本
```

## 快速构建与测试
```powershell
# 一键构建前端与后端、运行全部测试并同步运行资产
.\scripts\build_all.ps1

# 仅跑后端测试
cd host && dotnet test MoHud.sln

# 仅跑前端类型检查与单测
cd web && npm run typecheck && npm run test
```

## 文档导航
- [架构与接口契约](docs/01-架构与接口契约.md)
- [逆向地址与内存布局速查](docs/02-逆向地址与内存布局速查.md)
- [V2 解耦规范与扩展指南](docs/03-V2解耦规范与扩展指南.md)
- [版本变更记录](CHANGELOG.md)
