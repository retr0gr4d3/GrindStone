using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.DependencyInjection;
using Skua.Core.Interfaces;
using Skua.Core.Models;
using Skua.Core.Models.Skills;
using System.Text.Json;

namespace Skua.Core.Skills;

/// <summary>
/// The class skill sets: the baseline shipped with GrindStone, with the user's own changes on top. Only the changes are
/// saved, so a new GrindStone version brings new baseline sets without touching what the user made.
/// </summary>
public class AdvancedSkillContainer : ObservableRecipient, IAdvancedSkillContainer, IDisposable
{
    private List<AdvancedSkill> _loadedSkills = new();
    private readonly string _baselinePath;
    private readonly string _userSkillsSetsPath;
    private CancellationTokenSource? _saveCts;
    private Task? _saveTask;
    private readonly Func<bool> _useFunctionBasedSkills;
    private bool _skillsLoaded;

    public List<AdvancedSkill> LoadedSkills
    {
        get => _loadedSkills;
        set => SetProperty(ref _loadedSkills, value, true);
    }

    public AdvancedSkillContainer()
        : this(
            Path.Combine(AppContext.BaseDirectory, "AdvancedSkills.json"),
            ClientFileSources.SkuaDIR,
            () => Ioc.Default.GetService<IScriptOption>()?.UseFunctionBasedSkills == true)
    { }

    /// <param name="baselinePath">The skill sets shipped with GrindStone; never written to.</param>
    /// <param name="dataFolder">The folder with the user's changes (UserAdvancedSkills.json).</param>
    /// <param name="useFunctionBasedSkills">Whether the function-based skills option is on: no sets are loaded then.</param>
    public AdvancedSkillContainer(string baselinePath, string dataFolder, Func<bool> useFunctionBasedSkills)
    {
        _useFunctionBasedSkills = useFunctionBasedSkills;
        _baselinePath = baselinePath;
        _userSkillsSetsPath = Path.Combine(dataFolder, "UserAdvancedSkills.json");
        ConvertFullCopy(Path.Combine(dataFolder, "AdvancedSkills.json"));
        LoadSkills();
    }

