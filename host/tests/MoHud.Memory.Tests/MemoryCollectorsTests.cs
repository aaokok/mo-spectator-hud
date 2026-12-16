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

        const uint scenarioPtr = 0x0F000000u;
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

        mem.Alloc(scenarioPtr, 0x2000);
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
        mem.WriteUInt32(YrOffsets.Scenario, scenarioPtr);
        mem.WriteAscii(scenarioPtr + 0x125C, "fixture.map");
        mem.WriteUtf16(scenarioPtr + 0x1360, "Fixture Map");
        mem.WriteAscii(scenarioPtr + 0x13BA, "FixtureUiName");
        mem.WriteInt32(scenarioPtr + 0x0614, 600);
        mem.WriteInt32(scenarioPtr + 0x061C, 60);
        mem.WriteUInt32(YrOffsets.HouseArray + YrOffsets.VecItems, houseItemsPtr);
        mem.WriteInt32(YrOffsets.HouseArray + YrOffsets.VecCount, 1);
        mem.WriteInt32(YrOffsets.HouseArray + YrOffsets.VecCapacity, 16);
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
        mem.WriteInt32(YrOffsets.UnitArray + YrOffsets.VecCapacity, 16);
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
        mem.WriteUInt32(factoryPtr + YrOffsets.FactoryOwner, housePtr);

        // SuperClass (UseChargeDrain 停用回充：rawReady=1 但 drain=0 && rem>0 -> 应修正为 ready=false)
        mem.WriteUInt32(YrOffsets.SuperArray + YrOffsets.VecItems, superItemsPtr);
        mem.WriteInt32(YrOffsets.SuperArray + YrOffsets.VecCount, 1);
        mem.WriteInt32(YrOffsets.SuperArray + YrOffsets.VecCapacity, 16);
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
        Assert.Equal("fixture.map", snap.MapFile);
        Assert.Equal("Fixture Map", snap.Map);
        Assert.Equal("FixtureUiName", snap.MapUiName);
        Assert.Single(snap.Players);
        Assert.Equal(1, snap.UnitAggSkipped);

        var p = snap.Players[0];
        Assert.Equal("测试指挥官", p.UiName);
        Assert.Equal(12500, p.Cash);
        Assert.True(p.Infiltration.StolenTechOk);
        Assert.Equal((1u << 1) | (1u << 11), p.Infiltration.StolenTech);

        Assert.Single(p.UnitTypes);
        Assert.Equal("APOC", p.UnitTypes[0].Id);
        Assert.Equal(1, p.UnitTypes[0].Veterancy); // Elite requires 2.0.

        Assert.True(p.Queues.ContainsKey("vehicle"));
        Assert.Equal(50, p.Queues["vehicle"].Pct);

        Assert.Single(p.Supers);
        Assert.False(p.Supers[0].Ready); // Ares ChargeDrain 修正生效
        Assert.Equal(60, p.Supers[0].Pct);

        // Same process, same scenario/object addresses, lower frame: cached type metadata must be reloaded.
        mem.WriteUInt32(YrOffsets.CurrentFrame, 100);
        mem.WriteInt32(superPtr + YrOffsets.SuperTimerStart, 20);
        mem.WriteAscii(apocTypePtr + YrOffsets.TypeId, "HTNK");
        mem.WriteSingle(unit1Ptr + YrOffsets.TechnoVeterancy, 2f);
        mem.WriteAscii(swTypePtr + YrOffsets.TypeId, "TestSpecial");
        var nextMatch = feed.CollectFromReader(mem, null, true);
        Assert.Equal(snap.Pid, nextMatch.Pid);
        Assert.NotEqual(snap.MatchId, nextMatch.MatchId);
        var nextUnit = Assert.Single(Assert.Single(nextMatch.Players).UnitTypes);
        Assert.Equal("HTNK", nextUnit.Id);
        Assert.Equal(2, nextUnit.Veterancy);
        Assert.Equal("TestSpecial", Assert.Single(Assert.Single(nextMatch.Players).Supers).Id);
        Assert.Equal("HTNK", nextMatch.Players[0].Queues["vehicle"].Id);

        mem.WriteInt32(YrOffsets.UnitArray + YrOffsets.VecCount, 17);
        Assert.Throws<InvalidDataException>(() => feed.CollectFromReader(mem, null, true));
    }

    [Fact]
    public void FrameTimer_HandlesWrapFutureAndStoppedTimers()
    {
        Assert.True(ProductionCollector.TryGetRemainingFrames(1, unchecked((int)0xFFFFFFFEu), 10, out int remaining));
        Assert.Equal(7, remaining);
        Assert.False(ProductionCollector.TryGetRemainingFrames(4, 5, 10, out _));
        Assert.False(ProductionCollector.TryGetRemainingFrames(4, 1, -1, out _));
        Assert.True(ProductionCollector.TryGetRemainingFrames(50, -1, 10, out remaining));
        Assert.Equal(10, remaining);
    }

    [Fact]
    public void Canvas_UsesConsistentWindowDimensions_AndClockUsesSystemTicks()
    {
        Assert.Equal((1920, 1080), MatchAndScreenCollector.ResolveCanvasSize(2560, 1440, 1440,
            [0, 0, 1752, 1048], [1752, 158, 168, 922], [0, 0, 1920, 1080]));
        Assert.Equal(2, MatchAndScreenCollector.ResolveElapsedSeconds(2000, 62, 62));
        Assert.Equal(2, MatchAndScreenCollector.ResolveElapsedSeconds(10000, -1, 125));
    }

    [Fact]
    public async Task FileReplay_ValidatesInputAndRecoversAfterAnInvalidUpdate()
    {
        string dir = Path.Combine(Path.GetTempPath(), "mohud-replay-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string file = Path.Combine(dir, "match.json");
            await Assert.ThrowsAsync<ArgumentException>(() => JsonFileDataFeed.OpenReplayAsync(dir, Path.GetFullPath(file)));
            await File.WriteAllTextAsync(file, """{"schema":1}""");
            await Assert.ThrowsAsync<InvalidDataException>(() => JsonFileDataFeed.OpenReplayAsync(dir, "match.json"));
            await File.WriteAllTextAsync(file, """{"schema":2,"frame":10}""");
            var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var initial = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var recovered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            await using var feed = await JsonFileDataFeed.OpenReplayAsync(dir, "match.json", _ => failed.TrySetResult());
            feed.SampleIntervalMs = 50;
            feed.SnapshotProduced += snapshot =>
            {
                if (snapshot.Frame == 10) initial.TrySetResult();
                if (snapshot.Frame == 20) recovered.TrySetResult();
            };
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await feed.StartAsync(timeout.Token);
            await initial.Task.WaitAsync(timeout.Token);
            await File.WriteAllTextAsync(file, """{"schema":1}""", timeout.Token);
            await failed.Task.WaitAsync(timeout.Token);
            await File.WriteAllTextAsync(file, """{"schema":2,"frame":20}""", timeout.Token);
            await recovered.Task.WaitAsync(timeout.Token);
        }
        finally
        {
            File.Delete(Path.Combine(dir, "match.json"));
            Directory.Delete(dir);
        }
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

        // 即使 WindowBounds 也误报为 2K 桌面尺寸，只要 view+sidebar 为 1920x1080 仍必须以游戏画布为准
        var oversizedWindowBounds = MatchAndScreenCollector.ResolveCanvasSize(
            primaryW: 2560,
            primaryH: 1440,
            sidebarSurfH: 1080,
            viewRect: [0, 0, 1752, 1048],
            sidebarRect: [1752, 158, 168, 922],
            windowRect: [0, 0, 2560, 1440]);
        Assert.Equal((1920, 1080), oversizedWindowBounds);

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

    [Fact]
    public void SessionOptionsAndDummyZeroStrengthUnit_AreParsedWithoutRejectingFrame()
    {
        using var mem = new FakeMemoryReader();
        mem.Alloc(0x0087F7E0u, 0x2000);
        mem.Alloc(0x00886F80u, 0x1000);
        mem.Alloc(0x0089F970u, 0x100);
        mem.Alloc(0x008B4100u, 0x100);
        mem.Alloc(0x00A80220u, 0x10000);
        mem.Alloc(0x00AC1000u, 0x400);
        mem.Alloc(0x00B72F40u, 0x100);

        const uint scenarioPtr = 0x0F000000u;
        const uint housePtr = 0x10000000u;
        const uint houseItemsPtr = 0x13000000u;
        const uint unitItemsPtr = 0x14000000u;
        const uint dummyUnitPtr = 0x15200000u;
        const uint dummyTypePtr = 0x16200000u;

        mem.Alloc(scenarioPtr, 0x2000);
        mem.Alloc(housePtr, 0x17000);
        mem.Alloc(houseItemsPtr, 0x40);
        mem.Alloc(unitItemsPtr, 0x40);
        mem.Alloc(dummyUnitPtr, 0x800);
        mem.Alloc(dummyTypePtr, 0x1000);

        mem.WriteUInt32(YrOffsets.CurrentFrame, 300);
        mem.WriteUInt32(YrOffsets.Scenario, scenarioPtr);
        mem.WriteInt32(scenarioPtr + YrOffsets.ScenarioHouseIndices + 4, 2); // spawn slot 1 -> house index 2

        // Session & GameModeOptions 修正后偏移验证
        mem.WriteInt32(YrOffsets.Session + YrOffsets.SessionMaxPlayers, 6);
        mem.WriteInt32(YrOffsets.Session + YrOffsets.SessionMPlayerCount, 4);
        mem.WriteByte(YrOffsets.Session + YrOffsets.SessionOutOfSync, 1);
        mem.WriteAscii(YrOffsets.Session + YrOffsets.SessionFileName, "real_mp.map");
        mem.WriteInt32(YrOffsets.GameModeOptions + YrOffsets.GmoMoney, 25000);
        mem.WriteInt32(YrOffsets.GameModeOptions + YrOffsets.GmoSpeed, 5);
        mem.WriteByte(YrOffsets.GameModeOptions + YrOffsets.GmoShortGame, 1);

        mem.WriteUInt32(YrOffsets.HouseArray + YrOffsets.VecItems, houseItemsPtr);
        mem.WriteInt32(YrOffsets.HouseArray + YrOffsets.VecCount, 1);
        mem.WriteInt32(YrOffsets.HouseArray + YrOffsets.VecCapacity, 8);
        mem.WriteUInt32(houseItemsPtr, housePtr);
        mem.WriteInt32(housePtr + YrOffsets.HouseIndex, 2);
        mem.WriteInt32(housePtr + YrOffsets.HouseSideIndex, 1);
        mem.WriteByte(housePtr + YrOffsets.HouseIsHuman, 1);

        // Strength=0 且 Spawned=0 的假载荷单位（SALA_1）应被正常过滤，不得整帧拒收
        mem.WriteUInt32(YrOffsets.UnitArray + YrOffsets.VecItems, unitItemsPtr);
        mem.WriteInt32(YrOffsets.UnitArray + YrOffsets.VecCount, 1);
        mem.WriteInt32(YrOffsets.UnitArray + YrOffsets.VecCapacity, 8);
        mem.WriteUInt32(unitItemsPtr, dummyUnitPtr);
        mem.WriteByte(dummyUnitPtr + YrOffsets.ObjIsAlive, 1);
        mem.WriteUInt32(dummyUnitPtr + YrOffsets.TechnoOwner, housePtr);
        mem.WriteUInt32(dummyUnitPtr + YrOffsets.UnitTypePtr, dummyTypePtr);
        mem.WriteAscii(dummyTypePtr + YrOffsets.TypeId, "SALA_1");
        mem.WriteInt32(dummyTypePtr + YrOffsets.TypeStrength, 0);
        mem.WriteByte(dummyTypePtr + YrOffsets.TypeSpawned, 0);

        var feed = new MemoryGameDataFeed();
        var snap = feed.CollectFromReader(mem, null, true);

        Assert.True(snap.Ok);
        Assert.Equal(6, snap.PlayersMax);
        Assert.Equal(4, snap.PlayersInSession);
        Assert.True(snap.OutOfSync);
        Assert.Equal("real_mp.map", snap.SessionFile);
        Assert.Equal(25000, snap.Options.Money);
        Assert.Equal(5, snap.Options.Speed);
        Assert.Equal(1, snap.Options.ShortGame);
        Assert.Equal(1, snap.UnitAggSkipped);
        Assert.Equal(1, Assert.Single(snap.Players).Spawn);
    }

    [Fact]
    public void HouseCollector_PrefersParentCountryAndDoesNotCacheLoadingFrame()
    {
        using var mem = new FakeMemoryReader();
        mem.Alloc(0x0087F7E0u, 0x2000);
        mem.Alloc(0x00886F80u, 0x1000);
        mem.Alloc(0x0089F970u, 0x100);
        mem.Alloc(0x008B4100u, 0x100);
        mem.Alloc(0x00A80220u, 0x10000);
        mem.Alloc(0x00AC1000u, 0x400);
        mem.Alloc(0x00B72F40u, 0x100);

        const uint scenarioPtr = 0x0F000000u;
        const uint housePtr = 0x10000000u;
        const uint houseTypePtr = 0x11000000u;
        const uint houseItemsPtr = 0x13000000u;

        mem.Alloc(scenarioPtr, 0x2000);
        mem.Alloc(housePtr, 0x17000);
        mem.Alloc(houseTypePtr, 0x200);
        mem.Alloc(houseItemsPtr, 0x40);

        mem.WriteUInt32(YrOffsets.Scenario, scenarioPtr);
        mem.WriteUInt32(YrOffsets.HouseArray + YrOffsets.VecItems, houseItemsPtr);
        mem.WriteInt32(YrOffsets.HouseArray + YrOffsets.VecCount, 1);
        mem.WriteInt32(YrOffsets.HouseArray + YrOffsets.VecCapacity, 8);
        mem.WriteUInt32(houseItemsPtr, housePtr);
        mem.WriteInt32(housePtr + YrOffsets.HouseIndex, 0);
        mem.WriteInt32(housePtr + YrOffsets.HouseSideIndex, 1);
        mem.WriteByte(housePtr + YrOffsets.HouseIsHuman, 1);
        mem.WriteUInt32(housePtr + YrOffsets.HouseType, houseTypePtr);

        // 加载期（frame=0）：HouseType 暂为旧/占位值
        mem.WriteUInt32(YrOffsets.CurrentFrame, 0);
        mem.WriteAscii(houseTypePtr + YrOffsets.HouseTypeId, "Americans");
        mem.WriteAscii(houseTypePtr + YrOffsets.HouseTypeParentCountry, "UnitedStates");

        var feed = new MemoryGameDataFeed();
        var loadingSnap = feed.CollectFromReader(mem, null, true);
        Assert.False(loadingSnap.Ok);

        // 开局（frame=1）：同地址 HouseType 更新为真实阵营，且 ParentCountry 与 ID 不同
        mem.WriteUInt32(YrOffsets.CurrentFrame, 1);
        mem.WriteAscii(houseTypePtr + YrOffsets.HouseTypeId, "MapHouse1");
        mem.WriteAscii(houseTypePtr + YrOffsets.HouseTypeParentCountry, "Chinese");

        var matchSnap = feed.CollectFromReader(mem, null, true);
        Assert.True(matchSnap.Ok);
        var player = Assert.Single(matchSnap.Players);
        Assert.Equal("Chinese", player.Country);
        Assert.Equal("MapHouse1", player.Faction);
    }

    [Fact]
    public void UnitCollector_MergesAmphibiousWaterAndLandFormsIntoCanonicalBucket()
    {
        using var mem = new FakeMemoryReader();
        mem.Alloc(0x00A80220u, 0x10000);

        const uint housePtr = 0x10000000u;
        const uint unitItemsPtr = 0x14000000u;
        const uint borekPtr = 0x15000000u;
        const uint borekw1Ptr = 0x15100000u;
        const uint borekw2Ptr = 0x15200000u;
        const uint reaplPtr = 0x15300000u;
        const uint borekTypePtr = 0x16000000u;
        const uint borekwTypePtr = 0x16100000u;
        const uint reaplTypePtr = 0x16200000u;

        mem.Alloc(unitItemsPtr, 0x40);
        mem.Alloc(borekPtr, 0x800);
        mem.Alloc(borekw1Ptr, 0x800);
        mem.Alloc(borekw2Ptr, 0x800);
        mem.Alloc(reaplPtr, 0x800);
        mem.Alloc(borekTypePtr, 0x1000);
        mem.Alloc(borekwTypePtr, 0x1000);
        mem.Alloc(reaplTypePtr, 0x1000);

        mem.WriteUInt32(YrOffsets.UnitArray + YrOffsets.VecItems, unitItemsPtr);
        mem.WriteInt32(YrOffsets.UnitArray + YrOffsets.VecCount, 4);
        mem.WriteInt32(YrOffsets.UnitArray + YrOffsets.VecCapacity, 8);
        mem.WriteUInt32(unitItemsPtr + 0, borekPtr);
        mem.WriteUInt32(unitItemsPtr + 4, borekw1Ptr);
        mem.WriteUInt32(unitItemsPtr + 8, borekw2Ptr);
        mem.WriteUInt32(unitItemsPtr + 12, reaplPtr);

        void WriteUnit(uint objPtr, uint typePtr, string id, int maxHp, int hp, float vet)
        {
            mem.WriteByte(objPtr + YrOffsets.ObjIsAlive, 1);
            mem.WriteInt32(objPtr + YrOffsets.ObjHealth, hp);
            mem.WriteUInt32(objPtr + YrOffsets.TechnoOwner, housePtr);
            mem.WriteSingle(objPtr + YrOffsets.TechnoVeterancy, vet);
            mem.WriteUInt32(objPtr + YrOffsets.UnitTypePtr, typePtr);
            mem.WriteAscii(typePtr + YrOffsets.TypeId, id);
            mem.WriteInt32(typePtr + YrOffsets.TypeStrength, maxHp);
            mem.WriteByte(typePtr + YrOffsets.TypeSpawned, 0);
        }

        // 1 辆陆地 BOREK（老兵） + 2 辆水上 BOREKW（其中 1 辆精英） + 1 辆陆上 REAPL
        WriteUnit(borekPtr, borekTypePtr, "BOREK", 500, 400, 1.0f);
        WriteUnit(borekw1Ptr, borekwTypePtr, "BOREKW", 500, 500, 0.0f);
        WriteUnit(borekw2Ptr, borekwTypePtr, "BOREKW", 500, 300, 2.0f);
        WriteUnit(reaplPtr, reaplTypePtr, "REAPL", 420, 420, 1.0f);

        var collector = new UnitCollector(new MoHud.Memory.Rules.UnitFilterRules());
        var result = collector.Collect(mem, new HashSet<uint> { housePtr });

        Assert.Equal(0, result.SkippedCount);
        var units = result.ByOwner[housePtr];
        Assert.Equal(2, units.Count);

        var borek = Assert.Single(units, u => u.Id == "BOREK");
        Assert.Equal(3, borek.Count);
        Assert.Equal(1200, borek.Hp);
        Assert.Equal(1500, borek.MaxHp);
        Assert.Equal(2, borek.Veterancy);

        var reap = Assert.Single(units, u => u.Id == "REAP");
        Assert.Equal(1, reap.Count);
        Assert.Equal(420, reap.Hp);
        Assert.Equal(1, reap.Veterancy);
    }

    [Theory]
    [InlineData("ROBO", "ROBOW", "ROBO")]
    [InlineData("ARCH", "ARCHW", "ARCH2")]
    public void UnitCollector_FormTransitionsKeepOneStableBucket(string primary, string water, string deployed)
    {
        using var mem = new FakeMemoryReader();
        mem.Alloc(0x00A80220u, 0x10000);
        const uint owner = 0x10000000, items = 0x14000000;
        mem.Alloc(items, 32);
        mem.WriteUInt32(YrOffsets.UnitArray + YrOffsets.VecItems, items);
        mem.WriteInt32(YrOffsets.UnitArray + YrOffsets.VecCount, 8);
        mem.WriteInt32(YrOffsets.UnitArray + YrOffsets.VecCapacity, 8);
        uint[] types = [0x16000000, 0x16100000, 0x16200000];
        string[] ids = [primary, water, deployed];
        for (int i = 0; i < types.Length; i++)
        {
            mem.Alloc(types[i], 0x1000);
            mem.WriteAscii(types[i] + YrOffsets.TypeId, ids[i]);
            mem.WriteInt32(types[i] + YrOffsets.TypeStrength, 500);
        }
        var collector = new UnitCollector(new MoHud.Memory.Rules.UnitFilterRules());
        var owners = new HashSet<uint> { owner };
        foreach (int afloat in new[] { 0, 2, 5, 8, 2, 0 })
        {
            for (uint i = 0; i < 8; i++)
            {
                uint obj = 0x15000000 + i * 0x1000;
                mem.Alloc(obj, 0x800);
                mem.WriteUInt32(items + i * 4, obj);
                mem.WriteByte(obj + YrOffsets.ObjIsAlive, 1);
                mem.WriteUInt32(obj + YrOffsets.TechnoOwner, owner);
                mem.WriteInt32(obj + YrOffsets.ObjHealth, 300 + (int)i);
                mem.WriteSingle(obj + YrOffsets.TechnoVeterancy, i == 0 ? 2 : 0);
                mem.WriteUInt32(obj + YrOffsets.UnitTypePtr, types[i < afloat ? 1 : i % 2 == 0 ? 0 : 2]);
            }
            var bucket = Assert.Single(collector.Collect(mem, owners).ByOwner[owner]);
            Assert.Equal(primary, bucket.Id);
            Assert.Equal(8, bucket.Count);
            Assert.Equal(2428, bucket.Hp);
            Assert.Equal(4000, bucket.MaxHp);
            Assert.Equal(2, bucket.Veterancy);
        }
    }
}
