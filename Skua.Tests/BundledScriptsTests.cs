using Skua.Core.Interfaces;
using Skua.Core.Models;
using Skua.Core.Models.Items;
using Skua.Core.Models.Quests;
using Skua.Core.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Xunit;

namespace Skua.Tests;

/// <summary>The scripts that come with GrindStone for Omniscope's generators.</summary>
public class BundledScriptsTests : IDisposable
{
    private const string Merge = "Tools/ForDevelopers/MergeTemplateHelperV3.cs", Quests = "Tools/ForDevelopers/WeeklyReleaseGeneratorV3.cs";

    private readonly string _folder = Path.Combine(TestEnvironment.Root, "bundled-" + Guid.NewGuid().ToString("N"));
    private string Source => Path.Combine(_folder, "app");
    private string Scripts => Path.Combine(_folder, "scripts");
    private string Target => Path.Combine(Scripts, "Tools", "A.cs");

    public BundledScriptsTests()
    {
        Directory.CreateDirectory(Path.Combine(Source, "Tools"));
        Directory.CreateDirectory(Path.GetDirectoryName(Target)!);
    }

    public void Dispose() => Directory.Delete(_folder, true);

    private void Install(string version)
    {
        File.WriteAllText(Path.Combine(Source, "Tools", "A.cs"), version);
        BundledScripts.Install(Source, Scripts, Path.Combine(_folder, "state.json"));
    }

