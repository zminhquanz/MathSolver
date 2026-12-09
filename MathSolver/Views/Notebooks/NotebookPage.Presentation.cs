using System.Globalization;
using MathSolver.Controls;
using MathSolver.Services.Notebooks;

namespace MathSolver.Views;

public sealed partial class NotebookPage
{
    private static string BlockIcon(NotebookBlockKind kind) => kind switch
    {
        NotebookBlockKind.Note => NotebookIconPath.Note,
        NotebookBlockKind.Expression => NotebookIconPath.Expression,
        _ => NotebookIconPath.Graph
    };

    private static ThemedSvgPathIcon VectorIcon(string path, double size = 20)
    {
        var icon = new ThemedSvgPathIcon { Data = path, WidthRequest = size, HeightRequest = size,
            VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.Center };
        AutomationProperties.SetIsInAccessibleTree(icon, false);
        return icon;
    }

    private static Grid WithIcon(Button button, string path)
    {
        button.Padding = new(34, 4, 10, 4);
        var host = new Grid();
        host.Add(button);
        var icon = VectorIcon(path, 18);
        icon.HorizontalOptions = LayoutOptions.Start;
        icon.Margin = new(10, 0, 0, 0);
        if (button.AutomationId is "NotebookSave" or "NotebookDialogsave")
        {
            var shape = new Microsoft.Maui.Controls.Shapes.Path
            {
                Data = (Microsoft.Maui.Controls.Shapes.Geometry?)new Microsoft.Maui.Controls.Shapes.PathGeometryConverter().ConvertFromInvariantString(path),
                Aspect = Stretch.Uniform, WidthRequest = 18, HeightRequest = 18,
                HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Center,
                Margin = new(10, 0, 0, 0), InputTransparent = true
            };
            shape.SetDynamicResource(Microsoft.Maui.Controls.Shapes.Shape.FillProperty, "OnPrimaryColor");
            AutomationProperties.SetIsInAccessibleTree(shape, false);
            host.Add(shape);
        }
        else host.Add(icon);
        return host;
    }

    private Border CreateLibraryRow(NotebookListing notebook)
    {
        var title = TextLabel(notebook.Title, "SolverSectionTitleStyle");
        var date = TextLabel(string.Format(CultureInfo.CurrentCulture, T("SavedAt"),
            notebook.UpdatedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)), "SolverSupportingTextStyle");
        var text = new VerticalStackLayout { Spacing = 4, VerticalOptions = LayoutOptions.Center, Children = { title, date } };
        var open = ActionButton(T("OpenShort"), (_, _) => _ = WorkAsync(() => OpenAsync(notebook.Id)),
            "NotebookOpenSaved", quiet: true);
        SemanticProperties.SetDescription(open, string.Format(T("OpenNamed"), notebook.Title));
        var delete = ActionButton(T("Remove"), (_, _) => _ = WorkAsync(() => DeleteNotebookAsync(notebook)),
            "NotebookDeleteSaved", quiet: true);
        delete.SetDynamicResource(Button.TextColorProperty, "DangerColor");
        SemanticProperties.SetDescription(delete, string.Format(T("DeleteNamed"), notebook.Title));
        var actions = new HorizontalStackLayout { Spacing = 4,
            Children = { WithIcon(open, NotebookIconPath.Open), WithIcon(delete, NotebookIconPath.Delete) } };
        var row = new Grid
        {
            ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) },
            RowDefinitions = { new(GridLength.Auto), new(GridLength.Auto) }, ColumnSpacing = 12, RowSpacing = 8
        };
        row.Add(VectorIcon(NotebookIconPath.Outline, 24));
        row.Add(text, 1);
        row.Add(actions, 1, 1);
        return Card(row);
    }

    private async Task DeleteNotebookAsync(NotebookListing notebook)
    {
        string? action = await ShowNotebookDialogAsync(T("DeleteTitle"), string.Format(T("DeleteHint"), notebook.Title),
            [("delete", T("Remove"), NotebookIconPath.Delete)], T("Cancel"));
        if (action != "delete") return;
        await _store.DeleteAsync(notebook.Id);
        if (_documentId == notebook.Id)
        {
            _hasSaved = false;
            _dirty = true;
            RefreshDocumentState();
        }
        await ShowLibraryAsync();
    }

    private async Task<string?> ShowNotebookDialogAsync(string title, string description,
        (string Id, string Caption, string Icon)[] choices, string cancelCaption)
    {
        var completion = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _dialogCompletion = completion;
        var heading = TextLabel(title, "SolverSectionTitleStyle");
        SemanticProperties.SetHeadingLevel(heading, SemanticHeadingLevel.Level1);
        var titleRow = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) }, ColumnSpacing = 12 };
        titleRow.Add(VectorIcon(NotebookIconPath.Outline, 24));
        titleRow.Add(heading, 1);
        var body = new VerticalStackLayout { Spacing = 12, Children = { titleRow,
            TextLabel(description, "SolverSupportingTextStyle") } };
        var actions = new Grid { ColumnSpacing = 8 };
        foreach (var choice in choices)
        {
            var button = ActionButton(choice.Caption, (_, _) => completion.TrySetResult(choice.Id),
                "NotebookDialog" + choice.Id, primary: choice.Id == "save");
            if (choice.Id is "discard" or "delete") button.SetDynamicResource(Button.TextColorProperty, "DangerColor");
            int column = actions.ColumnDefinitions.Count;
            actions.ColumnDefinitions.Add(new(GridLength.Star));
            actions.Add(WithIcon(button, choice.Icon), column);
        }
        var cancel = ActionButton(cancelCaption, (_, _) => completion.TrySetResult(null), "NotebookDialogCancel");
        actions.ColumnDefinitions.Add(new(new GridLength(choices.Length > 1 ? 1.5 : 1, GridUnitType.Star)));
        actions.Add(cancel, choices.Length);
        body.Add(actions);
        var card = Card(new ScrollView { Content = body });
        card.Padding = 20;
        double dialogWidth = choices.Length > 1 ? 640 : 440;
        card.MaximumWidthRequest = dialogWidth;
        card.HorizontalOptions = card.VerticalOptions = LayoutOptions.Center;
        var overlay = new Grid { Padding = 16, BackgroundColor = Color.FromArgb("#80000000"), ZIndex = 100 };
        overlay.Add(card);
        overlay.SizeChanged += (_, _) =>
        {
            card.WidthRequest = Math.Min(dialogWidth, Math.Max(0, overlay.Width - 32));
            card.MaximumHeightRequest = Math.Max(0, overlay.Height - 32);
        };
        Grid.SetRowSpan(overlay, 2);
#if WINDOWS
        overlay.Loaded += (_, _) =>
        {
            if (overlay.Handler?.PlatformView is Microsoft.UI.Xaml.UIElement native)
            {
                var escape = new Microsoft.UI.Xaml.Input.KeyboardAccelerator { Key = global::Windows.System.VirtualKey.Escape };
                escape.Invoked += (_, args) => { completion.TrySetResult(null); args.Handled = true; };
                native.KeyboardAccelerators.Add(escape);
            }
        };
#endif
        _root.Add(overlay);
        Dispatcher.Dispatch(() => cancel.Focus());
        try { return await completion.Task; }
        finally
        {
            _root.Remove(overlay);
            _dialogCompletion = null;
        }
    }
}
