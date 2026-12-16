using System.Text.Json;
using MoHud.Contracts;
using MoHud.Memory.Rules;
using Xunit;

namespace MoHud.Memory.Tests;

public sealed class UnitFilterRulesTests
{
    [Fact]
    public void BuiltinDefaults_ExcludeLoadedDracod_AndExcludeAllDummies()
    {
        var rules = new UnitFilterRules();

        Assert.Equal(UnitCountPolicy.ExcludeLoaded, rules.GetPolicy("DRACOD"));
        Assert.True(rules.ShouldExclude("DRACOD", inLimbo: true, hasTransporter: true));
        Assert.False(rules.ShouldExclude("DRACOD", inLimbo: false, hasTransporter: false));

        Assert.True(rules.ShouldExclude("SALA_1", inLimbo: false, hasTransporter: false));
        Assert.False(rules.ShouldExclude("APOC", inLimbo: false, hasTransporter: false));
    }

    [Fact]
    public void ParseIni_ValidAndInvalidInputs()
    {
        string valid = """
            [meta]
            version=1
            [units]
            DRACOD=exclude_loaded
            SALA_1=exclude_all
            HTNK=normal
            """;
        var parsed = UnitFilterRules.ParseIni(valid);
        Assert.NotNull(parsed);
        Assert.Equal(UnitCountPolicy.ExcludeLoaded, parsed!["dracod"]);
        Assert.Equal(UnitCountPolicy.ExcludeAll, parsed["SALA_1"]);
        Assert.Equal(UnitCountPolicy.Normal, parsed["HTNK"]);

        // 缺少 version 或含非法通配符应拒绝整份文件
        Assert.Null(UnitFilterRules.ParseIni("[units]\nDRACOD=exclude_loaded"));
        Assert.Null(UnitFilterRules.ParseIni("[meta]\nversion=1\n[units]\nBAD*=exclude_all"));
    }

    [Fact]
    public void MorphUnitMap_NormalizesSecondaryForms()
    {
        var rules = new UnitFilterRules();
        Assert.Equal("DEVO", rules.NormalizeMorphId("DEVOD"));
        Assert.Equal("ETNK", rules.NormalizeMorphId("ETNK2"));
        Assert.Equal("APOC", rules.NormalizeMorphId("APOC"));
    }

    [Fact]
    public void EmbeddedIdentityTable_MatchesCanonicalRulesForEveryAlias()
    {
        using var stream = typeof(UnitIdentity).Assembly.GetManifestResourceStream("MoHud.UnitAliases.json");
        Assert.NotNull(stream);
        using var doc = JsonDocument.Parse(stream);
        var aliases = doc.RootElement.GetProperty("aliases");
        Assert.Equal(24, aliases.GetArrayLength());
        var rules = new UnitFilterRules();
        foreach (var alias in aliases.EnumerateArray())
        {
            string id = alias.GetProperty("id").GetString()!;
            string canonical = alias.GetProperty("canonical").GetString()!;
            Assert.Equal(canonical, rules.NormalizeMorphId(id));
            Assert.Equal(canonical, rules.NormalizeMorphId(canonical));
        }
        Assert.Equal("LIBRC", rules.NormalizeMorphId("LIBRC"));
        Assert.Equal("UNKNOWNW", rules.NormalizeMorphId("UNKNOWNW"));
    }

