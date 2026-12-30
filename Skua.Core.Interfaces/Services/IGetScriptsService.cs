using Skua.Core.Models.GitHub;
using Skua.Core.Utils;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;

namespace Skua.Core.Interfaces;

/// <summary>The scripts in the Scripts folder on this computer.</summary>
public interface IGetScriptsService : INotifyPropertyChanged
{
    /// <summary>The scripts found by the last <see cref="RefreshScriptsAsync"/>.</summary>
    RangedObservableCollection<ScriptInfo> Scripts { get; }

    /// <summary>Reads the Scripts folder again.</summary>
    Task RefreshScriptsAsync(CancellationToken token = default);

    /// <summary>Deletes the script's file; throws when it cannot be deleted.</summary>
    Task DeleteScriptAsync(ScriptInfo info);
}
