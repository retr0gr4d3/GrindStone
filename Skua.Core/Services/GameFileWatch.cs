using Newtonsoft.Json.Linq;
using Skua.Core.Utils;
using System.Diagnostics;

namespace Skua.Core.Services;

/// <summary>
/// Notices that SwordShine published a new game file after this client loaded its own. Logging in again, or changing
/// server, keeps the loaded file, so a client left open would otherwise run an old game without anyone knowing.
/// </summary>
public sealed class GameFileWatch(HttpClient client)
{
    private const string Root = "https://swordshine.online/";

    private Task<string?> _loaded = Task.FromResult<string?>(null);

    /// <summary>Call when the client starts loading the game: remembers which file is the current one.</summary>
    public void GameLoading() => _loaded = ReadAsync();

    /// <summary>Whether the game file has changed since. False when either one could not be read.</summary>
    public async Task<bool> IsOutdatedAsync()
    {
        string? loaded = await _loaded.ConfigureAwait(false);
        if (loaded is null)
            return false;
        string? current = await ReadAsync().ConfigureAwait(false);
        return current is not null && current != loaded;
    }

    // The name alone is not enough: a new file is sometimes published under the old name.
    private async Task<string?> ReadAsync()
    {
        try
        {
            string version = await ValidatedHttpExtensions.GetStringAsync(client, Root + "api/data/gameversion").ConfigureAwait(false);
            string? file = (string?)JObject.Parse(version)["sFile"];
            if (string.IsNullOrWhiteSpace(file))
                return null;

            using HttpRequestMessage request = new(HttpMethod.Head, Root + "gamefiles/" + file);
            using HttpResponseMessage response = await client.SendAsync(request).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            return $"{file}|{response.Content.Headers.LastModified?.ToUnixTimeSeconds()}";
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"Could not read the game file's version: {ex.Message}");
            return null;
        }
    }
}
