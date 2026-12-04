using MoHud.Contracts;
using MoHud.Memory.Core;
using MoHud.Memory.Rules;

namespace MoHud.Memory.Collectors;

public sealed record UnitCollectionResult(
    IReadOnlyDictionary<uint, IReadOnlyList<UnitCountItem>> ByOwner,
    int SkippedCount);

/// <summary>
/// 遍历步兵 / 载具 / 飞机三表，完成存活/乘员/子机/规则过滤、形态归一与按稳定序聚合。
/// </summary>
public sealed class UnitCollector
{
    private sealed record TypeMeta(string Id, int Strength, bool Spawned);

    private sealed class AggBucket
    {
        public string Id { get; }
        public long TotalMaxHp;
        public int Count;
        public long TotalHp;
        public int MaxVet;

        public AggBucket(string id) => Id = id;
    }

    private readonly UnitFilterRules _rules;
    private readonly Dictionary<uint, TypeMeta> _typeCache = [];

    public UnitCollector(UnitFilterRules rules) => _rules = rules;

    public void ClearCache() => _typeCache.Clear();

    public UnitCollectionResult Collect(IMemoryReader reader, IReadOnlySet<uint> validOwners)
    {
        var bucketsByOwner = new Dictionary<uint, Dictionary<string, AggBucket>>();
        int skipped = 0;

        skipped += ScanArray(reader, YrOffsets.UnitArray, YrOffsets.UnitTypePtr, validOwners, bucketsByOwner);
        skipped += ScanArray(reader, YrOffsets.InfantryArray, YrOffsets.InfantryTypePtr, validOwners, bucketsByOwner);
        skipped += ScanArray(reader, YrOffsets.AircraftArray, YrOffsets.AircraftTypePtr, validOwners, bucketsByOwner);

        var result = new Dictionary<uint, IReadOnlyList<UnitCountItem>>(bucketsByOwner.Count);
        foreach (var (owner, map) in bucketsByOwner)
        {
            var list = map.Values
                .OrderByDescending(b => b.Count)
                .ThenBy(b => b.Id, StringComparer.Ordinal)
                .Select(b => new UnitCountItem
                {
                    Id = b.Id,
                    Count = b.Count,
                    Hp = (int)Math.Min(b.TotalHp, int.MaxValue),
                    MaxHp = (int)Math.Min(b.TotalMaxHp, int.MaxValue),
                    Veterancy = b.MaxVet
                })
                .ToList();
            result[owner] = list;
        }

        return new UnitCollectionResult(result, skipped);
    }

    private int ScanArray(
        IMemoryReader reader,
        uint arrayAddr,
        int typePtrOffset,
        IReadOnlySet<uint> validOwners,
        Dictionary<uint, Dictionary<string, AggBucket>> dest)
    {
        if (!reader.TryReadPointerVector(arrayAddr, 8192, out var pointers))
            throw new InvalidDataException("Unit vector changed during sampling");

        int skipped = 0;
        foreach (uint objPtr in pointers)
        {
            if (objPtr == 0 || !MemoryReaderExtensions.IsPointerRange(objPtr, (uint)typePtrOffset + 4))
                continue;

            if (!reader.TryReadByte(objPtr + YrOffsets.ObjIsAlive, out byte isAlive) || isAlive == 0) continue;
            if (!reader.TryReadUInt32(objPtr + YrOffsets.TechnoOwner, out uint owner) || !validOwners.Contains(owner)) continue;

            if (!reader.TryReadByte(objPtr + YrOffsets.ObjInLimbo, out byte inLimboByte) ||
                !reader.TryReadUInt32(objPtr + YrOffsets.TechnoTransporter, out uint transporter))
                continue;

            bool inLimbo = inLimboByte != 0;
            bool hasTransporter = transporter != 0;

            // R15：非载具内乘员的 limbo（工厂排队/待部署）剔除；载具内乘员放行
            if (inLimbo && !hasTransporter) continue;

            if (!reader.TryReadUInt32(objPtr + (uint)typePtrOffset, out uint typePtr) ||
                !MemoryReaderExtensions.IsPointerRange(typePtr, YrOffsets.TypeSpawned + 1))
                continue;

            var meta = ReadTypeMeta(reader, typePtr);
            if (meta is null || string.IsNullOrEmpty(meta.Id)) continue;

            // R16：子机与特殊单位规则剔除（必须在血量校验前过滤，防止假载荷 Strength=0 误伤整帧）
            if (meta.Spawned || _rules.ShouldExclude(meta.Id, inLimbo, hasTransporter))
            {
                skipped++;
                continue;
            }

            // 血量与老兵度（VeterancyStruct @+0x150 为 float 4B：>=1.0 老兵，>=2.0 精英）
            if (!reader.TryReadInt32(objPtr + YrOffsets.ObjHealth, out int hp)) continue;
            reader.TryReadSingle(objPtr + YrOffsets.TechnoVeterancy, out float vetRaw);
            int vet = !float.IsFinite(vetRaw) ? 0 : vetRaw >= 2f ? 2 : vetRaw >= 1f ? 1 : 0;

            string canonicalId = _rules.NormalizeMorphId(meta.Id);
            if (!dest.TryGetValue(owner, out var ownerMap))
            {
                ownerMap = new Dictionary<string, AggBucket>(StringComparer.Ordinal);
                dest[owner] = ownerMap;
            }
            if (!ownerMap.TryGetValue(canonicalId, out var bucket))
            {
                bucket = new AggBucket(canonicalId);
                ownerMap[canonicalId] = bucket;
            }

            bucket.Count++;
            bucket.TotalHp += Math.Max(0, hp);
            bucket.TotalMaxHp += meta.Strength;
            if (vet > bucket.MaxVet) bucket.MaxVet = vet;
        }
        return skipped;
    }

    private TypeMeta? ReadTypeMeta(IMemoryReader reader, uint typePtr)
    {
        if (_typeCache.TryGetValue(typePtr, out var cached)) return cached;
        string id = reader.ReadAsciiString(typePtr + YrOffsets.TypeId, 24);
        if (string.IsNullOrEmpty(id)) return null;
        if (!reader.TryReadInt32(typePtr + YrOffsets.TypeStrength, out int strength) ||
            !reader.TryReadByte(typePtr + YrOffsets.TypeSpawned, out byte spawned))
            return null;
        var meta = new TypeMeta(id, strength > 0 ? strength : 1, spawned != 0);
        _typeCache[typePtr] = meta;
        return meta;
    }
}
