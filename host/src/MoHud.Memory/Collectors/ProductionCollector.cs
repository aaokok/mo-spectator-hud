using System.Buffers.Binary;
using MoHud.Contracts;
using MoHud.Memory.Core;

namespace MoHud.Memory.Collectors;

/// <summary>
/// 采集玩家侧栏生产状态：6 大主工厂槽建造队列 + 支援技能/超武（含 UseChargeDrain 运作倒计时）。
/// </summary>
public sealed class ProductionCollector
{
    private sealed record SwTypeMeta(string Id, int RechargeFrames, bool UseChargeDrain, bool ManualControl, bool Hidden);

    private static readonly HashSet<string> HiddenCameoSupers = new(StringComparer.Ordinal)
    {
        "ArsenalMedicSpawn", "ConfusionGridSpawn", "CraneSpecial", "CrateDropSpecial",
        "CryomineSpawn", "EMPMineSpawn", "EliteReservesMessage", "FakeChemplugSpawn",
        "FauxDominatorSpecial", "GenomineSpawn", "IronGuardSpecial", "KnightfallSpawn",
        "PsychicBeaconSpecial", "ReproCashFix", "StasisGridSpawn", "SuperFlashSpawn",
        "TickTrapSpawn"
    };

    private readonly Dictionary<uint, string> _typeIdCache = [];
    private readonly Dictionary<uint, SwTypeMeta> _swTypeCache = [];
    private readonly Dictionary<uint, int> _drainDurationCache = [];

    public void ClearCache()
    {
        _typeIdCache.Clear();
        _swTypeCache.Clear();
        _drainDurationCache.Clear();
    }

    public IReadOnlyDictionary<string, QueueChannel> CollectQueues(
        IMemoryReader reader,
        IReadOnlyDictionary<string, uint> primaryFactories)
    {
        var queues = new Dictionary<string, QueueChannel>(primaryFactories.Count);
        foreach (var (channel, factoryPtr) in primaryFactories)
        {
            if (factoryPtr == 0) continue;
            reader.TryReadInt32(factoryPtr + YrOffsets.FactoryProgress, out int progress);
            reader.TryReadByte(factoryPtr + YrOffsets.FactorySuspended, out byte suspended);
            reader.TryReadUInt32(factoryPtr + YrOffsets.FactoryObject, out uint curObjPtr);

            string curId = ResolveObjectTypeId(reader, curObjPtr);
            int pct = string.IsNullOrEmpty(curId)
                ? 0
                : Math.Clamp((int)Math.Round(progress * 100.0 / YrOffsets.FactoryMaxSteps), 0, 100);

            var next = ReadQueuedTypeIds(reader, factoryPtr);
            queues[channel] = new QueueChannel
            {
                Id = curId,
                Pct = pct,
                Suspended = suspended != 0,
                Next = next
            };
        }
        return queues;
    }

