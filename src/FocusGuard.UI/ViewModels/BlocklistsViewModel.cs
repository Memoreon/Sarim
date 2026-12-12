using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FocusGuard.Core.Ipc;
using FocusGuard.Core.Models;
using FocusGuard.UI.Services;
using FocusGuard.UI.Views.Dialogs;
using Microsoft.Win32;

namespace FocusGuard.UI.ViewModels;

public sealed record RuleTypeOption(RuleType Type, string Label, string Example);

public sealed record RuleItem(long Id, RuleType Type, string Value, string Kind);

public sealed partial class BlockListItem(BlockList list) : ObservableObject
{
    public BlockList List { get; } = list;
    public long Id => List.Id;
    public string Name => List.Name;
    public bool Enabled => List.Enabled;

    public string Summary
    {
        get
        {
            var web = List.Rules.Count(r => r.Type is not (RuleType.ExecutableName or RuleType.ExecutablePath));
            var apps = List.Rules.Count - web;
            var parts = $"{web} web {(web == 1 ? "rule" : "rules")}, {apps} {(apps == 1 ? "app" : "apps")}";
            return Enabled ? parts : parts + ", paused";
        }
    }

    [ObservableProperty] public partial bool IsLocked { get; set; }
}

public sealed partial class BlocklistsViewModel : ObservableObject
{
    private readonly AppServices _app;

    public BlocklistsViewModel(AppServices app)
    {
        _app = app;
        _app.Data.Changed += (_, _) => Rebuild();
        _app.Monitor.Updated += (_, _) => UpdateLockState();
        NewWebType = WebRuleTypes[0];
    }

    public ObservableCollection<BlockListItem> Lists { get; } = [];
    public ObservableCollection<RuleItem> WebRules { get; } = [];
    public ObservableCollection<RuleItem> AppRules { get; } = [];

    public IReadOnlyList<RuleTypeOption> WebRuleTypes { get; } =
    [
        new(RuleType.Domain, "Whole website", "reddit.com"),
        new(RuleType.UrlPattern, "Page or section", "youtube.com/shorts/*"),
        new(RuleType.UrlKeyword, "Word in the address", "casino"),
        new(RuleType.TitleKeyword, "Word in the page title", "trailer"),
    ];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    [NotifyCanExecuteChangedFor(nameof(RenameListCommand), nameof(DeleteListCommand), nameof(ToggleEnabledCommand),
        nameof(AddWebRuleCommand), nameof(AddAppRuleCommand), nameof(PickRunningAppCommand), nameof(BrowseForAppCommand), nameof(RemoveRuleCommand))]
    public partial BlockListItem? Selected { get; set; }

    [ObservableProperty] public partial bool IsConnected { get; private set; }

    /// <summary>Rename, pause, delete and rule removal are allowed only when no enforcing lock covers the list.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RenameListCommand), nameof(DeleteListCommand), nameof(ToggleEnabledCommand), nameof(RemoveRuleCommand))]
    public partial bool IsSelectedEditable { get; private set; }

