using System.Buffers.Binary;
using System.Text;
using MoHud.Memory.Collectors;
using MoHud.Memory.Core;
using MoHud.Memory.Feeds;
using Xunit;

namespace MoHud.Memory.Tests;

internal sealed class FakeMemoryReader : IMemoryReader
{
    private readonly Dictionary<uint, byte[]> _blocks = [];
    public bool IsAttached => true;
    public int ProcessId => 12345;

    public void Alloc(uint baseAddr, int size) => _blocks[baseAddr] = new byte[size];

    public void WriteUInt32(uint addr, uint value)
    {
        Span<byte> buf = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(buf, value);
        WriteBytes(addr, buf);
    }

    public void WriteInt32(uint addr, int value)
    {
        Span<byte> buf = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(buf, value);
        WriteBytes(addr, buf);
    }

    public void WriteSingle(uint addr, float value)
    {
        Span<byte> buf = stackalloc byte[4];
        BinaryPrimitives.WriteSingleLittleEndian(buf, value);
        WriteBytes(addr, buf);
    }

    public void WriteByte(uint addr, byte value) => WriteBytes(addr, [value]);

    public void WriteAscii(uint addr, string s)
    {
        var bytes = Encoding.ASCII.GetBytes(s + "\0");
        WriteBytes(addr, bytes);
    }

    public void WriteUtf16(uint addr, string s)
    {
        var bytes = Encoding.Unicode.GetBytes(s + "\0");
        WriteBytes(addr, bytes);
    }

    private void WriteBytes(uint addr, ReadOnlySpan<byte> data)
    {
        foreach (var (baseAddr, block) in _blocks)
        {
            if (addr >= baseAddr && addr + (uint)data.Length <= baseAddr + (uint)block.Length)
            {
                data.CopyTo(block.AsSpan((int)(addr - baseAddr), data.Length));
                return;
            }
        }
        var fresh = new byte[Math.Max(64, data.Length)];
        data.CopyTo(fresh);
        _blocks[addr] = fresh;
    }

    public bool TryReadBytes(uint address, Span<byte> buffer)
    {
        foreach (var (baseAddr, block) in _blocks)
        {
            if (address >= baseAddr && address + (uint)buffer.Length <= baseAddr + (uint)block.Length)
            {
                block.AsSpan((int)(address - baseAddr), buffer.Length).CopyTo(buffer);
                return true;
            }
        }
        return false;
    }

    public bool IsReadableAddress(uint address, int size = 4)
        => _blocks.Any(kv => address >= kv.Key && address + (uint)size <= kv.Key + (uint)kv.Value.Length);

    public bool IsProcessAlive() => true;
    public void Dispose() { }
}

