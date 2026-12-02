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
}
