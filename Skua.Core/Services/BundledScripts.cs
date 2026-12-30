using Skua.Core.Models;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

namespace Skua.Core.Services;

/// <summary>
/// The few scripts that come with GrindStone: Omniscope's two script generators and the Core files that they and the
/// scripts they write need. They are copied to the user's Scripts folder, where scripts look for their includes.
/// </summary>
public static class BundledScripts
{
    public static string SourceFolder { get; } = Path.Combine(AppContext.BaseDirectory, "Scripts");

    // Only of use to other scripts, so they aren't listed as scripts to run
    private static readonly HashSet<string> _supportFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        "CoreBots.cs", "CoreFarms.cs", "CoreAdvanced.cs", "CoreStory.cs",
        "Tools/ForDevelopers/GeneratorHelpers/DropPacketCollector.cs",
        "Tools/ForDevelopers/GeneratorHelpers/GenerateSupportUtils.cs",
        "Tools/ForDevelopers/GeneratorHelpers/LocationSwfQuestReader.cs",
        "Tools/ForDevelopers/GeneratorHelpers/QuestPacketCollector.cs"
    };

    /// <param name="relativePath">Path within the Scripts folder, with forward slashes.</param>
    public static bool IsSupportFile(string relativePath) => _supportFiles.Contains(relativePath);

    /// <summary>Copies the scripts to the user's Scripts folder; a failure is only logged.</summary>
    public static void Install()
    {
        try
        {
            using Mutex mutex = new(false, ClientFileSources.GlobalName("GrindStoneBundledScripts"));
            bool owned;
            try { owned = mutex.WaitOne(TimeSpan.FromSeconds(10)); }
            catch (AbandonedMutexException) { owned = true; }
            if (!owned)
                return; // another GrindStone process is installing them

            try { Install(SourceFolder, ClientFileSources.SkuaScriptsDIR, Path.Combine(ClientFileSources.SkuaDIR, "BundledScripts.json")); }
            finally { mutex.ReleaseMutex(); }
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"The scripts that come with GrindStone could not be installed: {ex}");
        }
    }

    /// <summary>
    /// Copies each script that is missing, or that changed in GrindStone since it was last copied. A file that isn't
    /// GrindStone's copy (Skua's, or one the user edited) is kept beside the new one as <c>.old</c>.
    /// </summary>
    /// <param name="stateFile">Remembers which version of each script was copied.</param>
    public static void Install(string source, string scripts, string stateFile)
    {
        if (!Directory.Exists(source))
            return;

        Dictionary<string, string> installed = ReadState(stateFile);
        bool changed = false;
        foreach (string file in Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories))
        {
            string name = Path.GetRelativePath(source, file).Replace('\\', '/');
            string target = Path.Combine(scripts, name);
            string hash = Hash(file);
            installed.TryGetValue(name, out string? previous);

            if (File.Exists(target))
            {
                if (previous == hash)
                    continue; // up to date; edits the user made to it stay

                string current = Hash(target);
                if (current != hash && current != previous)
                    File.Move(target, FreeName(target + ".old"));
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            string temporary = target + ".tmp";
            File.Copy(file, temporary, true);
            File.Move(temporary, target, true);
            installed[name] = hash;
            changed = true;
        }

        if (changed)
            File.WriteAllText(stateFile, JsonSerializer.Serialize(installed));
    }

    private static Dictionary<string, string> ReadState(string stateFile)
    {
        try
        {
            if (File.Exists(stateFile))
                return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(stateFile)) ?? new();
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            // Unreadable: treated as never installed, so changed files are kept as .old
        }

        return new();
    }

    private static string Hash(string file) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)));

    private static string FreeName(string path)
    {
        string name = path;
        for (int i = 2; File.Exists(name); i++)
            name = path + i;
        return name;
    }
}