public sealed class MemoryCollectorsTests
{
    [Fact]
    public void CollectFromReader_ParsesHouseUnitsQueueSuperAndAresStolenTech()
    {
        using var mem = new FakeMemoryReader();
        // 全局区与对象分配
        mem.Alloc(0x0087F7E0u, 0x2000);
        mem.Alloc(0x00886F80u, 0x1000);
        mem.Alloc(0x0089F970u, 0x100);
        mem.Alloc(0x008B4100u, 0x100);
        mem.Alloc(0x00A80220u, 0x10000);
        mem.Alloc(0x00AC1000u, 0x400);
        mem.Alloc(0x00B72F40u, 0x100);

        const uint housePtr = 0x10000000u;
        const uint houseTypePtr = 0x11000000u;
        const uint aresExtPtr = 0x12000000u;
        const uint houseItemsPtr = 0x13000000u;
        const uint unitItemsPtr = 0x14000000u;
        const uint unit1Ptr = 0x15000000u;
        const uint unit2SpawnedPtr = 0x15100000u;
        const uint apocTypePtr = 0x16000000u;
        const uint hornetTypePtr = 0x16100000u;
        const uint factoryPtr = 0x17000000u;
        const uint superItemsPtr = 0x18000000u;
        const uint superPtr = 0x18100000u;
        const uint swTypePtr = 0x18200000u;

        mem.Alloc(housePtr, 0x17000);
        mem.Alloc(houseTypePtr, 0x200);
        mem.Alloc(aresExtPtr, 0x100);
        mem.Alloc(houseItemsPtr, 0x40);
        mem.Alloc(unitItemsPtr, 0x40);
        mem.Alloc(unit1Ptr, 0x800);
        mem.Alloc(unit2SpawnedPtr, 0x800);
        mem.Alloc(apocTypePtr, 0x1000);
        mem.Alloc(hornetTypePtr, 0x1000);
        mem.Alloc(factoryPtr, 0x100);
        mem.Alloc(superItemsPtr, 0x40);
        mem.Alloc(superPtr, 0x100);
        mem.Alloc(swTypePtr, 0x200);

        // 帧与 House 数组
        mem.WriteUInt32(YrOffsets.CurrentFrame, 900);
        mem.WriteUInt32(YrOffsets.HouseArray + YrOffsets.VecItems, houseItemsPtr);
        mem.WriteInt32(YrOffsets.HouseArray + YrOffsets.VecCount, 1);
        mem.WriteUInt32(houseItemsPtr, housePtr);

        // House 数据
        mem.WriteInt32(housePtr + YrOffsets.HouseIndex, 0);
        mem.WriteUInt32(housePtr + YrOffsets.HouseType, houseTypePtr);
        mem.WriteAscii(houseTypePtr + YrOffsets.HouseTypeId, "USSR");
        mem.WriteInt32(housePtr + YrOffsets.HouseSideIndex, 1);
        mem.WriteByte(housePtr + YrOffsets.HouseIsHuman, 1);
        mem.WriteInt32(housePtr + YrOffsets.HouseBalance, 12500);
        mem.WriteInt32(housePtr + YrOffsets.HousePowerOutput, 500);
        mem.WriteInt32(housePtr + YrOffsets.HousePowerDrain, 320);
        mem.WriteUtf16(housePtr + YrOffsets.HouseUiName, "测试指挥官");
        mem.WriteUInt32(housePtr + YrOffsets.HouseAresExtPtr, aresExtPtr);
        mem.WriteUInt32(aresExtPtr + YrOffsets.AresHouseStolenTech, (1u << 1) | (1u << 11));
        mem.WriteUInt32(housePtr + YrOffsets.HousePrimaryVehicles, factoryPtr);

        // Unit 表（1 辆精英天启 + 1 架应被过滤的 Spawned 子机）
        mem.WriteUInt32(YrOffsets.UnitArray + YrOffsets.VecItems, unitItemsPtr);
        mem.WriteInt32(YrOffsets.UnitArray + YrOffsets.VecCount, 2);
        mem.WriteUInt32(unitItemsPtr, unit1Ptr);
        mem.WriteUInt32(unitItemsPtr + 4, unit2SpawnedPtr);

        mem.WriteUInt32(unit1Ptr, YrOffsets.VtableUnit);
        mem.WriteByte(unit1Ptr + YrOffsets.ObjIsAlive, 1);
        mem.WriteUInt32(unit1Ptr + YrOffsets.TechnoOwner, housePtr);
        mem.WriteInt32(unit1Ptr + YrOffsets.ObjHealth, 800);
        mem.WriteSingle(unit1Ptr + YrOffsets.TechnoVeterancy, 1.6f);
        mem.WriteUInt32(unit1Ptr + YrOffsets.UnitTypePtr, apocTypePtr);
        mem.WriteAscii(apocTypePtr + YrOffsets.TypeId, "APOC");
        mem.WriteInt32(apocTypePtr + YrOffsets.TypeStrength, 1000);

        mem.WriteUInt32(unit2SpawnedPtr, YrOffsets.VtableUnit);
        mem.WriteByte(unit2SpawnedPtr + YrOffsets.ObjIsAlive, 1);
        mem.WriteUInt32(unit2SpawnedPtr + YrOffsets.TechnoOwner, housePtr);
        mem.WriteUInt32(unit2SpawnedPtr + YrOffsets.UnitTypePtr, hornetTypePtr);
        mem.WriteAscii(hornetTypePtr + YrOffsets.TypeId, "HORNET");
        mem.WriteByte(hornetTypePtr + YrOffsets.TypeSpawned, 1);

        // FactoryClass (27 / 54 = 50%)
        mem.WriteInt32(factoryPtr + YrOffsets.FactoryProgress, 27);
        mem.WriteUInt32(factoryPtr + YrOffsets.FactoryObject, unit1Ptr);

        // SuperClass (UseChargeDrain 停用回充：rawReady=1 但 drain=0 && rem>0 -> 应修正为 ready=false)
        mem.WriteUInt32(YrOffsets.SuperArray + YrOffsets.VecItems, superItemsPtr);
        mem.WriteInt32(YrOffsets.SuperArray + YrOffsets.VecCount, 1);
        mem.WriteUInt32(superItemsPtr, superPtr);
        mem.WriteByte(superPtr + YrOffsets.SuperIsPresent, 1);
        mem.WriteUInt32(superPtr + YrOffsets.SuperOwner, housePtr);
        mem.WriteUInt32(superPtr + YrOffsets.SuperType, swTypePtr);
        mem.WriteInt32(superPtr + YrOffsets.SuperTimerStart, 800);
        mem.WriteInt32(superPtr + YrOffsets.SuperTimerLeft, 500);
        mem.WriteByte(superPtr + YrOffsets.SuperIsReady, 1);
        mem.WriteInt32(superPtr + YrOffsets.SuperChargeDrainState, 0);
        mem.WriteAscii(swTypePtr + YrOffsets.TypeId, "BlasticadeSpecial");
        mem.WriteInt32(swTypePtr + YrOffsets.SwTypeRechargeTime, 1000);
        mem.WriteByte(swTypePtr + YrOffsets.SwTypeUseChargeDrain, 1);

        var feed = new MemoryGameDataFeed();
        var snap = feed.CollectFromReader(mem, null, true);

        Assert.True(snap.Ok);
        Assert.Equal("match", snap.Phase);
        Assert.Single(snap.Players);
        Assert.Equal(1, snap.UnitAggSkipped);

        var p = snap.Players[0];
        Assert.Equal("测试指挥官", p.UiName);
        Assert.Equal(12500, p.Cash);
        Assert.True(p.Infiltration.StolenTechOk);
        Assert.Equal((1u << 1) | (1u << 11), p.Infiltration.StolenTech);

        Assert.Single(p.UnitTypes);
        Assert.Equal("APOC", p.UnitTypes[0].Id);
        Assert.Equal(2, p.UnitTypes[0].Veterancy);

        Assert.True(p.Queues.ContainsKey("vehicle"));
        Assert.Equal(50, p.Queues["vehicle"].Pct);

        Assert.Single(p.Supers);
        Assert.False(p.Supers[0].Ready); // Ares ChargeDrain 修正生效
        Assert.Equal(60, p.Supers[0].Pct);
    }

