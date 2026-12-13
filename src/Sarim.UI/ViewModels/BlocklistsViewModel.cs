using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sarim.Core.Desktop;
using Sarim.Core.Ipc;
using Sarim.Core.Models;
using Sarim.UI.Services;
using Sarim.UI.Views.Dialogs;
using Microsoft.Win32;

namespace Sarim.UI.ViewModels;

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
            var parts = L.F("Lists.SummaryJoin", L.Plural("Lists.WebRules", web), L.Plural("Lists.Apps", apps));
            return Enabled ? parts : L.F("Lists.Paused", parts);
        }
    }

    /// <summary>Re-reads <see cref="Summary"/> after a language switch.</summary>
    public void RefreshText() => OnPropertyChanged(nameof(Summary));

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
        WebRuleTypes = BuildWebRuleTypes();
        NewWebType = WebRuleTypes[0];
        LocalizationService.Instance.LanguageChanged += (_, _) => OnLanguageChanged();
    }

    public ObservableCollection<BlockListItem> Lists { get; } = [];
    public ObservableCollection<RuleItem> WebRules { get; } = [];
    public ObservableCollection<RuleItem> AppRules { get; } = [];

    [ObservableProperty] public partial IReadOnlyList<RuleTypeOption> WebRuleTypes { get; private set; }

    private static IReadOnlyList<RuleTypeOption> BuildWebRuleTypes() =>
    [
        new(RuleType.Domain, L.T("Rule.TypeDomain"), "reddit.com"),
        new(RuleType.UrlPattern, L.T("Rule.TypePattern"), "youtube.com/shorts/*"),
        new(RuleType.UrlKeyword, L.T("Rule.TypeKeyword"), "casino"),
        new(RuleType.TitleKeyword, L.T("Rule.TypeTitle"), "trailer"),
    ];

    /// <summary>Labels the view composes are rebuilt in place; selection, typed text and the selected list survive.</summary>
    private void OnLanguageChanged()
    {
        var type = NewWebType?.Type ?? RuleType.Domain; // the ComboBox may clear the selection while its items change
        WebRuleTypes = BuildWebRuleTypes();
        NewWebType = WebRuleTypes.First(t => t.Type == type);
        foreach (var item in Lists) item.RefreshText();
        RebuildRules();
        UpdateLockState();
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(ShowChooseGroup), nameof(IsSelectedLocked))]
    [NotifyCanExecuteChangedFor(nameof(RenameListCommand), nameof(DeleteListCommand), nameof(ToggleEnabledCommand),
        nameof(AddWebRuleCommand), nameof(AddAppRuleCommand), nameof(PickRunningAppCommand), nameof(BrowseForAppCommand), nameof(RemoveRuleCommand))]
    public partial BlockListItem? Selected { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSelectedLocked))]
    public partial bool IsConnected { get; private set; }

    /// <summary>Rename, pause, delete and rule removal are allowed only when no enforcing lock covers the list.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RenameListCommand), nameof(DeleteListCommand), nameof(ToggleEnabledCommand), nameof(RemoveRuleCommand))]
    [NotifyPropertyChangedFor(nameof(IsSelectedLocked))]
    public partial bool IsSelectedEditable { get; private set; }

    /// <summary>The selected group is covered by an enforcing lock (connected, so not merely unreachable).</summary>
    public bool IsSelectedLocked => IsConnected && Selected is not null && !IsSelectedEditable;

    [ObservableProperty] public partial string LockNotice { get; private set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewWebPlaceholder), nameof(AddWebText))]
    public partial RuleTypeOption NewWebType { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddWebRuleCommand))]
    public partial string NewWebValue { get; set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddAppRuleCommand))]
    public partial string NewAppValue { get; set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateListCommand))]
    [NotifyPropertyChangedFor(nameof(NewListNameLooksLikeSite))]
    public partial string NewListName { get; set; } = "";

    /// <summary>A website typed as a group name: the view shows a gentle reminder but still lets it be created.</summary>
    public bool NewListNameLooksLikeSite => GroupNameHint.LooksLikeWebAddress(NewListName);

    public bool HasSelection => Selected is not null;

    /// <summary>No groups yet: the groups pane is hidden and the empty state carries the "create a group" step.</summary>
    public bool HasLists => Lists.Count > 0;

    /// <summary>Groups exist but none is selected (Ctrl+click clears the selection).</summary>
    public bool ShowChooseGroup => HasLists && !HasSelection;
    public string NewWebPlaceholder => L.F("Lists.Example", NewWebType?.Example ?? "");

    /// <summary>"Add domain" for whole websites, plain "Add" for the other rule types.</summary>
    public string AddWebText => L.T(NewWebType?.Type is null or RuleType.Domain ? "Lists.AddDomain" : "Common.Add");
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
        OnPropertyChanged(nameof(HasLists));
        OnPropertyChanged(nameof(ShowChooseGroup));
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
                RuleType.Domain => L.T("Rule.KindDomain"),
                RuleType.UrlPattern => L.T("Rule.KindPattern"),
                RuleType.UrlKeyword => L.T("Rule.KindKeyword"),
                RuleType.TitleKeyword => L.T("Rule.KindTitle"),
                RuleType.ExecutableName => L.T("Rule.KindExeName"),
                RuleType.ExecutablePath => L.T("Rule.KindExePath"),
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
            LockType.Restart => L.T("Lists.LockUntilRestart"),
            LockType.RandomText when covering.RemainingSeconds is null => L.T("Lists.LockUntilText"),
            _ when covering.RemainingSeconds is { } s => L.F("Lists.LockFor", L.Words(TimeSpan.FromSeconds(s))),
            _ => L.T("Lists.LockForNow"),
        };
        return L.F("Lists.LockNotice", until);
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
        var name = await _app.Feedback.PromptAsync(L.T("Lists.RenameTitle"), L.T("Lists.NameLabel"), list.Name, L.T("Common.Rename"));
        if (name is null || name == list.Name) return;

        if (await _app.Feedback.TryAsync(() => _app.Client.RenameBlockListAsync(list.Id, name)))
            await _app.RefreshAllAsync();
    }

    [RelayCommand(CanExecute = nameof(CanEditSelected))]
    private async Task DeleteListAsync()
    {
        if (Selected is not { } list) return;
        var ok = await _app.Feedback.ConfirmDestructiveAsync(L.F("Lists.DeleteTitle", L.Name(list.Name)),
            L.T("Lists.DeleteBody"), L.T("Lists.DeleteConfirm"));
        if (!ok) return;

        if (await _app.Feedback.TryAsync(() => _app.Client.DeleteBlockListAsync(list.Id), L.F("Lists.Deleted", L.Name(list.Name))))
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
            Title = L.T("Lists.BrowseTitle"),
            Filter = L.T("Lists.BrowseFilter"),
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
