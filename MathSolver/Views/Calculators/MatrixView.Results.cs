using MathSolver.Controls;
using MathSolver.Services;
using MathSolver.Services.Core;
using Microsoft.Maui.Controls.Shapes;
using System.Globalization;

namespace MathSolver.Views;

public sealed partial class MatrixView
{
    private Border _resultCard = null!;
    private readonly Label _resultOperation = TextLabel(), _resultSize = TextLabel(),
        _resultDuration = TextLabel(), _resultMode = TextLabel(), _resultWorkers = TextLabel(), _technicalBackend = TextLabel(),
        _technicalStorage = TextLabel(), _technicalBatches = TextLabel(), _solutionHeading = TextLabel(),
        _solutionPrompt = TextLabel(), _technicalLocation = TextLabel(), _technicalWorkspace = TextLabel(),
        _technicalCache = TextLabel(), _technicalShortcut = TextLabel(), _technicalScanBackend = TextLabel(),
        _technicalScanWorkers = TextLabel(), _technicalScanComparisons = TextLabel(),
        _technicalExecutionTimes = TextLabel(), _technicalPackedElements = TextLabel(),
        _technicalPairedBatches = TextLabel(), _technicalStorageTimes = TextLabel(), _technicalBlocks = TextLabel();
    private readonly VerticalStackLayout _technical = new() { IsVisible = false, Spacing = 8 },
        _solutionSteps = new() { Spacing = 16 };

    private Border BuildResultCard()
    {
        var metrics = FlowGrid(200, 2);
        metrics.Add(ResultMetric("ResultOperation", _resultOperation));
        metrics.Add(ResultMetric("ResultSize", _resultSize));
        metrics.Add(ResultMetric("ResultDuration", _resultDuration));
        metrics.Add(ResultMetric("ResultMode", _resultMode));
        metrics.Add(ResultMetric("ResultWorkers", _resultWorkers));
        _technical.Add(metrics);
        var exact = Caption("ExactResult");
        exact.SetDynamicResource(Label.TextColorProperty, "WallpaperTextSecondaryColor");
        _technical.Add(exact);

        var toggle = _technicalDetailsToggle = new EmojiActionButton { Style = GetStyle("SolverSecondaryActionStyle"),
            MinimumHeightRequest = 46, FontSize = 15, Padding = new Thickness(10, 8) };
        toggle.AutomationId = "MatrixTechnicalDetails";
        DisplayDensityManager.BindControl(toggle);
        void RefreshToggle()
        {
            toggle.Emoji = "ⓘ";
            toggle.Caption = T("TechnicalDetails");
            SemanticProperties.SetDescription(toggle, T("TechnicalDetails"));
        }
        toggle.Clicked += (_, _) => OpenMatrixTechnicalDetails();
        _translations.Add(RefreshToggle);

        _technical.Add(_technicalBackend);
        _technical.Add(_technicalStorage);
        _technical.Add(_technicalLocation);
        _technical.Add(_technicalWorkspace);
        _technical.Add(_technicalCache);
        _technical.Add(_technicalShortcut);
        _technical.Add(_technicalBatches);
        _technical.Add(_technicalPairedBatches);
        _technical.Add(_technicalPackedElements);
        _technical.Add(_technicalExecutionTimes);
        _technical.Add(_technicalStorageTimes);
        _technical.Add(_technicalBlocks);
        _technical.Add(Caption("WorkerTimingHelp"));
        _technical.Add(_technicalScanBackend);
        _technical.Add(_technicalScanWorkers);
        _technical.Add(_technicalScanComparisons);
        _technical.Add(Caption("BackendHelp"));
        _resultSummary.FontSize = 13;
        _resultSummary.MaxLines = 2;
        _resultSummary.FontAttributes = FontAttributes.Bold;
        _resultSummary.HorizontalTextAlignment = TextAlignment.Center;
        _resultCard = new Border { Padding = 0, StrokeThickness = 0, BackgroundColor = Colors.Transparent, Content = _resultSummary };
        _resultCard.IsVisible = false;
        return _resultCard;
    }

