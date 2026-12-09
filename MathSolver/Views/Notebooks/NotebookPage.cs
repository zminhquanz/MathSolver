using MathSolver.Controls;
using MathSolver.Services;
using MathSolver.Services.Notebooks;
using RoundRectangle = Microsoft.Maui.Controls.Shapes.RoundRectangle;

namespace MathSolver.Views;

public sealed partial class NotebookPage : ContentPage
{
    private const double ReadingWidth = 800;
    private readonly NotebookStore _store = new(Path.Combine(FileSystem.AppDataDirectory, "CalculationNotebooks"));
    private readonly List<NotebookBlock> _blocks = [];
    private readonly Dictionary<Guid, NotebookPlot> _plots = [];
    private readonly VerticalStackLayout _editor = new() { Spacing = 16 };
    private readonly VerticalStackLayout _blockList = new() { Spacing = 12 };
    private readonly VerticalStackLayout _library = new() { Spacing = 8, IsVisible = false };
    private readonly HorizontalStackLayout _commands = new() { Spacing = 8, AutomationId = "NotebookCommands" };
    private readonly Grid _blockChoices = new() { ColumnSpacing = 4, IsVisible = false };
    private readonly ScrollView _scroll = new();
    private readonly Entry _name = new() { MaxLength = NotebookDocument.MaxTitleLength, AutomationId = "NotebookName" };
    private readonly ActivityIndicator _progress = new() { WidthRequest = 20, HeightRequest = 20, IsVisible = false };
    private readonly Label _status = TextLabel(string.Empty, "SolverSupportingTextStyle");
    private readonly Label _documentState = TextLabel(string.Empty, "SolverSupportingTextStyle");
    private readonly Label _emptyBlocks = TextLabel(T("EmptyBlocks"), "SolverSupportingTextStyle");
    private Button _back;
    private readonly Border _toolbar;
    private readonly Grid _root;
    private TaskCompletionSource<string?>? _dialogCompletion;
    private Guid _documentId;
    private bool _hasSaved;
    private bool _loading;
    private bool _dirty;
    private bool _busy;
    private bool _leaving;
    private Shell? _shell;

    public NotebookPage()
    {
        Title = T("Title");
        Shell.SetNavBarIsVisible(this, false);
        Shell.SetBackButtonBehavior(this, new BackButtonBehavior { IsVisible = false });
        Shell.SetTabBarIsVisible(this, false);
        SetDynamicResource(BackgroundColorProperty, "PageBackgroundColor");

        _back = ProfilePageHeader.Attach(this, NotebookIconPath.Outline,
            "Notebook.Title", "Notebook.Subtitle", RequestBack);
        _back.AutomationId = "NotebookBack";
        var addBlock = ActionButton(T("AddBlockTitle"), (_, _) => ToggleBlockChoices(), "NotebookAddBlock");
        SemanticProperties.SetDescription(addBlock, T("AddBlockTitle"));
        _commands.Add(WithIcon(ActionButton(T("New"), (_, _) => _ = WorkAsync(NewAsync), "NotebookNew"), NotebookIconPath.New));
        _commands.Add(WithIcon(ActionButton(T("Open"), (_, _) => _ = WorkAsync(ShowLibraryAsync), "NotebookOpen"), NotebookIconPath.Open));
        _commands.Add(WithIcon(addBlock, NotebookIconPath.Add));
        _commands.Add(WithIcon(ActionButton(T("Save"), (_, _) => _ = WorkAsync(async () => { await SaveAsync(); }), "NotebookSave", primary: true), NotebookIconPath.Save));
        _commands.Add(_progress);
        _status.IsVisible = false;


        foreach (var kind in Enum.GetValues<NotebookBlockKind>())
        {
            int index = _blockChoices.ColumnDefinitions.Count;
            _blockChoices.ColumnDefinitions.Add(new(GridLength.Star));
            _blockChoices.Add(WithIcon(ActionButton(T(kind.ToString()), (_, _) => _ = WorkAsync(() => AddBlockAsync(kind)),
                $"NotebookAdd{kind}"), BlockIcon(kind)), index);
        }
        var compactCommands = new ScrollView
        {
            Orientation = ScrollOrientation.Horizontal,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Default,
            Padding = new(0, 0, 0, 8),
            Content = _commands
        };
        var toolbarContent = new VerticalStackLayout
        {
            Spacing = 8,
            Children = { compactCommands, _blockChoices, _status }
        };
        _toolbar = Card(toolbarContent);
        _toolbar.Padding = new(8, 8, 8, 0);
        _toolbar.AutomationId = "NotebookToolbar";
        var header = new VerticalStackLayout
        {
            Padding = new(16, 16, 16, 0), HorizontalOptions = LayoutOptions.Center,
            Children = { _toolbar }
        };
        var headerSurface = new Grid { Children = { header } };
        headerSurface.SetDynamicResource(BackgroundColorProperty, "PageBackgroundColor");
        headerSurface.SizeChanged += (_, _) =>
        {
            if (headerSurface.Width <= 0) return;
            header.WidthRequest = Math.Min(ReadingWidth, headerSurface.Width);
        };

        var nameLabel = TextLabel(T("Name"), "SolverSupportingTextStyle");
        _name.TextChanged += (_, _) => { if (!_loading) MarkDirty(); };
        _name.Placeholder = T("Untitled");
        SemanticProperties.SetDescription(_name, T("Name"));
        _name.FontSize = 18;
        _name.MinimumHeightRequest = 44;
        var nameHeader = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, ColumnSpacing = 8 };
        nameHeader.Add(nameLabel);
        nameHeader.Add(_documentState, 1);
        _editor.Children.Add(new VerticalStackLayout { Spacing = 4, Children = { nameHeader, InputSurface(_name) } });
        _editor.Children.Add(_blockList);
        _editor.Children.Add(_emptyBlocks);