    // Earlier versions kept a copy of the default sets in the data folder and a full copy of them, with the user's
    // changes, in the user's file. What is the same in both was never changed by the user.
    private void ConvertFullCopy(string oldDefaultsPath)
    {
        try
        {
            if (!File.Exists(oldDefaultsPath))
                return;

            if (File.Exists(_userSkillsSetsPath))
            {
                Dictionary<SkillKey, AdvancedSkill> oldDefaults = ReadSkills(oldDefaultsPath, out _).ToDictionary(KeyOf);
                IEnumerable<AdvancedSkill> changed = ReadSkills(_userSkillsSetsPath, out _)
                    .Where(s => !oldDefaults.TryGetValue(KeyOf(s), out AdvancedSkill? old) || !SameContent(s, old));
                if (oldDefaults.Count > 0)
                    WriteChanges(changed, []);
            }

            File.Move(oldDefaultsPath, Path.ChangeExtension(oldDefaultsPath, ".old.json"), true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Another tab is converting it, or the folder is read-only: the full copy still works as changes
        }
    }

    private readonly record struct SkillKey(string ClassName, ClassUseMode Mode);

    // Scripts look classes up ignoring case, so the sets are matched the same way
    private static SkillKey KeyOf(AdvancedSkill skill) => new(skill.ClassName.ToUpperInvariant(), skill.ClassUseMode);

    private static bool SameContent(AdvancedSkill a, AdvancedSkill b)
        => a.Skills == b.Skills && a.SkillTimeout == b.SkillTimeout && a.SkillUseMode == b.SkillUseMode && a.ResetComboOnTargetChange == b.ResetComboOnTargetChange;

    public void Add(AdvancedSkill skill)
    {
        _loadedSkills.Add(skill);
        Save();
    }

    public void Remove(AdvancedSkill skill)
    {
        _loadedSkills.Remove(skill);
        Save();
    }

    public void TryOverride(AdvancedSkill skill)
    {
        if (!_loadedSkills.Contains(skill))
        {
            _loadedSkills.Add(skill);
            Save();
            return;
        }

        int index = _loadedSkills.IndexOf(skill);
        _loadedSkills[index] = skill;
        Save();
    }

    public async void SyncSkills()
    {
        try
        {
            _saveCts?.Cancel();
            await (_saveTask ?? Task.CompletedTask);
            _saveCts?.Dispose();
            _saveCts = new CancellationTokenSource();

            await Task.Factory.StartNew(() =>
            {
                File.Delete(_userSkillsSetsPath);
                LoadSkills();
            }, _saveCts.Token);
        }
        catch {/* ignored */}
    }

    public void LoadSkills()
    {
        List<AdvancedSkill> loadedSkills = new();

        bool load = !_useFunctionBasedSkills();
        if (load)
        {
            loadedSkills = ReadSkills(_baselinePath, out _);
            List<AdvancedSkill> userSkills = ReadSkills(_userSkillsSetsPath, out List<SkillKey> removed);
            foreach (AdvancedSkill changed in userSkills)
            {
                int index = loadedSkills.FindIndex(s => KeyOf(s) == KeyOf(changed));
                if (index >= 0)
                    loadedSkills[index] = changed;
                else
                    loadedSkills.Add(changed);
            }
            loadedSkills.RemoveAll(s => removed.Contains(KeyOf(s)));
        }

        // Swap in a complete snapshot; consumers holding the old list can finish safely.
        _skillsLoaded = load;
        LoadedSkills = loadedSkills;
    }

    // Every tab reads and saves the same file
    private static string ReadShared(string path) => RetryWhileInUse(() =>
    {
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using StreamReader reader = new(stream);
        return reader.ReadToEnd();
    });

    private static T RetryWhileInUse<T>(Func<T> action)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return action();
            }
            catch (Exception ex) when (attempt < 20 && ex is not FileNotFoundException && (ex is IOException or UnauthorizedAccessException))
            {
                Thread.Sleep(25);
            }
        }
    }

    // One set per class and mode; a mode saved as null is one the user removed from the baseline
    private List<AdvancedSkill> ReadSkills(string path, out List<SkillKey> removed)
    {
        Dictionary<SkillKey, AdvancedSkill> skills = new();
        removed = new();

        try
        {
            if (!File.Exists(path) || JsonSerializer.Deserialize<AdvancedSkillsConfigJson>(ReadShared(path)) is not { } config)
                return new();

            foreach ((string className, Dictionary<string, SkillModeJson?> modes) in config)
            {
                foreach ((string modeName, SkillModeJson? skillMode) in modes)
                {
                    ClassUseMode mode = Enum.Parse<ClassUseMode>(modeName, ignoreCase: true);
                    if (skillMode is null)
                    {
                        removed.Add(new SkillKey(className.ToUpperInvariant(), mode));
                        continue;
                    }

                    AdvancedSkill skill = new(
                        className,
                        ConvertSkillsToString(skillMode.Skills),
                        skillMode.SkillTimeout,
                        mode,
                        skillMode.SkillUseMode == "UseIfAvailable" ? SkillUseMode.UseIfAvailable : SkillUseMode.WaitForCooldown,
                        skillMode.ResetComboOnTargetChange);
                    skills[KeyOf(skill)] = skill;
                }
            }
        }
        catch
        {
            // Never publish a partially parsed skill set.
            removed.Clear();
            return new();
        }

        return skills.Values.ToList();
    }

    private string ConvertSkillsToString(List<AdvancedSkillJson> skills)
    {
        List<string> parts = new();
        foreach (AdvancedSkillJson skill in skills)
        {
            string skillStr = skill.SkillId.ToString();
            if (skill.Rules?.Count > 0)
            {
                skillStr += " " + ConvertRulesToString(skill.Rules, skill.MultiAura, skill.MultiAuraOperator);
            }
            if (skill.SkipOnMatch)
            {
                skillStr += "S";
            }
            parts.Add(skillStr);
        }
        return string.Join(" | ", parts);
    }

    private string ConvertRulesToString(List<SkillRuleJson> rules, bool isMultiAura, string? multiAuraOperator)
    {
        List<string> ruleParts = new();
        List<SkillRuleJson> multiAuraRules = new();
        List<SkillRuleJson> singleAuraRules = new();
        List<SkillRuleJson> otherRules = new();

        foreach (SkillRuleJson rule in rules)
        {
            if (isMultiAura && rule.Type == "MultiAura")
                multiAuraRules.Add(rule);
            else if (!isMultiAura && rule.Type == "Aura")
                singleAuraRules.Add(rule);
            else if (rule.Type is not "MultiAura" and not "Aura" and not "Skip")
                otherRules.Add(rule);
        }

        foreach (SkillRuleJson? rule in otherRules)
        {
            string percentIndicator = (rule.IsPercentage ?? true) ? "%" : "#";
            switch (rule.Type)
            {
                case "Health":
                    ruleParts.Add($"H{(rule.Comparison == "greater" ? ">" : "<")}{rule.Value}{percentIndicator}");
                    break;

                case "Mana":
                    ruleParts.Add($"M{(rule.Comparison == "greater" ? ">" : "<")}{rule.Value}{percentIndicator}");
                    break;

                case "PartyHealth":
                    ruleParts.Add($"PH{(rule.Comparison == "greater" ? ">" : "<")}{rule.Value}{percentIndicator}");
                    break;

                case "Wait":
                    ruleParts.Add($"WW{rule.Timeout}");
                    break;
            }
        }

        if (isMultiAura && multiAuraRules.Count > 0)
        {
            string opChar = "&";
            if (!string.IsNullOrEmpty(multiAuraOperator))
            {
                opChar = multiAuraOperator switch
                {
                    "OR" => ":",
                    _ => "&"
                };
            }

            for (int i = 0; i < multiAuraRules.Count; i++)
            {
                SkillRuleJson rule = multiAuraRules[i];
                string suffix = i < multiAuraRules.Count - 1 ? opChar : "";
                ruleParts.Add($"MA{(rule.Comparison == "greater" ? ">" : "<")}\"{rule.AuraName}\" {rule.Value}{(rule.AuraTarget == "target" ? " TARGET" : "")}{suffix}");
            }
        }
        else if (singleAuraRules.Count > 1)
        {
            for (int i = 0; i < singleAuraRules.Count; i++)
            {
                SkillRuleJson rule = singleAuraRules[i];
                string suffix = i < singleAuraRules.Count - 1 ? "&" : "";
                ruleParts.Add($"MA{(rule.Comparison == "greater" ? ">" : "<")}\"{rule.AuraName}\" {rule.Value}{(rule.AuraTarget == "target" ? " TARGET" : "")}{suffix}");
            }
        }
        else if (singleAuraRules.Count == 1)
        {
            SkillRuleJson rule = singleAuraRules[0];
            ruleParts.Add($"A{(rule.Comparison == "greater" ? ">" : "<")}\"{rule.AuraName}\" {rule.Value}{(rule.AuraTarget == "target" ? " TARGET" : "")}");
        }

        return string.Join(" ", ruleParts);
    }

    public Dictionary<string, List<string>> GetAvailableClassModes()
        => _loadedSkills.GroupBy(s => s.ClassName).ToDictionary(g => g.Key, g => g.Select(s => s.ClassUseMode.ToString()).Distinct().ToList());

    public AdvancedSkill? GetClassModeSkills(string className, string mode)
    {
        return _loadedSkills.FirstOrDefault(s => s.ClassName == className && s.ClassUseMode.ToString() == mode);
    }

    public void ResetSkillsSets()
    {
        SyncSkills();
    }

    public async void Save()
    {
        _saveCts?.Cancel();
        await (_saveTask ?? Task.CompletedTask);
        _saveCts?.Dispose();
        _saveCts = new CancellationTokenSource();

        _saveTask = Task.Factory.StartNew(() =>
        {
            try
            {
                SaveChanges();

                if (!_saveCts.Token.IsCancellationRequested)
                {
                    LoadSkills();
                }
            }
            catch
            {
            }
        }, _saveCts.Token);
    }

    private void SaveChanges()
    {
        List<AdvancedSkill> current = _loadedSkills.ToList();
        Dictionary<SkillKey, AdvancedSkill> baseline = ReadSkills(_baselinePath, out _).ToDictionary(KeyOf);
        List<(string ClassName, ClassUseMode Mode)> removed = new();

        if (_skillsLoaded)
        {
            HashSet<SkillKey> kept = current.Select(KeyOf).ToHashSet();
            removed.AddRange(baseline.Values.Where(s => !kept.Contains(KeyOf(s))).Select(s => (s.ClassName, s.ClassUseMode)));
        }
        else
        {
            // With function-based skills on, the list holds only what was added since: keep the saved changes
            HashSet<SkillKey> added = current.Select(KeyOf).ToHashSet();
            current.InsertRange(0, ReadSkills(_userSkillsSetsPath, out List<SkillKey> alreadyRemoved).Where(s => !added.Contains(KeyOf(s))));
            removed.AddRange(baseline.Values.Where(s => alreadyRemoved.Contains(KeyOf(s)) && !added.Contains(KeyOf(s))).Select(s => (s.ClassName, s.ClassUseMode)));
        }

        WriteChanges(current.Where(s => !baseline.TryGetValue(KeyOf(s), out AdvancedSkill? shipped) || !SameContent(s, shipped)), removed);
    }

    private void WriteChanges(IEnumerable<AdvancedSkill> changed, IEnumerable<(string ClassName, ClassUseMode Mode)> removed)
    {
        AdvancedSkillsConfigJson config = new();
        Dictionary<string, SkillModeJson?> Modes(string className)
            => config.TryGetValue(className, out Dictionary<string, SkillModeJson?>? modes) ? modes : config[className] = new();

        foreach (AdvancedSkill skill in changed)
        {
            Modes(skill.ClassName)[skill.ClassUseMode.ToString()] = new SkillModeJson
            {
                SkillUseMode = skill.SkillUseMode == SkillUseMode.UseIfAvailable ? "UseIfAvailable" : "WaitForCooldown",
                SkillTimeout = skill.SkillTimeout,
                ResetComboOnTargetChange = skill.ResetComboOnTargetChange,
                Skills = AdvancedSkillsParser.ParseSkillString(skill.Skills)
            };
        }

        foreach ((string className, ClassUseMode mode) in removed)
            Modes(className)[mode.ToString()] = null;

        // Written beside the file and moved in, so another tab never reads half of it
        string json = JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        string temporaryFile = $"{_userSkillsSetsPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temporaryFile, json);
            RetryWhileInUse(() => { File.Move(temporaryFile, _userSkillsSetsPath, true); return true; });
        }
        finally
        {
            File.Delete(temporaryFile);
        }
    }

    private bool _disposed = false;

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (_disposed)
        {
            return;
        }

        if (disposing)
        {
            _saveCts?.Cancel();
            try
            {
                _saveTask?.Wait(1000);
            }
            catch { }
            _saveCts?.Dispose();
            _loadedSkills.Clear();
        }

        _disposed = true;
    }

    ~AdvancedSkillContainer()
    {
        Dispose(false);
    }
}