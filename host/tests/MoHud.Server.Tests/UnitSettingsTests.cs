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

    [Theory]
    [InlineData("ARCHW", true)]
    [InlineData("ARCH", false)]
    public void RepeatedTopLevelKeys_LastValueWins_WithOrWithoutMigration(string id, bool migrated)
    {
        string original = """{"score_l":1,"score_l":2,"hidden_units":["ARCH2"],"hidden_units":["ID_HERE"]}"""
            .Replace("ID_HERE", id);
        byte[] bytes = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(System.Text.Encoding.UTF8.GetBytes(original)).ToArray();
        File.WriteAllBytes(Settings, bytes);

        var store = new ControlStore(_dir.FullName);
        Assert.Equal(2, store.Get().ScoreLeft);
        Assert.Equal(["ARCH"], store.Get().HiddenUnits);
        if (!migrated)
        {
            Assert.False(File.Exists(Backup));
            Assert.Equal(bytes, File.ReadAllBytes(Settings));
            store.Patch(JsonSerializer.SerializeToElement(new { score_r = 3 }));
        }

        Assert.Equal(bytes, File.ReadAllBytes(Backup));
        Assert.Single(_dir.GetFiles("*.bak"));
        var saved = File.ReadAllBytes(Settings);
        File.SetLastWriteTimeUtc(Settings, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var writeTime = File.GetLastWriteTimeUtc(Settings);
        var reloaded = new ControlStore(_dir.FullName);
        Assert.Equal(2, reloaded.Get().ScoreLeft);
        Assert.Equal(writeTime, File.GetLastWriteTimeUtc(Settings));
        Assert.Equal(saved, File.ReadAllBytes(Settings));
        Assert.Single(_dir.GetFiles("*.bak"));
    }

    [Fact]
    public void BackupFailure_LeavesOriginal_AndNextPatchRetriesWithoutLosingUnknownFields()
    {
        const string original = """{"hidden_units":["ARCHW"],"score_l":1,"score_l":2,"legacy":{"keep":[1,2]}}""";
        File.WriteAllText(Settings, original);
        var blocker = Directory.CreateDirectory(Backup);
        var logs = new AppLogStore();
        var store = new ControlStore(_dir.FullName, logs);
        Assert.Equal(2, store.Get().ScoreLeft);
        Assert.Equal(["ARCH"], store.Get().HiddenUnits);
        Assert.Equal(original, File.ReadAllText(Settings));
        Assert.Contains(logs.GetAll(), log => log.Level == "WARN");
        Assert.ThrowsAny<IOException>(() => store.Patch(JsonSerializer.SerializeToElement(new { score_l = 8 })));
        Assert.Equal(2, store.Get().ScoreLeft);
        Assert.Equal(original, File.ReadAllText(Settings));

        blocker.Delete();
        store.Patch(JsonSerializer.SerializeToElement(new { score_l = 7 }));
        Assert.Equal(original, File.ReadAllText(Backup));
        using var doc = JsonDocument.Parse(File.ReadAllText(Settings));
        Assert.Equal("ARCH", doc.RootElement.GetProperty("hidden_units")[0].GetString());
        Assert.Equal(2, doc.RootElement.GetProperty("legacy").GetProperty("keep")[1].GetInt32());
        Assert.Equal(7, new ControlStore(_dir.FullName).Get().ScoreLeft);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("{\"score_l\":\"invalid\"}")]
    public void FailedRead_BlocksPatchAndReplace_WithoutOverwritingSource(string original)
    {
        File.WriteAllText(Settings, original);
        var logs = new AppLogStore();
        var store = new ControlStore(_dir.FullName, logs);
        Assert.Equal(0, store.Get().ScoreLeft);
        Assert.Throws<IOException>(() => store.Patch(JsonSerializer.SerializeToElement(new { score_l = 7 })));
        Assert.Throws<IOException>(() => store.Replace(new ControlState { ScoreLeft = 7 }));
        Assert.Equal(original, File.ReadAllText(Settings));
        Assert.Contains(logs.GetAll(), log => log.Level == "WARN");
    }

    [Fact]
    public void Patch_LeavesUntouchedKnownValuesInOriginalDocument()
    {
        File.WriteAllText(Settings, """{"score_l":123,"other_setting":{"keep":true}}""");
        var store = new ControlStore(_dir.FullName);
        store.Patch(JsonSerializer.SerializeToElement(new { score_r = 17 }));
        using var doc = JsonDocument.Parse(File.ReadAllText(Settings));
        Assert.Equal(123, doc.RootElement.GetProperty("score_l").GetInt32());
        Assert.Equal(17, doc.RootElement.GetProperty("score_r").GetInt32());
        Assert.False(doc.RootElement.TryGetProperty("pinned_units", out _));
        Assert.True(doc.RootElement.GetProperty("other_setting").GetProperty("keep").GetBoolean());
        Assert.Equal(99, new ControlStore(_dir.FullName).Get().ScoreLeft);
    }

    [Fact]
    public void Patch_WontOverwriteAFileChangedAfterLoad()
    {
        const string changed = """{"score_l":17,"note":"external edit"}""";
        var store = new ControlStore(_dir.FullName);
        File.WriteAllText(Settings, changed);
        Assert.Throws<IOException>(() => store.Patch(JsonSerializer.SerializeToElement(new { score_l = 7 })));
        Assert.Equal(changed, File.ReadAllText(Settings));
        Assert.Equal(0, store.Get().ScoreLeft);
    }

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

        var store = new ControlStore(_dir.FullName);
        store.Patch(JsonSerializer.SerializeToElement(new { score_l = 9 }));
        Assert.Equal(9, new ControlStore(_dir.FullName).Get().ScoreLeft);
        using var patched = JsonDocument.Parse(File.ReadAllText(Settings));
        Assert.True(patched.RootElement.GetProperty("other_setting").GetProperty("keep").GetBoolean());
        Assert.Single(_dir.GetFiles("*.bak"));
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

    [Fact]
    public void CustomLayoutAndEffectSettings_SanitizePersistAndReload()
    {
        var store = new ControlStore(_dir.FullName);
        var updated = store.Patch(JsonSerializer.SerializeToElement(new
        {
            layout_id = "custom",
            custom_layout = new
            {
                schema_version = 1,
                base_variant = "floating",
                widgets = new object[]
                {
                    new { id = "super-bar-left", anchor = "bottom-left", dock = "bottom-bar", x = 14, y = 14, w = 272, h = 118, scale = 9.0, orientation = "auto", variant = "inherit", max_items = 99, grid_cols = -2, grid_rows = 2, show_overflow = false },
                    new { id = "super-bar-left", anchor = "top-left", dock = "free", x = 0, y = 0, w = 100, h = 100, scale = 1.0, orientation = "auto", variant = "inherit" },
                    new { id = "match-score-center", anchor = "top-center", dock = "free", x = 0, y = 8, w = 320, h = 68, scale = 1.0, orientation = "horizontal", variant = "inherit" },
                    new { id = "cash-left", anchor = "top-left", dock = "free", x = 14, y = 8, w = 230, h = 62, scale = 1.0, orientation = "auto", variant = "inherit" },
                    new { id = "power-right", anchor = "top-right", dock = "free", x = 14, y = 8, w = 210, h = 58, scale = 1.0, orientation = "auto", variant = "inherit" },
                    new { id = "invalid-widget", anchor = "top-left", dock = "free", x = 0, y = 0, w = 100, h = 100, scale = 1.0, orientation = "auto", variant = "inherit" }
                }
            },
            effect_settings = new
            {
                preset = "custom",
                hero_glow_intensity = 5.0,
                hero_sheen_period_sec = 0.5,
                hero_ko_ms = 2500,
                count_delta_scale = -1.0,
                count_delta_ms = 50,
                flip_enabled = true,
                flip_duration_ms = 999,
                epic_glow_intensity = 1.5,
                queue_finish_enabled = true,
                queue_finish_intensity = 1.2,
                queue_finish_ms = 700
            }
        }));

        Assert.Equal("custom", updated.LayoutId);
        Assert.Equal("floating", updated.CustomLayout.BaseVariant);
        Assert.Equal(4, updated.CustomLayout.Widgets.Count);
        var first = updated.CustomLayout.Widgets[0];
        Assert.Equal("super-bar-left", first.Id);
        Assert.Equal("bottom-bar", first.Dock);
        Assert.Equal(1.4, first.Scale);
        Assert.Equal(36, first.MaxItems);
        Assert.Equal(0, first.GridCols);
        Assert.Equal(2, first.GridRows);
        Assert.False(first.ShowOverflow);
        Assert.Contains(updated.CustomLayout.Widgets, w => w.Id == "match-score-center");
        Assert.Contains(updated.CustomLayout.Widgets, w => w.Id == "cash-left");
        Assert.Contains(updated.CustomLayout.Widgets, w => w.Id == "power-right");

        Assert.Equal("custom", updated.EffectSettings.Preset);
        Assert.Equal(2.0, updated.EffectSettings.HeroGlowIntensity);
        Assert.Equal(2.0, updated.EffectSettings.HeroSheenPeriodSec);
        Assert.Equal(1500, updated.EffectSettings.HeroKoMs);
        Assert.Equal(0.0, updated.EffectSettings.CountDeltaScale);
        Assert.Equal(200, updated.EffectSettings.CountDeltaMs);
        Assert.Equal(600, updated.EffectSettings.FlipDurationMs);

        var reloaded = new ControlStore(_dir.FullName).Get();
        Assert.Equal("custom", reloaded.LayoutId);
        Assert.Equal(4, reloaded.CustomLayout.Widgets.Count);
        Assert.Equal(1.5, reloaded.EffectSettings.EpicGlowIntensity);
    }
}