    private View ResultMetric(string key, Label value)
    {
        var caption = Caption(key);
        caption.FontSize = 13;
        caption.SetDynamicResource(Label.TextColorProperty, "WallpaperTextSecondaryColor");
        value.FontSize = 18;
        value.FontAttributes = FontAttributes.Bold;
        value.LineBreakMode = LineBreakMode.CharacterWrap;
        var host = new Border { Padding = new Thickness(12, 10), StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(12) },
            Content = new VerticalStackLayout { Spacing = 4, Children = { caption, value } } };
        host.SetDynamicResource(BackgroundColorProperty, "WallpaperSurfaceAltColor");
        return host;
    }

    private Border BuildSolutionCard()
    {
        _solutionHeading.Style = GetStyle("SolverSectionTitleStyle");
        _solutionPrompt.SetDynamicResource(Label.TextColorProperty, "WallpaperTextSecondaryColor");
        return Card(new VerticalStackLayout { Spacing = 12,
            Children = { _solutionHeading, _solutionPrompt, _solutionSteps } });
    }

    private void RefreshExecution()
    {
        _resultCard.IsVisible = _result is not null && _elapsed is not null;
        if (_result is { } result && _elapsed is { } elapsed)
        {
            _resultOperation.Text = T(result.Operation switch
            { MatrixOperation.Subtract => "Subtract", MatrixOperation.Multiply => "Multiply", _ => "Add" });
            _resultSize.Text = F("ResultSizeValue", result.Rows, result.Columns);
            _resultDuration.Text = elapsed < 0.001 ? T("UnderMillisecond")
                : elapsed < 1 ? F("Milliseconds", (elapsed * 1000).ToString("0.##", CultureInfo.CurrentCulture))
                : F("Seconds", elapsed.ToString("0.###", CultureInfo.CurrentCulture));
            _resultSummary.Text = F("Workspace.ResultSummary", _resultOperation.Text, result.Rows, result.Columns, _resultDuration.Text);
            ToolTipProperties.SetText(_resultSummary, _resultSummary.Text);
            _resultMode.Text = T(result.UsedUniformShortcut ? "UniformShortcutMode" : result.WorkerCount > 1
                ? result.VectorBatches > 0 ? "ParallelSimdMode" : "ParallelScalarMode"
                : result.VectorBatches > 0 ? "SimdMode" : "ScalarMode");
            var scan = result.UniformScan;
            _resultWorkers.Text = result.UsedUniformShortcut
                ? F("UniformWorkerUsage", scan.WorkerCount, scan.WorkerLimit, result.WorkerCount)
                : F("WorkerUsage", result.WorkerCount, result.WorkerLimit);
            _technicalBackend.Text = F("RecordedBackend", MatrixBackendLabel(result.Backend));
            _technicalStorage.Text = F("ResultStorage", string.Join(", ", result.StorageKinds.OrderBy(kind => kind)));
            _technicalLocation.Text = F("StorageDetails", T(result.IsFileBacked ? "DiskStorage" : "MemoryStorage"),
                result.BlockSize > 0 ? F("BlockSizeValue", result.BlockSize) : T("DenseStorage"),
                result.StoredBytes.ToString("N0", CultureInfo.CurrentCulture));
            _technicalWorkspace.Text = F("WorkspaceLimit", Mebibytes(result.WorkspaceLimitBytes));
            RefreshCacheDetails(result);
            _technicalShortcut.Text = T(result.UsedUniformShortcut ? "UniformShortcutUsed" : "UniformShortcutUnused");
            _technicalBatches.Text = F("VectorBatches", result.VectorBatches);
            var execution = result.Execution;
            var storage = execution.Storage;
            _technicalPairedBatches.Text = F("PairedVectorBatches", execution.PairVectorBatches);
            _technicalPackedElements.Text = F("PackedElements", execution.PackedAElements, execution.PackedBElements);
            _technicalExecutionTimes.Text = F("ExecutionTimings", Milliseconds(execution.PackingTime),
                Milliseconds(execution.KernelTime), Milliseconds(execution.ResultConversionTime));
            _technicalStorageTimes.Text = F("StorageTimings", Milliseconds(storage.EncodingTime),
                Milliseconds(storage.LockWaitTime), Milliseconds(storage.WriteTime));
            _technicalBlocks.Text = F("BlocksWritten", storage.BlocksWritten);
            bool showScan = result.UsedUniformShortcut || scan.CellsExamined > 0;
            _technicalScanBackend.IsVisible = _technicalScanWorkers.IsVisible = _technicalScanComparisons.IsVisible = showScan;
            if (showScan)
            {
                _technicalScanBackend.Text = F("UniformScanBackend", MatrixBackendLabel(scan.Backend));
                _technicalScanWorkers.Text = F("UniformScanWorkers", scan.WorkerCount, scan.WorkerLimit);
                _technicalScanComparisons.Text = F("UniformScanComparisons", scan.VectorBatches, scan.CellsExamined);
            }
        }
        RefreshSolution();
        RefreshMatrixLayout();
    }

    private static string MatrixBackendLabel(MatrixBackend backend) => backend switch
    {
        MatrixBackend.Neon => MatrixEngine.NeonBackendName,
        MatrixBackend.Sve => "SVE · 128-bit",
        MatrixBackend.Sve2 => "SVE2 · 128-bit",
        MatrixBackend.Sse2 => "SSE2 · 128-bit", MatrixBackend.Avx2 => "AVX2 · 256-bit",
        MatrixBackend.Avx512 => "AVX-512F · 512-bit", _ => "Scalar"
    };

    private static string Mebibytes(long bytes) => (bytes / (1024d * 1024)).ToString("0.###", CultureInfo.CurrentCulture);
    private static string Milliseconds(TimeSpan duration) => duration.TotalMilliseconds.ToString("0.###", CultureInfo.CurrentCulture);

    private void RefreshCacheDetails(MatrixCalculation result) =>
        _technicalCache.Text = F("CacheUsage", Mebibytes(result.CachedBytes), Mebibytes(result.CacheLimitBytes));

    private void RefreshSolution()
    {
        _solutionSteps.Clear();
        bool hasCell = _selected == 2 && _result is not null;
        _solutionPrompt.IsVisible = !hasCell;
        _solutionSteps.IsVisible = hasCell;
        _solutionHeading.Text = T("CellSolution");
        _solutionPrompt.Text = T(_result is null ? "CellSolutionHelp" : "SelectResultCell");
        if (!hasCell || _a is not { } a || _b is not { } b) return;

        int row = _viewport.SelectedRow, column = _viewport.SelectedColumn;
        MatrixCellSolution solution;
        try
        {
            solution = MatrixSolutionPresentation.ForCell(a.Matrix, b.Matrix, _result!, row, column);
            RefreshCacheDetails(_result!);
        }
        catch (Exception error) when (IsResultStorageFailure(error))
        {
            ReportResultReadFailure(_result!, error);
            _solutionPrompt.IsVisible = true;
            _solutionSteps.IsVisible = false;
            _solutionPrompt.Text = T("StorageUnavailable");
            return;
        }
        _solutionHeading.Text = F("SolutionForCell", row + 1, column + 1);
        if (_result!.Operation == MatrixOperation.Multiply)
        {
            _solutionSteps.Add(SolutionStep(1, "ChooseRowColumn", F("RowColumnRule", row + 1, column + 1, a.Columns)));
            var products = SolutionStep(2, "MultiplyElements");
            if (solution.RemainingCount > 0) products.Add(SolutionText(F("ProductPreview", solution.Terms.Count, a.Columns), secondary: true));
            foreach (var term in solution.Terms)
            {
                products.Add(SolutionText(term.Formula, secondary: true));
                products.Add(SolutionText(term.Calculation));
            }
            _solutionSteps.Add(products);
            var sum = SolutionStep(3, "SumProducts");
            if (solution.RemainingCount > 0)
            {
                sum.Add(SolutionText(F("LeadingSubtotal", solution.Terms.Count, solution.LeadingSum)));
                sum.Add(SolutionText(F("RemainingSubtotal", solution.RemainingCount, solution.RemainingSum)));
            }
            sum.Add(SolutionText(solution.Calculation));
            _solutionSteps.Add(sum);
        }
        else
        {
            _solutionSteps.Add(SolutionStep(1, "ChooseSamePosition", F("SamePositionRule", row + 1, column + 1), solution.Formula));
            _solutionSteps.Add(SolutionStep(2, "SubstituteAndCalculate", solution.Calculation));
        }
        var answer = SolutionText($"{solution.Cell} = {solution.Answer.ToString(CultureInfo.InvariantCulture)}");
        answer.FontSize = 22;
        answer.FontAttributes = FontAttributes.Bold;
        answer.HorizontalTextAlignment = TextAlignment.Center;
        answer.SetDynamicResource(Label.TextColorProperty, "ContentAccentTextColor");
        var answerTitle = SolutionText(T("CellAnswer"), secondary: true);
        answerTitle.HorizontalTextAlignment = TextAlignment.Center;
        _solutionSteps.Add(new VerticalStackLayout { Spacing = 6, Children = { answerTitle, answer } });
    }

    private VerticalStackLayout SolutionStep(int number, string title, params string[] lines)
    {
        var heading = SolutionText(F("StepTitle", number, T(title)));
        heading.FontAttributes = FontAttributes.Bold;
        heading.SetDynamicResource(Label.TextColorProperty, "ContentAccentTextColor");
        var step = new VerticalStackLayout { Spacing = 6, Children = { heading } };
        foreach (string line in lines) step.Add(SolutionText(line));
        return step;
    }

    private static Label SolutionText(string text, bool secondary = false)
    {
        var label = TextLabel();
        label.Text = text;
        label.LineBreakMode = LineBreakMode.CharacterWrap;
        label.LineHeight = 1.2;
        if (secondary) label.SetDynamicResource(Label.TextColorProperty, "WallpaperTextSecondaryColor");
        return label;
    }
}
