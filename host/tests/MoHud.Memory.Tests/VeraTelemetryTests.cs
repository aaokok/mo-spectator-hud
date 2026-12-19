using System.Text.Json;
using MoHud.Memory.Feeds;
using MoHud.Memory.Rules;
using Xunit;

namespace MoHud.Memory.Tests;

public class VeraTelemetryTests
{
    private static MoHud.Contracts.HudSnapshot Detailed(string units, bool menu = false, bool paused = false, string layout = "null")
    {
        using var doc = JsonDocument.Parse($$"""
            {"version":32,"tick":127,"timing":{"budget_ms":32},"session":{
             "live":true,"game_mode":"skirmish","game_speed":2,"held":false,"map_name":"Test","hud_layout":{{layout}},
             "world_paused":{{JsonSerializer.Serialize(paused)}},"menu_open":{{JsonSerializer.Serialize(menu)}}},
             "houses":[{"name":"Computer1","passive":false,"defeated":false,"is_human":false,"credits":0,
             "power_drain":0,"power_output":0,"spent":0,"score":0,"color":null,"side_index":0,"production":[],
             "roster":[{"type_name":"OLD","category":"Unit","count":8}],
             "hud":{"units":{{units}},"supers":[
               {"id":"AmericanParaDropSpecial","total":100,"left":50,"pct":50,"ready":false,"suspended":true},
               {"id":"TickTrapSpawn","ready":true,"left":0,"pct":100}
             ]} } ]}
            """);
        return VeraTelemetryFeed.ConvertSnapshot(doc.RootElement, 42, new UnitFilterRules());
    }

    [Theory]
    [InlineData("[1752,166,168,861]", true)]
    [InlineData("[1752,153,168,861]", false)]
    [InlineData("[1752,166,168,960]", false)]
    [InlineData("[1752,166,168]", false)]
    [InlineData("null", false)]
    public void AcceptsOnlyQueuesInsideTheSidebarBelowRadar(string queue, bool valid)
    {
        var s = Detailed("[]", layout: $$"""
            {"width":1920,"height":1080,"view_rect":[0,0,1752,1048],
             "sidebar_rect":[1752,0,168,1080],"radar_rect":[1768,49,140,108],"queue_rect":{{queue}} }
            """);
        Assert.True(s.Ok);
        Assert.Equal(valid, s.Screen.Valid);
        if (valid) Assert.Equal(new[] { 1752, 166, 168, 861 }, s.Screen.QueueRect);
        else Assert.Null(s.Screen.QueueRect);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void EscIsIndependentOfPauseAndFrame(bool menu, bool paused)
    {
        var s = Detailed("[]", menu, paused);
        Assert.Equal(menu, s.MenuOpen);
        Assert.Equal(paused, s.Paused);
        Assert.Empty(Assert.Single(s.Players).UnitTypes);
    }

    [Fact]
    public void CountsAliasesAndPassengersWithoutFactoryOrSpawnedHelpers()
    {
        var player = Assert.Single(Detailed("""
            [{"id":"DEVOD","count":1,"hp":300,"maxhp":500,"veterancy":1,"loaded":false},
             {"id":"devo","count":2,"hp":800,"maxhp":1000,"veterancy":2,"loaded":true},
             {"id":"DRACOD","count":1,"hp":1,"maxhp":1,"veterancy":0,"loaded":true},
             {"id":"SALA_1","count":1,"hp":1,"maxhp":1,"veterancy":0,"loaded":false}]
            """).Players);
        var u = Assert.Single(player.UnitTypes);
        Assert.Equal(("DEVO", 3, 1100, 1500, 2), (u.Id, u.Count, u.Hp, u.MaxHp, u.Veterancy));
        var sw = player.Supers[0];
        Assert.Equal(2, sw.RemainingSec);
        Assert.True(sw.Suspended);
        Assert.Equal(50, sw.Pct);
        Assert.False(sw.Hidden);
        Assert.True(player.Supers[1].Hidden);
    }

    [Fact]
    public void DetailedUnitsSurviveTopSixteenCutoff()
    {
        var units = Enumerable.Range(0, 32).Select(i => new
            { id = $"TYPE{i}", count = 1, hp = 100, maxhp = 100, loaded = false, veterancy = 0 });
        Assert.Equal(32, Detailed(JsonSerializer.Serialize(units)).Players.Single().UnitTypes.Count);
    }

    [Fact]
    public void SkirmishMapsEconomyRosterAndProduction()
    {
        using var frame = JsonDocument.Parse("""
            {"version":32,"tick":150,"session":{"live":true,"game_mode":"skirmish",
             "map_name":"Ice","game_speed":2,"world_paused":false,"held":false},
             "houses":[{"passive":true,"is_human":true},{"passive":false,"name":"Computer1","side_index":1,
             "color":[50,60,70],"is_human":false,"credits":9700,"spent":300,"score":0,
             "power_output":100,"power_drain":120,"defeated":false,
             "roster":[{"category":"Structure","type_name":"NAPOWR","count":1},
                       {"category":"Unit","type_name":"HTNK","count":3}],
             "production":[{"category":"Ship","active_type":"SUB","progress":27,
             "on_hold":true,"suspended":false,"queue":["SUB"]},
             {"category":"Building","active_type":null,"progress":54,
             "ready_to_place":["NAHAND"],"on_hold":false,"suspended":false,"queue":[]}]}]}
            """);
        var s = VeraTelemetryFeed.ConvertSnapshot(frame.RootElement, 42);
        Assert.True(s.Ok);
        Assert.True(s.Observer.IsObserver);
        Assert.Equal(10, s.ElapsedSec);
        var p = Assert.Single(s.Players);
        Assert.Equal(9700, p.Cash);
        Assert.Equal(-20, p.Power[2]);
        Assert.Equal(3, Assert.Single(p.UnitTypes).Count);
        Assert.Equal(50, p.Queues["navy"].Pct);
        Assert.True(p.Queues["navy"].Suspended);
        Assert.Equal("NAHAND", p.Queues["building"].Id);
        Assert.Equal(100, p.Queues["building"].Pct);
        var launch = VeraSpawnInfo.Parse(["[Settings]", "PlayerCount=1", "Scenario=Ice",
            "UIMapName=Artificial Ice", "[HouseCountries]", "Multi2=3"]);
        Assert.Equal("USSR", launch.Apply(s).Players[0].Country);
        Assert.Equal("Artificial Ice", launch.Apply(s).MapUiName);
        var other = s with { Map = "Other" };
        Assert.Same(other, launch.Apply(other));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{\"live\":false}")]
    [InlineData("{\"live\":true,\"game_mode\":\"lan\"}")]
    [InlineData("{\"live\":true,\"game_mode\":\"wol\"}")]
    public void OutsideLocalMatchDoesNotPublishPlayerData(string session)
    {
        using var frame = JsonDocument.Parse($$"""{"version":32,"session":{{session}}}""");
        var s = VeraTelemetryFeed.ConvertSnapshot(frame.RootElement, 42);
        Assert.False(s.Ok);
        Assert.Empty(s.Players);
    }
}