    [ObservableProperty] public partial string LockNotice { get; private set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewWebPlaceholder))]
    public partial RuleTypeOption NewWebType { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddWebRuleCommand))]
    public partial string NewWebValue { get; set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddAppRuleCommand))]
    public partial string NewAppValue { get; set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateListCommand))]
    public partial string NewListName { get; set; } = "";

    public bool HasSelection => Selected is not null;
    public string NewWebPlaceholder => $"For example {NewWebType.Example}";
    public bool CanToggleOn => Selected is { Enabled: false };

    partial void OnSelectedChanged(BlockListItem? value)
    {
        RebuildRules();
        UpdateLockState();
    }

    private void Rebuild()
    {
        var selectedId = Selected?.Id;
        Lists.Clear();
        foreach (var list in _app.Data.BlockLists) Lists.Add(new BlockListItem(list));
        Selected = Lists.FirstOrDefault(l => l.Id == selectedId) ?? Lists.FirstOrDefault();
        RebuildRules();
        UpdateLockState();
    }

    private void RebuildRules()
    {
        WebRules.Clear();
        AppRules.Clear();
        if (Selected is null) return;

        foreach (var rule in Selected.List.Rules.OrderBy(r => r.Value, StringComparer.OrdinalIgnoreCase))
        {
            var label = rule.Type switch
            {
                RuleType.Domain => "Website",
                RuleType.UrlPattern => "Page",
                RuleType.UrlKeyword => "Address word",
                RuleType.TitleKeyword => "Title word",
                RuleType.ExecutableName => "App name",
                RuleType.ExecutablePath => "App file",
                _ => rule.Type.ToString(),
            };
            var item = new RuleItem(rule.Id, rule.Type, rule.Value, label);
            (rule.Type is RuleType.ExecutableName or RuleType.ExecutablePath ? AppRules : WebRules).Add(item);
        }
    }

    private void UpdateLockState()
    {
        var status = _app.Monitor.Status;
        IsConnected = status is not null;
        foreach (var item in Lists) item.IsLocked = !status.IsBlockListEditable(item.Id) && status is not null;

        IsSelectedEditable = Selected is not null && status.IsBlockListEditable(Selected.Id);
        LockNotice = Selected is not null && status is not null && !IsSelectedEditable
            ? LockText(status, Selected.Id)
            : "";

        AddWebRuleCommand.NotifyCanExecuteChanged();
        AddAppRuleCommand.NotifyCanExecuteChanged();
        PickRunningAppCommand.NotifyCanExecuteChanged();
        BrowseForAppCommand.NotifyCanExecuteChanged();
        CreateListCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanToggleOn));
    }

    private static string LockText(ServiceStatus status, long listId)
    {
        var covering = status.Locks.Where(l => l.IsEnforcing && (l.BlockListId is null || l.BlockListId == listId))
            .OrderByDescending(l => l.RemainingSeconds ?? double.MaxValue).First();
        var until = covering.Type switch
        {
            LockType.Restart => "until Windows restarts",
            LockType.RandomText when covering.RemainingSeconds is null => "until you type the unlock text",
            _ when covering.RemainingSeconds is { } s => $"for {Core.Time.DurationText.Words(TimeSpan.FromSeconds(s))}",
            _ => "for now",
        };
        return $"This blocklist is locked {until}. You can still add rules, but not remove, pause or delete.";
    }

    private bool CanCreateList() => IsConnected && NewListName.Trim().Length > 0;

    [RelayCommand(CanExecute = nameof(CanCreateList))]
    private async Task CreateListAsync()
    {
        var name = NewListName.Trim();
        BlockList? created = null;
        if (await _app.Feedback.TryAsync(async () => created = await _app.Client.CreateBlockListAsync(name)))
        {
            NewListName = "";
            await _app.RefreshAllAsync();
            Selected = Lists.FirstOrDefault(l => l.Id == created?.Id) ?? Selected;
        }
    }

    private bool CanEditSelected() => Selected is not null && IsSelectedEditable;
    private bool CanAddToSelected() => Selected is not null && IsConnected;

    [RelayCommand(CanExecute = nameof(CanEditSelected))]
    private async Task RenameListAsync()
    {
        if (Selected is not { } list) return;
        var name = await _app.Feedback.PromptAsync("Rename blocklist", "Blocklist name", list.Name, "Rename");
        if (name is null || name == list.Name) return;

        if (await _app.Feedback.TryAsync(() => _app.Client.RenameBlockListAsync(list.Id, name)))
            await _app.RefreshAllAsync();
    }

    [RelayCommand(CanExecute = nameof(CanEditSelected))]
    private async Task DeleteListAsync()
    {
        if (Selected is not { } list) return;
        var ok = await _app.Feedback.ConfirmAsync($"Delete {list.Name}?",
            "Its rules and any schedules that use it are deleted too. This can't be undone.", "Delete blocklist");
        if (!ok) return;

        if (await _app.Feedback.TryAsync(() => _app.Client.DeleteBlockListAsync(list.Id), $"Deleted {list.Name}"))
            await _app.RefreshAllAsync();
    }

    /// <summary>Turning a list on is always allowed; turning it off needs it to be editable.</summary>
    private bool CanToggle() => Selected is not null && IsConnected && (IsSelectedEditable || !Selected.Enabled);

    [RelayCommand(CanExecute = nameof(CanToggle))]
    private async Task ToggleEnabledAsync()
    {
        if (Selected is not { } list) return;
        await _app.Feedback.TryAsync(() => _app.Client.SetBlockListEnabledAsync(list.Id, !list.Enabled));
        await _app.RefreshAllAsync(); // also snaps the switch back if the service refused
    }

    private bool CanAddWebRule() => CanAddToSelected() && NewWebValue.Trim().Length > 0;

    [RelayCommand(CanExecute = nameof(CanAddWebRule))]
    private async Task AddWebRuleAsync()
    {
        if (await AddRuleAsync(NewWebType.Type, NewWebValue.Trim()))
            NewWebValue = "";
    }

    private bool CanAddAppRule() => CanAddToSelected() && NewAppValue.Trim().Length > 0;

    [RelayCommand(CanExecute = nameof(CanAddAppRule))]
    private async Task AddAppRuleAsync()
    {
        var value = NewAppValue.Trim().Trim('"');
        var type = value.Contains('\\') || value.Contains('/') ? RuleType.ExecutablePath : RuleType.ExecutableName;
        if (type == RuleType.ExecutableName && !value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            value += ".exe";
        if (await AddRuleAsync(type, value))
            NewAppValue = "";
    }

    [RelayCommand(CanExecute = nameof(CanAddToSelected))]
    private async Task PickRunningAppAsync()
    {
        var picker = new ProcessPickerWindow { Owner = _app.Feedback.Owner };
        if (picker.ShowDialog() != true || picker.Result is not { } pick) return;
        await AddRuleAsync(pick.Type, pick.Value);
    }

    [RelayCommand(CanExecute = nameof(CanAddToSelected))]
    private async Task BrowseForAppAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose an app to block",
            Filter = "Programs (*.exe)|*.exe",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        };
        if (dialog.ShowDialog(_app.Feedback.Owner) == true)
            await AddRuleAsync(RuleType.ExecutablePath, dialog.FileName);
    }

    [RelayCommand(CanExecute = nameof(CanEditSelected))]
    private async Task RemoveRuleAsync(RuleItem? rule)
    {
        if (rule is null) return;
        if (await _app.Feedback.TryAsync(() => _app.Client.RemoveRuleAsync(rule.Id)))
            await _app.RefreshAllAsync();
    }

    private async Task<bool> AddRuleAsync(RuleType type, string value)
    {
        if (Selected is not { } list) return false;
        if (!await _app.Feedback.TryAsync(() => _app.Client.AddRuleAsync(list.Id, type, value))) return false;
        await _app.RefreshAllAsync();
        return true;
    }
}
