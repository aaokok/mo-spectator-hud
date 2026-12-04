using System.Buffers.Binary;
using MoHud.Contracts;
using MoHud.Memory.Core;

namespace MoHud.Memory.Collectors;

public sealed record HouseRecord(
    uint HousePtr,
    PlayerSnapshot BaseSnapshot,
    IReadOnlyDictionary<string, uint> PrimaryFactories);

/// <summary>
/// 采集 HouseClass 基础信息、经济、电力、战损、渗透与 Ares 32 位 StolenTech 账本。
/// </summary>
public sealed class HouseCollector
{
    public void ClearCache() { }

    public IReadOnlyList<HouseRecord> Collect(
        IMemoryReader reader,
        uint observerPtr,
        IReadOnlyList<int>? scenarioHouseIndices = null)
    {
        if (!reader.TryReadPointerVector(YrOffsets.HouseArray, 64, out var pointers))
            throw new InvalidDataException("House vector changed during sampling");

        var records = new List<HouseRecord>(pointers.Length);
        Span<byte> rgb = stackalloc byte[3];
        var seen = new HashSet<int>();
        for (int slot = 0; slot < pointers.Length; slot++)
        {
            uint hp = pointers[slot];
            if (hp == 0 || !MemoryReaderExtensions.IsPointerRange(hp, (uint)YrOffsets.HousePowerSurplus + 4))
                continue;

            if (!reader.TryReadInt32(hp + YrOffsets.HouseSideIndex, out int side) ||
                !reader.TryReadByte(hp + YrOffsets.HouseIsHuman, out byte humanByte))
                continue;
            bool isHuman = humanByte != 0;
            if (side < 0 && !isHuman) continue; // 过滤 Neutral / Special 房

            if (!reader.TryReadInt32(hp + YrOffsets.HouseIndex, out int index) || index is < 0 or >= 64 || !seen.Add(index))
                continue;

            reader.TryReadUInt32(hp + YrOffsets.HouseType, out uint typePtr);
            var (country, faction) = ReadHouseType(reader, typePtr);

            reader.TryReadInt32(hp + YrOffsets.HouseAiDiff, out int aiDiff);
            reader.TryReadByte(hp + YrOffsets.HouseIsInControl, out byte inCtrl);
            reader.TryReadInt32(hp + YrOffsets.HouseTeamId, out int teamId);
            reader.TryReadUInt32(hp + YrOffsets.HouseAlliesMask, out uint alliesMask);

            int spawn = ResolveSpawnPosition(reader, hp, index, scenarioHouseIndices);

            int[] color = reader.TryReadBytes(hp + YrOffsets.HouseColorRgb, rgb)
                ? [rgb[0], rgb[1], rgb[2]]
                : [146, 152, 143];

            string plainName = reader.ReadAsciiString(hp + YrOffsets.HousePlainName, 21);
            string uiName = reader.ReadUtf16String(hp + YrOffsets.HouseUiName, 21);
            bool isObserverHouse = (observerPtr != 0 && hp == observerPtr) || (isHuman && spawn < 0 && side < 0);

            // 经济与电力
            reader.TryReadInt32(hp + YrOffsets.HouseBalance, out int cash);
            reader.TryReadInt32(hp + YrOffsets.HouseCreditsSpent, out int spent);
            reader.TryReadInt32(hp + YrOffsets.HouseHarvested, out int harvested);
            reader.TryReadInt32(hp + YrOffsets.HouseStolenCredits, out int stolen);
            reader.TryReadInt32(hp + YrOffsets.HouseTotalStorage, out int storage);
            reader.TryReadInt32(hp + YrOffsets.HousePowerOutput, out int powerOut);
            reader.TryReadInt32(hp + YrOffsets.HousePowerDrain, out int powerDrain);
            reader.TryReadInt32(hp + YrOffsets.HousePowerSurplus, out int powerSurplus);

            // 击杀与战损
            int killsUnits = SumIntArray(reader, hp + YrOffsets.HouseKillsUnits, 20);
            int killsBld = SumIntArray(reader, hp + YrOffsets.HouseKillsBuildings, 20);
            reader.TryReadInt32(hp + YrOffsets.HouseLostUnits, out int lostUnits);
            reader.TryReadInt32(hp + YrOffsets.HouseLostBuildings, out int lostBld);
            reader.TryReadInt32(hp + YrOffsets.HousePointTotal, out int score);

            // 胜负标志
            reader.TryReadByte(hp + YrOffsets.HouseIsWinner, out byte win);
            reader.TryReadByte(hp + YrOffsets.HouseIsLoser, out byte lose);
            reader.TryReadByte(hp + YrOffsets.HouseDefeated, out byte defeated);
            reader.TryReadByte(hp + YrOffsets.HouseIsGameOver, out byte gameover);
            reader.TryReadByte(hp + YrOffsets.HouseIsResigner, out byte resigned);
            reader.TryReadByte(hp + YrOffsets.HouseIsGiverUpper, out byte gaveup);
            reader.TryReadByte(hp + YrOffsets.HouseLostConn, out byte lostconn);

            // 老兵渗透 + Ares 32 位 StolenTech 账本
            reader.TryReadByte(hp + YrOffsets.HouseSide0Tech, out byte s0);
            reader.TryReadByte(hp + YrOffsets.HouseSide1Tech, out byte s1);
            reader.TryReadByte(hp + YrOffsets.HouseSide2Tech, out byte s2);
            reader.TryReadByte(hp + YrOffsets.HouseBarracksInf, out byte infBrk);
            reader.TryReadByte(hp + YrOffsets.HouseWarFactoryInf, out byte infWf);

            uint stolenTech = 0;
            bool stolenTechOk = false;
            if (reader.TryReadUInt32(hp + YrOffsets.HouseAresExtPtr, out uint extPtr) &&
                MemoryReaderExtensions.IsPointerRange(extPtr, YrOffsets.AresHouseStolenTech + 4) &&
                reader.IsReadableAddress(extPtr + YrOffsets.AresHouseStolenTech, 4) &&
                reader.TryReadUInt32(extPtr + YrOffsets.AresHouseStolenTech, out uint bits))
            {
                stolenTech = bits;
                stolenTechOk = true;
            }

            // 六大主工厂槽
            var factories = new Dictionary<string, uint>(6);
            ReadFactorySlot(reader, hp + YrOffsets.HousePrimaryBuildings, "building", factories);
            ReadFactorySlot(reader, hp + YrOffsets.HousePrimaryDefenses, "defense", factories);
            ReadFactorySlot(reader, hp + YrOffsets.HousePrimaryInfantry, "infantry", factories);
            ReadFactorySlot(reader, hp + YrOffsets.HousePrimaryVehicles, "vehicle", factories);
            ReadFactorySlot(reader, hp + YrOffsets.HousePrimaryShips, "navy", factories);
            ReadFactorySlot(reader, hp + YrOffsets.HousePrimaryAircraft, "aircraft", factories);

            var snap = new PlayerSnapshot
            {
                Slot = slot,
                Index = index,
                Name = plainName,
                UiName = uiName,
                Country = country,
                Faction = string.IsNullOrEmpty(faction) ? country : faction,
                Side = side,
                AiDiff = aiDiff,
                Color = color,
                Team = teamId,
                AlliesMask = alliesMask,
                Human = isHuman,
                InControl = inCtrl != 0,
                IsObserverHouse = isObserverHouse,
                Cash = cash,
                Spent = spent,
                Harvested = harvested,
                Stolen = stolen,
                Storage = storage,
                Power = [powerOut, powerDrain, powerSurplus],
                Kills = killsUnits + killsBld,
                KillsUnits = killsUnits,
                KillsBuildings = killsBld,
                Lost = lostUnits + lostBld,
                LostUnits = lostUnits,
                LostBuildings = lostBld,
                Score = score,
                Spawn = spawn,
                Flags = new PlayerFlags
                {
                    Win = win,
                    Lose = lose,
                    Defeated = defeated,
                    GameOver = gameover,
                    Resigned = resigned,
                    GaveUp = gaveup,
                    LostConn = lostconn
                },
                Infiltration = new InfiltrationState
                {
                    Side0 = s0,
                    Side1 = s1,
                    Side2 = s2,
                    Barracks = infBrk,
                    WarFactory = infWf,
                    StolenTech = stolenTech,
                    StolenTechOk = stolenTechOk
                }
            };

            records.Add(new HouseRecord(hp, snap, factories));
        }

        return records;
    }

