# P1-1 报告：MO 观战槽（observer）机制确认

> 任务书：`notes/05-逆向任务书.md` §P1-1
> 执行日期：2026-10-14
> 数据来源：`repos/yrpp-spawner/src/`（GPL-3.0 源码）、`repos/yrrp-analyser/src/`、`repos/YRpp/HouseClass.h`、MO 3.3.6 包内 CnCNet 客户端反编译

---

## 0. 结论先行

1. **observer 在引擎里就是一个 house 标志**：`HouseClass::Observer`（静态指针，地址 `0xAC1198`），判定式为 `pHouse == Observer`。另有全局 `Game::ObserverMode`（`0xAC10C8`）标记"本机是观战者"。
2. **spawn.ini 有三种写法**，分别对应本机、远程玩家、house 层：`[Settings]IsSpectator`、`[OtherN]IsSpectator`、`[IsSpectator]MultiN`。CnCNet 客户端**确实按这三种写法生成 spawn.ini**（反编译证据，§3.3）。
3. **插件判定"本局我是观战"推荐读内存标志**：`Game::ObserverMode`（本机）与 `pHouse->IsInitiallyObserver()`（逐 house）。不要解析 spawn.ini——文件在对局开始后可能被覆盖，且需要自己处理三种写法。
4. **MO 实测未执行**——本机缺原版尤复 1.001 的 7 个基础文件，无法开局。标注见 §5。

---

## 1. spawn.ini 观战语法

### 1.1 三个字段位置

`repos/yrpp-spawner/src/Spawner/Spawner.Config.cpp:126-156` 定义了 8 个玩家的段名/标签映射：

```cpp
const char* PlayerSectionArray[8] = { "Settings", "Other1", "Other2", ... "Other7" };
const char* MultiTagArray[8]      = { "Multi1",  "Multi2",  "Multi3",  ... "Multi8" };
```

**读取点 1 —— 玩家配置（本机 + 远程人类玩家）**
`Spawner.Config.cpp:188`（`PlayerConfig::LoadFromINIFile`）：

```cpp
this->IsObserver = pINI->ReadBool(pSection, "IsSpectator", this->IsObserver);
```
- `pSection` = `Settings`（本机，index 0）或 `Other1..Other7`（远程人类玩家）
- → **写法：`[Settings] IsSpectator=true` / `[OtherN] IsSpectator=true`**

**读取点 2 —— house 配置（引擎 HouseClass 层）**
`Spawner.Config.cpp:209`（`HouseConfig::LoadFromINIFile`）：

```cpp
this->IsObserver = pINI->ReadBool("IsSpectator", pMultiTag, this->IsObserver);
```
- 段固定为 `IsSpectator`，键为 `Multi1..Multi8`
- → **写法：`[IsSpectator] Multi1=true`**

**读取点 3 —— 全局行为开关**（`Spawner.Config.cpp:120-121`）
```cpp
DefeatedBecomesObserver  = pINI->ReadBool(pSettingsSection, "DefeatedBecomesObserver", ...);
Observer_ShowAIOnSidebar = pINI->ReadBool(pSettingsSection, "Observer.ShowAIOnSidebar", ...);
```
- 都在 `[Settings]` 段。`DefeatedBecomesObserver`：被打败的玩家自动转观战。

### 1.2 汇总表

| 段 | 键 | 取值 | 语义 | 出处 |
|---|---|---|---|---|
| `[Settings]` | `IsSpectator` | bool | **本机**是否为观战者 | `Spawner.Config.cpp:188` |
| `[Other1..7]` | `IsSpectator` | bool | 第 N 个**远程人类玩家**是否为观战者 | `Spawner.Config.cpp:188` |
| `[IsSpectator]` | `Multi1..8` | bool | 第 N 个 house 是否为观战者 | `Spawner.Config.cpp:209` |
| `[Settings]` | `DefeatedBecomesObserver` | bool | 战败自动转观战 | `Spawner.Config.cpp:120` |
| `[Settings]` | `Observer.ShowAIOnSidebar` | bool | 观战者侧栏是否显示 AI | `Spawner.Config.cpp:121` |

> 注意：任务书假设的键名 `IsSpectator=` 是对的，但**段名不统一**——`[Settings]/[OtherN]` 用键，`[IsSpectator]` 用段。这是插件若要解析 spawn.ini 时必须处理的分支。

