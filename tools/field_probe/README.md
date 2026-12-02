# 偏移推导工具（唯一保留版本）

`off9.cpp` + `b9.bat` 用 MSVC x86 的 `offsetof` 从 YRpp 头文件求出探针用到的全部结构偏移。
输出即 `offsets9.exe` 的运行结果，是 `HUD-字段验证工具包` 中所有硬编码偏移的来源。

`off10.cpp` + `b10.bat` 覆盖 `off9` 没打印的对象层与类型层：`ObjectClass`/`TechnoClass`/`FootClass`/
`Unit`/`Infantry`/`Aircraft`/`Building`、`TechnoTypeClass`/`HouseTypeClass`/`SuperWeaponTypeClass`、
`SuperClass`、`FactoryClass`、`StageClass`，以及 `NodeNameType` 等。输出 `offsets10.exe`。

```bat
b9.bat           :: 编译 off9.cpp  -> offsets9.exe
b10.bat          :: 编译 off10.cpp -> offsets10.exe
offsets9.exe     :: 打印 sizeof 与逐字段偏移
offsets10.exe
```

涵盖：`ScenarioClass`（含 `ElapsedTimer`/`PauseTimer`/`IsGamePaused`/`Name`/`FileName`/`HouseIndices`/地图尺寸）、
`HouseClass`（`Owned*Types`/`Active*Types`/`FactoryProduced*`/`OwnedUnits`/`Base`/`BaseSpawnCell`）、
`ObjectClass`、`TacticalClass`（`TacticalPos`/`ZoomInFactor`/`VisibleCellCount`/`ContainingMapCoords`）、
`SessionClass`、`GameModeOptionsClass`。

历史版本（offsets/offsets2..8）与其截图、旧探针源码已删除，避免与 v4 混淆。
