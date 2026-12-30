using Newtonsoft.Json;
using System;
using System.IO;

namespace Skua.Core.Models.GitHub;

/// <summary>A script on this computer.</summary>
public class ScriptInfo
{
    private string _name = string.Empty;
    [JsonProperty("name")]
    public string Name
    {
        get => !string.IsNullOrWhiteSpace(_name) && !_name.Equals("null", StringComparison.OrdinalIgnoreCase)
            ? _name
            : !string.IsNullOrWhiteSpace(FileName) && !FileName.Equals("null", StringComparison.OrdinalIgnoreCase)
                ? Path.GetFileNameWithoutExtension(FileName)
                : Path.GetFileNameWithoutExtension(FilePath);
        set => _name = value;
    }

    [JsonProperty("description")]
    public string Description { get; set; } = string.Empty;

    [JsonProperty("tags")]
    public string[] Tags { get; set; } = Array.Empty<string>();

    /// <summary>The path from the Scripts folder, or the whole path of a script outside it.</summary>
    [JsonProperty("path")]
    public string FilePath { get; set; } = string.Empty;

    [JsonProperty("size")]
    public int Size { get; set; }

    [JsonProperty("creationDate")]
    public DateTime? CreationDate { get; set; }

    private string _fileName = string.Empty;
    [JsonProperty("fileName")]
    public string FileName
    {
        get => !string.IsNullOrWhiteSpace(_fileName) && !_fileName.Equals("null", StringComparison.OrdinalIgnoreCase)
            ? _fileName
            : Path.GetFileName(FilePath);
        set => _fileName = value;
    }

    public string LocalFile => Path.GetFullPath(Path.Combine(ClientFileSources.SkuaScriptsDIR, FilePath.Replace('/', Path.DirectorySeparatorChar)));

    public override string ToString() => FileName;
}
