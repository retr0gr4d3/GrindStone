using CommunityToolkit.Mvvm.Input;
using Avalonia.Threading;
using Skua.Core.Interfaces;
using Skua.Core.Utils;

namespace Skua.Shared.Avalonia.ViewModels;

public class AboutViewModel : BotControlViewModelBase
{
    private string _markDownContent = "Loading content...";

    public AboutViewModel(IProcessService processService) : base("About")
    {
        _processService = processService;
        _markDownContent = string.Empty;

        Task.Run(async () => await GetAboutContent());

        NavigateCommand = new RelayCommand<string>(NavigateToUrl);
    }

    private readonly IProcessService _processService;

    public string MarkdownDoc
    {
        get => _markDownContent; set => SetProperty(ref _markDownContent, value);
    }

    public IRelayCommand NavigateCommand { get; }

    private void NavigateToUrl(string? url)
    {
        if (string.IsNullOrEmpty(url))
            return;

        try
        {
            if (url.StartsWith("./"))
            {
                _processService.OpenLink($"https://github.com/retr0gr4d3/GrindStone/blob/main/{url.Substring(2)}");
            }
            else
            {
                _processService.OpenLink(url);
            }
        }
        catch
        {
            /* ignored */
        }
    }

    private async Task GetAboutContent()
    {
        MarkdownDoc = @"# GrindStone
The desktop client for SwordShine (swordshine.online), made for its players by a SwordShine developer.

### Key Features
* **Several accounts at once:** Tabs, a grid view and controls for every account together.
* **Automation:** Script and army queues, a Task Scheduler, automatic relogin and a watchdog for stuck scripts.
* **Omniscope:** Shows live game data and writes scripts from it.
* **Discord messages:** For script starts, stops, crashes, relogs and chosen drops.
* **Headless mode:** Less processor and graphics work per account.

### Terms
Using GrindStone on SwordShine is allowed and does not break SwordShine's terms of service. This applies to SwordShine only. The software is provided as is, under the MIT License, without warranty.

Source code and full credits: github.com/retr0gr4d3/GrindStone";
        await Task.CompletedTask;
    }
}
