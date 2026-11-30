using Android.Content;
using Android.Text;
using Android.Views.InputMethods;
using Android.Widget;

namespace MathSolver.Platforms.Android;

internal static class AndroidMathInput
{
    internal static void Attach(InputView input)
    {
        input.HandlerChanged += (_, _) => Configure(input);
        input.Focused += (_, _) =>
        {
            if (input.Handler?.PlatformView is EditText native && native.WindowToken is { } token &&
                native.Context?.GetSystemService(Context.InputMethodService) is InputMethodManager manager)
            {
                manager.HideSoftInputFromWindow(token, HideSoftInputFlags.None);
            }
        };
        Configure(input);
    }

    internal static void Focus(InputView input)
    {
        // MAUI's Focus command can explicitly show the system keyboard on Android.
        if (input.Handler?.PlatformView is EditText native)
            native.RequestFocus();
    }

    private static void Configure(InputView input)
    {
        if (input.Handler?.PlatformView is not EditText native) return;
        native.ShowSoftInputOnFocus = false;
        // Opt out of the IME connection while retaining the editor's hardware key listener.
        native.SetRawInputType(InputTypes.Null);
    }
}
