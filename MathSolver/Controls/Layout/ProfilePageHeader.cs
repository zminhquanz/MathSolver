using MathSolver.MarkupExtensions;

namespace MathSolver.Controls;

internal static class ProfilePageHeader
{
    internal static Button Attach(ContentPage page, string iconData, string titleKey, string subtitleKey, Action? backRequested = null)
    {
        Shell.SetNavBarIsVisible(page, true);
        Shell.SetBackButtonBehavior(page, new BackButtonBehavior { IsVisible = false });

        var back = new Button();
        back.SetDynamicResource(VisualElement.StyleProperty, "PlatformBackButtonStyle");
        back.SetBinding(SemanticProperties.DescriptionProperty, Translation("PlayerProgress.Back"));
        back.Clicked += async (_, _) =>
        {
            if (backRequested is not null) { backRequested(); return; }
            if (!back.IsEnabled || Shell.Current is not { } shell || shell.CurrentPage != page) return;
            back.IsEnabled = false;
            try { await shell.GoToAsync(".."); }
            finally { back.IsEnabled = true; }
        };

        var backHost = new Grid { VerticalOptions = LayoutOptions.Center };
        backHost.Add(back);
        backHost.Add(Icon("M313-440h487v-80H313l223-223-56-57-320 320 320 320 56-57-223-223Z", 18));
        var text = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center };
        var title = LabelFor(titleKey, "AppPageHeaderTitleStyle");
        SemanticProperties.SetHeadingLevel(title, SemanticHeadingLevel.Level1);
        text.Add(title);
        text.Add(LabelFor(subtitleKey, "AppPageHeaderSubtitleStyle"));

        var header = new Grid
        {
            Padding = new Thickness(2, 0, 8, 0), ColumnSpacing = 6,
            ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star) }
        };
        header.Add(backHost);
        header.Add(Icon(iconData, 24), 1);
        header.Add(text, 2);
        Shell.SetTitleView(page, header);
        return back;
    }

    private static ThemedSvgPathIcon Icon(string data, double size)
    {
        var icon = new ThemedSvgPathIcon
        {
            Data = data, WidthRequest = size, HeightRequest = size,
            HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center
        };
        AutomationProperties.SetIsInAccessibleTree(icon, false);
        return icon;
    }

    private static Label LabelFor(string key, string style)
    {
        var label = new Label { MaxLines = 1 };
        label.SetDynamicResource(VisualElement.StyleProperty, style);
        label.SetBinding(Label.TextProperty, Translation(key));
        return label;
    }

    private static BindingBase Translation(string key) => (BindingBase)new TranslateExtension { Key = key }.ProvideValue(null!);
}