        var column = new VerticalStackLayout
        {
            Padding = new(16, 16, 16, 24), MaximumWidthRequest = ReadingWidth,
            HorizontalOptions = LayoutOptions.Center, Children = { _editor, _library }
        };
        _scroll.SizeChanged += (_, _) =>
        {
            if (_scroll.Width > 0) column.WidthRequest = Math.Min(ReadingWidth, _scroll.Width);
        };
        _scroll.Content = column;
        var layout = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Star) } };
        layout.Add(headerSurface);
        layout.Add(_scroll, 0, 1);
        _root = layout;
        Content = layout;
        ApplyDocument(NotebookDocument.Create(T("Untitled")), []);
    }

    protected override bool OnBackButtonPressed()
    {
        RequestBack();
        return true;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _shell = Shell.Current;
        if (_shell is not null) _shell.Navigating += OnShellNavigating;
    }

    protected override void OnDisappearing()
    {
        if (_shell is not null) _shell.Navigating -= OnShellNavigating;
        _shell = null;
        base.OnDisappearing();
    }

    private void OnShellNavigating(object? sender, ShellNavigatingEventArgs e)
    {
        if (_leaving || !e.CanCancel || _shell?.CurrentPage != this ||
            e.Source is not (ShellNavigationSource.Pop or ShellNavigationSource.PopToRoot)) return;
        e.Cancel();
        Dispatcher.Dispatch(RequestBack);
    }

    private void RequestBack()
    {
        if (_dialogCompletion is not null) { _dialogCompletion.TrySetResult(null); return; }
        if (_blockChoices.IsVisible)
        {
            _blockChoices.IsVisible = false;
            return;
        }
        _ = WorkAsync(async () =>
        {
            if (_library.IsVisible)
            {
                ShowEditor();
                return;
            }
            if (!await ConfirmReplaceAsync() || _shell is not { } shell) return;
            _leaving = true;
            try { await shell.GoToAsync(".."); }
            finally { _leaving = false; }
        });
    }

    private async Task NewAsync()
    {
        if (!await ConfirmReplaceAsync()) return;
        ApplyDocument(NotebookDocument.Create(T("Untitled")), []);
        await _scroll.ScrollToAsync(0, 0, false);
    }

    private async Task ShowLibraryAsync()
    {
        var notebooks = await Task.Run(_store.ListAsync);
        _library.Children.Clear();
        if (notebooks.Count == 0) _library.Children.Add(Card(TextLabel(T("LibraryEmpty"), "SolverSupportingTextStyle")));
        foreach (var notebook in notebooks) _library.Children.Add(CreateLibraryRow(notebook));
        _editor.IsVisible = _commands.IsVisible = false;
        _toolbar.IsVisible = false;
        _library.IsVisible = true;
        SetPageHeader(library: true);
        ShowStatus(null);
        await _scroll.ScrollToAsync(0, 0, false);
    }

    private async Task OpenAsync(Guid id)
    {
        if (!await ConfirmReplaceAsync()) return;
        var (document, plots) = await Task.Run(async () =>
        {
            var loaded = await _store.LoadAsync(id);
            var loadedPlots = new Dictionary<Guid, NotebookPlot>();
            foreach (var block in loaded.Blocks.Where(block => block.IsPlotted))
            {
                if (!NotebookMath.TryPlot(block.Text, block.XMin, block.XMax, out var plot, out _))
                    throw new InvalidDataException("Invalid saved plot.");
                loadedPlots.Add(block.Id, plot);
            }
            return (loaded, loadedPlots);
        });
        ApplyDocument(document, plots);
        await _scroll.ScrollToAsync(0, 0, false);
    }

    private async Task<bool> SaveAsync()
    {
        if (string.IsNullOrWhiteSpace(_name.Text))
        {
            ShowStatus("NameRequired");
            return false;
        }
        var snapshot = new NotebookDocument(_documentId, _name.Text, default, [.. _blocks]);
        await Task.Run(() => _store.SaveAsync(snapshot));
        _hasSaved = true;
        _dirty = false;
        RefreshDocumentState();
        ShowStatus(null);
        if (Handler is not null) SemanticScreenReader.Default.Announce(T("Saved"));
        return true;
    }

    private async Task<bool> ConfirmReplaceAsync()
    {
        if (!_dirty) return true;
        string? action = await ShowNotebookDialogAsync(T("Unsaved"), T("UnsavedHint"),
            [("save", T("Save"), NotebookIconPath.Save), ("discard", T("Discard"), NotebookIconPath.Delete)], T("KeepEditing"));
        return action == "discard" || (action == "save" && await SaveAsync());
    }

    private void ApplyDocument(NotebookDocument document, Dictionary<Guid, NotebookPlot> plots)
    {
        _loading = true;
        _documentId = document.Id;
        _hasSaved = document.UpdatedAt != default;
        _name.Text = document.Title;
        _blocks.Clear();
        _blocks.AddRange(document.Blocks);
        _plots.Clear();
        foreach (var pair in plots) _plots.Add(pair.Key, pair.Value);
        _blockList.Children.Clear();
        foreach (var block in _blocks) _blockList.Children.Add(CreateBlockCard(block));
        _loading = _dirty = false;
        RefreshDocumentState();
        ShowEditor();
        ShowStatus(null);
    }

    private void ShowEditor()
    {
        _library.IsVisible = false;
        _editor.IsVisible = _commands.IsVisible = true;
        _toolbar.IsVisible = true;
        SetPageHeader(library: false);
    }

    private async Task WorkAsync(Func<Task> action)
    {
        if (_busy) return;
        _blockChoices.IsVisible = false;
        _busy = _progress.IsRunning = _progress.IsVisible = true;
        _back.IsEnabled = _commands.IsEnabled = _editor.IsEnabled = _library.IsEnabled = false;
        try { await action(); }
        catch (Exception error) when (NotebookStore.IsStorageError(error))
        {
            System.Diagnostics.Debug.WriteLine(error);
            ShowStatus("StorageError");
        }
        finally
        {
            _busy = _progress.IsRunning = _progress.IsVisible = false;
            _back.IsEnabled = _commands.IsEnabled = _editor.IsEnabled = _library.IsEnabled = true;
        }
    }

    private void MarkDirty()
    {
        _dirty = true;
        RefreshDocumentState();
        ShowStatus(null);
    }

    private void RefreshDocumentState()
    {
        _documentState.Text = _dirty ? T("StatusUnsaved") : _hasSaved ? T("StatusSaved") : string.Empty;
        _documentState.IsVisible = _dirty || _hasSaved;
        _emptyBlocks.IsVisible = _blocks.Count == 0;
    }

    private void SetPageHeader(bool library)
    {
        _back = ProfilePageHeader.Attach(this, NotebookIconPath.Outline,
            library ? "Notebook.Library" : "Notebook.Title",
            library ? "Notebook.LibrarySubtitle" : "Notebook.Subtitle", RequestBack);
        _back.AutomationId = "NotebookBack";
    }

    private void ShowStatus(string? key)
    {
        _status.Text = key is null ? string.Empty : T(key);
        _status.IsVisible = key is not null;
        if (key is not null && Handler is not null) SemanticScreenReader.Default.Announce(_status.Text);
    }

    private static string T(string key) => LocalizationService.TranslateKey("Notebook." + key);

    private static Label TextLabel(string text, string style)
    {
        var label = new Label { Text = text, LineBreakMode = LineBreakMode.WordWrap };
        label.SetDynamicResource(StyleProperty, style);
        return label;
    }

    private static Button ActionButton(string text, EventHandler action, string? id = null, bool primary = false, bool quiet = false)
    {
        var button = new Button
        {
            Text = text, MinimumHeightRequest = 44, MinimumWidthRequest = 44, FontSize = 14,
            Padding = new(8, 4), LineBreakMode = LineBreakMode.WordWrap, CornerRadius = 8
        };
        if (id is not null) button.AutomationId = id;
        if (quiet)
        {
            button.SetDynamicResource(StyleProperty, "AppButtonBaseStyle");
            button.SetDynamicResource(Button.TextColorProperty, "TextPrimaryColor");
            button.BackgroundColor = Colors.Transparent;
        }
        else button.SetDynamicResource(StyleProperty, primary ? "SolverPrimaryActionStyle" : "SolverOutlinedActionStyle");
        button.Clicked += action;
        return button;
    }

    private static Border Card(View content)
    {
        var card = new Border { Content = content, Padding = 12, StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 12 } };
        card.SetDynamicResource(BackgroundColorProperty, "SurfaceColor");
        card.SetDynamicResource(Border.StrokeProperty, "BorderBrush");
        return card;
    }

    private static Border InputSurface(View input)
    {
        var border = Card(input);
        border.Padding = input is Editor ? new(8, 8) : new(8, 0);
        border.StrokeShape = new RoundRectangle { CornerRadius = 8 };
        border.SetDynamicResource(BackgroundColorProperty, "SurfaceAltColor");
        input.Focused += (_, _) => border.SetDynamicResource(Border.StrokeProperty, "PrimaryBorderBrush");
        input.Unfocused += (_, _) => border.SetDynamicResource(Border.StrokeProperty, "BorderBrush");
        return border;
    }
}
