using MathSolver.Controls;
using MathSolver.Graphics;
using MathSolver.Models;
using MathSolver.Services;
using MathSolver.Services.Notebooks;

namespace MathSolver.Views;

public sealed partial class NotebookPage
{
    private void ToggleBlockChoices()
    {
        if (_busy) return;
        if (_blocks.Count >= NotebookDocument.MaxBlocks)
        {
            ShowStatus("BlockLimit");
            return;
        }
        _blockChoices.IsVisible = !_blockChoices.IsVisible;
    }

    private async Task AddBlockAsync(NotebookBlockKind kind)
    {
        var block = NotebookBlock.Create(kind);
        _blocks.Add(block);
        var card = CreateBlockCard(block);
        _blockList.Children.Add(card);
        MarkDirty();
        await _scroll.ScrollToAsync(card, ScrollToPosition.MakeVisible, true);
    }

    private Border CreateBlockCard(NotebookBlock block)
    {
        string type = T(block.Kind.ToString());
        var heading = TextLabel(type, "SolverSectionTitleStyle");
        heading.VerticalOptions = LayoutOptions.Center;
        SemanticProperties.SetHeadingLevel(heading, SemanticHeadingLevel.Level2);
        var header = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, ColumnSpacing = 8 };
        var body = new VerticalStackLayout { Spacing = 8, Children = { header } };
        var card = Card(body);
        card.AutomationId = $"Notebook{block.Kind}Block";

        string removeLabel = string.Format(T("RemoveBlock"), type);
        var remove = ActionButton("×", (_, _) => _ = WorkAsync(async () =>
        {
            if (!string.IsNullOrWhiteSpace(block.Text) &&
                await ShowNotebookDialogAsync(removeLabel, T("RemoveConfirm"),
                    [("delete", T("Remove"), NotebookIconPath.Delete)], T("Cancel")) != "delete") return;
            _blocks.RemoveAll(item => item.Id == block.Id);
            _plots.Remove(block.Id);
            _blockList.Children.Remove(card);
            MarkDirty();
        }), quiet: true);
        remove.WidthRequest = 44;
        remove.Padding = 0;
        SemanticProperties.SetDescription(remove, removeLabel);
        ToolTipProperties.SetText(remove, removeLabel);
        var caption = new HorizontalStackLayout { Spacing = 8, Children = { VectorIcon(BlockIcon(block.Kind)), heading } };
        header.Add(caption);
        header.Add(remove, 1);

        void Publish(NotebookBlock updated)
        {
            int index = _blocks.FindIndex(item => item.Id == block.Id);
            if (index < 0 || block == updated) return;
            _blocks[index] = block = updated;
            MarkDirty();
        }

