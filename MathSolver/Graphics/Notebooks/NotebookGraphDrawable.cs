using System.Globalization;
using MathSolver.Services;
using MathSolver.Services.Notebooks;

namespace MathSolver.Graphics;

internal sealed class NotebookGraphDrawable(NotebookPlot plot) : IDrawable
{
    public void Draw(ICanvas canvas, RectF bounds)
    {
        if (bounds.Width < 120 || bounds.Height < 80) return;
        var area = new RectF(bounds.X + 56, bounds.Y + 14, bounds.Width - 70, bounds.Height - 44);
        double xSpan = plot.XMax - plot.XMin, ySpan = plot.YMax - plot.YMin;
        float ProjectX(double x) => area.Left + (float)((x - plot.XMin) / xSpan) * area.Width;
        float ProjectY(double y) => area.Bottom - (float)((y - plot.YMin) / ySpan) * area.Height;

        canvas.SaveState();
        try
        {
            var ink = ThemeResource.GetColor("TextSecondaryColor", "#475569");
            canvas.StrokeColor = ThemeResource.GetColor("DividerColor", "#CBD5E1");
            canvas.FontColor = ink;
            canvas.FontSize = 11;
            canvas.StrokeSize = 1;
            int columns = area.Width >= 350 ? 4 : 2;
            for (int i = 0; i <= columns; i++)
            {
                double value = plot.XMin + xSpan * i / columns;
                float x = ProjectX(value);
                canvas.DrawLine(x, area.Top, x, area.Bottom);
                float left = Math.Clamp(x - 32, bounds.Left, bounds.Right - 64);
                canvas.DrawString(Tick(value), left, area.Bottom + 5, 64, 16, HorizontalAlignment.Center, VerticalAlignment.Center);
            }
            for (int i = 0; i <= 4; i++)
            {
                double value = plot.YMin + ySpan * i / 4;
                float y = ProjectY(value);
                canvas.DrawLine(area.Left, y, area.Right, y);
                canvas.DrawString(Tick(value), bounds.Left + 1, y - 8, 49, 16, HorizontalAlignment.Right, VerticalAlignment.Center);
            }

            canvas.StrokeColor = ink;
            if (plot.XMin <= 0 && plot.XMax >= 0)
                canvas.DrawLine(ProjectX(0), area.Top, ProjectX(0), area.Bottom);
            if (plot.YMin <= 0 && plot.YMax >= 0)
                canvas.DrawLine(area.Left, ProjectY(0), area.Right, ProjectY(0));

            canvas.ClipRectangle(area);
            var curve = new PathF();
            curve.MoveTo(area.Left, ProjectY(plot.Values[0]));
            for (int i = 1; i < plot.Values.Length; i++)
                curve.LineTo(area.Left + area.Width * i / (plot.Values.Length - 1), ProjectY(plot.Values[i]));
            canvas.StrokeColor = ThemeResource.GetColor("ContentAccentTextColor", "#2563EB");
            canvas.StrokeSize = 2.5f;
            canvas.DrawPath(curve);
        }
        finally { canvas.RestoreState(); }
    }

    private static string Tick(double value) => value.ToString("G3", CultureInfo.CurrentCulture);
}
