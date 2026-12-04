# 偏移推导工具（`tools/field_probe`）

使用 MSVC x86 编译 `offsetof` 探针，基于 [reference/YRpp/](../../reference/YRpp/) 推导并校验 YR 1.001 结构体字节偏移，对应写入 [YrOffsets.cs](../../host/src/MoHud.Memory/Core/YrOffsets.cs) 与 [02-逆向地址与内存布局速查.md](../../docs/02-逆向地址与内存布局速查.md)。

| 脚本 / 源码 | 覆盖范围 |
|---|---|
| `b9.bat` / `off9.cpp` | `ScenarioClass`、`HouseClass`、`ObjectClass`、`TacticalClass`、`SessionClass`、`GameModeOptionsClass` |
| `b10.bat` / `off10.cpp` | `TechnoClass`/`FootClass`/四类单位对象、`TechnoTypeClass`/`HouseTypeClass`/`SuperWeaponTypeClass`、`SuperClass`、`FactoryClass`、`NodeNameType` |
| `b11.bat` / `off11.cpp` | 扩展结构与新增字段偏移校验 |

## 使用方式（x86 Native Tools Command Prompt）
```bat
b9.bat  && offsets9.exe
b10.bat && offsets10.exe
b11.bat && offsets11.exe
```
