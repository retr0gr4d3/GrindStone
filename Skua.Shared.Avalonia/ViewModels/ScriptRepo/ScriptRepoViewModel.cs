using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Skua.Core.Interfaces;
using Skua.Core.Interfaces.Services;
using Skua.Core.Messaging;
using Skua.Core.Models;
using Skua.Core.Models.GitHub;
using Skua.Core.Models.Scripts;
using Skua.Core.Utils;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Skua.Shared.Avalonia.ViewModels.ScriptRepo;

public partial class ScriptRepoViewModel : BotControlViewModelBase
{
    public ScriptRepoViewModel(
        IGetScriptsService getScripts,
        IProcessService processService,
        ICustomScriptService customScripts)
        : base("Search Scripts", 969, 500)
    {
        _getScriptsService = getScripts;
        _processService = processService;
        _customScripts = customScripts;
        OpenScriptFolderCommand = new RelayCommand(_processService.OpenVSC);
    }

    private readonly SemaphoreSlim _refreshSemaphore = new(1, 1);
    private volatile bool _isReadingFolder;
    private volatile bool _refreshAgain;

    protected override void OnActivated()
    {
        _getScriptsService.PropertyChanged += GetScriptsService_PropertyChanged;

        if (!IsBusy)
            _ = LoadScripts();
    }

    // Reads the Scripts folder again, so files added or removed since show up, then rebuilds the list
    private async Task LoadScripts()
    {
        _isReadingFolder = true;
        IsLoadingScripts = true;
        try
        {
            await _getScriptsService.RefreshScriptsAsync();
        }
        catch (Exception ex)
        {
            Ioc.Default.GetService<IDialogService>()?.ShowMessageBox($"The Scripts folder could not be read.\r\n{ex.Message}", "Search Scripts Error");
        }
        finally
        {
            _isReadingFolder = false;
        }
        await RefreshScriptsList();
    }

    protected override void OnDeactivated()
    {
        _getScriptsService.PropertyChanged -= GetScriptsService_PropertyChanged;
    }

