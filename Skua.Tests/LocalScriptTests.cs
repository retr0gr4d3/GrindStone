using Skua.App.Avalonia.Services;
using Skua.Core.Models;
using Skua.Core.Models.GitHub;
using Skua.Core.Scripts;
using Skua.Core.Services;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Xunit;

namespace Skua.Tests;

/// <summary>Scripts come from the folders on this computer only.</summary>
public class LocalScriptTests : IDisposable
{
    private readonly string _folder = Path.Combine(TestEnvironment.Root, "scripts-" + Guid.NewGuid().ToString("N"));

    public LocalScriptTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, true);

    private void Write(string path, string text)
    {
        string file = Path.Combine(_folder, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }

    [Fact]
    public void Scripts_are_listed_with_the_details_from_their_header()
    {
        Write("Farm/Gold.cs", "/*\r\nname: Gold Farm\r\ndescription: Farms gold: fast\r\ntags: gold, farm,,\r\n*/\r\nusing System;");

        ScriptInfo script = Assert.Single(LocalScriptCatalog.Read(_folder));

        Assert.Equal("Gold Farm", script.Name);
        Assert.Equal("Farms gold: fast", script.Description);
        Assert.Equal(["gold", "farm"], script.Tags);
        Assert.Equal("Farm/Gold.cs", script.FilePath);
    }

    [Theory]
    [InlineData("/*\nname: null\ndescription: null\ntags: null\n*/")]
    [InlineData("using System; /*\nname: Not a header\n*/")]
    [InlineData("/* name: never closed")]
    [InlineData("")]
    public void A_script_without_details_is_named_after_its_file(string text)
    {
        Write("Mine.cs", text);

        ScriptInfo script = Assert.Single(LocalScriptCatalog.Read(_folder));

        Assert.Equal("Mine", script.Name);
        Assert.Empty(script.Description);
        Assert.Empty(script.Tags);
    }

    [Fact]
    public void An_edited_or_deleted_script_shows_at_the_next_read()
    {
        Write("A.cs", "/*\nname: Old\n*/");
        Assert.Equal("Old", Assert.Single(LocalScriptCatalog.Read(_folder)).Name);

        Write("A.cs", "/*\nname: Renamed\n*/");
        Assert.Equal("Renamed", Assert.Single(LocalScriptCatalog.Read(_folder)).Name);

        File.Delete(Path.Combine(_folder, "A.cs"));
        Assert.Empty(LocalScriptCatalog.Read(_folder));
        Assert.Empty(LocalScriptCatalog.Read(Path.Combine(_folder, "missing")));
    }

    [Fact]
    public async Task The_service_lists_and_deletes_scripts_in_the_Scripts_folder()
    {
        string name = "Local" + Guid.NewGuid().ToString("N");
        string file = Path.Combine(ClientFileSources.SkuaScriptsDIR, name + ".cs");
        Directory.CreateDirectory(ClientFileSources.SkuaScriptsDIR);
        File.WriteAllText(file, "// test");
        GetScriptsService service = new();

        await service.RefreshScriptsAsync();
        ScriptInfo script = Assert.Single(service.Scripts, s => s.Name == name);
        Assert.Equal(file, script.LocalFile);

        await service.DeleteScriptAsync(script);
        await service.RefreshScriptsAsync();
        Assert.False(File.Exists(file));
        Assert.DoesNotContain(service.Scripts, s => s.Name == name);
    }

    [Fact]
    public void The_title_shows_the_version_that_was_built()
        => Assert.Equal(AppTitle.Name, $"GrindStone {typeof(AppTitle).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0]}");

    [Theory]
    [InlineData("1.0.0.0", true)]
    [InlineData("1.4.4.4", true)]
    [InlineData("1.4.5.0", true)]
    [InlineData("1.4.5.1", false)]
    public void Scripts_for_Skua_up_to_1_4_5_0_pass_the_version_check(string required, bool accepted)
    {
        object manager = RuntimeHelpers.GetUninitializedObject(typeof(ScriptManager));
        MethodInfo check = typeof(ScriptManager).GetMethod("CheckScriptVersionRequirement", BindingFlags.Instance | BindingFlags.NonPublic)!;

        Exception? error = Record.Exception(() => check.Invoke(manager, [$"/*\nname: A\nversion: {required}\n*/"]));

        Assert.Equal(accepted, error is null);
        if (!accepted)
            Assert.IsType<ScriptVersionException>(error!.InnerException);
    }
}
