namespace MathSolver.Controls;

internal static class VerticalScrollbarGutter
{
#if WINDOWS
    internal const double Width = 24;
#elif ANDROID
    internal const double Width = 12;
#else
    internal const double Width = 0;
#endif

#if WINDOWS
    // Native headers center against the full list, separately from its padded items.
    internal const double HeaderTrailingMargin = Width;
#else
    internal const double HeaderTrailingMargin = 0;
#endif

    internal static void Attach(CollectionView list)
    {
#if WINDOWS || ANDROID
        list.HandlerChanged += Apply;
        list.Loaded += Apply;
#endif
    }

#if WINDOWS || ANDROID
    private static void Apply(object? sender, EventArgs args)
    {
        if (sender is not CollectionView list) return;
#if WINDOWS
        // WinUI overlays the bar on the list. Pad the items inside the native control
        // so the track stays at the viewport edge.
        if (list.Handler?.PlatformView is Microsoft.UI.Xaml.Controls.Control native)
        {
            var padding = native.Padding;
            if (padding.Right < Width)
                native.Padding = new Microsoft.UI.Xaml.Thickness(padding.Left, padding.Top, Width, padding.Bottom);
        }
#elif ANDROID
        if (list.Handler?.PlatformView is Android.Views.View native)
        {
            native.ScrollBarStyle = Android.Views.ScrollbarStyles.OutsideOverlay;
            double density = native.Resources?.DisplayMetrics?.Density ?? 1;
            int padding = (int)Math.Ceiling(Width * density);
            if (native.PaddingEnd < padding)
                native.SetPaddingRelative(native.PaddingStart, native.PaddingTop, padding, native.PaddingBottom);
        }
#endif
    }
#endif
}