---

## 2. 引擎侧：observer 是什么

### 2.1 核心事实

`repos/YRpp/HouseClass.h`：

| 成员 | 地址/实现 | 行号 | 语义 |
|---|---|---|---|
| `HouseClass::Observer` | 静态引用 `0xAC1198` | 173 | 观战者那个 house 的指针 |
| `HouseClass::CurrentPlayer` | 静态 | — | 本机玩家 house |
| `Game::ObserverMode` | 静态引用 `0xAC10C8`（`YRpp/Unsorted.h:64`） | — | 全局：本机处于观战模式 |
| `bool IsObserver() const` | `return this == Observer;` | 756-758 | 本 house 是否为观战者 |
| `bool IsInitiallyObserver() const` | `return IsHumanPlayer && (GetSpawnPosition() == -1);` | 760-763 | **开局即观战**（人类玩家 + 无出生点） |
| `bool MakeObserver() const` | 需 `CurrentPlayer == this`，然后 `Observer = this` | 218-224 | 把本机设为观战者 |
| `static bool IsCurrentPlayerObserver()` | `CurrentPlayer && CurrentPlayer->IsObserver()` | 766-768 | 本机是否观战 |

**关键区别**：
- `IsObserver()` = "这个 house 就是那个唯一的观战 house"（`Observer` 是**单个**静态指针）。
- `IsInitiallyObserver()` = "这个人类玩家开局没有出生点" → **这是可逐 house 判定观战身份的方法**，也是 spawner 实际使用的那个。

### 2.2 spawner 如何把 spawn.ini 变成 house 标志

`repos/yrpp-spawner/src/Spawner/Spawner.cpp:105-118`：

```cpp
for (int indexOfHouseArray = 0; indexOfHouseArray < count; indexOfHouseArray++) {
    const auto pHouse = HouseClass::Array.GetItem(indexOfHouseArray);
    if (pHouse->Type->MultiplayPassive) continue;
    const auto pHousesConfig = &Spawner::Config->Houses[indexOfHouseArray];
    const int nSpawnLocations = pHousesConfig->SpawnLocations;
    const bool isObserver = pHouse->IsHumanPlayer && pHousesConfig->IsObserver;   // 115
    ...
}
```
→ spawner 把 `HouseConfig::IsObserver` 与 `IsHumanPlayer` 相与，得到 observer 判定；观战者的出生点被设为 `-1`（`Spawner.Config.h:60` 默认 `SpawnLocations = -2`，观战时由客户端写 `StartingWaypoint = 90`，见 §3.4）。

`Spawner.cpp:269-277`（观战者写进 NodeNameType 与全局模式）：
```cpp
if (pPlayer->IsObserver && !Spawner::Config->IsCampaign) {
    if (pNode->Country < 0) pNode->Country = HouseTypeClass::TempObserverID;
    pNode->SpectatorFlag = 0xFFFFFFFF;
    if (playerIndex == 0) Game::ObserverMode = true;      // 277: 本机是观战者
}
```

### 2.3 观战者的引擎行为补丁（spawner 干了什么）

`repos/yrpp-spawner/src/Misc/Observers.cpp`（202 行）用 13 个 hook 让观战者可用：

| Hook 地址 | 名称 | 作用 |
|---|---|---|
| `0x5D69BF` | `MPGameMode__AssignStartingPositions_SetObserverSpawn` | 跳过为观战者分配出生点 |
| `0x5C98E5` | `MultiplayerScore__5C98A0_SkipObserverScore` | 计分板跳过观战者 |
| `0x6583B2` | `RadarClass__658330_SetObserverColorScheme` | 外交菜单用浅灰 |
| `0x658473` | `RadarClass__658330_SetObserverFlag` | 外交菜单用观战者旗标 |
| `0x5533E0` / `0x5539E4` / `0x5536A0` | `LoadProgressMgr__Draw_*` | 载入界面适配观战 |
| `0x6439F4` / `0x642B60` | `ProgressScreenClass__*` | 遭遇战载入界面允许观战 |

