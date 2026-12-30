using System.Reflection;
using Newtonsoft.Json;
using Skua.Core.Interfaces;
using Skua.Core.Models.Quests;
using Skua.Core.Models.Servers;
using Skua.Core.Scripts;

namespace Skua.Tests;

/// <summary>What differs between SwordShine and AQW: one server on its own port, and looser quest JSON.</summary>
public class SwordShineTests
{
    // The answer of https://swordshine.online/api/data/servers on 2026-12-30.
    private const string ServersJson =
        """[{"sName":"SwordShine","sIP":"130.162.189.229","iCount":5,"iLevel":1,"iMax":1000,"bOnline":1,"iChat":2,"bUpg":0,"sLang":"xx","iPort":5589}]""";

    private static List<Server> Servers() => JsonConvert.DeserializeObject<List<Server>>(ServersJson)!;

    private static Server? Pick(string? reloginServer, string? preferred, List<Server> listed)
    {
        IScriptOption options = Stub.Of<IScriptOption>(s => s.Set("ReloginServer", _ => reloginServer));
        IFlashUtil flash = Stub.Of<IFlashUtil>(s => s
            .Set("GetGameObject", args => args![0] is "serialCmd.servers" ? listed : args.Length > 1 ? args[1] : null)
            .Set("GetGameObjectStatic", args => args is { Length: > 1 } ? args[1] : null));
        ScriptServers servers = new(new(() => flash), new(() => Stub.Of<IScriptPlayer>()), new(() => Stub.Of<IScriptWait>()),
            new(() => options), new(() => Stub.Of<IScriptBotStats>()), new(() => Stub.Of<IScriptManager>()), new(() => Stub.Of<ILogService>()));
        typeof(ScriptServers).GetField("_cachedServers", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(servers, listed);
        return (Server?)typeof(ScriptServers).GetMethod("SelectReloginServer", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(servers, [preferred, null]);
    }

    [Fact]
    public void The_server_list_is_read_with_its_own_port()
    {
        Server server = Assert.Single(Servers());
        Assert.Equal(("SwordShine", "130.162.189.229", 5589, true), (server.Name, server.IP, server.Port, server.Online));
    }

    [Theory]
    [InlineData("SwordShine", "SwordShine")]
    [InlineData("Twilly", "Twilly")] // saved while the client was still for AQW
    [InlineData("SwordShine", "Artix")] // an old scheduled job
    public void An_account_always_finds_the_server(string reloginServer, string preferred)
        => Assert.Equal("SwordShine", Pick(reloginServer, preferred, Servers())?.Name);

    [Fact]
    public void A_listed_server_that_is_offline_is_waited_for()
    {
        List<Server> listed = Servers();
        listed[0].Online = false;
        listed.Add(new() { Name = "Second", IP = "127.0.0.1", Port = 5589, Online = true, MaxPlayers = 100 });
        Assert.Null(Pick("SwordShine", "SwordShine", listed));
    }

    private static Dictionary<int, Quest> ReadQuests(string tree)
    {
        IFlashUtil flash = Stub.Of<IFlashUtil>(s => s.Set("Call", _ => "1|" + tree));
        static Lazy<T> Lazily<T>() where T : class => new(() => Stub.Of<T>());
        ScriptQuest quests = new(new(() => flash), Lazily<IScriptWait>(), Lazily<IScriptOption>(), Lazily<IScriptPlayer>(), Lazily<IScriptSend>(), Lazily<IScriptInventory>(),
            Lazily<IScriptTempInv>(), Lazily<IScriptInventoryHelper>(), Lazily<IScriptLite>(), Lazily<IScriptMap>(), Lazily<IScriptDrop>(), Lazily<ILogService>());
        return quests.Quests;
    }

    [Fact]
    public void One_unreadable_quest_does_not_hide_the_others()
        => Assert.Equal([1, 3], ReadQuests("""{"1":{"QuestID":1,"sName":"One"},"2":{"QuestID":"broken"},"3":{"QuestID":3,"sName":"Three"}}""").Keys.Order());

    [Theory]
    [InlineData("[]")]
    [InlineData("{")]
    [InlineData("null")]
    public void An_empty_or_cut_quest_tree_reads_as_no_quests(string tree) => Assert.Empty(ReadQuests(tree));

    [Theory]
    [InlineData("\"S\"", 1)]
    [InlineData("\"C\"", 2)]
    [InlineData("\"R\"", 3)]
    [InlineData("2", 2)]
    [InlineData("\"2\"", 2)]
    public void Reward_types_are_read_as_letters_or_numbers(string type, int expected)
        => Assert.Equal(expected, JsonConvert.DeserializeObject<SimpleReward>($$"""{"iType":{{type}}}""")!.Type);
}
