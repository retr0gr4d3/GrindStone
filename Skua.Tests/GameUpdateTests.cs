using System.Net;
using Skua.Core.Interfaces;
using Skua.Core.Services;
using Skua.Core.Utils;

namespace Skua.Tests;

/// <summary>Name colours come from the server, and a client left open says when the game it loaded is old.</summary>
public class GameUpdateTests
{
    private sealed class GameSite : HttpMessageHandler
    {
        public string File = "Game1.swf";
        public DateTimeOffset Published = new(2026, 12, 30, 16, 0, 0, TimeSpan.Zero);
        public bool Broken;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.Method == HttpMethod.Get)
                return Task.FromResult(new HttpResponseMessage { Content = new StringContent(Broken ? "oops" : $$"""{"sFile":"{{File}}","sVersion":"1"}""") });

            Assert.Equal($"https://swordshine.online/gamefiles/{File}", request.RequestUri!.AbsoluteUri);
            HttpResponseMessage head = new(HttpStatusCode.OK) { Content = new ByteArrayContent([]) };
            head.Content.Headers.LastModified = Published;
            return Task.FromResult(head);
        }
    }

    [Theory]
    [InlineData("nothing", false)]
    [InlineData("new name", true)]
    [InlineData("same name", true)]
    [InlineData("unreadable", false)]
    public async Task A_game_published_after_the_client_loaded_is_noticed(string change, bool outdated)
    {
        GameSite site = new();
        GameFileWatch watch = new(new HttpClient(site));
        watch.GameLoading();
        Assert.False(await watch.IsOutdatedAsync());

        if (change == "new name") site.File = "Game2.swf";
        if (change == "same name") site.Published = site.Published.AddHours(5);
        if (change == "unreadable") site.Broken = true;
        Assert.Equal(outdated, await watch.IsOutdatedAsync());

        watch.GameLoading(); // a client opened now has the new file
        Assert.False(await watch.IsOutdatedAsync());
    }

    [Fact]
    public async Task An_unknown_loaded_version_gives_no_warning()
    {
        GameSite site = new() { Broken = true };
        GameFileWatch watch = new(new HttpClient(site));
        watch.GameLoading();
        await watch.IsOutdatedAsync();
        site.Broken = false;
        Assert.False(await watch.IsOutdatedAsync());
    }

    [Theory]
    [InlineData(0x00FF00, 60, 0, 0x00FF00)] // the server's colour goes before the access level's
    [InlineData(0, 60, 0, 0)] // black is a colour too
    [InlineData(null, 60, 0, 0xFECB38)]
    [InlineData(-1, 60, 0, 0xFECB38)]
    [InlineData(-1, 100, 0, 0xBB6DFF)]
    [InlineData(-1, 40, 0, 0x50FF28)]
    [InlineData(-1, 30, 0, 0x00CE91)]
    [InlineData(-1, 1, 5, 0x8CD5FF)]
    [InlineData(-1, 1, -1, 0xFFFFFF)]
    public void A_name_goes_back_to_the_colour_the_game_gives_it(int? fromServer, int accessLevel, int upgradeDays, int expected)
    {
        IFlashUtil flash = Stub.Of<IFlashUtil>(s => s.Set("GetGameObject", args => ((string)args![0]!).Split('.')[^1] switch
        {
            "intColorName" => fromServer ?? args[1],
            "intAccessLevel" => accessLevel,
            "iUpgDays" => upgradeDays,
            _ => throw new ArgumentException((string)args[0]!)
        }));
        Assert.Equal(expected, NameColors.FromServer(flash));
    }
}
