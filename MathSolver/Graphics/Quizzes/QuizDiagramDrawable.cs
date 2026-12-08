using MathSolver.Models;
using MathSolver.Services;
using Microsoft.Maui.Graphics;
using System.Numerics;

namespace MathSolver.Graphics;

public sealed class QuizDiagramDrawable(QuizDiagram diagram) : IDrawable
{
    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        if (dirtyRect.Width < 80 || dirtyRect.Height < 80) return;
        if (diagram.GeometryShape is string shape)
        {
            GeometryShapeType type = shape switch
            {
                "square" => GeometryShapeType.Square,
                "rectangle" => GeometryShapeType.Rectangle,
                "triangle" => GeometryShapeType.Triangle,
                "trapezoid" => GeometryShapeType.Trapezoid,
                "rhombus" => GeometryShapeType.Rhombus,
                "parallelogram" => GeometryShapeType.Parallelogram,
                "circle" => GeometryShapeType.Circle,
                "cube" => GeometryShapeType.Cube,
                "rectangular_prism" => GeometryShapeType.RectangularPrism,
                _ => throw new ArgumentOutOfRangeException(nameof(shape))
            };
            new GeometryShapeDrawable { ShapeType = type, DimensionLabels = diagram.DimensionLabels }.Draw(canvas, dirtyRect);
            return;
        }
        canvas.SaveState();
        try
        {
            canvas.Translate(dirtyRect.X, dirtyRect.Y);
            Color accent = ThemeResource.GetColor("PrimaryColor", "#16A34A");
            Color text = ThemeResource.GetColor("WallpaperTextPrimaryColor", "#1E293B");
            canvas.StrokeColor = accent;
            canvas.StrokeSize = 2;
            canvas.FontColor = text;
            canvas.FontSize = 14;
            float width = dirtyRect.Width - 28;
            bool fractions = diagram.Kind == "fractions";
            float rowHeight = dirtyRect.Height / Math.Max(1, diagram.Rows.Count);
            if (fractions) rowHeight = Math.Min(rowHeight, 104);
            float topInset = fractions ? (dirtyRect.Height - rowHeight * diagram.Rows.Count) / 2 : 0;
            void Text(string value, float x, float y, float w, float h = 30) =>
                canvas.DrawString(value, x, y, w, h, HorizontalAlignment.Center, VerticalAlignment.Center);
            void FractionLabel(string numerator, string denominator, float y, float height)
            {
                float fontSize = Math.Min(14, Math.Max(1, (height - 7) / 2));
                float fractionWidth = Math.Max(24, Math.Max(numerator.Length, denominator.Length) * fontSize * .65f);
                float x = (dirtyRect.Width - fractionWidth) / 2;
                float top = y + (height - fontSize * 2 - 5) / 2;
                canvas.FontSize = fontSize;
                Text(numerator.Replace('-', '−'), x, top, fractionWidth, fontSize + 2);
                canvas.DrawLine(x, top + fontSize + 3, x + fractionWidth, top + fontSize + 3);
                Text(denominator.Replace('-', '−'), x, top + fontSize + 5, fractionWidth, fontSize + 2);
                canvas.FontSize = 14;
            }
            for (int index = 0; index < diagram.Rows.Count; index++)
            {
                QuizDiagramRow row = diagram.Rows[index];
                float y = topInset + index * rowHeight + 4;
                float labelHeight = Math.Min(42, rowHeight * .4f);
                string[] labelParts = row.Label.Split('/');
                bool fractionLabel = fractions && labelParts.Length == 2 &&
                    BigInteger.TryParse(labelParts[0], out _) && BigInteger.TryParse(labelParts[1], out _);
                if (fractionLabel) FractionLabel(labelParts[0], labelParts[1], y, labelHeight);
                else Text(row.Label, 14, y, width, labelHeight);
                float top = y + labelHeight + 6;
                if (fractions)
                {
                    if (row.FractionNumerator is not int n || row.FractionDenominator is not int d || d <= 0 ||
                        n < 0 || n > (long)d * 6)
                        continue;
                    int wholes = Math.Max(1, (int)((n + (long)d - 1) / d));
                    float barHeight = Math.Min(20, (rowHeight - labelHeight - 14) / wholes - 3);
                    if (barHeight < 2) continue;
                    float barWidth = Math.Min(width, 420);
                    float x = (dirtyRect.Width - barWidth) / 2;
                    // Dense divisions merge at screen scale. In that case keep the
                    // exact label and fill the same proportion without tiny ticks.
                    bool showDivisions = d <= 32 && barWidth / d >= 5;
                    for (int whole = 0; whole < wholes; whole++)
                    {
                        float cellY = top + whole * (barHeight + 3);
                        double filled = Math.Clamp((n - (long)whole * d) / (double)d, 0, 1);
                        canvas.FillColor = accent.WithAlpha(.08f);
                        canvas.FillRectangle(x, cellY, barWidth, barHeight);
                        if (filled > 0)
                        {
                            canvas.FillColor = accent.WithAlpha(.65f);
                            canvas.FillRectangle(x, cellY, (float)(barWidth * filled), barHeight);
                        }
                        canvas.DrawRectangle(x, cellY, barWidth, barHeight);
                        if (showDivisions)
                            for (int part = 1; part < d; part++)
                            {
                                float division = x + barWidth * part / d;
                                canvas.DrawLine(division, cellY, division, cellY + barHeight);
                            }
                    }
                }
                else if (row.Direction != 0)
                {
                    float left = 28, right = dirtyRect.Width - 28, lineY = top + 16;
                    canvas.DrawLine(left, lineY, right, lineY);
                    float tip = row.Direction > 0 ? right : left;
                    canvas.DrawLine(tip, lineY, tip - row.Direction * 12, lineY - 8);
                    canvas.DrawLine(tip, lineY, tip - row.Direction * 12, lineY + 8);
                    // Movement is schematic; arrow lengths do not encode computed travel distances.
                    foreach (QuizDiagramSegment segment in row.Segments) Text(segment.Text, 14, lineY + 10, width);
                }
                else if (row.Segments.Count > 0)
                {
                    float maxParts = diagram.Rows.Max(item => item.Segments.Sum(segment => segment.Parts));
                    // Keep the complete bar, text and stroke inside its row,
                    // including bottom padding on the last row of a three-row diagram.
                    float barHeight = Math.Min(42, Math.Max(1, rowHeight - labelHeight - 18));
                    float x = 14;
                    foreach (QuizDiagramSegment segment in row.Segments)
                    {
                        float segmentWidth = width * segment.Parts / Math.Max(1, maxParts);
                        canvas.FillColor = accent.WithAlpha(segment.Highlight ? .3f : .1f);
                        canvas.FillRectangle(x, top, segmentWidth, barHeight);
                        canvas.DrawRectangle(x, top, segmentWidth, barHeight);
                        Text(segment.Text, x + 2, top + 2, segmentWidth - 4, Math.Max(1, barHeight - 4));
                        x += segmentWidth;
                    }
                }
            }
        }
        finally { canvas.RestoreState(); }
    }
}
