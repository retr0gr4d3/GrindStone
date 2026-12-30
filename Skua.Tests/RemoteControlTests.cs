using Skua.Core.Interfaces;
using Skua.Core.Models;
using Skua.Core.Services;
using System;
using System.Text.Json;
using Xunit;

namespace Skua.Tests;

/// <summary>Remote control has no password, so it only runs for users who turned it on.</summary>
public class RemoteControlTests
{
    [Fact]
    public void It_is_off_until_turned_on()
    {
        RemoteControlService service = new(Stub.Of<ISettingsService>(s => s.Set("GetClient", _ => new ClientSettings())), Stub.Of<IServiceProvider>());
        service.Start();
        Assert.False(service.IsRunning);
    }

    [Fact]
    public void A_saved_choice_is_kept()
        => Assert.True(JsonSerializer.Deserialize<ClientSettings>("{\"RemoteControlServerEnabled\":true}")!.RemoteControlServerEnabled);
}
