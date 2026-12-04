namespace MoHud.Memory.Core;

/// <summary>
/// YR 1.001 + Ares 3.0 + Mental Omega 3.3.6 内存地址与结构体偏移常量表。
/// 权威出处：docs/02-逆向地址与内存布局速查.md。
/// </summary>
public static class YrOffsets
{
    public const ushort ExpectMachine = 0x014C;
    public const uint ExpectTimeDateStamp = 0x3BDF544Eu;

    // DynamicVectorClass<T> 布局
    public const int VecItems = 0x04;
    public const int VecCapacity = 0x08;
    public const int VecCount = 0x10;

    // 全局变量
    public const uint HouseArray = 0x00A80228u;
    public const uint CurrentPlayer = 0x00A83D4Cu;
    public const uint Observer = 0x00AC1198u;
    public const uint ObserverMode = 0x00AC10C8u;
    public const uint CurrentFrame = 0x00A8ED84u;
    public const uint Session = 0x00A8B238u;
    public const uint Scenario = 0x00A8B230u;
    public const uint GameModeOptions = 0x00A8B250u;
    public const uint NodeNameArray = 0x00A8DA74u;
    public const uint SuperArray = 0x00A83CB8u;
    public const uint FactoryArray = 0x00A83E30u;
    public const uint BuildingArray = 0x00A8EB40u;
    public const uint UnitArray = 0x008B4108u;
    public const uint InfantryArray = 0x00A83DE8u;
    public const uint AircraftArray = 0x00A8E390u;
    public const uint OwnerDrawDlgDepth = 0x00B72F50u;

    // 屏幕与 UI 像素布局
    public const uint PrimarySurface = 0x00887308u;
    public const uint SidebarSurface = 0x00887300u;
    public const uint GameOptions = 0x00A8EB60u;
    public const uint WindowedMode = 0x0089F978u;
    public const uint SidebarBounds = 0x00886F90u;
    public const uint ViewBounds = 0x00886FA0u;
    public const uint WindowBounds = 0x00886FB0u;
    public const uint MapInstance = 0x0087F7E8u;

    public const int GoSidebarMode = 0x001C;
    public const int SurfWidth = 0x0004;
    public const int SurfHeight = 0x0008;
    public const int RadarScale = 0x1488;
    public const int RadarRect = 0x149C;
    public const int RadarViewRect = 0x14DC;

    // SessionClass / ScenarioClass / GameModeOptionsClass（对齐 reference/reports/字段与地址手册.md）
    public const int SessionGameMode = 0x0000;
    public const int SessionMaxPlayers = 0x0310;
    public const int SessionMPlayerCount = 0x0314;
    public const int SessionOutOfSync = 0x068A;
    public const int SessionFileName = 0x06A8;

    public const int ScenarioElapsedStart = 0x0614;
    public const int ScenarioElapsedLeft = 0x061C;
    public const int ScenarioIsPaused = 0x0630;
    public const int ScenarioHouseIndices = 0x1180;
    public const int ScenarioFileName = 0x125C;
    public const int ScenarioName = 0x1360;
    public const int ScenarioUiName = 0x13BA;

    public const int GmoMoney = 0x000C;
    public const int GmoShortGame = 0x0012;
    public const int GmoSpeed = 0x0018;
    public const int GmoAiPlayers = 0x0024;
    public const int GmoAiDiff = 0x0028;