    private static int ResolveSpawnPosition(
        IMemoryReader reader,
        uint hp,
        int houseIndex,
        IReadOnlyList<int>? scenarioHouseIndices)
    {
        if (scenarioHouseIndices is { Count: > 0 })
        {
            for (int i = 0; i < scenarioHouseIndices.Count; i++)
            {
                if (scenarioHouseIndices[i] == houseIndex) return i;
            }
            // 若 Scenario.HouseIndices 全为默认值 0（例如最小化单测），回退读 HouseClass.StartingPoint
            if (scenarioHouseIndices.Any(v => v != 0)) return -1;
        }
        return reader.TryReadInt32(hp + YrOffsets.HouseSpawnPos, out int rawSpawn) ? rawSpawn : -1;
    }

    /// <summary>
    /// 直读 HouseTypeClass 的 ID(+0x24) 与 ParentCountry(+0x98)，不缓存指针映射（避免加载期 frame=0 污染整局）；
    /// 对齐 v1 口径：优先以 ParentCountry 作为国家标识 Country，ID 作为 Faction，二者空缺时互为兜底。
    /// </summary>
    private static (string Country, string Faction) ReadHouseType(IMemoryReader reader, uint typePtr)
    {
        if (!MemoryReaderExtensions.IsPointerRange(typePtr, (uint)YrOffsets.HouseTypeParentCountry + 25))
            return ("", "");
        string typeId = reader.ReadAsciiString(typePtr + YrOffsets.HouseTypeId, 24);
        string parent = reader.ReadAsciiString(typePtr + YrOffsets.HouseTypeParentCountry, 25);
        string country = string.IsNullOrEmpty(parent) ? typeId : parent;
        string faction = string.IsNullOrEmpty(typeId) ? parent : typeId;
        return (country, faction);
    }

    private static void ReadFactorySlot(IMemoryReader reader, uint addr, string key, Dictionary<string, uint> dest)
    {
        if (reader.TryReadUInt32(addr, out uint fp) && fp != 0)
            dest[key] = fp;
    }

    private static int SumIntArray(IMemoryReader reader, uint addr, int count)
    {
        var buf = new byte[count * 4];
        if (!reader.TryReadBytes(addr, buf)) return 0;
        int sum = 0;
        for (int i = 0; i < count; i++)
            sum += BinaryPrimitives.ReadInt32LittleEndian(buf.AsSpan(i * 4, 4));
        return sum;
    }
}
