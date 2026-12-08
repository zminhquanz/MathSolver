using System.Globalization;
using MathSolver.Controls;
using MathSolver.Services;

namespace MathSolver.Views;

public partial class QuizAchievementsPage : ContentPage
{
    public QuizAchievementsPage()
    {
        InitializeComponent();
        ProfilePageHeader.Attach(this, PlayerBadgeIconPaths.Trophy, "PlayerProgress.QuizAction", "PlayerProgress.AchievementsSubtitle");
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await RefreshAsync();
    }

    private async void OnRetryClicked(object? sender, EventArgs e) => await RefreshAsync();

    private async Task RefreshAsync()
    {
        if (Loading.IsRunning) return;

        Loading.IsVisible = Loading.IsRunning = true;
        NoActivePlayer.IsVisible = Dashboard.IsVisible = StorageError.IsVisible = RetryButton.IsVisible = false;
        try
        {
            if (PlayerSession.Active is not { } active)
            {
                NoActivePlayer.IsVisible = true;
                return;
            }

            PlayerProgress progress = await PlayerSession.Store.GetProgressAsync(active.Id);
            ShowProgress(active, progress);
        }
        catch (Exception error) when (PlayerSession.IsStorageError(error))
        {
            System.Diagnostics.Debug.WriteLine(error);
            StorageError.IsVisible = RetryButton.IsVisible = true;
        }
        finally
        {
            Loading.IsVisible = Loading.IsRunning = false;
        }
    }

    private void ShowProgress(Player active, PlayerProgress progress)
    {
        ActiveName.Text = active.Name;
        CorrectCount.Text = progress.Correct.ToString("N0", CultureInfo.CurrentCulture);
        IncorrectCount.Text = progress.Incorrect.ToString("N0", CultureInfo.CurrentCulture);
        long submitted = progress.Correct + progress.Incorrect;
        Accuracy.Text = submitted == 0 ? "—" : ((double)progress.Correct / submitted).ToString("P0", CultureInfo.CurrentCulture);
        BadgeCount.Text = Format("Count", progress.Badges.Count(badge => badge.UnlockedAt is not null), progress.Badges.Count);

        BadgeList.Clear();
        AdvancedBadgeList.Clear();
        foreach (BadgeProgress badge in progress.Badges)
            (badge.IsAdvanced ? AdvancedBadgeList : BadgeList).Add(CreateBadgeRow(badge));
        Dashboard.IsVisible = true;
    }

    private Grid CreateBadgeRow(BadgeProgress badge)
    {
        var icon = new ThemedSvgPathIcon
        {
            Data = PlayerBadgeIconPaths.For(badge.Key),
            WidthRequest = 28,
            HeightRequest = 28,
            VerticalOptions = LayoutOptions.Center
        };
        AutomationProperties.SetIsInAccessibleTree(icon, false);
        var tile = new Border
        {
            Padding = new Thickness(7),
            StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = new CornerRadius(9) },
            VerticalOptions = LayoutOptions.Start,
            Content = icon
        };
        tile.SetDynamicResource(VisualElement.BackgroundColorProperty,
            badge.UnlockedAt is null ? "SurfaceAltColor" : "PrimarySoftColor");

        string status = badge.UnlockedAt is { } date
            ? Format("Unlocked", date.ToLocalTime().ToString("d", CultureInfo.CurrentCulture))
            : Format("BadgeProgress", badge.Current, badge.Target);
        var descriptions = new VerticalStackLayout { Spacing = 3 };
        var title = new Label
        {
            Text = Text($"Badge.{badge.Key}.Title"),
            FontAttributes = FontAttributes.Bold,
            FontSize = 16,
            LineBreakMode = LineBreakMode.WordWrap
        };
        title.SetDynamicResource(Label.TextColorProperty, "TextPrimaryColor");
        descriptions.Add(title);
        descriptions.Add(new Label { Text = Text($"Badge.{badge.Key}.Rule"), Style = (Style)Resources["PlayerBody"] });
        var state = new Label { Text = status, Style = (Style)Resources["PlayerBody"] };
        if (badge.UnlockedAt is not null)
            state.SetDynamicResource(Label.TextColorProperty, "PrimaryColor");
        descriptions.Add(state);

        var row = new Grid
        {
            ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) },
            ColumnSpacing = 10
        };
        row.Add(tile);
        row.Add(descriptions, 1);
        return row;
    }

    private static string Text(string key) => LocalizationService.TranslateKey($"PlayerProgress.{key}");

    private static string Format(string key, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, Text(key), args);
}