    [Fact]
    public void PhaseStateMachine_TransitionsCleanlyWithPostMatchGrace()
    {
        var session = new ProcessSession();
        Assert.Equal("no_client", session.ComputePhase(false, false, false, 1000));
        Assert.Equal("lobby", session.ComputePhase(false, false, true, 1500));
        Assert.Equal("loading", session.ComputePhase(true, false, true, 2000));
        Assert.Equal("match", session.ComputePhase(true, true, true, 3000));
        Assert.Equal("post_match", session.ComputePhase(false, false, true, 3500));
        Assert.Equal("lobby", session.ComputePhase(false, false, true, 6000));
    }

    [Fact]
    public void ResolveCanvasSize_PrefersGameCanvasOverDesktopPrimaryInWindowedMode()
    {
        // 2K 桌面下运行 1K (1920x1080) 窗口化：PrimarySurface 为 2560x1440，但实际游戏布局为 1920x1080
        var windowed = MatchAndScreenCollector.ResolveCanvasSize(
            primaryW: 2560,
            primaryH: 1440,
            sidebarSurfH: 1080,
            viewRect: [0, 0, 1752, 1048],
            sidebarRect: [1752, 158, 168, 922],
            windowRect: [0, 0, 1920, 1080]);
        Assert.Equal((1920, 1080), windowed);

        // 2K 全屏下各表面一致，保持 2560x1440
        var fullscreen2k = MatchAndScreenCollector.ResolveCanvasSize(
            primaryW: 2560,
            primaryH: 1440,
            sidebarSurfH: 1440,
            viewRect: [0, 0, 2392, 1408],
            sidebarRect: [2392, 158, 168, 1282],
            windowRect: [0, 0, 2560, 1440]);
        Assert.Equal((2560, 1440), fullscreen2k);
    }
}
