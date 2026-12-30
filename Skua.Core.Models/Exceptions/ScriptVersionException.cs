namespace Skua.Core.Models;

public class ScriptVersionException : ScriptCompileException
{
    public string RequiredVersion { get; }
    public string CurrentVersion { get; }
    public string UpdateUrl { get; }

    public ScriptVersionException(string requiredVersion, string currentVersion, string updateUrl = "https://github.com/retr0gr4d3/GrindStone/releases")
        : base($"This script requires version {requiredVersion} or higher.\nYour version of GrindStone is {currentVersion}.\nScripts made for Skua ask for a Skua version and do not run in GrindStone.", string.Empty)
    {
        RequiredVersion = requiredVersion;
        CurrentVersion = currentVersion;
        UpdateUrl = updateUrl;
    }
}