另有 `repos/yrpp-spawner/src/Misc/Observers.Visibility.cpp`：让观战者**看穿隐形单位**（`HouseClass::IsCurrentPlayerObserver()` 为真时跳过 Cloak 检查，8 个 hook：`0x703A09`、`0x45455B`、`0x692540`、`0x6925AA`、`0x6DA412`、`0x6F4F19`、`0x4ABE3C`、`0x692686`、`0x70D386`、`0x4AE62B`）。

> **对插件的意义**：观战机上的 Cloak 判定被 spawner 改写，观战者能看到双方隐形单位——这对"观战统计"是好事（数据更全），但**统计口径要意识到：观战者视角 ≠ 玩家视角**。

### 2.4 与 .yrrp 录像的关系

`repos/yrrp-analyser/src/YrrpAnalyser.Core/Model.cs:112-123`：
```csharp
public enum HouseStatsFlags : uint {
    None = 0, Defeated = 1u<<0, Winner = 1u<<1, Loser = 1u<<2,
    Observer = 1u<<3, Human = 1u<<4, LostConnection = 1u<<5,
    Resigned = 1u<<6, RecordingPlayer = 1u<<7,
}
```
`StatisticsAnalysis.cs:51`：`public bool IsSpectator => (First.Flags & HouseStatsFlags.Observer) != 0;`

写入端 `repos/yrpp-spawner/src/Spawner/Statistics.cpp:74`：
```cpp
const bool isObserver = (pHouse && pHouse->IsInitiallyObserver());
```
→ **录像里的 `Observer` 标志 = 引擎的 `IsInitiallyObserver()`**。三方（引擎 / spawner / 录像分析器）语义一致，可以放心用同一判定。

---

## 3. CnCNet 客户端侧（MO 打包版反编译）

### 3.1 反编译对象

`MentalOmega336/Resources/clientdx.exe`（636,928 B，2021-09-14，.NET）→ ilspycmd 9.1.0.7988 反编译得 944 KB C#。另有 `Resources/Binaries/ClientCore.dll` 等。

### 3.2 观战者的侧栏索引

`clientdx.decompiled.cs:24599-24612`：
```csharp
public int InternalSideIndex {
    get {
        if (IsSpectator && !string.IsNullOrEmpty(ClientConfiguration.Instance.SpectatorInternalSideIndex))
            return int.Parse(ClientConfiguration.Instance.SpectatorInternalSideIndex);
        ...
    }
}
```
`clientdx.decompiled.cs:9369` `GetSpectatorSideIndex()` / `:9544` `array[j].IsSpectator = Players[j].SideId == GetSpectatorSideIndex();`
→ 观战者在 UI 上是一个**伪阵营槽位**；`SpectatorInternalSideIndex` 在 MO 的 `ClientDefinitions.ini` 中**未定义**（已 grep 全包，无该键），所以走 fallback 逻辑。

### 3.3 spawn.ini 生成（与 §1 完全吻合）

`clientdx.decompiled.cs:9618-9702`：

```csharp
IniFile val = new IniFile(ProgramConstants.GamePath + "spawn.ini");
IniSection val2 = new IniSection("Settings");
...
val2.SetBooleanValue("IsSpectator", array[num].IsSpectator);          // 9624  ← 本机
val.AddSection(val2);
...
foreach (...) {                                                        // 9667  ← 远程玩家
    string text = "Other" + num2;
    val.SetStringValue(text, "Name", playerInfo.Name);
    val.SetBooleanValue(text, "IsSpectator", playerHouseInfo.IsSpectator);
}
...
for (int num7 = 0; num7 < list.Count; num7++) {                        // 9699  ← house 层
    if (array[num8].IsSpectator)
        val.SetBooleanValue("IsSpectator", "Multi" + (num7 + 1), true);
}
```
**与 spawner 的三个读取点逐一对应**，确认 §1 的语法是权威且当前的。

### 3.4 观战者出生点

`clientdx.decompiled.cs:24673`（`PlayerHouseInfo.RandomizeStart`）：
```csharp
if (IsSpectator) { StartingWaypoint = 90; return false; }
```
→ 观战者出生点被设为 **90**（越界值），spawner 侧再转成"无出生点"，最终 `GetSpawnPosition() == -1` → `IsInitiallyObserver()` 为真。**闭环成立。**

---

## 4. 插件侧推荐读取方式