    [Theory]
    [InlineData("A", "A", "B", "C")] // 自引用
    [InlineData("A", "B", "B", "A")] // 循环
    [InlineData("A", "B", "B", "C")] // 多级映射
    [InlineData("A", "B", "A", "C")] // 重复 ID
    [InlineData("A", "B", "C", "")]  // 空目标
    public void Identity_RejectsAmbiguousOrInvalidAliases(string a, string b, string c, string d)
    {
        using var source = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(new
        {
            version = 1,
            aliases = new[] { new { id = a, canonical = b }, new { id = c, canonical = d } }
        }));
        Assert.Throws<InvalidDataException>(() => new UnitIdentity(source));
    }

    [Theory]
    [InlineData("BOREKW", "BOREK")]
    [InlineData("borekw", "BOREK")]
    [InlineData("ARMAW", "ARMA")]
    [InlineData("GHTNKW", "GHTNK")]
    [InlineData("ROBOW", "ROBO")]
    [InlineData("REAPL", "REAP")]
    [InlineData("UMINW", "UMIN")]
    [InlineData("MARAW", "MARA")]
    [InlineData("COYOW", "COYO")]
    [InlineData("MSAW", "MSA")]
    [InlineData("ARCHW", "ARCH")]
    public void MorphUnitMap_NormalizesAmphibiousWaterAndLandForms(string variantId, string expectedCanonicalId)
    {
        var rules = new UnitFilterRules();
        Assert.Equal(expectedCanonicalId, rules.NormalizeMorphId(variantId));
        Assert.Equal(expectedCanonicalId, rules.NormalizeMorphId(expectedCanonicalId));
    }

    [Fact]
    public void Policy_UsesExplicitFormBeforeCanonicalFallback()
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "[meta]\nversion=1\n[units]\nBOREK=exclude_all\nARCH=exclude_loaded\nARCHW=normal\nREAPL=exclude_all");
            var rules = new UnitFilterRules(path);
            Assert.True(rules.ShouldExclude("borekw", false, false));
            Assert.True(rules.ShouldExclude("ARCH2", true, true));
            Assert.False(rules.ShouldExclude("ARCHW", true, true));
            Assert.False(rules.ShouldExclude("REAP", false, false));
            Assert.True(rules.ShouldExclude("REAPL", false, false));
            Assert.Equal(UnitCountPolicy.Normal, rules.GetPolicy("SALA_1"));
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData("[meta]\nversion=1\n[unit]\nARCH=exclude_all")]
    [InlineData("[meta]\nversion=1\n[extra]\n[units]\nARCH=normal")]
    [InlineData("[meta]\nversion=1\n")]
    [InlineData("[meta]\nversion=1\n[units")]
    public void UserRules_InvalidEditsRetainThePreviousRules_ThenRecover(string badEdit)
    {
        using var dir = new TempDirectory();
        string user = Path.Combine(dir.Path, "user.ini");
        string template = Path.Combine(dir.Path, "template.ini");
        const string header = "[meta]\nversion=1\n[units]\n";
        File.WriteAllText(template, header + "ROBO=exclude_all");
        File.WriteAllText(user, header + "ARCH=exclude_all");
        var warnings = new List<string>();
        var rules = new UnitFilterRules(user, warnings.Add, template);
        File.WriteAllText(user, badEdit);
        rules.ReloadIfChanged();
        rules.ReloadIfChanged();
        Assert.Equal(UnitCountPolicy.ExcludeAll, rules.GetPolicy("ARCHW"));
        Assert.Single(warnings);
        File.WriteAllText(user, header); // Intentionally empty, not a missing section.
        rules.ReloadIfChanged();
        Assert.Equal(UnitCountPolicy.Normal, rules.GetPolicy("ARCHW"));
        Assert.Equal(UnitCountPolicy.Normal, rules.GetPolicy("ROBOW"));
        File.WriteAllText(user, header + "ARCH=exclude_loaded");
        rules.ReloadIfChanged();
        Assert.Equal(UnitCountPolicy.ExcludeLoaded, rules.GetPolicy("ARCHW"));
        File.Delete(user);
        rules.ReloadIfChanged();
        Assert.Equal(UnitCountPolicy.ExcludeAll, rules.GetPolicy("ROBOW"));
        Assert.Equal(UnitCountPolicy.Normal, rules.GetPolicy("ARCHW"));
        Assert.Single(warnings);
    }

    private sealed class TempDirectory : IDisposable
    {
        private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("mohud-rules-invalid-");
        public string Path => _dir.FullName;
        public void Dispose() => _dir.Delete(recursive: true);
    }

    [Fact]
    public void UserRules_HotReloadAndFallBackWithoutCombiningFiles()
    {
        var dir = Directory.CreateTempSubdirectory("mohud-rules-");
        try
        {
            string user = Path.Combine(dir.FullName, "unit_count_rules.ini");
            string template = Path.Combine(dir.FullName, "unit_count_rules.default.ini");
            const string header = "[meta]\nversion=1\n[units]\n";
            File.WriteAllText(template, header + "ARCH=exclude_all");
            var warnings = new List<string>();
            var rules = new UnitFilterRules(user, warnings.Add, template);
            Assert.False(File.Exists(user));
            Assert.Equal(UnitCountPolicy.ExcludeAll, rules.GetPolicy("ARCHW"));

            File.WriteAllText(user, header + "ROBO=exclude_all");
            File.SetLastWriteTimeUtc(user, File.GetLastWriteTimeUtc(template));
            rules.ReloadIfChanged();
            Assert.Equal(UnitCountPolicy.Normal, rules.GetPolicy("ARCHW"));
            Assert.Equal(UnitCountPolicy.ExcludeAll, rules.GetPolicy("ROBOW"));
            File.WriteAllText(user, "invalid");
            rules.ReloadIfChanged();
            rules.ReloadIfChanged();
            Assert.Single(warnings);
            Assert.Equal(UnitCountPolicy.ExcludeAll, rules.GetPolicy("ROBOW"));
            var coldStart = new UnitFilterRules(user, defaultIniPath: template);
            Assert.Equal(UnitCountPolicy.ExcludeAll, coldStart.GetPolicy("ARCHW"));

            File.WriteAllText(user, header + "ROBOW=exclude_loaded");
            rules.ReloadIfChanged();
            Assert.Equal(UnitCountPolicy.ExcludeLoaded, rules.GetPolicy("ROBOW"));
            File.Delete(user);
            rules.ReloadIfChanged();
            Assert.Equal(UnitCountPolicy.ExcludeAll, rules.GetPolicy("ARCHW"));
            Assert.Equal(UnitCountPolicy.Normal, rules.GetPolicy("ROBOW"));
            File.Delete(template);
            rules.ReloadIfChanged();
            Assert.Equal(UnitCountPolicy.Normal, rules.GetPolicy("ARCHW"));
            Assert.Equal(UnitCountPolicy.ExcludeLoaded, rules.GetPolicy("DRACOD"));

            warnings.Clear();
            File.WriteAllText(user, "invalid");
            File.WriteAllText(template, "invalid");
            rules.ReloadIfChanged();
            rules.ReloadIfChanged();
            Assert.Equal(2, warnings.Count); // 两份文件各警告一次，不在每次轮询重复刷屏。
            Assert.Equal(UnitCountPolicy.ExcludeLoaded, rules.GetPolicy("DRACOD"));
        }
        finally { dir.Delete(recursive: true); }
    }
}