    public IReadOnlyDictionary<uint, IReadOnlyList<SuperWeaponState>> CollectSupers(
        IMemoryReader reader,
        uint currentFrame,
        IReadOnlySet<uint> validOwners,
        int maxPerPlayer = 32)
    {
        var result = new Dictionary<uint, List<SuperWeaponState>>();
        if (!reader.TryReadUInt32(YrOffsets.SuperArray + YrOffsets.VecItems, out uint items) || items == 0)
            return new Dictionary<uint, IReadOnlyList<SuperWeaponState>>();
        if (!reader.TryReadInt32(YrOffsets.SuperArray + YrOffsets.VecCount, out int count) || count <= 0 || count > 4096)
            return new Dictionary<uint, IReadOnlyList<SuperWeaponState>>();

        var ptrBuf = new byte[count * 4];
        if (!reader.TryReadBytes(items, ptrBuf))
            return new Dictionary<uint, IReadOnlyList<SuperWeaponState>>();

        Span<byte> blk = stackalloc byte[0x88];
        for (int i = 0; i < count; i++)
        {
            uint sp = BinaryPrimitives.ReadUInt32LittleEndian(ptrBuf.AsSpan(i * 4, 4));
            if (sp == 0 || !reader.TryReadBytes(sp, blk)) continue;

            if (blk[YrOffsets.SuperIsPresent] == 0) continue;
            uint owner = BinaryPrimitives.ReadUInt32LittleEndian(blk[YrOffsets.SuperOwner..(YrOffsets.SuperOwner + 4)]);
            if (!validOwners.Contains(owner)) continue;

            uint swTypePtr = BinaryPrimitives.ReadUInt32LittleEndian(blk[YrOffsets.SuperType..(YrOffsets.SuperType + 4)]);
            var meta = ReadSwType(reader, swTypePtr);
            if (string.IsNullOrEmpty(meta.Id)) continue;

            int custom = BinaryPrimitives.ReadInt32LittleEndian(blk[YrOffsets.SuperCustomCharge..(YrOffsets.SuperCustomCharge + 4)]);
            int start = BinaryPrimitives.ReadInt32LittleEndian(blk[YrOffsets.SuperTimerStart..(YrOffsets.SuperTimerStart + 4)]);
            int left = BinaryPrimitives.ReadInt32LittleEndian(blk[YrOffsets.SuperTimerLeft..(YrOffsets.SuperTimerLeft + 4)]);
            bool rawReady = blk[YrOffsets.SuperIsReady] != 0;
            bool suspended = blk[YrOffsets.SuperIsSuspended] != 0;
            int drain = BinaryPrimitives.ReadInt32LittleEndian(blk[YrOffsets.SuperChargeDrainState..(YrOffsets.SuperChargeDrainState + 4)]);

            int total = custom > 0 ? custom : meta.RechargeFrames;
            int rem = start != -1 ? Math.Max(0, left - (int)(currentFrame - (uint)start)) : Math.Max(0, left);

            // Ares 实战坑：UseChargeDrain 停用回充时 IsReady 不会被清 0，必须结合 rem 修正
            bool effReady = rawReady && !(meta.UseChargeDrain && drain != 2 && rem > 0);
            int drainTotal = 0;
            int pct;

            if (drain == 2)
            {
                if (!_drainDurationCache.TryGetValue(sp, out int maxSeen) || rem > maxSeen)
                {
                    maxSeen = Math.Max(rem, 1);
                    _drainDurationCache[sp] = maxSeen;
                }
                drainTotal = maxSeen;
                pct = Math.Clamp((int)Math.Round(rem * 100.0 / drainTotal), 0, 100);
            }
            else if (effReady)
            {
                pct = 100;
            }
            else if (total > 0)
            {
                pct = Math.Clamp((int)Math.Round((total - rem) * 100.0 / total), 0, 100);
            }
            else
            {
                pct = 0;
            }

            if (!result.TryGetValue(owner, out var list))
            {
                list = new List<SuperWeaponState>();
                result[owner] = list;
            }
            if (list.Count >= maxPerPlayer) continue;

            list.Add(new SuperWeaponState
            {
                Id = meta.Id,
                Pct = pct,
                Ready = effReady,
                Suspended = suspended,
                Total = total,
                Left = rem,
                Drain = drain,
                DrainTotal = drainTotal,
                Manual = meta.ManualControl,
                Hidden = meta.Hidden
            });
        }

        return result.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<SuperWeaponState>)kv.Value);
    }

    private string ResolveObjectTypeId(IMemoryReader reader, uint objPtr)
    {
        if (objPtr == 0 || !reader.TryReadUInt32(objPtr, out uint vtable)) return "";
        int typeOffset = vtable switch
        {
            YrOffsets.VtableUnit or YrOffsets.VtableAircraft => YrOffsets.UnitTypePtr,
            YrOffsets.VtableInfantry => YrOffsets.InfantryTypePtr,
            YrOffsets.VtableBuilding => YrOffsets.BuildingTypePtr,
            _ => -1
        };
        if (typeOffset < 0) return "";
        if (!reader.TryReadUInt32(objPtr + (uint)typeOffset, out uint typePtr) || typePtr == 0) return "";
        return ReadTypeId(reader, typePtr);
    }

    private IReadOnlyList<string> ReadQueuedTypeIds(IMemoryReader reader, uint factoryPtr)
    {
        if (!reader.TryReadUInt32(factoryPtr + YrOffsets.FactoryQueuedItems, out uint items) || items == 0) return [];
        if (!reader.TryReadInt32(factoryPtr + YrOffsets.FactoryQueuedCount, out int count) || count <= 0 || count > 32) return [];

        var buf = new byte[count * 4];
        if (!reader.TryReadBytes(items, buf)) return [];
        var list = new List<string>(count);
        for (int i = 0; i < count; i++)
        {
            uint tp = BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(i * 4, 4));
            string id = ReadTypeId(reader, tp);
            if (!string.IsNullOrEmpty(id)) list.Add(id);
        }
        return list;
    }

    private string ReadTypeId(IMemoryReader reader, uint typePtr)
    {
        if (typePtr == 0) return "";
        if (_typeIdCache.TryGetValue(typePtr, out var cached)) return cached;
        string id = reader.ReadAsciiString(typePtr + YrOffsets.TypeId, 24);
        _typeIdCache[typePtr] = id;
        return id;
    }

    private SwTypeMeta ReadSwType(IMemoryReader reader, uint typePtr)
    {
        if (typePtr == 0) return new SwTypeMeta("", 0, false, true, false);
        if (_swTypeCache.TryGetValue(typePtr, out var cached)) return cached;
        string id = reader.ReadAsciiString(typePtr + YrOffsets.TypeId, 24);
        reader.TryReadInt32(typePtr + YrOffsets.SwTypeRechargeTime, out int recharge);
        reader.TryReadByte(typePtr + YrOffsets.SwTypeUseChargeDrain, out byte useCd);
        reader.TryReadByte(typePtr + YrOffsets.SwTypeManualControl, out byte manual);
        var meta = new SwTypeMeta(id, recharge, useCd != 0, manual != 0, HiddenCameoSupers.Contains(id));
        _swTypeCache[typePtr] = meta;
        return meta;
    }
}
