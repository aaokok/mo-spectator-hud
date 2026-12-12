using System.Text.Json;
using MoHud.Contracts;
using MoHud.Server.State;
using Xunit;

namespace MoHud.Server.Tests;

public sealed class UnitSettingsTests : IDisposable
{
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("mohud-settings-");
    private string Settings => Path.Combine(_dir.FullName, "control.json");
    private string Backup => Settings + ".pre-unit-identity.bak";
    public void Dispose() => _dir.Delete(recursive: true);

    [Fact]
    public void Load_MigratesOnce_PreservingOriginalAndUnrelatedFields()
    {
        const string original = """
            {"hidden_units":["ROBOW","ROBO","ARCHW","custom_X"],
             "pinned_units":["ARCHW","ROBO","ARCH2","ARCH"],
             "unit_icon_overrides":{"ARCHW":"APOC","ARCH2":"ARCHW","ROBOW":"TANY","ROBO":"custom/Mixed.png"},
             "hidden_tags":["veh"],"score_l":3,"other_setting":{"keep":true}}
            """;
        File.WriteAllText(Settings, original);
        var logs = new AppLogStore();
        var state = new ControlStore(_dir.FullName, logs).Get();
        Assert.Equal(2, logs.GetAll().Count(e => e.Level == "WARN"));
        Assert.Equal(["ROBO", "ARCH", "custom_X"], state.HiddenUnits);
        Assert.Equal(["ARCH", "ROBO"], state.PinnedUnits);
        Assert.Equal("ARCHW", state.UnitIconOverrides["ARCH"]);
        Assert.Equal("custom/Mixed.png", state.UnitIconOverrides["ROBO"]);
        Assert.Equal(2, state.UnitIconOverrides.Count);
        Assert.Equal(["veh"], state.HiddenTags);
        Assert.Equal(3, state.ScoreLeft);
        Assert.Equal(original, File.ReadAllText(Backup));
        var saved = File.ReadAllText(Settings);
        using var doc = JsonDocument.Parse(saved);
        Assert.True(doc.RootElement.GetProperty("other_setting").GetProperty("keep").GetBoolean());
        Assert.DoesNotContain("ROBOW", saved);
        File.SetLastWriteTimeUtc(Settings, new DateTime(2020, 1, 1));
        var stamp = File.GetLastWriteTimeUtc(Settings);
        var reloaded = new ControlStore(_dir.FullName).Get();
        Assert.Equal(state.PinnedUnits, reloaded.PinnedUnits);
        Assert.Equal(stamp, File.GetLastWriteTimeUtc(Settings));
        Assert.Equal(original, File.ReadAllText(Backup));
    }

    [Fact]
    public void Migration_PreservesPriorBackupAndNormalizesOnlyChangedSettings()
    {
        File.WriteAllText(Backup, "older backup");
        const string original = """{"unit_icon_overrides":{"DEVOD":"custom/Case.png"},"score_l":123}""";
        File.WriteAllText(Settings, original);
        var store = new ControlStore(_dir.FullName);
        Assert.Equal("custom/Case.png", store.Get().UnitIconOverrides["DEVO"]);
        Assert.Equal("older backup", File.ReadAllText(Backup));
        Assert.Equal(original, File.ReadAllText(Assert.Single(_dir.GetFiles("*.pre-unit-identity.*.bak")).FullName));
        using var doc = JsonDocument.Parse(File.ReadAllText(Settings));
        Assert.Equal(123, doc.RootElement.GetProperty("score_l").GetInt32());
        Assert.False(doc.RootElement.TryGetProperty("pinned_units", out _));
    }

    [Fact]
    public void Migration_WhenWriteFails_UsesCanonicalStateAndRetriesBackupBeforeSaving()
    {
        const string original = """{"hidden_units":["ARCH2"]}""";
        File.WriteAllText(Settings, original);
        var logs = new AppLogStore();
        // 阻塞临时文件写入，无需依赖宿主系统的文件锁语义。
        var blocker = Directory.CreateDirectory(Settings + ".tmp");
        var store = new ControlStore(_dir.FullName, logs);
        Assert.Equal(["ARCH"], store.Get().HiddenUnits);
        Assert.Equal(original, File.ReadAllText(Settings));
        Assert.Contains(logs.GetAll(), entry => entry.Level == "WARN");
        blocker.Delete();
        store.Patch(JsonSerializer.SerializeToElement(new { score_l = 7 }));
        Assert.Equal(original, File.ReadAllText(Backup));
        var saved = JsonSerializer.Deserialize<ControlState>(File.ReadAllText(Settings))!;
        Assert.Equal(["ARCH"], saved.HiddenUnits);
        Assert.Equal(7, saved.ScoreLeft);
    }

    [Fact]
    public void ReplaceAndPatch_PublishTheSameCanonicalStateAsDisk()
    {
        var store = new ControlStore(_dir.FullName);
        var (id, events) = store.Subscribe();
        var input = new ControlState
        {
            PinnedUnits = [" arch2 ", "BOREKW", "arch", "LIBRC", "LIBRA"],
            HiddenUnits = ["REAPL", "reap", "NEW_W"],
            UnitIconOverrides = new Dictionary<string, string> { ["ARCH"] = "ARCH2", ["ARCHW"] = "ROBO" }
        };
        var replaced = store.Replace(input);
        Assert.Equal(["ARCH", "BOREK", "LIBRC", "LIBRA"], replaced.PinnedUnits);
        Assert.Equal(["REAP", "NEW_W"], replaced.HiddenUnits);
        Assert.Equal("ARCH2", Assert.Single(replaced.UnitIconOverrides).Value);
        var patched = store.Patch(JsonSerializer.SerializeToElement(input));
        Assert.Equal(JsonSerializer.Serialize(replaced), JsonSerializer.Serialize(patched));
        Assert.True(events.TryRead(out var message));
        Assert.Equal(JsonSerializer.Serialize(patched), message);
        Assert.Equal(message, JsonSerializer.Serialize(JsonSerializer.Deserialize<ControlState>(File.ReadAllText(Settings))));
        Assert.False(File.Exists(Backup));
        store.Unsubscribe(id);
    }
}
