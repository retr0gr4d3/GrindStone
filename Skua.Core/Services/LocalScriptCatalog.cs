using Skua.Core.Models.GitHub;
using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace Skua.Core.Services;

/// <summary>Lists the scripts in a folder on this computer, with the details from the comment at the top of each file.</summary>
public static class LocalScriptCatalog
{
    // The header comment is at the top of the file, so the rest is never read
    private const int HeaderLength = 4096;

    private static readonly Regex _header = new(@"\A\s*/\*(.*?)\*/", RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex _field = new(@"^[ \t*]*(name|description|tags)[ \t]*:[ \t]*(.*?)[ \t]*\r?$", RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // A file is only read again when its size or date changed
    private static readonly ConcurrentDictionary<string, (long Length, DateTime Written, Header Header)> _headers = new(StringComparer.OrdinalIgnoreCase);

    private sealed record Header(string Name, string Description, string[] Tags);

    /// <summary>Every script in <paramref name="folder"/> and its subfolders, without the Core files that come with GrindStone; none when the folder is missing.</summary>
    public static List<ScriptInfo> Read(string folder, CancellationToken token = default)
    {
        List<ScriptInfo> scripts = new();
        if (!Directory.Exists(folder))
            return scripts;

        EnumerationOptions options = new() { RecurseSubdirectories = true, IgnoreInaccessible = true };
        foreach (string path in Directory.EnumerateFiles(folder, "*.cs", options))
        {
            token.ThrowIfCancellationRequested();
            string relativePath = Path.GetRelativePath(folder, path).Replace('\\', '/');
            if (BundledScripts.IsSupportFile(relativePath))
                continue;

            try
            {
                FileInfo file = new(path);
                Header header = ReadHeader(file);
                scripts.Add(new ScriptInfo
                {
                    Name = header.Name,
                    Description = header.Description,
                    Tags = header.Tags,
                    FileName = file.Name,
                    FilePath = relativePath,
                    Size = (int)file.Length,
                    CreationDate = file.CreationTime
                });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Deleted or locked while the folder was listed
            }
        }

        return scripts;
    }

    private static Header ReadHeader(FileInfo file)
    {
        if (_headers.TryGetValue(file.FullName, out var known) && known.Length == file.Length && known.Written == file.LastWriteTimeUtc)
            return known.Header;

        char[] buffer = new char[HeaderLength];
        int read;
        using (FileStream stream = new(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (StreamReader reader = new(stream))
            read = reader.ReadBlock(buffer, 0, buffer.Length);

        Header header = ParseHeader(new string(buffer, 0, read));
        _headers[file.FullName] = (file.Length, file.LastWriteTimeUtc, header);
        return header;
    }

    private static Header ParseHeader(string text)
    {
        string name = string.Empty, description = string.Empty;
        string[] tags = Array.Empty<string>();

        Match comment = _header.Match(text);
        if (comment.Success)
        {
            foreach (Match field in _field.Matches(comment.Groups[1].Value))
            {
                string value = field.Groups[2].Value;
                if (value.Length == 0 || value.Equals("null", StringComparison.OrdinalIgnoreCase))
                    continue;

                switch (field.Groups[1].Value.ToLowerInvariant())
                {
                    case "name":
                        name = value;
                        break;
                    case "description":
                        description = value;
                        break;
                    default:
                        tags = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                        break;
                }
            }
        }

        return new Header(name, description, tags);
    }
}