    [Fact]
    public void A_missing_script_is_restored_and_a_new_version_replaces_the_old_one()
    {
        Install("one");
        Assert.Equal("one", File.ReadAllText(Target));

        File.Delete(Target);
        Install("one");
        Assert.Equal("one", File.ReadAllText(Target));

        Install("two");
        Assert.Equal("two", File.ReadAllText(Target));
        Assert.Single(Directory.GetFiles(Scripts, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void A_file_that_was_already_there_is_kept_as_old()
    {
        File.WriteAllText(Target, "from Skua");
        Install("one");

        Assert.Equal("one", File.ReadAllText(Target));
        Assert.Equal("from Skua", File.ReadAllText(Target + ".old"));
    }

    [Fact]
    public void Edits_stay_until_GrindStone_changes_the_script_and_are_kept_then()
    {
        Install("one");
        File.WriteAllText(Target, "my edit");
        Install("one");
        Assert.Equal("my edit", File.ReadAllText(Target));

        Install("two");
        Assert.Equal("two", File.ReadAllText(Target));
        Assert.Equal("my edit", File.ReadAllText(Target + ".old"));

        File.WriteAllText(Target, "second edit");
        Install("three");
        Assert.Equal("my edit", File.ReadAllText(Target + ".old"));
        Assert.Equal("second edit", File.ReadAllText(Target + ".old2"));
    }

    [Fact]
    public void Only_the_generators_are_listed_as_scripts()
        => Assert.Equal([Merge, Quests], LocalScriptCatalog.Read(BundledScripts.SourceFolder).Select(s => s.FilePath).Order());

    [Fact]
    public void They_contact_nothing_but_SwordShine()
    {
        foreach (string file in Directory.GetFiles(BundledScripts.SourceFolder, "*.cs", SearchOption.AllDirectories))
        {
            string text = File.ReadAllText(file);
            Assert.All(Regex.Matches(text, @"https?://[^\s""]+"), link => Assert.StartsWith("https://swordshine.online/", link.Value));
            Assert.DoesNotContain("aq.com", text);
        }
    }

    [Fact]
    public void The_generators_and_the_scripts_they_write_compile()
    {
        BundledScripts.Install();

        object merge = Compile(Merge, File.ReadAllText(Path.Combine(ClientFileSources.SkuaScriptsDIR, Merge)));
        object quests = Compile(Quests, File.ReadAllText(Path.Combine(ClientFileSources.SkuaScriptsDIR, Quests)));
        Assert.NotNull(merge);

        // The quest generator's own output, for a quest without requirements and one with a map item
        List<Quest> list =
        [
            new() { ID = 1, Name = "Talk \"now\"", Slot = 5, Value = 1, Once = true },
            new() { ID = 2, Name = "Find it", Slot = 5, Value = 2 }
        ];
        list[1].Requirements.Add(new ItemBase { ID = 7, Name = "Clue Found", Quantity = 2, Temp = true });
        MethodInfo build = quests.GetType().GetMethod("BuildStory", BindingFlags.Instance | BindingFlags.NonPublic)!;
        ParameterInfo[] parameters = build.GetParameters();
        Array noMonsters = Array.CreateInstance(parameters[3].ParameterType.GetGenericArguments()[0], 0);
        object noKnownItems = Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(parameters[5].ParameterType.GetGenericArguments()))!;
        Dictionary<int, IReadOnlyList<int>> mapItems = new() { [2] = [42] };
        string[] story = (string[])build.Invoke(quests, ["Testmap", "testmap", list, noMonsters, mapItems, noKnownItems, null, null, false, null])!;

        Assert.Contains(story, line => line.Contains("Story.MapItemQuest(2, \"testmap\", 42, 2);"));
        Compile("WIP/Testmap.cs", string.Join("\n", story));
        Compile("WIP/TestMerge.cs", MergeSample);
    }

    // What the merge generator writes; it needs a shop from the game to do it itself
    private const string MergeSample = """
        //cs_include Scripts/CoreBots.cs
        //cs_include Scripts/CoreFarms.cs
        //cs_include Scripts/CoreAdvanced.cs
        using Skua.Core.Interfaces;
        using Skua.Core.Models.Items;
        using Skua.Core.Options;

        public class TestMerge
        {
            private IScriptInterface Bot => IScriptInterface.Instance;
            private CoreBots Core => CoreBots.Instance;
            private static CoreFarms Farm { get => _Farm ??= new CoreFarms(); set => _Farm = value; }
            private static CoreFarms _Farm;
            private static CoreAdvanced Adv { get => _Adv ??= new CoreAdvanced(); set => _Adv = value; }
            private static CoreAdvanced _Adv;
            private static CoreAdvanced sAdv { get => _sAdv ??= new CoreAdvanced(); set => _sAdv = value; }
            private static CoreAdvanced _sAdv;

            public List<IOption> Generic = sAdv.MergeOptions;
            public string[] MultiOptions = { "Generic", "Select" };
            public string OptionsStorage = sAdv.OptionsStorage;

            public void ScriptMain(IScriptInterface Bot)
            {
                Core.BankingBlackList.AddRange(["Fang"]);
                Core.SetOptions();
                BuyAllMerge();
                Core.SetOptions(false);
            }

            public void BuyAllMerge(string? buyOnlyThis = null, mergeOptionsEnum? buyMode = null)
            {
                Adv.StartBuyAllMerge("testmap", 12, findIngredients, buyOnlyThis, buyMode: buyMode);

                void findIngredients()
                {
                    ItemBase req = Adv.externalItem;
                    int quant = Adv.externalQuant;
                    switch (req.Name)
                    {
                        case "Voucher":
                            Farm.Voucher(req.Name, quant);
                            break;
                        case "Fang":
                            Core.EquipClass(ClassType.Solo);
                            Core.FarmingLogger(req.Name, quant);
                            Core.RegisterQuests(1, Core.IsMember ? 2 : 3);
                            Core.HuntMonster("testmap", "Wolf", req.Name, quant, req.Temp);
                            Core.CancelRegisteredQuests();
                            break;
                    }
                }
            }

            public List<IOption> Select = [new Option<bool>("1", "Sword", "Buy it?", false)];
        }
        """;

    private static object Compile(string path, string source)
    {
        IScriptManager manager = TestClient.Instance.Manager;
        manager.SetLoadedScript(Path.Combine(ClientFileSources.SkuaScriptsDIR, path));
        return manager.Compile(source)!;
    }
}
