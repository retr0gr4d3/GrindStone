using Skua.Core.Models.Skills;
using Skua.Core.Skills;
using System.IO;
using System.Linq;
using System.Threading;
using Xunit;

namespace Skua.Tests;

/// <summary>The skill sets shipped with GrindStone, and the user's own on top of them.</summary>
public class SkillSetTests : IDisposable
{
    private const string Mage = """ "Mage": { "Base": { "skillUseMode": "WaitForCooldown", "skillTimeout": 100, "skills": [ { "skillId": 1 }, { "skillId": 2 } ] } } """;
    private const string NewMage = """ "Mage": { "Base": { "skillUseMode": "WaitForCooldown", "skillTimeout": 100, "skills": [ { "skillId": 4 } ] } } """;
    private const string Rogue = """ "Rogue": { "Solo": { "skillUseMode": "WaitForCooldown", "skillTimeout": 100, "skills": [ { "skillId": 3 } ] } } """;

    private readonly string _folder = Path.Combine(TestEnvironment.Root, "skills-" + Guid.NewGuid().ToString("N"));
    private readonly string _baseline;
    private string UserFile => Path.Combine(_folder, "UserAdvancedSkills.json");

    public SkillSetTests()
    {
        Directory.CreateDirectory(_folder);
        _baseline = Path.Combine(_folder, "shipped.json");
        Ship(Mage, Rogue);
    }

    public void Dispose() => Directory.Delete(_folder, true);

    private void Ship(params string[] classes) => File.WriteAllText(_baseline, $"{{{string.Join(",", classes)}}}");

    private AdvancedSkillContainer Open(bool functionBased = false) => new(_baseline, _folder, () => functionBased);

    private static string? Skills(AdvancedSkillContainer sets, string className, string mode) => sets.GetClassModeSkills(className, mode)?.Skills;

    // Changes are saved in the background
    private void Change(Action<AdvancedSkillContainer> change, Func<AdvancedSkillContainer, bool> saved)
    {
        using AdvancedSkillContainer sets = Open();
        change(sets);
        Assert.True(SpinWait.SpinUntil(() => { using AdvancedSkillContainer other = Open(); return saved(other); }, 10_000));
    }

    [Fact]
    public void Every_shipped_class_has_usable_skills()
    {
        string shipped = Path.Combine(AppContext.BaseDirectory, "AdvancedSkills.json");
        using AdvancedSkillContainer sets = new(shipped, _folder, () => false);

        Assert.True(sets.GetAvailableClassModes().Count >= 269, $"{sets.GetAvailableClassModes().Count} classes");
        Assert.All(sets.LoadedSkills, s => Assert.NotEmpty(s.Skills));
        Assert.False(File.Exists(UserFile));
    }

    [Fact]
    public void An_own_set_stays_when_the_shipped_sets_change()
    {
        Change(s => s.TryOverride(new AdvancedSkill("Rogue", "1 | 2", 50, ClassUseMode.Solo, SkillUseMode.UseIfAvailable)), s => Skills(s, "Rogue", "Solo") == "1 | 2");
        Assert.DoesNotContain("Mage", File.ReadAllText(UserFile));

        Ship(NewMage, Rogue);
        using AdvancedSkillContainer sets = Open();
        Assert.Equal("4", Skills(sets, "Mage", "Base"));
        Assert.Equal("1 | 2", Skills(sets, "Rogue", "Solo"));
        Assert.Equal(2, sets.LoadedSkills.Count);
    }

    [Fact]
    public void A_set_for_another_class_is_added()
    {
        Change(s => s.Add(new AdvancedSkill("SwordShine Class", "2 | 3", 100, ClassUseMode.Farm, SkillUseMode.WaitForCooldown)), s => Skills(s, "SwordShine Class", "Farm") == "2 | 3");

        using AdvancedSkillContainer sets = Open();
        Assert.Equal(3, sets.LoadedSkills.Count);
    }

    [Fact]
    public void A_removed_shipped_set_stays_removed_until_the_reset()
    {
        Change(s => s.Remove(s.GetClassModeSkills("Mage", "Base")!), s => Skills(s, "Mage", "Base") is null);
        Change(s => s.ResetSkillsSets(), s => Skills(s, "Mage", "Base") == "1 | 2");
        Assert.False(File.Exists(UserFile));
    }

    [Fact]
    public void A_full_copy_from_an_earlier_version_keeps_only_the_users_changes()
    {
        File.WriteAllText(Path.Combine(_folder, "AdvancedSkills.json"), $"{{{Mage},{Rogue}}}");
        File.WriteAllText(UserFile, $"{{{Mage},{Rogue.Replace("3", "5")}}}");
        Ship(NewMage, Rogue);

        using AdvancedSkillContainer sets = Open();

        Assert.Equal("4", Skills(sets, "Mage", "Base"));
        Assert.Equal("5", Skills(sets, "Rogue", "Solo"));
        Assert.False(File.Exists(Path.Combine(_folder, "AdvancedSkills.json")));
    }

    [Fact]
    public void Adding_a_set_with_function_based_skills_on_keeps_the_saved_changes()
    {
        File.WriteAllText(UserFile, $"{{{Rogue.Replace("3", "5")}, \"Mage\": {{ \"Base\": null }}}}");
        using (AdvancedSkillContainer sets = Open(functionBased: true))
        {
            Assert.Empty(sets.LoadedSkills);
            sets.Add(new AdvancedSkill("Bard", "1", 100, ClassUseMode.Base, SkillUseMode.WaitForCooldown));
            Assert.True(SpinWait.SpinUntil(() => { using AdvancedSkillContainer other = Open(); return Skills(other, "Bard", "Base") == "1"; }, 10_000));
        }

        using AdvancedSkillContainer saved = Open();
        Assert.Equal("5", Skills(saved, "Rogue", "Solo"));
        Assert.Equal("1", Skills(saved, "Bard", "Base"));
        Assert.Null(Skills(saved, "Mage", "Base"));
    }

    [Fact]
    public void A_damaged_user_file_leaves_the_shipped_sets()
    {
        File.WriteAllText(UserFile, "{ \"Mage\": {");
        using AdvancedSkillContainer sets = Open();
        Assert.Equal(2, sets.LoadedSkills.Count);
    }
}