        switch (block.Kind)
        {
            case NotebookBlockKind.Note:
                var note = new Editor
                {
                    Text = block.Text, Placeholder = T("NoteHint"), MaxLength = NotebookBlock.MaxNoteLength,
                    MinimumHeightRequest = 48, AutoSize = EditorAutoSizeOption.TextChanges, AutomationId = "NotebookNote"
                };
                SemanticProperties.SetDescription(note, type);
                note.TextChanged += (_, e) => Publish(block with { Text = e.NewTextValue ?? string.Empty });
                body.Children.Add(InputSurface(note));
                break;
            case NotebookBlockKind.Expression:
                BuildExpression(body, () => block, Publish);
                break;
            case NotebookBlockKind.Graph:
                BuildGraph(body, () => block, Publish);
                break;
        }
        return card;
    }

    private void BuildExpression(VerticalStackLayout body, Func<NotebookBlock> get, Action<NotebookBlock> publish)
    {
        var entry = Input(get().Text, "1/2 + 3/4", T("Expression"), "NotebookExpression", RationalExpressionEngine.MaximumLength);
        var output = new VerticalStackLayout();
        var error = ErrorLabel();

        void Render()
        {
            output.Children.Clear();
            output.IsVisible = get().Result is not null;
            if (get().Result is not { } result) return;

            string shown = result.IsApproximate ? "≈ " + result.Answer : result.Answer;
            var answer = MathLine(shown.Length > 160 ? shown[..157] + "…" : shown, 24);
            answer.AutomationId = "NotebookResultValue";
            SemanticProperties.SetDescription(answer, T("Result") + " " + shown);
            answer.SetDynamicResource(FractionExpressionView.MathColorProperty, "ContentAccentTextColor");
            var panel = new VerticalStackLayout { Spacing = 4, Padding = new(12, 8), Children = { TextLabel(T("Result"), "SolverSupportingTextStyle"), answer } };
            var actions = new Grid { HorizontalOptions = LayoutOptions.Start, MaximumWidthRequest = 360, ColumnSpacing = 4 };
            actions.ColumnDefinitions.Add(new(GridLength.Star));
            actions.Add(ActionButton(T("CopyResult"), (_, _) => _ = WorkAsync(async () =>
            {
                await Clipboard.Default.SetTextAsync(shown);
                ShowStatus("Copied");
            }), quiet: true));
            panel.Children.Add(actions);
            if (result.Steps.Length > 0 || result.HasMoreSteps)
            {
                var worked = new VerticalStackLayout { Spacing = 6, IsVisible = false };
                actions.ColumnDefinitions.Add(new(GridLength.Star));
                actions.Add(ActionButton(T("Steps"), (sender, _) =>
                {
                    if (worked.Children.Count == 0)
                    {
                        foreach (string step in result.Steps) worked.Children.Add(MathLine(step, 16));
                        if (result.HasMoreSteps) worked.Children.Add(TextLabel(T("MoreSteps"), "SolverSupportingTextStyle"));
                    }
                    worked.IsVisible = !worked.IsVisible;
                    ((Button)sender!).Text = T(worked.IsVisible ? "HideSteps" : "Steps");
                }, quiet: true), 1);
                panel.Children.Add(worked);
            }
            var rule = new BoxView { WidthRequest = 3, InputTransparent = true };
            rule.SetDynamicResource(BoxView.ColorProperty, "ContentAccentTextColor");
            var surface = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) } };
            surface.SetDynamicResource(BackgroundColorProperty, "SurfaceAltColor");
            surface.Add(rule);
            surface.Add(panel, 1);
            output.Children.Add(surface);
        }

        Task CalculateAsync() => WorkAsync(async () =>
        {
            error.IsVisible = false;
            var draft = get();
            try
            {
                var result = await Task.Run(() => NotebookMath.Calculate(draft.Text));
                publish(draft with { Result = result });
                Render();
            }
            catch (RationalExpressionException ex)
            {
                string prefix = ex.Error is RationalExpressionError.Empty or RationalExpressionError.TooLong
                    or RationalExpressionError.InvalidExpression or RationalExpressionError.NonRealRoot
                    ? "CompositeExpression.Error." : "Fraction.Expression.Error.";
                ShowError(error, LocalizationService.TranslateKey(prefix + ex.Error));
            }
        });

        entry.TextChanged += (_, e) =>
        {
            publish(get() with { Text = e.NewTextValue ?? string.Empty, Result = null });
            error.IsVisible = false;
            Render();
        };
        entry.Completed += (_, _) => _ = CalculateAsync();
        var input = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, ColumnSpacing = 8 };
        input.Add(InputSurface(entry));
        input.Add(WithIcon(ActionButton(T("Calculate"), (_, _) => _ = CalculateAsync(), "NotebookCalculate"), NotebookIconPath.Calculate), 1);
        body.Children.Add(input);
        body.Children.Add(error);
        body.Children.Add(output);
        Render();
    }

    private void BuildGraph(VerticalStackLayout body, Func<NotebookBlock> get, Action<NotebookBlock> publish)
    {
        var entry = Input(get().Text, "y = x^2 - 4", T("GraphFormula"), "NotebookGraphFormula", AlgebraicIdentityExpressionParser.MaximumLength);
        var xMin = Input(get().XMin, "-5", T("XMin"), "NotebookGraphMinimum", NotebookMath.MaxRangeLength);
        var xMax = Input(get().XMax, "5", T("XMax"), "NotebookGraphMaximum", NotebookMath.MaxRangeLength);
        var bounds = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star) }, ColumnSpacing = 8 };
        bounds.Add(new VerticalStackLayout { Spacing = 4, Children = { TextLabel(T("XMin"), "SolverSupportingTextStyle"), InputSurface(xMin) } });
        bounds.Add(new VerticalStackLayout { Spacing = 4, Children = { TextLabel(T("XMax"), "SolverSupportingTextStyle"), InputSurface(xMax) } }, 1);
        var graph = new GraphicsView { HeightRequest = 252, IsVisible = false, AutomationId = "NotebookPlot" };
        var plotSurface = Card(graph);
        plotSurface.Padding = 4;
        plotSurface.IsVisible = false;
        plotSurface.SetDynamicResource(BackgroundColorProperty, "SurfaceAltColor");
        var error = ErrorLabel();

        void Render()
        {
            if (!_plots.TryGetValue(get().Id, out var plot))
            {
                graph.Drawable = null;
                plotSurface.IsVisible = graph.IsVisible = false;
                return;
            }
            graph.Drawable = new NotebookGraphDrawable(plot);
            plotSurface.IsVisible = graph.IsVisible = true;
            SemanticProperties.SetDescription(graph, string.Format(T("PlotDescription"), get().Text, get().XMin, get().XMax));
            graph.Invalidate();
        }

        void UpdateInput(object? sender, TextChangedEventArgs args)
        {
            var current = get();
            _plots.Remove(current.Id);
            publish(current with { Text = entry.Text ?? string.Empty, XMin = xMin.Text ?? string.Empty,
                XMax = xMax.Text ?? string.Empty, IsPlotted = false });
            error.IsVisible = false;
            Render();
        }

        Task PlotAsync() => WorkAsync(async () =>
        {
            error.IsVisible = false;
            var draft = get();
            var (success, plot, failure) = await Task.Run(() =>
            {
                bool success = NotebookMath.TryPlot(draft.Text, draft.XMin, draft.XMax, out var plot, out var failure);
                return (success, plot, failure);
            });
            if (!success)
            {
                ShowError(error, T("PlotError" + failure));
                return;
            }
            _plots[draft.Id] = plot!;
            publish(draft with { IsPlotted = true });
            Render();
        });

        entry.TextChanged += UpdateInput;
        xMin.TextChanged += UpdateInput;
        xMax.TextChanged += UpdateInput;
        entry.Completed += (_, _) => _ = PlotAsync();
        body.Children.Add(TextLabel(T("GraphHint"), "SolverSupportingTextStyle"));
        body.Children.Add(InputSurface(entry));
        body.Children.Add(bounds);
        var plotButton = ActionButton(T("Plot"), (_, _) => _ = PlotAsync(), "NotebookDrawGraph");
        plotButton.HorizontalOptions = LayoutOptions.End;
        var plotAction = WithIcon(plotButton, NotebookIconPath.Graph);
        plotAction.HorizontalOptions = LayoutOptions.End;
        body.Children.Add(plotAction);
        body.Children.Add(error);
        body.Children.Add(plotSurface);
        Render();
    }

    private static Entry Input(string? value, string placeholder, string description, string id, int maxLength)
    {
        var entry = new Entry { Text = value, Placeholder = placeholder, MaxLength = maxLength,
            MinimumHeightRequest = 44, AutomationId = id, IsTextPredictionEnabled = false, IsSpellCheckEnabled = false };
        SemanticProperties.SetDescription(entry, description);
        return entry;
    }

    private static Label ErrorLabel()
    {
        var label = TextLabel(string.Empty, "SolverSupportingTextStyle");
        label.SetDynamicResource(Label.TextColorProperty, "DangerColor");
        label.IsVisible = false;
        return label;
    }

    private static void ShowError(Label label, string message)
    {
        label.Text = message;
        label.IsVisible = true;
        if (label.Handler is not null) SemanticScreenReader.Default.Announce(message);
    }

    private static FractionExpressionView MathLine(string line, double size)
    {
        var view = new FractionExpressionView { Expression = line, MathFontSize = size, WrapContent = true,
            CompactLongNumbers = true, ParseArithmeticExpressions = true, UseCompositeSyntax = true };
        view.SetDynamicResource(FractionExpressionView.MathColorProperty, "TextPrimaryColor");
        return view;
    }
}