    // HouseClass
    public const int HouseIndex = 0x0030;
    public const int HouseType = 0x0034;
    public const int HouseAiDiff = 0x0184;
    public const int HouseSideIndex = 0x01E8;
    public const int HouseIsHuman = 0x01EC;
    public const int HouseIsInControl = 0x01ED;
    public const int HouseDefeated = 0x01F5;
    public const int HouseIsGameOver = 0x01F6;
    public const int HouseIsWinner = 0x01F7;
    public const int HouseIsLoser = 0x01F8;
    public const int HouseTeamId = 0x0204;
    public const int HouseLostConn = 0x0208;
    public const int HouseIsResigner = 0x0247;
    public const int HouseIsGiverUpper = 0x0248;
    public const int HouseSide2Tech = 0x02BC;
    public const int HouseSide1Tech = 0x02BD;
    public const int HouseSide0Tech = 0x02BE;
    public const int HouseBarracksInf = 0x02BF;
    public const int HouseWarFactoryInf = 0x02C0;
    public const int HouseCreditsSpent = 0x02DC;
    public const int HouseHarvested = 0x02E0;
    public const int HouseStolenCredits = 0x02E4;
    public const int HouseBalance = 0x030C;
    public const int HouseTotalStorage = 0x0310;
    public const int HousePowerOutput = 0x53A4;
    public const int HousePowerDrain = 0x53A8;
    public const int HousePrimaryAircraft = 0x53AC;
    public const int HousePrimaryInfantry = 0x53B0;
    public const int HousePrimaryVehicles = 0x53B4;
    public const int HousePrimaryShips = 0x53B8;
    public const int HousePrimaryBuildings = 0x53BC;
    public const int HousePrimaryDefenses = 0x53CC;
    public const int HouseKillsUnits = 0x53E4;
    public const int HouseLostUnits = 0x5434;
    public const int HouseKillsBuildings = 0x5438;
    public const int HouseLostBuildings = 0x5488;
    public const int HousePointTotal = 0x54E8;
    public const int HouseColorRgb = 0x56F9;
    public const int HouseAlliesMask = 0x5788;
    public const int HouseSpawnPos = 0x16058;
    public const int HousePlainName = 0x15FF4;
    public const int HouseUiName = 0x1602A;
    public const int HouseAresExtPtr = 0x16084;
    public const int HousePowerSurplus = 0x160B4;
    public const int AresHouseStolenTech = 0x0040;

    // HouseTypeClass
    public const int HouseTypeId = 0x0024;
    public const int HouseTypeParentCountry = 0x0098;

    // TechnoClass / ObjectClass / TypeClass
    public const uint VtableUnit = 0x007F5C70u;
    public const uint VtableAircraft = 0x007E22A4u;
    public const uint VtableInfantry = 0x007EB058u;
    public const uint VtableBuilding = 0x007E3EBCu;

    public const int ObjHealth = 0x006C;
    public const int ObjInLimbo = 0x0081;
    public const int ObjIsAlive = 0x0090;
    public const int TechnoTransporter = 0x011C;
    public const int TechnoVeterancy = 0x0150;
    public const int TechnoOwner = 0x021C;

    public const int UnitTypePtr = 0x06C4;
    public const int AircraftTypePtr = 0x06C4;
    public const int InfantryTypePtr = 0x06C0;
    public const int BuildingTypePtr = 0x0520;

    public const int TypeId = 0x0024;
    public const int TypeStrength = 0x00A0;
    public const int TypeSpawned = 0x0D54;

    // FactoryClass
    public const int FactoryProgress = 0x0024;
    public const int FactoryQueuedItems = 0x0044;
    public const int FactoryQueuedCount = 0x0050;
    public const int FactoryObject = 0x0058;
    public const int FactoryOwner = 0x006C;
    public const int FactorySuspended = 0x0070;
    public const int FactoryMaxSteps = 54;

    // SuperClass / SuperWeaponTypeClass
    public const int SuperCustomCharge = 0x0024;
    public const int SuperType = 0x0028;
    public const int SuperOwner = 0x002C;
    public const int SuperTimerStart = 0x0030;
    public const int SuperTimerLeft = 0x0038;
    public const int SuperIsPresent = 0x006D;
    public const int SuperIsReady = 0x006F;
    public const int SuperIsSuspended = 0x0070;
    public const int SuperChargeDrainState = 0x007C;

    public const int SwTypeRechargeTime = 0x00B0;
    public const int SwTypeUseChargeDrain = 0x00E5;
    public const int SwTypeManualControl = 0x00F5;
}