    // The remote control can read the folder again too, from a worker thread
    private void GetScriptsService_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IGetScriptsService.Scripts) && !_isReadingFolder)
            global::Avalonia.Threading.Dispatcher.UIThread.Post(() => _ = RefreshScriptsList());
    }

    private readonly IGetScriptsService _getScriptsService;
    private readonly IProcessService _processService;
    private readonly ICustomScriptService _customScripts;

    [ObservableProperty]
    private bool _isManagerMode;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ScriptQuantity), nameof(PinnedQuantity))]
    private RangedObservableCollection<ScriptInfoViewModel> _scripts = new();

    [ObservableProperty]
    private RangedObservableCollection<ScriptInfoViewModel> _filteredScripts = new();

    [ObservableProperty]
    private ScriptInfoViewModel? _selectedItem;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private bool _isBusy;

    // True while the folder is read or the list rebuilt, so an empty list shows "Loading" instead of "No scripts found"
    [ObservableProperty]
    private bool _isLoadingScripts;

    [ObservableProperty]
    private string _sortBy = SortByName;

    [ObservableProperty]
    private bool _sortDescending = false;

    [ObservableProperty]
    private string _filterBy = "All";

    // Which part of a script the search looks in (Skua 1.4.5's scopes)
    public List<string> SearchScopes { get; } = new() { "All", "Name", "Tag", "Description", "File" };

    [ObservableProperty]
    private string _searchScope = "All";

    partial void OnSearchScopeChanged(string value) => ApplySearchFilter();

    public List<string> FilterOptions { get; } = new()
    {
        "All", "Pinned", "Custom", "Army", "Classes", "Dailies", "Evil", "Farm", "Good", "Legion", "Nation", "Other", "Rep", "Seasonal", "Story", "Ultras"
    };

    public int ScriptQuantity => _scripts.Count;
    public int PinnedQuantity => _scripts.Count(s => s.IsPinned);
    public bool ShowStartButton => !IsManagerMode;
    public IRelayCommand OpenScriptFolderCommand { get; }

    private const string SortByName = "Name";
    private const string SortByDate = "Date Created";

    private bool IsSortedByDate => SortBy == SortByDate;

    public string SortDirectionText => IsSortedByDate
        ? (SortDescending ? "Newest first" : "Oldest first")
        : (SortDescending ? "Name Z to A" : "Name A to Z");
    public string SortDirectionIcon => IsSortedByDate
        ? "ClockOutline"
        : (SortDescending ? "SortDescending" : "SortAscending");

    // The button's lit state: off for A to Z and Newest, on for their reverses. It alternates on every click, as a
    // ToggleButton does by itself, so the two stay in step through the four orders.
    public bool IsSortReversed => IsSortedByDate ? !SortDescending : SortDescending;

    // A to Z, Z to A, Newest, Oldest, and round again. Each step changes one property, so each sorts once.
    [RelayCommand]
    private void CycleSort()
    {
        if (IsSortedByDate)
        {
            if (SortDescending)
                SortDescending = false;
            else
                SortBy = SortByName;
        }
        else if (SortDescending)
        {
            SortBy = SortByDate;
        }
        else
        {
            SortDescending = true;
        }
    }

    [RelayCommand]
    private void ClearSearch()
    {
        SearchText = string.Empty;
        SearchScope = "All";
        FilterBy = "All";
    }

    private CancellationTokenSource? _searchCts;

    partial void OnIsManagerModeChanged(bool value) => OnPropertyChanged(nameof(ShowStartButton));
    
    partial void OnSearchTextChanged(string value)
    {
        _searchCts?.Cancel();
        _searchCts?.Dispose();
        _searchCts = new CancellationTokenSource();
        CancellationToken token = _searchCts.Token;

        _ = Task.Run(async () =>
        {
            await Task.Delay(100, token);
            if (token.IsCancellationRequested) return;

            List<ScriptInfoViewModel> matches = FindMatches(value, SearchScope);

            if (token.IsCancellationRequested) return;

            await global::Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            {
                FilteredScripts.ReplaceRange(matches);
                if (SelectedItem != null && !matches.Contains(SelectedItem))
                    SelectedItem = null;
            });
        }, token);
    }

    partial void OnSortByChanged(string value)
    {
        OnSortOrderChanged();
    }

    partial void OnSortDescendingChanged(bool value)
    {
        OnSortOrderChanged();
    }

    private void OnSortOrderChanged()
    {
        OnPropertyChanged(nameof(SortDirectionText));
        OnPropertyChanged(nameof(SortDirectionIcon));
        OnPropertyChanged(nameof(IsSortReversed));
        ApplySort();
    }

    partial void OnFilterByChanged(string value)
    {
        _ = RefreshScriptsList();
    }

    private void ApplySort()
    {
        if (_scripts.Count == 0) return;

        List<ScriptInfoViewModel> sorted = _scripts.ToList();
        sorted.Sort(CurrentSortOrder());

        _scripts.ReplaceRange(sorted);
        ApplySearchFilter();
    }

    // The order is read once: a sort can run on a worker while the button is clicked, and a comparer that changes
    // partway through can throw
    private Comparison<ScriptInfoViewModel> CurrentSortOrder()
    {
        bool byDate = IsSortedByDate;
        bool descending = SortDescending;
        return (a, b) => CompareScripts(a, b, byDate, descending);
    }

    private static int CompareScripts(ScriptInfoViewModel a, ScriptInfoViewModel b, bool byDate, bool descending)
    {
        if (a.IsPinned != b.IsPinned)
            return a.IsPinned ? -1 : 1;

        if (byDate)
        {
            // Scripts without a date go last either way; scripts with the same date fall back to the name
            if (a.HasCreationDate != b.HasCreationDate)
                return a.HasCreationDate ? -1 : 1;

            int dateCmp = a.HasCreationDate
                ? a.Info.CreationDate!.Value.ToUniversalTime().CompareTo(b.Info.CreationDate!.Value.ToUniversalTime())
                : 0;
            if (dateCmp != 0)
                return descending ? -dateCmp : dateCmp;

            return string.Compare(a.FileName, b.FileName, StringComparison.OrdinalIgnoreCase);
        }

        int cmp = string.Compare(a.FileName, b.FileName, StringComparison.OrdinalIgnoreCase);
        return descending ? -cmp : cmp;
    }

    [RelayCommand]
    private async Task TogglePin(ScriptInfoViewModel? script = null)
    {
        ScriptInfoViewModel? target = script ?? SelectedItem;
        if (target is null)
            return;

        target.IsPinned = !target.IsPinned;

        ISettingsService? settingsService = Ioc.Default.GetService<ISettingsService>();
        if (settingsService != null)
        {
            StringCollection? pinnedList = settingsService.Get<StringCollection>("UserPinnedScripts")
                                           ?? settingsService.GetShared()?.UserPinnedScripts
                                           ?? new StringCollection();

            string key = target.ScriptKey;
            for (int i = pinnedList.Count - 1; i >= 0; i--)
            {
                if (string.Equals(pinnedList[i]?.Replace('\\', '/').Trim(), key, StringComparison.OrdinalIgnoreCase))
                {
                    pinnedList.RemoveAt(i);
                }
            }

            if (target.IsPinned)
            {
                pinnedList.Add(key);
            }

            settingsService.Set("UserPinnedScripts", pinnedList);
        }

        OnPropertyChanged(nameof(PinnedQuantity));

        if (string.Equals(FilterBy, "Pinned", StringComparison.OrdinalIgnoreCase))
        {
            await RefreshScriptsList();
        }
        else
        {
            ApplySort();
        }
    }

    [RelayCommand]
    private async Task AddCustomFolder()
    {
        IFileDialogService? fileDialog = Ioc.Default.GetService<IFileDialogService>();
        if (fileDialog == null)
            return;

        string? folder = await fileDialog.OpenFolderAsync(ClientFileSources.SkuaScriptsDIR);
        if (!string.IsNullOrEmpty(folder))
        {
            ISettingsService? settings = Ioc.Default.GetService<ISettingsService>();
            settings?.Set("UserCustomScriptsFolder", folder);
            _customScripts.SetCustomFolder(folder);
            FilterBy = "Custom";
            await RefreshScriptsList();
        }
    }

    [RelayCommand]
    private async Task ClearCustomFolder()
    {
        ISettingsService? settings = Ioc.Default.GetService<ISettingsService>();
        settings?.Set("UserCustomScriptsFolder", string.Empty);
        _customScripts.SetCustomFolder(string.Empty);
        await RefreshScriptsList();
    }

    [RelayCommand]
    private async Task LoadLocalScript()
    {
        IFileDialogService? fileDialog = Ioc.Default.GetService<IFileDialogService>();
        if (fileDialog == null)
            return;

        string? path = fileDialog.OpenFile(ClientFileSources.SkuaScriptsDIR, "Skua Scripts (*.cs)|*.cs");
        if (!string.IsNullOrEmpty(path))
        {
            ISettingsService? settings = Ioc.Default.GetService<ISettingsService>();
            if (settings != null)
            {
                StringCollection? list = settings.Get<StringCollection>("UserCustomScriptsList") ?? settings.GetShared()?.UserCustomScriptsList ?? new StringCollection();
                if (!list.Contains(path))
                {
                    list.Add(path);
                    settings.Set("UserCustomScriptsList", list);
                    _customScripts.AddCustomFile(path);
                    FilterBy = "Custom";
                    await RefreshScriptsList();
                }
            }

            StrongReferenceMessenger.Default.Send<LoadScriptMessage, int>(new(path), (int)MessageChannels.ScriptStatus);
        }
    }

    [RelayCommand]
    private void OpenScript(ScriptInfoViewModel? script = null)
    {
        ScriptInfoViewModel? target = script ?? SelectedItem;
        if (target is null)
            return;

        _processService.OpenVSC(target.LocalFile);
    }

    [RelayCommand]
    private Task RefreshScripts() => LoadScripts();

    private async Task RefreshScriptsList()
    {
        if (!await _refreshSemaphore.WaitAsync(0))
        {
            // The rebuild in progress may have started from the old list or category
            _refreshAgain = true;
            return;
        }
        _refreshAgain = false;

        IsLoadingScripts = true;
        try
        {
            string sortBy = SortBy;
            bool sortDescending = SortDescending;
            Comparison<ScriptInfoViewModel> sortOrder = CurrentSortOrder();

            List<ScriptInfoViewModel> scriptViewModels = await Task.Run(() =>
            {
                ISettingsService? settingsService = Ioc.Default.GetService<ISettingsService>();
                settingsService?.ReloadSettings();

                StringCollection? pinnedList = settingsService?.Get<StringCollection>("UserPinnedScripts")
                                               ?? settingsService?.GetShared()?.UserPinnedScripts;
                HashSet<string> pinnedSet = new(
                    pinnedList?.Cast<string>().Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Replace('\\', '/').Trim()) ?? Enumerable.Empty<string>(),
                    StringComparer.OrdinalIgnoreCase
                );

                List<ScriptInfoViewModel> viewModels = new();
                string filter = FilterBy;
                bool isAllFilter = string.Equals(filter, "All", StringComparison.OrdinalIgnoreCase);
                bool isPinnedFilter = string.Equals(filter, "Pinned", StringComparison.OrdinalIgnoreCase);
                bool isCustomFilter = string.Equals(filter, "Custom", StringComparison.OrdinalIgnoreCase);

                // 1. The Scripts folder (not when only custom scripts are asked for)
                if (!isCustomFilter)
                {
                    foreach (ScriptInfo script in _getScriptsService.Scripts.ToList())
                    {
                        string scriptKey = script.FilePath.Replace('\\', '/').Trim();
                        bool isPinned = pinnedSet.Contains(scriptKey) || pinnedSet.Contains(script.LocalFile.Replace('\\', '/').Trim());

                        if (isPinnedFilter)
                        {
                            if (!isPinned) continue;
                        }
                        else if (!isAllFilter)
                        {
                            bool matches = false;
                            string[] parts = script.FilePath.Split('/', '\\');
                            for (int i = 0; i < parts.Length; i++)
                            {
                                if (parts[i].StartsWith(filter, StringComparison.OrdinalIgnoreCase))
                                {
                                    matches = true;
                                    break;
                                }
                            }
                            if (!matches) continue;
                        }

                        viewModels.Add(new ScriptInfoViewModel(script, isPinned: isPinned));
                    }
                }

                // 2. Custom Folders and Custom Scripts (shown when FilterBy is "All", "Custom", or "Pinned")
                if (isAllFilter || isCustomFilter || isPinnedFilter)
                {
                    try
                    {
                        string? localFolder = settingsService?.Get<string>("UserCustomScriptsFolder");
                        if (string.IsNullOrWhiteSpace(localFolder))
                            localFolder = settingsService?.GetShared()?.UserCustomScriptsFolder;
                        if (string.IsNullOrWhiteSpace(localFolder))
                            localFolder = settingsService?.GetClient()?.UserCustomScriptsFolder;
                        if (string.IsNullOrWhiteSpace(localFolder))
                            localFolder = settingsService?.GetManager()?.UserCustomScriptsFolder;
                        if (string.IsNullOrWhiteSpace(localFolder) && _customScripts != null)
                        {
                            var roots = _customScripts.GetSearchRoots();
                            if (roots != null && roots.Count > 0)
                                localFolder = roots[0];
                        }

                        // A custom folder or file can also be in the Scripts folder
                        HashSet<string> seenPaths = new(viewModels.Select(v => v.LocalFile), StringComparer.OrdinalIgnoreCase);

                        if (!string.IsNullOrEmpty(localFolder) && Directory.Exists(localFolder))
                        {
                            foreach (string filePath in Directory.EnumerateFiles(localFolder, "*.cs", SearchOption.AllDirectories))
                            {
                                if (!seenPaths.Add(Path.GetFullPath(filePath))) continue;

                                string customKey = Path.GetFullPath(filePath).Replace('\\', '/').Trim();
                                bool isPinned = pinnedSet.Contains(customKey);
                                if (isPinnedFilter && !isPinned) continue;

                                FileInfo file = new(filePath);
                                ScriptInfo info = new()
                                {
                                    Name = Path.GetFileNameWithoutExtension(file.Name),
                                    FileName = file.Name,
                                    FilePath = file.FullName,
                                    Description = "Local Custom Script",
                                    Tags = new[] { "Local" },
                                    CreationDate = file.CreationTime,
                                    Size = (int)file.Length
                                };
                                viewModels.Add(new ScriptInfoViewModel(info, file.FullName, isCustom: true, isPinned: isPinned));
                            }
                        }

                        StringCollection? scriptList = settingsService?.Get<StringCollection>("UserCustomScriptsList");
                        if (scriptList == null || scriptList.Count == 0)
                            scriptList = settingsService?.GetShared()?.UserCustomScriptsList;
                        if (scriptList == null || scriptList.Count == 0)
                            scriptList = settingsService?.GetClient()?.UserCustomScriptsList;
                        if (scriptList == null || scriptList.Count == 0)
                            scriptList = settingsService?.GetManager()?.UserCustomScriptsList;

                        if (scriptList != null && scriptList.Count > 0)
                        {
                            foreach (string? filePath in scriptList)
                            {
                                if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) continue;
                                if (!seenPaths.Add(Path.GetFullPath(filePath))) continue;

                                string singleKey = filePath.Replace('\\', '/').Trim();
                                bool isPinned = pinnedSet.Contains(singleKey);
                                if (isPinnedFilter && !isPinned) continue;

                                FileInfo file = new(filePath);
                                ScriptInfo info = new()
                                {
                                    Name = Path.GetFileNameWithoutExtension(file.Name),
                                    FileName = file.Name,
                                    FilePath = file.FullName,
                                    Description = "Local Single Script",
                                    Tags = new[] { "Local", "Single" },
                                    CreationDate = file.CreationTime,
                                    Size = (int)file.Length
                                };
                                viewModels.Add(new ScriptInfoViewModel(info, filePath, isCustom: true, isPinned: isPinned));
                            }
                        }
                    }
                    catch { }
                }

                // 3. Fast in-place sorting
                viewModels.Sort(sortOrder);

                return viewModels;
            });

            // Clicked during the rebuild: that click's own sort ran on the old list, so this one has to catch up
            if (sortBy != SortBy || sortDescending != SortDescending)
                scriptViewModels.Sort(CurrentSortOrder());

            _scripts.ReplaceRange(scriptViewModels);

            ApplySearchFilter();
            OnPropertyChanged(nameof(Scripts));
            OnPropertyChanged(nameof(ScriptQuantity));
            OnPropertyChanged(nameof(PinnedQuantity));
        }
        finally
        {
            IsLoadingScripts = false;
            _refreshSemaphore.Release();
        }

        if (_refreshAgain)
            await RefreshScriptsList();
    }

    [RelayCommand]
    private async Task Delete(ScriptInfoViewModel? script = null)
    {
        ScriptInfoViewModel? target = script ?? SelectedItem;
        IDialogService? dialogService = Ioc.Default.GetService<IDialogService>();
        if (target is null || dialogService is null)
            return;

        IsBusy = true;
        try
        {
            bool isSingle = target.Info.Tags.Contains("Single") && target.IsCustom;
            string? answer = isSingle
                ? dialogService.ShowMessageBox(
                    $"Do you want to permanently delete {target.FileName} from your computer, or just remove it from the Custom Scripts list?",
                    "Remove Custom Script", "Cancel", "Remove from List", "Delete File")?.Text
                : dialogService.ShowMessageBox(
                    $"This script is in {(target.IsCustom ? "your Custom Scripts folder" : "the Scripts folder")}.\r\nDo you want to permanently delete {target.FileName} from your computer?",
                    "Delete Script", "No", "Yes")?.Text;

            if (answer is not ("Yes" or "Delete File" or "Remove from List"))
                return;

            if (answer != "Remove from List")
                await _getScriptsService.DeleteScriptAsync(target.Info);

            if (isSingle)
            {
                ISettingsService? settings = Ioc.Default.GetService<ISettingsService>();
                StringCollection? list = settings?.Get<StringCollection>("UserCustomScriptsList");
                if (list != null && list.Contains(target.Info.FilePath))
                {
                    list.Remove(target.Info.FilePath);
                    settings?.Set("UserCustomScriptsList", list);
                }
            }

            await LoadScripts();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            dialogService.ShowMessageBox($"{target.FileName} could not be deleted.\r\n{ex.Message}", "Delete Script");
        }
        finally
        {
            IsBusy = false;
        }
    }

    // Matches in rank order. OrderBy is stable, so within a rank the list keeps its order: pinned first, then the
    // chosen sort.
    private List<ScriptInfoViewModel> FindMatches(string? text, string scope)
    {
        string query = (text ?? string.Empty).Trim();
        if (query.Length == 0)
            return _scripts.ToList();

        return _scripts.Select(s => (Script: s, Rank: s.SearchRank(query, scope)))
            .Where(m => m.Rank.HasValue)
            .OrderBy(m => m.Rank)
            .Select(m => m.Script)
            .ToList();
    }

    private void ApplySearchFilter()
    {
        List<ScriptInfoViewModel> matches = FindMatches(SearchText, SearchScope);

        FilteredScripts.ReplaceRange(matches);

        if (SelectedItem is not null && !matches.Contains(SelectedItem))
            SelectedItem = null;
    }
}