| 需求 | 推荐读法 | 地址/表达式 | 强度 |
|---|---|---|---|
| **本机是否观战局** | 读全局 `Game::ObserverMode` | `0xAC10C8`（1 字节 bool） | 静态证据（`YRpp/Unsorted.h:64`）+ spawner 写入点 `Spawner.cpp:277` |
| **本机观战 house 指针** | 读静态 `HouseClass::Observer` | `0xAC1198`（4 字节指针） | 静态证据（`YRpp/HouseClass.h:173`） |
| **逐 house 判定观战** | `pHouse->IsInitiallyObserver()` | `IsHumanPlayer && GetSpawnPosition()==-1` | 静态证据 + 三方一致（§2.4） |
| 是否"战败转观战" | 读 `DefeatedBecomesObserver` 行为下的 `IsObserver()` | `pHouse == Observer` | 推断 |

**为什么不解析 spawn.ini**：
1. spawn.ini 是**开局输入**，对局中可能被客户端重写或删除；
2. 要处理 3 种写法（§1.2）；
3. 只反映初始配置，不反映"战败转观战"（`DefeatedBecomesObserver`）这类运行期状态变化；
4. 内存读取与其它统计字段同源（都走 HouseClass），实现上更统一。

**推荐实现**（伪代码）：
```cpp
// 观战机自身判定
const bool iAmSpectator = Game::ObserverMode;
// 或 HouseClass::CurrentPlayer && HouseClass::CurrentPlayer->IsObserver();

// 逐 house 采集时标注观战者（与 .yrrp 的 Observer 位对齐）
for (int i = 0; i < HouseClass::Array.Count; i++) {
    auto pHouse = HouseClass::Array.GetItem(i);
    if (!pHouse || pHouse->Type->MultiplayPassive) continue;
    const bool isObserver = pHouse->IsInitiallyObserver();   // == 录像 Observer 位
    ...
}
```

---

## 5. MO 实测结果

**未执行。**

阻塞原因：MO 不是独立游戏，需要原版《尤里复仇》1.001 的 7 个文件（`BINKW32.dll`、`BLOWFISH.dll`、`gamemd.exe`、`ra2.mix`、`ra2md.mix`、`language.mix`、`langmd.mix`）。本机不存在这些文件（全盘搜索无 `gamemd*.exe`、无 `ra2*.mix`），无法开局。

客户端侧已给出**等价证据链**（§3.3 客户端写 spawn.ini 的代码 ↔ §1.1 spawner 读 spawn.ini 的代码，两侧字段名/段名逐一对应），因此 §1 与 §4 的结论在**源码层面已闭环**，实测的作用退化为"确认 MO 打包的 spawner 版本与上游源码一致"。

**待用户补齐 YR 基础文件后可执行的实测步骤**：
1. 用 MO 客户端开一局带观战位的遭遇战；
2. 保存生成的 `spawn.ini`，比对 §1.2 的三种写法是否都出现；
3. 保存 `.yrrp`，用 `repos/yrrp-analyser` 解析，确认 `HouseStatsFlags.Observer` 位正确置位；
4. 若 spawner 行为与源码不符，才需要反汇编 MO 打包的 `CnCNet-Spawner.dll` 对应分支。

---

## 6. 验收对照

| 验收标准 | 状态 |
|---|---|
| spawn.ini 观战语法（字段名+取值+出处源码文件:行号） | ✅ §1.2，三个读取点均给出文件:行号 |
| 插件侧判定"本局为观战局"的推荐读取方式（内存标志位 or spawn.ini） | ✅ §4，推荐内存标志位并给出地址与理由 |
| MO 实测结果（通过/不符+差异） | ⚠ **未执行**（缺 YR 基础文件），已用客户端反编译做等价闭环，见 §5 |

### 残留不确定性

- MO 打包的 spawner 是否为上游 `yrpp-spawner` 的 hardened 变体，未验证（需要 MO 的 `CnCNet-Spawner.dll`——本包内**不存在**该文件，推测由 CnCNet 客户端在启动时下载/生成，或在 `clientupdt.dat` 内）。标注为**未执行**。
- `SpectatorInternalSideIndex` 未在 MO 配置中定义，fallback 分支的具体行为未展开。标注为**未执行**。
