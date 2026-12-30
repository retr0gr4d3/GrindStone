using CommunityToolkit.Mvvm.ComponentModel;
using Skua.Core.Interfaces;
using Skua.Core.Models;
using Skua.Core.Models.GitHub;
using Skua.Core.Utils;

namespace Skua.Core.Services;

/// <summary>The scripts in the Scripts folder. Nothing is downloaded: the folder holds what the user puts there.</summary>
public partial class GetScriptsService : ObservableObject, IGetScriptsService
{
    private readonly SemaphoreSlim _loading = new(1, 1);

    [ObservableProperty]
    private RangedObservableCollection<ScriptInfo> _scripts = new();

    public async Task RefreshScriptsAsync(CancellationToken token = default)
    {
        await _loading.WaitAsync(token).ConfigureAwait(false);
        try
        {
            List<ScriptInfo> scripts = await Task.Run(() => LocalScriptCatalog.Read(ClientFileSources.SkuaScriptsDIR, token), token).ConfigureAwait(false);
            _scripts.ReplaceRange(scripts);
        }
        finally
        {
            _loading.Release();
        }

        OnPropertyChanged(nameof(Scripts));
    }

    public Task DeleteScriptAsync(ScriptInfo info) => Task.Run(() => File.Delete(info.LocalFile));
}
