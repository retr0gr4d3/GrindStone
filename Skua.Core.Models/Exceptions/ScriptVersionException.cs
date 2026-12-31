namespace Skua.Core.Models;

public class ScriptVersionException : ScriptCompileException
{
    public string RequiredVersion { get; }
    public string CurrentVersion { get; }
    public string UpdateUrl { get; }

    public ScriptVersionException(string requiredVersion, string currentVersion, string updateUrl = "https://github.com/retr0gr4d3/GrindStone/releases")
        : base($"This script requires Skua version {requiredVersion} or higher.\nGrindStone {ClientFileSources.AssemblyVersion} runs scripts made for Skua {currentVersion} or lower.", string.Empty)
    {
        RequiredVersion = requiredVersion;
        CurrentVersion = currentVersion;
        UpdateUrl = updateUrl;
    }
}
