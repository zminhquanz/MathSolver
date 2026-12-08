using MathSolver.Controls;
using MathSolver.Services;
using System.Globalization;

namespace MathSolver.Views;

public partial class PlayerProfilesPage : ContentPage
{
    private readonly bool _startup;
    private bool _busy;
    private bool _finishStartup;
    private Player? _renaming;
    private IDispatcherTimer? _usageTimer;
    private Guid _overviewPlayer;
    private long _previousUsage;

    public PlayerProfilesPage() : this(false) { }

    internal PlayerProfilesPage(bool startup)
    {
        _startup = startup;
        InitializeComponent();
        if (!startup)
            ProfilePageHeader.Attach(this, PlayerBadgeIconPaths.Player, "PlayerProgress.Title", "PlayerProgress.MenuHint");
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!_startup)
        {
            if (_usageTimer is null)
            {
                _usageTimer = Dispatcher.CreateTimer();
                _usageTimer.Interval = TimeSpan.FromSeconds(1);
                _usageTimer.Tick += (_, _) => UpdateUsageLabel();
            }
            _usageTimer.Start();
        }
        await RunAsync(RefreshAsync);
    }

    protected override void OnDisappearing()
    {
        _usageTimer?.Stop();
        base.OnDisappearing();
    }

    private async Task RefreshAsync()
    {
        PlayerSelection selection = await PlayerSession.Store.GetPlayersAsync();
        PlayerSession.Active = selection.Active;
        if (_startup && selection.Active is not null)
        {
            _finishStartup = true;
            return;
        }

        if (selection.Active is not { } active)
        {
            ShowNameForm();
            return;
        }

        PlayerProgress progress = await PlayerSession.Store.GetProgressAsync(active.Id);
        _previousUsage = await PlayerSession.Store.GetPriorUsageAsync(active.Id, PlayerSession.Usage.RunId);
        _overviewPlayer = active.Id;
        AchievementTotal.Text = Format("Count", progress.Badges.Count(badge => badge.UnlockedAt is not null), progress.Badges.Count);
        NameCard.IsVisible = false;
        ActiveName.Text = active.Name;
        DeletePlayer.IsVisible = selection.Players.Count > 1;
        OtherPlayers.Clear();
        foreach (Player player in selection.Players.Where(player => player.Id != active.Id))
        {
            var button = new Button
            {
                Text = Format("SwitchTo", player.Name),
                Style = (Style)Resources["PlayerAction"]
            };
            button.Clicked += async (_, _) => await RunAsync(async () =>
            {
                await PlayerSession.Store.SelectPlayerAsync(player.Id);
                await RefreshAsync();
            });
            OtherPlayers.Add(button);
        }

        Dashboard.IsVisible = true;
        UpdateUsageLabel();
    }

    private void UpdateUsageLabel()
    {
        if (!Dashboard.IsVisible) return;

        TimeSpan elapsed = TimeSpan.FromMilliseconds(_previousUsage) + PlayerSession.Usage.Elapsed(_overviewPlayer);
        UsageTotal.Text = elapsed.TotalHours >= 1
            ? Format("UsageHours", (long)elapsed.TotalHours, elapsed.Minutes)
            : elapsed.TotalMinutes >= 1
                ? Format("UsageMinutes", elapsed.Minutes, elapsed.Seconds)
                : Format("UsageSeconds", elapsed.Seconds);
    }

    private void OnAddPlayer(object? sender, EventArgs e) => ShowNameForm();

    private void OnRenamePlayer(object? sender, EventArgs e) => ShowNameForm(PlayerSession.Active);

    private void ShowNameForm(Player? player = null)
    {
        _renaming = player;
        NameHeading.Text = Text(player is not null ? "Rename" : _startup ? "Welcome" : "NewPlayer");
        NameHint.IsVisible = _startup;
        NameEntry.Text = player?.Name ?? "";
        NameError.IsVisible = false;
        CancelName.IsVisible = !_startup;
        SaveName.Text = Text(player is not null ? "SaveName" : "Create");
        NameCard.IsVisible = true;
        Dashboard.IsVisible = false;
        if (!_startup) NameEntry.Focus();
    }

    private async void OnCancelName(object? sender, EventArgs e) => await RunAsync(RefreshAsync);

    private async void OnRetryClicked(object? sender, EventArgs e) => await RunAsync(RefreshAsync);

    private async void OnSaveName(object? sender, EventArgs e)
    {
        if (_busy) return;
        string? name = PlayerProgressStore.NormalizeName(NameEntry.Text);
        if (name is null)
        {
            ShowNameError("InvalidName");
            return;
        }

        await RunAsync(async () =>
        {
            NameError.IsVisible = false;
            bool saved = _renaming is { } renamed
                ? await PlayerSession.Store.RenamePlayerAsync(renamed.Id, name)
                : await PlayerSession.Store.CreatePlayerAsync(name) is not null;
            if (!saved)
            {
                ShowNameError("DuplicateName");
                return;
            }
            NameEntry.Unfocus();
            await RefreshAsync();
        });
    }

    private async void OnDeletePlayer(object? sender, EventArgs e)
    {
        if (PlayerSession.Active is not { } player) return;
        await RunAsync(async () =>
        {
            if (!await MaterialDialogService.ConfirmAsync(this, Text("Delete"),
                    Format("DeletePrompt", player.Name), Text("Delete"), Text("Cancel")))
                return;
            await PlayerSession.Store.DeletePlayerAsync(player.Id);
            await RefreshAsync();
        });
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (_busy) return;
        _busy = true;
        SetLoading(true);
        NameCard.IsEnabled = Dashboard.IsEnabled = false;
        StorageError.IsVisible = RetryButton.IsVisible = false;
        try
        {
            await action();
        }
        catch (Exception error) when (PlayerSession.IsStorageError(error))
        {
            System.Diagnostics.Debug.WriteLine(error);
            StorageError.IsVisible = RetryButton.IsVisible = true;
        }
        finally
        {
            _busy = false;
            SetLoading(false);
            NameCard.IsEnabled = Dashboard.IsEnabled = true;
        }

        if (_finishStartup && Window is { } window && ReferenceEquals(window.Page, this))
            window.Page = new AppShell();
    }

    private void SetLoading(bool loading)
    {
        ProfileScroll.IsVisible = !loading;
        LoadingStatus.IsVisible = loading;
        LoadingIndicator.IsRunning = loading;
    }

    private void ShowNameError(string key)
    {
        NameError.Text = Text(key);
        NameError.IsVisible = true;
        SemanticScreenReader.Default.Announce(NameError.Text);
    }

    private static string Text(string key) => LocalizationService.TranslateKey($"PlayerProgress.{key}");

    private static string Format(string key, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, Text(key), args);
}
