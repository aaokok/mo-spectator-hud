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

    internal static bool IsHiddenCameo(string id) => HiddenCameoSupers.Contains(id);

    private readonly Dictionary<uint, string> _typeIdCache = [];
    private readonly Dictionary<uint, SwTypeMeta> _swTypeCache = [];
    private readonly Dictionary<uint, (uint Owner, uint Type, int Start, int Total)> _drainDurationCache = [];

    public void ClearCache()
    {
        _typeIdCache.Clear();
        _swTypeCache.Clear();
        _drainDurationCache.Clear();
    }

    public IReadOnlyDictionary<string, QueueChannel> CollectQueues(
        IMemoryReader reader,
        IReadOnlyDictionary<string, uint> primaryFactories,
        uint expectedOwner)
    {
        var queues = new Dictionary<string, QueueChannel>(primaryFactories.Count);
        foreach (var (channel, factoryPtr) in primaryFactories)
        {
            if (factoryPtr == 0 || !MemoryReaderExtensions.IsPointerRange(factoryPtr, YrOffsets.FactorySuspended + 1))
                continue;
            if (!reader.TryReadUInt32(factoryPtr + YrOffsets.FactoryOwner, out uint owner) || owner != expectedOwner)
                continue;
            if (!reader.TryReadInt32(factoryPtr + YrOffsets.FactoryProgress, out int progress) ||
                progress is < 0 or > YrOffsets.FactoryMaxSteps ||
                !reader.TryReadByte(factoryPtr + YrOffsets.FactorySuspended, out byte suspended) ||
                !reader.TryReadUInt32(factoryPtr + YrOffsets.FactoryObject, out uint curObjPtr))
                continue;

            string curId = ResolveObjectTypeId(reader, curObjPtr);
            int pct = string.IsNullOrEmpty(curId)
                ? 0
                : Math.Clamp((int)Math.Round(progress * 100.0 / YrOffsets.FactoryMaxSteps), 0, 100);

            var next = ReadQueuedTypeIds(reader, factoryPtr);

            // 回读 Owner 与当前在产对象，若采样瞬间主厂切换/销毁则仅跳过该通道
            if (!reader.TryReadUInt32(factoryPtr + YrOffsets.FactoryOwner, out uint verifyOwner) || verifyOwner != expectedOwner ||
                !reader.TryReadUInt32(factoryPtr + YrOffsets.FactoryObject, out uint verifyObj) || verifyObj != curObjPtr)
                continue;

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
        if (!reader.TryReadPointerVector(YrOffsets.SuperArray, 4096, out var pointers))
            throw new InvalidDataException("Super vector changed during sampling");

        var draining = new HashSet<uint>();
        Span<byte> blk = stackalloc byte[0x80];
        foreach (uint sp in pointers)
        {
            if (sp == 0 || !MemoryReaderExtensions.IsPointerRange(sp, (uint)blk.Length) || !reader.TryReadBytes(sp, blk))
                continue;

            if (blk[YrOffsets.SuperIsPresent] == 0) continue;
            uint owner = BinaryPrimitives.ReadUInt32LittleEndian(blk[YrOffsets.SuperOwner..(YrOffsets.SuperOwner + 4)]);
            if (!validOwners.Contains(owner)) continue;

            uint swTypePtr = BinaryPrimitives.ReadUInt32LittleEndian(blk[YrOffsets.SuperType..(YrOffsets.SuperType + 4)]);
            var meta = ReadSwType(reader, swTypePtr);
            if (meta is null || string.IsNullOrEmpty(meta.Id)) continue;

            int custom = BinaryPrimitives.ReadInt32LittleEndian(blk[YrOffsets.SuperCustomCharge..(YrOffsets.SuperCustomCharge + 4)]);
            int start = BinaryPrimitives.ReadInt32LittleEndian(blk[YrOffsets.SuperTimerStart..(YrOffsets.SuperTimerStart + 4)]);
            int left = BinaryPrimitives.ReadInt32LittleEndian(blk[YrOffsets.SuperTimerLeft..(YrOffsets.SuperTimerLeft + 4)]);
            bool rawReady = blk[YrOffsets.SuperIsReady] != 0;
            bool suspended = blk[YrOffsets.SuperIsSuspended] != 0;
            int drain = BinaryPrimitives.ReadInt32LittleEndian(blk[YrOffsets.SuperChargeDrainState..(YrOffsets.SuperChargeDrainState + 4)]);

            int total = custom > 0 ? custom : meta.RechargeFrames;
            if (!TryGetRemainingFrames(currentFrame, start, left, out int rem))
                continue;

            // Ares 实战坑：UseChargeDrain 停用回充时 IsReady 不会被清 0，必须结合 rem 修正
            bool effReady = rawReady && !(meta.UseChargeDrain && drain != 2 && rem > 0);
            int drainTotal = 0;
            int pct;

            if (drain == 2)
            {
                draining.Add(sp);
                if (_drainDurationCache.TryGetValue(sp, out var cached) &&
                    cached.Owner == owner &&
                    cached.Type == swTypePtr &&
                    (cached.Start == start || cached.Start == -1 || start == -1))
                {
                    drainTotal = Math.Max(cached.Total, left);
                }
                else
                {
                    drainTotal = Math.Max(1, left);
                }
                _drainDurationCache[sp] = (owner, swTypePtr, start, drainTotal);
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
                RemainingSec = (int)Math.Ceiling(rem * 0.016),
                Drain = drain,
                DrainTotal = drainTotal,
                Manual = meta.ManualControl,
                Hidden = meta.Hidden
            });
        }

        foreach (uint ptr in _drainDurationCache.Keys.Where(p => !draining.Contains(p)).ToArray())
            _drainDurationCache.Remove(ptr);

        return result.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<SuperWeaponState>)kv.Value);
    }

    public static bool TryGetRemainingFrames(uint currentFrame, int start, int budget, out int remaining)
    {
        remaining = 0;
        if (budget < 0) return false;
        uint elapsed = start == -1 ? 0 : unchecked(currentFrame - (uint)start);
        if (elapsed > int.MaxValue) return false;
        remaining = (int)Math.Max(0, (long)budget - elapsed);
        return true;
    }

    private string ResolveObjectTypeId(IMemoryReader reader, uint objPtr)
    {
        if (objPtr == 0 ||
            !MemoryReaderExtensions.IsPointerRange(objPtr, YrOffsets.UnitTypePtr + 4) ||
            !reader.TryReadUInt32(objPtr, out uint vtable))
            return "";
        int typeOffset = vtable switch
        {
            YrOffsets.VtableUnit => YrOffsets.UnitTypePtr,
            YrOffsets.VtableAircraft => YrOffsets.AircraftTypePtr,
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
        if (!reader.TryReadPointerVector(
                factoryPtr + YrOffsets.FactoryQueuedItems - YrOffsets.VecItems,
                8192,
                out var pointers,
                take: 32))
            return [];

        var list = new List<string>(pointers.Length);
        foreach (uint tp in pointers)
        {
            string id = ReadTypeId(reader, tp);
            if (!string.IsNullOrEmpty(id)) list.Add(id);
        }
        return list;
    }

    private string ReadTypeId(IMemoryReader reader, uint typePtr)
    {
        if (!MemoryReaderExtensions.IsPointerRange(typePtr, YrOffsets.TypeId + 24)) return "";
        if (_typeIdCache.TryGetValue(typePtr, out var cached)) return cached;
        string id = reader.ReadAsciiString(typePtr + YrOffsets.TypeId, 24);
        if (!string.IsNullOrEmpty(id)) _typeIdCache[typePtr] = id;
        return id;
    }

    private SwTypeMeta? ReadSwType(IMemoryReader reader, uint typePtr)
    {
        if (!MemoryReaderExtensions.IsPointerRange(typePtr, YrOffsets.SwTypeManualControl + 1))
            return null;
        if (_swTypeCache.TryGetValue(typePtr, out var cached)) return cached;
        string id = reader.ReadAsciiString(typePtr + YrOffsets.TypeId, 24);
        if (string.IsNullOrEmpty(id) ||
            !reader.TryReadInt32(typePtr + YrOffsets.SwTypeRechargeTime, out int recharge) ||
            !reader.TryReadByte(typePtr + YrOffsets.SwTypeUseChargeDrain, out byte useCd) ||
            !reader.TryReadByte(typePtr + YrOffsets.SwTypeManualControl, out byte manual))
            return null;
        var meta = new SwTypeMeta(id, recharge, useCd != 0, manual != 0, IsHiddenCameo(id));
        _swTypeCache[typePtr] = meta;
        return meta;
    }
}
