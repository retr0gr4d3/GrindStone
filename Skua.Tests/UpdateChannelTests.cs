using System.Runtime.InteropServices;
using Skua.Core.Services;

namespace Skua.Tests;

/// <summary>A client on the wrong channel would replace itself with a build its processor can't run, or never update.</summary>
public class UpdateChannelTests
{
    [Theory]
    [InlineData(true, Architecture.X64, false, "win")] // Clients installed before the ARM64 builds are on these two
    [InlineData(true, Architecture.X64, true, "nightly")]
    [InlineData(true, Architecture.X86, false, "win")]
    [InlineData(true, Architecture.Arm64, false, "win-arm64")]
    [InlineData(true, Architecture.Arm64, true, "nightly-win-arm64")]
    [InlineData(false, Architecture.X64, false, "linux-x64")]
    [InlineData(false, Architecture.X64, true, "nightly-linux-x64")]
    [InlineData(false, Architecture.Arm64, false, "linux-arm64")]
    [InlineData(false, Architecture.Arm64, true, "nightly-linux-arm64")]
    public void Every_kind_of_client_has_its_own_channel(bool windows, Architecture architecture, bool nightly, string expected)
        => Assert.Equal(expected, ClientUpdateService.ChannelFor(windows, architecture, nightly));
}
