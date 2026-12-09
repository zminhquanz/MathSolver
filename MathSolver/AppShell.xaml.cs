using MathSolver.Views;
using MathSolver.Services;
using System.Collections.Generic;

#if WINDOWS
using Microsoft.Maui.Platform;
using WindowsShellItemHandler = Microsoft.Maui.Controls.Handlers.ShellItemHandler;
using WinUINavigationView = Microsoft.UI.Xaml.Controls.NavigationView;
using WinUINavigationViewItem = Microsoft.UI.Xaml.Controls.NavigationViewItem;
using WinUIFrameworkElement = Microsoft.UI.Xaml.FrameworkElement;
using WinUIPopup = Microsoft.UI.Xaml.Controls.Primitives.Popup;
using WinUIWindow = Microsoft.UI.Xaml.Window;
using WindowsPoint = Windows.Foundation.Point;
#endif

#if ANDROID
using Android.Views;
using Android.Widget;
using CommunityToolkit.Maui.Alerts;
#endif

namespace MathSolver;

public partial class AppShell : Shell
{
    private bool _openingSettings;
    private bool _returningFromSettings;

    private SettingsMenuPage? _settingsOverlay;
    private Grid? _settingsOverlayHost;

#if WINDOWS
    private WinUIPopup? _windowsSettingsPopup;
    private WinUIFrameworkElement? _windowsOverlayHostElement;
    private WinUIFrameworkElement? _windowsSettingsPlatformView;

    // Geometry của nút Settings được chụp đúng lúc trước khi TitleActionButtons
    // bị ẩn. Nút này neo ở góc phải TitleView, nên top/right/size không phụ
    // thuộc chiều rộng cửa sổ. Khi maximize/restore chỉ cần đổi kích thước
    // full-window overlay và dùng lại geometry này; tuyệt đối không đo lại
    // một native button đang IsVisible=false vì WinUI giữ tọa độ layout cũ.
    private double _windowsSettingsButtonTop;
    private double _windowsSettingsButtonRight;
    private double _windowsSettingsButtonWidth = 42d;
    private double _windowsSettingsButtonHeight = 42d;
#endif

#if ANDROID
    // Android dùng PopupMenu native neo trực tiếp vào nút bánh răng. Không tạo
    // SettingsMenuPage/bottom-sheet trên điện thoại, nên UI gọn như menu hệ thống.
    private PopupMenu? _androidSettingsPopup;
#endif

    private bool _isShellChromeDimmed;

    // Mỗi lần quay từ một Settings detail về tab chính, WinUI/MAUI đôi lúc
    // hoàn tất logical Pop trước rồi mới cập nhật native Shell chrome. Khi
    // outgoing page từng đặt Shell.TabBarIsVisible=false, native update muộn
    // có thể làm hàng tab chính biến mất dù CurrentPage đã là trang chính.
    // Version này hủy các re-assert cũ khi một navigation mới bắt đầu.
    private int _mainTabBarRestoreVersion;

    // Shell trên WinUI đôi lúc cache text của native TabBar. Khi culture đổi,
    // ShellContent.Title đã đổi trong MAUI nhưng native label chỉ refresh khi
    // người dùng click tab. Version này dùng để re-assert title qua vài layout
    // turn mà không cho callback của culture cũ ghi đè culture mới.
    private int _mainTabLocalizationRefreshVersion;

    private string _activeMainRoute =
        "CalculationPage";

    private bool _isPowerRootCalculationInteractionLocked;

    private bool IsMainInteractionLocked =>
        _isPowerRootCalculationInteractionLocked;


    public AppShell()
    {
        InitializeComponent();


        // Giữ TitleActionButtons luôn trong visual tree. Khi cần ẩn ở trang
        // Settings detail chỉ đổi Opacity/InputTransparent, không IsVisible=false.
        // Nhờ vậy WinUI không dispose/re-create ImageButton qua mỗi lần vào/ra.
        SetSettingsActionPresentation(
            visible: true);

        // Ghi nhận tab ban đầu nhưng không chạy animation khi ứng dụng mở.
        _activeMainRoute =
            GetSelectedMainRoute() ??
            "CalculationPage";

        // Không đưa ShellContent vào legacy source-text tracker. AppShell tự
        // cập nhật title theo stable localization key sau khi JSON culture đã
        // đổi xong, tránh race với AppLanguageManager.LanguageChanged.
        LocalizationService.CultureChanged +=
            OnLocalizationCultureChanged;

        // AppShell tự sở hữu title của 4 main tab bằng stable localization key.
        // Không dựa vào legacy visual-tree translator hay XAML binding ở đây vì
        // native WinUI Shell có thể cache label cũ cho đến lần chọn tab kế tiếp.
        ApplyMainTabLocalizedTitles();

        AppThemeManager.ThemeChanged +=
            OnThemeChanged;

        if (Application.Current is Application application)
        {
            application.RequestedThemeChanged +=
                OnRequestedThemeChanged;
        }

        Routing.RegisterRoute(
            nameof(SettingsPage),
            typeof(SettingsPage));

        Routing.RegisterRoute(
            nameof(HardwarePerformancePage),
            typeof(HardwarePerformancePage));

        Routing.RegisterRoute(
            nameof(AboutPage),
            typeof(AboutPage));

        Routing.RegisterRoute(nameof(AiQuestionBankPage), typeof(AiQuestionBankPage));
        Routing.RegisterRoute(nameof(DataManagementPage), typeof(DataManagementPage));
        Routing.RegisterRoute(nameof(PlayerProfilesPage), typeof(PlayerProfilesPage));
        Routing.RegisterRoute(nameof(QuizAchievementsPage), typeof(QuizAchievementsPage));
        Routing.RegisterRoute(nameof(NotebookPage), typeof(NotebookPage));

        // Chặn navigation ở cấp Shell trước khi native TabBar commit route.
        // IsEnabled trên ShellContent không đủ tin cậy trên WinUI: native tab
        // đôi lúc vẫn phát navigation dù item đã disabled. Navigating là hard guard
        // cho click, keyboard và mọi route change khi đang tính lũy thừa lớn.
        Navigating +=
            OnShellNavigating;

        // Các trang cài đặt chi tiết là global route nằm ngoài cây Shell.
        // Menu cài đặt nhanh không còn là route; nó là visual-tree overlay của tab hiện tại.
        Navigated +=
            OnShellNavigated;

        UpdateSettingsAccessibilityText();
        ApplyShellChromeAppearance();
    }

    private void OnShellNavigating(
        object? sender,
        ShellNavigatingEventArgs args)
    {
        if (!IsMainInteractionLocked ||
            !args.CanCancel)
        {
            return;
        }

        // Hard navigation lock for any long-running operation that owns the
        // current main tab during a large power calculation.
        // This catches WinUI tab clicks even when the native TabBar ignores
        // ShellContent.IsEnabled, as well as keyboard/programmatic navigation.
        // Every new Shell navigation is cancelled until cancellation/completion
        // has fully unwound and the owner releases the interaction lock.
        args.Cancel();
    }

    public void SetPowerRootCalculationInteractionLocked(
        bool isLocked)
    {
        _isPowerRootCalculationInteractionLocked = isLocked;
        ApplyMainInteractionLock();
    }

    private void ApplyMainInteractionLock()
    {
        bool isLocked =
            IsMainInteractionLocked;

        // Keep only the tab that owns the active long-running operation enabled.
        // The selected tab must remain enabled or WinUI Shell can auto-select a
        // different item before the native NavigationView refresh completes.
        ShellContent? activeContent =
            _isPowerRootCalculationInteractionLocked
                ? CalculationShellContent
                : null;

        SetMainTabEnabled(
            CalculationShellContent,
            !isLocked ||
            ReferenceEquals(
                activeContent,
                CalculationShellContent));
        SetMainTabEnabled(
            FormulaShellContent,
            !isLocked ||
            ReferenceEquals(
                activeContent,
                FormulaShellContent));
        SetMainTabEnabled(
            MultiplicationShellContent,
            !isLocked ||
            ReferenceEquals(
                activeContent,
                MultiplicationShellContent));
        SetMainTabEnabled(
            MathPuzzleShellContent,
            !isLocked ||
            ReferenceEquals(
                activeContent,
                MathPuzzleShellContent));

        // WinUI keeps a cached NavigationView model for top-level Shell tabs.
        // Re-map it immediately so the disabled state is reflected in the native
        // tab containers on the first frame of a power calculation.
        RefreshWindowsMainTabEnabledState();

        SettingsButton.IsEnabled = !isLocked;
        SettingsButton.InputTransparent = isLocked;
        UpdateNotebookButtonAvailability();
    }

    private void SetMainTabEnabled(
        ShellContent shellContent,
        bool isEnabled)
    {
        shellContent.IsEnabled = isEnabled;

        // Direct ShellContent children in XAML are represented by implicit
        // ShellSection items at runtime. Keep the wrapper in sync too, both as
        // a logical guard and for compatibility if the TabBar is later changed
        // to explicit ShellSection nodes. Native WinUI refresh is handled once
        // for all tabs by RefreshWindowsMainTabEnabledState().
        foreach (ShellSection section in MainTabBar.Items)
        {
            foreach (ShellContent item in section.Items)
            {
                if (!ReferenceEquals(
                        item,
                        shellContent))
                {
                    continue;
                }

                section.IsEnabled = isEnabled;
                return;
            }
        }
    }

    private void RefreshWindowsMainTabEnabledState()
    {
#if WINDOWS
        // ShellItemHandler.MapTitle() calls MapMenuItems() on WinUI. Although
        // the method name sounds title-specific, MAUI 10.0.60 uses this mapper
        // to rebuild the cached top NavigationView models, including their
        // IsEnabled values. This fixes the implicit ShellSection/ShellContent
        // notification mismatch without replacing MAUI's Shell renderer.
        if (MainTabBar.Handler is not WindowsShellItemHandler shellItemHandler)
        {
            return;
        }

        WindowsShellItemHandler.MapTitle(
            shellItemHandler,
            MainTabBar);

        // Belt-and-suspenders for already-realized WinUI containers. The mapper
        // above updates the cached view models (so future containers are also
        // correct); this additionally updates the live NavigationViewItem now.
        // Keep only the currently selected owner tab enabled while a long-running
        // interaction lock is active. No reflection or custom Shell handler is required.
        if (shellItemHandler.PlatformView is not WinUINavigationView navigationView ||
            navigationView.MenuItemsSource is not System.Collections.IEnumerable menuItems)
        {
            return;
        }

        foreach (object? menuItem in menuItems)
        {
            if (menuItem is null ||
                navigationView.ContainerFromMenuItem(menuItem) is not WinUINavigationViewItem container)
            {
                continue;
            }

            bool isCurrentTab =
                ReferenceEquals(
                    menuItem,
                    navigationView.SelectedItem);

            container.IsEnabled =
                !IsMainInteractionLocked ||
                isCurrentTab;
        }
#endif
    }

    private async void OnNotebookClicked(object? sender, EventArgs e)
    {
        if (IsMainInteractionLocked || !NotebookButton.IsEnabled || !IsMainTabPage(CurrentPage)) return;
        NotebookButton.IsEnabled = false;
        try { await GoToAsync(nameof(NotebookPage)); }
        finally { UpdateNotebookButtonAvailability(); }
    }

    private async void OnSettingsClicked(
        object? sender,
        EventArgs e)
    {
        if (IsMainInteractionLocked ||
            _openingSettings ||
            _returningFromSettings ||
            Shell.Current is null)
        {
            return;
        }

        _openingSettings =
            true;


        try
        {
            // Phản hồi click ngay nhưng KHÔNG chặn việc tạo Popup. Trước đây
            // await toàn bộ animation (~185 ms) rồi mới ToPlatform/Open Popup,
            // nên người dùng cảm giác nút Settings khựng trước khi menu xuất hiện.
            // Animate riêng glyph để geometry của SettingsButtonHost luôn ổn định
            // cho phép đo vị trí neo Popup.
            _ = AnimateSettingsButtonAsync();

            if (IsSettingsRouteOpen())
            {
                await CloseSettingsAsync();
                return;
            }

#if ANDROID
            // Android không dùng overlay SettingsMenuPage. PopupMenu native tự
            // neo vào gear, tự dismiss khi chạm ra ngoài và chỉ hiển thị title.
            // Nếu handler chưa sẵn sàng (trường hợp rất hiếm), đi thẳng vào
            // SettingsPage thay vì fallback sang bottom-sheet lớn.
            if (!ShowAndroidSettingsPopup())
            {
                await NavigateFromAndroidSettingsPopupAsync(
                    nameof(SettingsPage));
            }

#else
            ContentPage? hostPage =
                Shell.Current.CurrentPage as ContentPage;

            if (hostPage?.Content is not Grid hostGrid)
            {
                // Bốn tab chính hiện tại đều dùng Grid làm root. Không thay
                // Content ở runtime để tránh detach/re-attach các native view
                // như GraphicsView trên WinUI.
                return;
            }

            var settingsMenu =
                new SettingsMenuPage();

            _settingsOverlay =
                settingsMenu;

            bool isFullWindowOverlay =
                TryAttachSettingsOverlayToWindow(
                    settingsMenu);

            if (!isFullWindowOverlay)
            {
                Grid.SetRow(
                    settingsMenu,
                    0);

                Grid.SetRowSpan(
                    settingsMenu,
                    Math.Max(
                        1,
                        hostGrid.RowDefinitions.Count));

                Grid.SetColumn(
                    settingsMenu,
                    0);

                Grid.SetColumnSpan(
                    settingsMenu,
                    Math.Max(
                        1,
                        hostGrid.ColumnDefinitions.Count));

                settingsMenu.ZIndex =
                    10000;

                _settingsOverlayHost =
                    hostGrid;

                // Fallback cho các nền tảng không gắn được overlay ở cấp Window.
                // SettingsMenuPage vẫn nằm trên content của tab và Shell chrome
                // được làm tối riêng.
                SetShellChromeDimmed(
                    true);

                hostGrid.Children.Add(
                    settingsMenu);
            }

            // Trên Windows, SettingsMenuPage nằm trong WinUI Popup layer phía
            // trên toàn bộ Shell. Fallback ở nền tảng khác vẫn dùng ContentPage overlay.
            if (!isFullWindowOverlay)
            {
                SetSettingsActionPresentation(
                    visible: true);
            }

            string? requestedRoute =
                await settingsMenu.WaitForCloseAsync();

            RemoveSettingsOverlay();

            if (!string.IsNullOrWhiteSpace(
                    requestedRoute) &&
                Shell.Current is not null)
            {
                // Ẩn bằng Opacity/InputTransparent nhưng KHÔNG tháo
                // TitleActionButtons khỏi visual tree. Điều này tránh WinUI
                // tái tạo ImageButton/behavior sau mỗi lần navigation.
                SetSettingsActionPresentation(
                    visible: false);

                // Hủy mọi re-assert TabBar còn sót từ lần Back trước. Nếu không,
                // một callback trễ có thể làm TabBar ló ra khi Settings detail
                // mới vừa được mở.
                CancelMainTabBarRestore();

                // Chỉ có đúng một lệnh Shell navigation: từ tab hiện tại tới
                // trang chi tiết. Không còn chuỗi ".." rồi push route mới.
                await Shell.Current.GoToAsync(
                    requestedRoute,
                    animate: false);
            }
#endif
        }
        finally
        {
            // Nếu có exception giữa chừng vẫn phải trả visual tree về trạng thái
            // hợp lệ trước khi cho phép bấm Settings lần tiếp theo.
            RemoveSettingsOverlay();


            _openingSettings =
                false;
        }
    }

#if ANDROID
    private bool ShowAndroidSettingsPopup()
    {
        if (SettingsButton.Handler?.PlatformView is not Android.Views.View anchor ||
            anchor.Context is not Android.Content.Context anchorContext)
        {
            return false;
        }

        bool useEnglish =
            AppLanguageManager.CurrentLanguage ==
            AppLanguage.English;

        int popupThemeResource =
            AppThemeManager.IsDarkThemeEffective
                ? Resource.Style.MathSolverPopupMenuDark
                : Resource.Style.MathSolverPopupMenuLight;

        Android.Content.Context popupContext =
            new ContextThemeWrapper(
                anchorContext,
                popupThemeResource);

        // Dynamic Color is optional. When enabled, apply the Material You
        // overlay to this popup-specific Light/Dark context as well so the
        // temporary menu surface follows the same wallpaper palette as the app.
        if (AndroidMaterialYouManager.IsDynamicColorEnabled)
        {
            popupContext =
                Google.Android.Material.Color.DynamicColors
                    .WrapContextIfAvailable(popupContext);
        }

        var popup =
            new PopupMenu(
                popupContext,
                anchor);

        // Android keeps the compact native PopupMenu, but uses the existing
        // project SVG assets as leading icons. No custom popup layout is needed.
        AddAndroidSettingsMenuItem(
            popup,
            anchorContext,
            itemId: 1,
            order: 0,
            title: useEnglish ? "Settings" : "Cài đặt",
            iconResource: Resource.Drawable.settings);

        AddAndroidSettingsMenuItem(
            popup,
            anchorContext,
            itemId: 6,
            order: 1,
            title: LocalizationService.TranslateKey("PlayerProgress.Title"),
            iconResource: Resource.Drawable.player_profile);

        AddAndroidSettingsMenuItem(
            popup,
            anchorContext,
            itemId: 5,
            order: 2,
            title: LocalizationService.TranslateKey("DataManagement.Title"),
            iconResource: Resource.Drawable.database);

        AddAndroidSettingsMenuItem(
            popup,
            anchorContext,
            itemId: 2,
            order: 3,
            title: useEnglish ? "Hardware information" : "Thông tin phần cứng",
            iconResource: Resource.Drawable.hardware_chip);

        AddAndroidSettingsMenuItem(
            popup,
            anchorContext,
            itemId: 3,
            order: 4,
            title: useEnglish ? "About" : "Giới thiệu",
            iconResource: Resource.Drawable.info);

        AddAndroidSettingsMenuItem(
            popup,
            anchorContext,
            itemId: 4,
            order: 5,
            title: useEnglish ? "Reset settings" : "Đặt lại cài đặt",
            iconResource: Resource.Drawable.reset_settings);

        // Framework PopupMenu exposes this from API 29 onward. Pixel 9/API 36
        // therefore shows the leading icons without reflection/custom UI.
        if (OperatingSystem.IsAndroidVersionAtLeast(29))
        {
            popup.SetForceShowIcon(true);
        }

        popup.MenuItemClick +=
            OnAndroidSettingsMenuItemClick;

        popup.DismissEvent +=
            OnAndroidSettingsPopupDismissed;

        _androidSettingsPopup =
            popup;

        popup.Show();
        return true;
    }

    private static void AddAndroidSettingsMenuItem(
        PopupMenu popup,
        Android.Content.Context context,
        int itemId,
        int order,
        string title,
        int iconResource)
    {
        IMenuItem? menuItem =
            popup.Menu?.Add(
                0,
                itemId,
                order,
                title);

        if (menuItem is null)
        {
            return;
        }

        Android.Graphics.Drawables.Drawable? icon =
            context.GetDrawable(iconResource)?.Mutate();

        if (icon is null)
        {
            return;
        }

        // SVGs are shared assets. Tint the generated Android drawable with the
        // current semantic text color so it follows Light/Dark/Dynamic Color.
        Microsoft.Maui.Graphics.Color iconColor =
            ThemeResource.GetColor(
                "TextPrimaryColor",
                "#1F2937");

        icon.SetTint(
            Android.Graphics.Color.Argb(
                ToAndroidColorChannel(iconColor.Alpha),
                ToAndroidColorChannel(iconColor.Red),
                ToAndroidColorChannel(iconColor.Green),
                ToAndroidColorChannel(iconColor.Blue)));

        menuItem.SetIcon(icon);
    }

    private static int ToAndroidColorChannel(
        float channel)
    {
        return (int)Math.Round(
            Math.Clamp(channel, 0f, 1f) *
            255f);
    }

    private async void OnAndroidSettingsMenuItemClick(
        object? sender,
        PopupMenu.MenuItemClickEventArgs e)
    {
        switch (e.Item?.ItemId)
        {
            case 6:
                await NavigateFromAndroidSettingsPopupAsync(nameof(PlayerProfilesPage));
                break;
            case 5:
                await NavigateFromAndroidSettingsPopupAsync(nameof(DataManagementPage));
                break;
            case 1:
                await NavigateFromAndroidSettingsPopupAsync(
                    nameof(SettingsPage));
                break;

            case 2:
                await NavigateFromAndroidSettingsPopupAsync(
                    nameof(HardwarePerformancePage));
                break;

            case 3:
                await NavigateFromAndroidSettingsPopupAsync(
                    nameof(AboutPage));
                break;

            case 4:
                bool useEnglish =
                    AppLanguageManager.CurrentLanguage ==
                    AppLanguage.English;

                Page? currentPage =
                    Shell.Current?.CurrentPage;

                if (currentPage is null)
                {
                    break;
                }

                bool confirmed =
                    await MaterialDialogService.ConfirmAsync(
                        currentPage,
                        useEnglish
                            ? "Reset settings"
                            : "Đặt lại cài đặt",
                        useEnglish
                            ? "Restore theme, font, language and advanced settings to their defaults?"
                            : "Khôi phục chủ đề, phông chữ, ngôn ngữ và cài đặt nâng cao về mặc định?",
                        useEnglish
                            ? "Reset"
                            : "Đặt lại",
                        useEnglish
                            ? "Cancel"
                            : "Hủy");

                if (!confirmed)
                {
                    break;
                }

                AppThemeManager.ResetToDefault();
                AppFontManager.ResetToDefault();
                AppLanguageManager.ResetToDefault();
                DeveloperModeManager.ResetToDefault();
                ResultNumberDisplayMode.ResetToDefault();
#if ANDROID
                AndroidMaterialYouManager.SetDynamicColorEnabled(false);
#endif

                await Snackbar.Make(
                        useEnglish
                            ? "Settings restored"
                            : "Đã khôi phục cài đặt")
                    .Show();
                break;
        }
    }

    private async Task NavigateFromAndroidSettingsPopupAsync(
        string route)
    {
        if (Shell.Current is null)
        {
            return;
        }

        // Giữ cùng navigation contract với Settings overlay trên Windows:
        // ẩn action button khi vào detail và hủy callback restore TabBar cũ.
        SetSettingsActionPresentation(
            visible: false);

        CancelMainTabBarRestore();

        // Detail pages already run their own entry animation; keep Shell's
        // native transition disabled to avoid double motion.
        await Shell.Current.GoToAsync(
            route,
            animate: false);
    }

    private void OnAndroidSettingsPopupDismissed(
        object? sender,
        PopupMenu.DismissEventArgs e)
    {
        if (ReferenceEquals(
                sender,
                _androidSettingsPopup))
        {
            _androidSettingsPopup =
                null;
        }
    }
#endif

    protected override bool OnBackButtonPressed()
    {
        if (_settingsOverlay is not null)
        {
            _ =
                _settingsOverlay.CloseWithAnimationAsync();

            return true;
        }

        return base.OnBackButtonPressed();
    }

    private void RemoveSettingsOverlay()
    {
        SettingsMenuPage? overlay =
            _settingsOverlay;

        Grid? host =
            _settingsOverlayHost;

        _settingsOverlay =
            null;

        _settingsOverlayHost =
            null;

        bool removedFromWindow =
            RemoveSettingsOverlayFromWindow();

        if (!removedFromWindow &&
            overlay is not null &&
            host is not null &&
            host.Children.Contains(
                overlay))
        {
            host.Children.Remove(
                overlay);
        }

        overlay?.ReleaseOverlayState();

        // TabBar chính luôn được giữ nguyên trạng thái hiển thị khi mở/đóng
        // Settings overlay. Không cần restore Shell.TabBarIsVisible ở đây nữa.
        SetShellChromeDimmed(
            false);

        SetSettingsActionPresentation(
            visible: !IsSettingsRouteOpen());
    }

    private bool TryAttachSettingsOverlayToWindow(
        SettingsMenuPage settingsMenu)
    {
#if WINDOWS
        if (Window?.Handler?.PlatformView is not
                WinUIWindow nativeWindow ||
            nativeWindow.Content is not
                WinUIFrameworkElement shellRoot ||
            shellRoot.XamlRoot is null)
        {
            return false;
        }

        var mauiContext =
            Window.Handler.MauiContext;

        if (mauiContext is null)
        {
            return false;
        }

        // Không thay nativeWindow.Content và không re-parent Shell root nữa.
        // Việc bọc lại Window.Content ở runtime có thể phá layout/title-bar
        // của MAUI Shell. WinUI Popup có popup layer riêng và nằm trên XamlRoot.
        WinUIFrameworkElement platformView =
            settingsMenu.ToPlatform(
                mauiContext);

        double overlayWidth =
            Math.Max(
                1d,
                shellRoot.XamlRoot.Size.Width);

        double overlayHeight =
            Math.Max(
                1d,
                shellRoot.XamlRoot.Size.Height);

        platformView.Width =
            overlayWidth;

        platformView.Height =
            overlayHeight;

        platformView.HorizontalAlignment =
            Microsoft.UI.Xaml.HorizontalAlignment.Left;

        platformView.VerticalAlignment =
            Microsoft.UI.Xaml.VerticalAlignment.Top;

        GetWindowsSettingsButtonGeometry(
            shellRoot,
            overlayWidth,
            out double buttonTop,
            out double buttonRight,
            out double buttonWidth,
            out double buttonHeight);

        // Lưu geometry theo right edge để resize/maximize chỉ cần cập nhật
        // kích thước overlay. SettingsButton thật vẫn được giữ trong visual tree
        // xuyên suốt vòng đời popup, tránh mất handler sau nhiều lần navigation.
        _windowsSettingsButtonTop =
            buttonTop;

        _windowsSettingsButtonRight =
            buttonRight;

        _windowsSettingsButtonWidth =
            buttonWidth;

        _windowsSettingsButtonHeight =
            buttonHeight;

        settingsMenu.UseFullWindowOverlayMode(
            overlayWidth,
            overlayHeight,
            _windowsSettingsButtonTop,
            _windowsSettingsButtonRight,
            _windowsSettingsButtonWidth,
            _windowsSettingsButtonHeight);

        var popup =
            new WinUIPopup
            {
                XamlRoot =
                    shellRoot.XamlRoot,

                Child =
                    platformView,

                HorizontalOffset =
                    0d,

                VerticalOffset =
                    0d,

                IsLightDismissEnabled =
                    false
            };

        _windowsSettingsPopup =
            popup;

        _windowsOverlayHostElement =
            shellRoot;

        _windowsSettingsPlatformView =
            platformView;

        shellRoot.SizeChanged +=
            OnWindowsOverlayHostSizeChanged;

        // Giữ SettingsButton thật trong visual tree/layout để không mất handler.
        // Quan trọng: KHÔNG ẩn gear thật trước khi Popup đã có native child.
        // Nếu ẩn ở đây, ToPlatform/WinUI Popup có thể mất vài frame (thậm chí lâu
        // hơn khi UI thread bận), tạo cảm giác gear biến mất rồi mới hiện lại.
        SetSettingsActionPresentation(
            visible: true);

        popup.IsOpen =
            true;

        // Chỉ handoff sau khi Popup đã được yêu cầu mở. Nếu Loaded đã xảy ra
        // đồng bộ trong IsOpen=true thì helper kiểm tra IsLoaded và hoàn tất ngay;
        // nếu chưa, event Loaded sẽ thực hiện handoff ở frame đầu tiên.
        PrepareWindowsSettingsButtonHandoff(
            popup,
            platformView,
            settingsMenu);

        // Native embedding không được phép phụ thuộc hoàn toàn vào MAUI Loaded
        // để chạy animation/lifecycle. Kích hoạt rõ ràng sau khi Popup đã mở.
        settingsMenu.ActivateFullWindowOverlay();

        SetShellChromeDimmed(
            false);

        return true;
#else
        return false;
#endif
    }

#if WINDOWS
    private void PrepareWindowsSettingsButtonHandoff(
        WinUIPopup popup,
        WinUIFrameworkElement platformView,
        SettingsMenuPage settingsMenu)
    {
        // Popup Settings có một gear riêng nằm trên scrim. Handoff chỉ được thực
        // hiện khi native child đã Loaded: gear Shell vẫn hiện trong toàn bộ thời
        // gian ToPlatform/Open Popup, sau đó được thay bởi gear của Popup trong
        // cùng một layout turn. Nhờ vậy không còn khoảng trống 0.5–1 s ở góc phải.
        void CompleteHandoff(
            object? sender,
            Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            platformView.Loaded -=
                CompleteHandoff;

            if (!ReferenceEquals(
                    _windowsSettingsPopup,
                    popup) ||
                popup.IsOpen != true)
            {
                return;
            }

            settingsMenu.ActivateSettingsButtonOpenAnimation(
                SettingsButtonIcon.Scale,
                SettingsButtonIcon.Rotation);

            SetBaseSettingsButtonVisual(
                visible: false);
        }

        platformView.Loaded +=
            CompleteHandoff;

        // Trường hợp WinUI đã load child ngay trong lúc gán Popup.Child, không
        // chờ event kế tiếp. Vẫn kiểm tra identity để không ẩn gear của Shell nếu
        // popup vừa bị đóng bởi một thao tác khác.
        if (platformView.IsLoaded)
        {
            platformView.Loaded -=
                CompleteHandoff;

            if (ReferenceEquals(
                    _windowsSettingsPopup,
                    popup) &&
                popup.IsOpen)
            {
                settingsMenu.ActivateSettingsButtonOpenAnimation(
                    SettingsButtonIcon.Scale,
                    SettingsButtonIcon.Rotation);

                SetBaseSettingsButtonVisual(
                    visible: false);
            }
        }
    }

    private void GetWindowsSettingsButtonGeometry(
        WinUIFrameworkElement shellRoot,
        double overlayWidth,
        out double buttonTop,
        out double buttonRight,
        out double buttonWidth,
        out double buttonHeight)
    {
        // Giá trị fallback chỉ được dùng nếu handler của SettingsButtonHost chưa
        // có platform view. Bình thường host thật luôn đã loaded khi click.
        buttonTop =
            4d;

        buttonRight =
            4d;

        buttonWidth =
            Math.Max(
                42d,
                SettingsButtonHost.Width);

        buttonHeight =
            Math.Max(
                42d,
                SettingsButtonHost.Height);

        // Đo chính Grid 42x42 đang chứa gear, không đo ImageButton trong suốt.
        // Icon thật được center theo SettingsButtonHost; Popup cũng dùng cùng
        // hộp này nên khi chuyển từ gear Shell sang gear Popup không nhảy vài px.
        if (SettingsButtonHost.Handler?.PlatformView is not
                WinUIFrameworkElement nativeSettingsHost ||
            nativeSettingsHost.XamlRoot is null ||
            !ReferenceEquals(
                nativeSettingsHost.XamlRoot,
                shellRoot.XamlRoot))
        {
            return;
        }

        try
        {
            var transform =
                nativeSettingsHost.TransformToVisual(
                    null);

            WindowsPoint origin =
                transform.TransformPoint(
                    new WindowsPoint(
                        0d,
                        0d));

            double measuredWidth =
                nativeSettingsHost.ActualWidth > 0d
                    ? nativeSettingsHost.ActualWidth
                    : 42d;

            double measuredHeight =
                nativeSettingsHost.ActualHeight > 0d
                    ? nativeSettingsHost.ActualHeight
                    : 42d;

            buttonTop =
                Math.Max(
                    0d,
                    origin.Y);

            buttonRight =
                Math.Max(
                    0d,
                    overlayWidth -
                    origin.X -
                    measuredWidth);

            buttonWidth =
                measuredWidth;

            buttonHeight =
                measuredHeight;
        }
        catch (InvalidOperationException)
        {
            // Nếu visual tree đang chuyển trạng thái đúng lúc click, fallback
            // ở trên vẫn giữ menu usable thay vì làm crash ứng dụng.
        }
        catch (ArgumentException)
        {
            // TransformToVisual có thể thất bại nếu visual vừa bị detach.
            // Không để lỗi layout của overlay làm crash Settings.
        }
    }

    private void OnWindowsOverlayHostSizeChanged(
        object sender,
        Microsoft.UI.Xaml.SizeChangedEventArgs e)
    {
        if (_windowsSettingsPopup?.IsOpen != true ||
            _windowsSettingsPlatformView is not
                WinUIFrameworkElement platformView ||
            _settingsOverlay is not
                SettingsMenuPage settingsMenu ||
            sender is not
                WinUIFrameworkElement shellRoot ||
            shellRoot.XamlRoot is null)
        {
            return;
        }

        double overlayWidth =
            Math.Max(
                1d,
                shellRoot.XamlRoot.Size.Width);

        double overlayHeight =
            Math.Max(
                1d,
                shellRoot.XamlRoot.Size.Height);

        platformView.Width =
            overlayWidth;

        platformView.Height =
            overlayHeight;

        // Dùng geometry neo theo cạnh phải đã chụp lúc mở popup. Right/top/size
        // ổn định khi maximize/restore, còn overlayWidth/Height luôn lấy mới.
        settingsMenu.UpdateFullWindowOverlayLayout(
            overlayWidth,
            overlayHeight,
            _windowsSettingsButtonTop,
            _windowsSettingsButtonRight,
            _windowsSettingsButtonWidth,
            _windowsSettingsButtonHeight);
    }
#endif

    private bool RemoveSettingsOverlayFromWindow()
    {
#if WINDOWS
        WinUIPopup? popup =
            _windowsSettingsPopup;

        WinUIFrameworkElement? hostElement =
            _windowsOverlayHostElement;

        _windowsSettingsPopup =
            null;

        _windowsOverlayHostElement =
            null;

        _windowsSettingsPlatformView =
            null;

        _windowsSettingsButtonTop =
            0d;

        _windowsSettingsButtonRight =
            0d;

        _windowsSettingsButtonWidth =
            42d;

        _windowsSettingsButtonHeight =
            42d;

        if (hostElement is not null)
        {
            hostElement.SizeChanged -=
                OnWindowsOverlayHostSizeChanged;
        }

        if (popup is null)
        {
            SetBaseSettingsButtonVisual(
                visible: true);

            return false;
        }

        popup.IsOpen =
            false;

        popup.Child =
            null;

        // Popup gear đã biến mất; trả lại duy nhất gear thật của Shell.
        SetBaseSettingsButtonVisual(
            visible: true);

        return true;
#else
        return false;
#endif
    }

    private async Task AnimateSettingsButtonAsync()
    {
        // Chỉ animate vector glyph, không transform SettingsButtonHost. Host là
        // mốc đo tọa độ để neo WinUI Popup; giữ host bất động vừa tránh pixel
        // drift vừa cho phép mở Popup song song với animation click.
        const double restScale = 0.833333d;

        SettingsButtonIcon.CancelAnimations();

        try
        {
            await Task.WhenAll(
                SettingsButtonIcon.ScaleToAsync(
                    0.72d,
                    65,
                    Easing.CubicOut),

                SettingsButtonIcon.RotateToAsync(
                    18d,
                    65,
                    Easing.CubicOut));

            await Task.WhenAll(
                SettingsButtonIcon.ScaleToAsync(
                    restScale,
                    105,
                    Easing.CubicOut),

                SettingsButtonIcon.RotateToAsync(
                    0d,
                    105,
                    Easing.CubicOut));
        }
        catch (OperationCanceledException)
        {
            // Một click/theme/navigation mới có thể cancel animation cũ. Đây là
            // trạng thái UI bình thường, không được làm ảnh hưởng flow mở menu.
        }
        catch (InvalidOperationException exception)
        {
            // Animation chỉ là phản hồi thị giác. Nếu native view vừa chuyển
            // trạng thái trong lúc Popup được attach thì bỏ animation, không để
            // lỗi phụ ảnh hưởng việc mở SettingsMenuPage.
            System.Diagnostics.Debug.WriteLine(
                $"Settings button animation skipped: {exception.Message}");
        }
        finally
        {
            SettingsButtonIcon.Scale =
                restScale;

            SettingsButtonIcon.Rotation =
                0d;
        }
    }

    private void OnLocalizationCultureChanged(
        object? sender,
        EventArgs e)
    {
        int refreshVersion =
            Interlocked.Increment(
                ref _mainTabLocalizationRefreshVersion);

        Dispatcher.Dispatch(
            () =>
            {
                ApplyMainTabLocalizedTitles();
                UpdateSettingsAccessibilityText();

                _ = ReassertMainTabLocalizedTitlesAsync(
                    refreshVersion);
            });
    }

    private void ApplyMainTabLocalizedTitles()
    {
        ReassertShellContentTitle(
            CalculationShellContent,
            LocalizationService.TranslateKey(
                "Tabs.Solve"));

        ReassertShellContentTitle(
            MathPuzzleShellContent,
            LocalizationService.TranslateKey(
                "Tabs.MathPuzzle"));

        ReassertShellContentTitle(
            FormulaShellContent,
            LocalizationService.TranslateKey(
                "Tabs.Formulas"));

        ReassertShellContentTitle(
            MultiplicationShellContent,
            LocalizationService.TranslateKey(
                "Tabs.TimesTables"));

        // TabBar là ShellItem/BindableObject, không phải VisualElement nên không
        // có InvalidateMeasure(). Chỉ invalidate AppShell (VisualElement) là đủ để
        // ép Shell đo/layout lại sau khi các ShellContent.Title đã được re-assert.
        InvalidateMeasure();
    }

    private async Task ReassertMainTabLocalizedTitlesAsync(
        int refreshVersion)
    {
        // Pass đầu đã chạy đồng bộ ở event CultureChanged. Hai pass sau vượt qua
        // binding/layout turn và native WinUI composition turn. Đây là đúng nơi
        // bug cũ xảy ra ngẫu nhiên khi đổi language trong Settings overlay.
        await Task.Yield();

        if (refreshVersion !=
            Volatile.Read(
                ref _mainTabLocalizationRefreshVersion))
        {
            return;
        }

        ApplyMainTabLocalizedTitles();

        await Task.Delay(
            32);

        if (refreshVersion !=
            Volatile.Read(
                ref _mainTabLocalizationRefreshVersion))
        {
            return;
        }

        ApplyMainTabLocalizedTitles();
    }

    private static void ReassertShellContentTitle(
        ShellContent shellContent,
        string localizedTitle)
    {
        // Nếu binding đã cập nhật Title trước callback này, gán lại cùng chuỗi
        // sẽ không phát PropertyChanged và native Shell có thể tiếp tục cache.
        // Zero-width space tạo một thay đổi property thật nhưng không tạo nháy
        // text; ngay sau đó trả về title chuẩn trong cùng UI turn.
        shellContent.Title =
            localizedTitle + "\u200B";

        shellContent.Title =
            localizedTitle;
    }

    private void OnThemeChanged(
        object? sender,
        EventArgs e)
    {
        Dispatcher.Dispatch(() =>
        {
            SettingsButtonIcon.RefreshThemeColor();
            ApplyShellChromeAppearance();
        });
    }

    private void OnRequestedThemeChanged(
        object? sender,
        AppThemeChangedEventArgs e)
    {
        Dispatcher.Dispatch(() =>
        {
            SettingsButtonIcon.RefreshThemeColor();
            ApplyShellChromeAppearance();
        });
    }

    private void SetBaseSettingsButtonVisual(
        bool visible)
    {
        // Popup Windows có một Settings button riêng nằm trên scrim để người
        // dùng có thể bấm lại và đóng menu. Nếu vẫn vẽ button/icon thật của
        // Shell ở bên dưới, hai glyph gần như trùng nhau qua lớp scrim và tạo
        // cảm giác icon bị đè/dày. Chỉ đổi Opacity: control thật vẫn ở nguyên
        // visual tree và vẫn giữ layout/handler ổn định.
        double opacity =
            visible
                ? 1d
                : 0d;

        if (visible)
        {
            // Gear thật của Shell bị ẩn trong lúc Popup mở. Nếu theme đã đổi
            // trong thời gian đó, refresh màu TRƯỚC khi đưa Opacity về 1 để
            // không lóe/mất icon do giữ Fill của theme cũ.
            SettingsButtonIcon.RefreshThemeColor();
        }

        SettingsButton.Opacity =
            opacity;

        SettingsButtonIcon.Opacity =
            opacity;
    }

    private void SetSettingsActionPresentation(
        bool visible)
    {
        // Không dùng IsVisible để ẩn TitleActionButtons. IsVisible=false khiến
        // WinUI Shell có thể detach/recreate native ImageButton sau nhiều vòng
        // detail -> Back. Giữ nguyên visual tree và chỉ đổi Opacity/InputTransparent.
        TitleActionButtons.IsVisible =
            true;

        TitleActionButtons.Opacity =
            visible
                ? 1d
                : 0d;

        TitleActionButtons.InputTransparent =
            !visible;

        SettingsButton.IsEnabled =
            visible && !IsMainInteractionLocked;
        SettingsButton.InputTransparent =
            !visible || IsMainInteractionLocked;
        UpdateNotebookButtonAvailability();

    }

    private void UpdateNotebookButtonAvailability()
    {
        bool enabled = !IsMainInteractionLocked && !TitleActionButtons.InputTransparent;
        NotebookButton.IsEnabled = enabled;
        NotebookButton.InputTransparent = !enabled;
    }

    private void SetShellChromeDimmed(
        bool isDimmed)
    {
        if (_isShellChromeDimmed == isDimmed)
        {
            return;
        }

        _isShellChromeDimmed =
            isDimmed;

        ApplyShellChromeAppearance();
    }

    private void ApplyShellChromeAppearance()
    {
        ShellTitleScrim.IsVisible =
            _isShellChromeDimmed;

#if ANDROID
        // Material 3 BottomNavigationView: map the app palette to Material-like
        // surface / primary / on-surface-variant roles. The active indicator,
        // ripple and label state are rendered by MAUI's Material 3 Shell handler.
        const string tabBackgroundKey = "SurfaceColor";
        const string tabForegroundKey = "PrimaryColor";
        const string tabUnselectedKey = "TextSecondaryColor";
#else
        // Keep the established WinUI Shell palette exactly as before.
        const string tabBackgroundKey = "ShellBackgroundColor";
        const string tabForegroundKey = "ShellForegroundColor";
        const string tabUnselectedKey = "ShellUnselectedColor";
#endif

        if (TryGetThemeColor(
                tabBackgroundKey,
                out Color shellBackgroundColor))
        {
            Shell.SetTabBarBackgroundColor(
                MainTabBar,
                _isShellChromeDimmed
                    ? BlendColorWithBlack(
                        shellBackgroundColor,
                        0.4f)
                    : shellBackgroundColor);
        }

        if (TryGetThemeColor(
                tabForegroundKey,
                out Color shellForegroundColor))
        {
            Color dimmedForegroundColor =
                _isShellChromeDimmed
                    ? BlendColorWithBlack(
                        shellForegroundColor,
                        0.4f)
                    : shellForegroundColor;

            Shell.SetTabBarForegroundColor(
                MainTabBar,
                dimmedForegroundColor);

            Shell.SetTabBarTitleColor(
                MainTabBar,
                dimmedForegroundColor);
        }

        if (TryGetThemeColor(
                tabUnselectedKey,
                out Color shellUnselectedColor))
        {
            Shell.SetTabBarUnselectedColor(
                MainTabBar,
                _isShellChromeDimmed
                    ? BlendColorWithBlack(
                        shellUnselectedColor,
                        0.4f)
                    : shellUnselectedColor);
        }
    }

    private static Color BlendColorWithBlack(
        Color source,
        float blackAmount)
    {
        float clampedBlackAmount =
            Math.Clamp(
                blackAmount,
                0f,
                1f);

        float retainedAmount =
            1f - clampedBlackAmount;

        return new Color(
            source.Red * retainedAmount,
            source.Green * retainedAmount,
            source.Blue * retainedAmount,
            source.Alpha);
    }

    private static bool TryGetThemeColor(
        string resourceKey,
        out Color color)
    {
        color =
            Colors.Transparent;

        if (Application.Current?.Resources is not
            ResourceDictionary resources)
        {
            return false;
        }

        return TryGetThemeColor(
            resources,
            resourceKey,
            out color);
    }

    private static bool TryGetThemeColor(
        ResourceDictionary resources,
        string resourceKey,
        out Color color)
    {
        // Mỗi phương thức có tham số out phải gán giá trị trên mọi
        // nhánh thoát, kể cả khi không tìm thấy resource.
        color =
            Colors.Transparent;

        if (resources.TryGetValue(
                resourceKey,
                out object? resourceValue))
        {
            if (resourceValue is Color resourceColor)
            {
                color =
                    resourceColor;

                return true;
            }

            if (resourceValue is SolidColorBrush resourceBrush)
            {
                color =
                    resourceBrush.Color;

                return true;
            }
        }

        // MergedDictionaries có kiểu ICollection<ResourceDictionary>,
        // nên không thể truy cập trực tiếp bằng toán tử [index].
        // Chép sang List để duyệt ngược theo đúng thứ tự ưu tiên.
        var mergedDictionaries =
            new List<ResourceDictionary>(
                resources.MergedDictionaries);

        for (int index =
                 mergedDictionaries.Count - 1;
             index >= 0;
             index--)
        {
            if (TryGetThemeColor(
                    mergedDictionaries[index],
                    resourceKey,
                    out color))
            {
                return true;
            }
        }

        return false;
    }

    private void UpdateSettingsAccessibilityText()
    {
        ToolTipProperties.SetText(
            SettingsButton,
            LocalizationService.Translate(
                "Cài đặt giao diện"));

        SemanticProperties.SetDescription(
            SettingsButton,
            LocalizationService.Translate(
                "Mở cài đặt giao diện"));
    }

    private void OnShellNavigated(
        object? sender,
        ShellNavigatedEventArgs e)
    {
        // TabBar chính vẫn có thể bấm khi Settings overlay đang mở. Nếu người
        // dùng chuyển sang tab khác, đóng overlay của tab cũ để không giữ một
        // WaitForCloseAsync treo và để lần quay lại tab cũ không còn lớp phủ.
        if (_settingsOverlay is not null)
        {
            SetSettingsActionPresentation(
                visible: true);

            _ =
                _settingsOverlay.CloseWithAnimationAsync();

            UpdateSettingsAccessibilityText();
            return;
        }

        bool settingsOpen =
            IsSettingsRouteOpen();

        SetSettingsActionPresentation(
            visible: !settingsOpen);

        // Dùng CurrentPage làm nguồn sự thật cho TabBar. CurrentState.Location
        // có thể trễ một nhịp trong đúng race PlatformView-null của WinUI,
        // trong khi CurrentPage đã là tab chính. Vì vậy chỉ cần thấy một trong
        // bốn main page là lập tức re-assert TabBar=true vài lần qua các frame.
        if (IsMainTabPage(CurrentPage))
        {
            ScheduleMainTabBarRestore();
        }
        else
        {
            CancelMainTabBarRestore();
        }

        UpdateSettingsAccessibilityText();

        // Không chạy animation trong Navigated. Mỗi trang tự quyết định
        // transition đúng một lần trong OnAppearing bằng route cuối đã hiển thị.
    }

    public bool TryConsumeMainTabTransition(
        string pageRoute,
        out int direction)
    {
        direction =
            0;

        int targetIndex =
            GetMainRouteIndex(
                pageRoute);

        if (targetIndex < 0 ||
            string.Equals(
                _activeMainRoute,
                pageRoute,
                StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        int currentIndex =
            GetMainRouteIndex(
                _activeMainRoute);

        // OnAppearing của chính trang đích là nguồn sự thật duy nhất.
        // Không phụ thuộc Shell.Navigating/CurrentItem vì hai sự kiện đó
        // có thể không phát theo cùng thứ tự trên Windows và Android.
        direction =
            targetIndex >= currentIndex
                ? 1
                : -1;

        // Commit trước khi trả về. Dù OnAppearing bị gọi lặp, cùng route
        // không thể nhận animation lần thứ hai.
        _activeMainRoute =
            pageRoute;

        return true;
    }

    public async Task CloseSettingsAsync(
        Page? sourcePage = null)
    {
        if (_returningFromSettings ||
            Shell.Current is null)
        {
            return;
        }

        if (!IsSettingsRouteOpen())
        {
            // Có thể logical Pop của một lệnh trước đã hoàn tất nhưng native
            // Shell chrome chưa kịp phục hồi. Không pop thêm; chỉ sửa TabBar.
            if (IsMainTabPage(CurrentPage))
            {
                ScheduleMainTabBarRestore();
            }

            return;
        }

        // Có trường hợp CloseSettingsAsync được gọi từ nút Settings của Shell
        // mà không truyền sourcePage. Chụp page detail hiện tại ngay từ đầu để
        // mọi retry đều biết chính xác page nào được phép đóng; nếu logical pop
        // đã đổi CurrentPage thì sẽ không bao giờ pop thêm tab chính.
        sourcePage ??=
            CurrentPage;

        // Nếu một lần back khác đã thắng race và CurrentPage không còn là
        // trang phát lệnh nữa thì không pop thêm lần thứ hai. Đây là guard
        // quan trọng cho WinUI, nơi handler có thể bị disconnect trong lúc
        // Shell đang hoàn tất một navigation trước đó.
        if (sourcePage is not null &&
            !ReferenceEquals(
                CurrentPage,
                sourcePage))
        {
            ReleaseSettingsTabBarOverrideIfDetached(
                sourcePage);

            if (IsMainTabPage(CurrentPage))
            {
                ScheduleMainTabBarRestore();
            }

            return;
        }

        _returningFromSettings = true;

        try
        {
            // Exit animation vừa kết thúc có thể vẫn còn một layout pass của
            // WinUI trong queue. Nhường đúng một UI turn trước khi pop để
            // tránh đụng handler đang ở pha disconnect/reconnect.
            await Task.Yield();

            if (sourcePage is not null &&
                !ReferenceEquals(
                    CurrentPage,
                    sourcePage))
            {
                return;
            }

#if WINDOWS
            // WinUI có một race hiếm trong MAUI Shell: PopAsync có thể đã đổi
            // CurrentPage về tab chính nhưng native transition vẫn tiếp tục dùng
            // PlatformView của page detail vừa bị disconnect. Khi đó MAUI ném
            // "PlatformView cannot be null here" dù logical navigation đã xong.
            //
            // Không để exception đó thoát ra ngoài. Thay vào đó serialize việc
            // back, chờ handler sẵn sàng, retry khi thật sự chưa pop, và coi là
            // thành công nếu Shell đã chuyển CurrentPage về trang chính.
            await CloseSettingsOnWindowsAsync(
                sourcePage);
#else
            // Android detail pages already animate their content out before the
            // logical pop, so avoid stacking a second Shell transition.
            await GoToAsync(
                "..",
                animate: false);
#endif
        }
        finally
        {
            _returningFromSettings = false;

            Dispatcher.Dispatch(() =>
            {
                SetSettingsActionPresentation(
                    visible: !IsSettingsRouteOpen());

                // Nếu logical pop đã thắng race thì outgoing detail không còn
                // là CurrentPage. Xóa luôn attached override false trên page đó
                // để một native callback trễ không thể áp lại trạng thái ẩn.
                ReleaseSettingsTabBarOverrideIfDetached(
                    sourcePage);

                if (IsMainTabPage(CurrentPage))
                {
                    ScheduleMainTabBarRestore();
                }
            });
        }
    }

    private static bool IsMainTabPage(Page? page) =>
        page is CalculationPage or
            MathPuzzlePage or
            FormulaPage or
            MultiplicationTablePage;

    private void ReleaseSettingsTabBarOverrideIfDetached(
        Page? sourcePage)
    {
        if (sourcePage is null ||
            ReferenceEquals(
                CurrentPage,
                sourcePage))
        {
            return;
        }

        // Detail page chỉ được quyền ẩn TabBar trong lúc nó thực sự active.
        // Khi đã pop khỏi CurrentPage, trả attached property về true.
        Shell.SetTabBarIsVisible(
            sourcePage,
            true);
    }

    private void CancelMainTabBarRestore()
    {
        unchecked
        {
            _mainTabBarRestoreVersion++;
        }
    }

    private void ScheduleMainTabBarRestore()
    {
        int version;

        unchecked
        {
            version =
                ++_mainTabBarRestoreVersion;
        }

        // Re-assert ngay lập tức, rồi thêm vài lần sau các layout/composition
        // turn của WinUI. Đây không phải polling dài hạn; tổng cửa sổ chỉ vài
        // trăm ms, đủ phủ race native Shell chrome sau PopAsync.
        RestoreMainTabBarVisibilityNow(
            version);

        _ = RestoreMainTabBarVisibilityAfterNavigationAsync(
            version);
    }

    private async Task RestoreMainTabBarVisibilityAfterNavigationAsync(
        int version)
    {
        int[] delays =
        [
            24,
            56,
            120,
            240
        ];

        foreach (int delay in delays)
        {
            await Task.Delay(
                delay);

            if (version !=
                _mainTabBarRestoreVersion)
            {
                return;
            }

            Dispatcher.Dispatch(() =>
                RestoreMainTabBarVisibilityNow(
                    version));
        }
    }

    private void RestoreMainTabBarVisibilityNow(
        int version)
    {
        if (version !=
            _mainTabBarRestoreVersion)
        {
            return;
        }

        Page? currentPage =
            CurrentPage;

        if (!IsMainTabPage(
                currentPage))
        {
            return;
        }
#if ANDROID
        // A false/true pulse queues Remove/Replace fragment transactions for
        // Android's bottom tabs. Reapply the current policy without removing them.
        Shell.SetTabBarIsVisible(
            currentPage,
            currentPage is not CalculationPage { KeepMatrixNavigationCompact: true });
        MainTabBar.Handler?.UpdateValue(Shell.TabBarIsVisibleProperty.PropertyName);
#else

        // Native Shell chrome có state riêng. Nếu attached property của main
        // page vốn đã là true thì gán true lần nữa có thể không phát
        // PropertyChanged. Pulse false -> true trong cùng UI turn để buộc Shell
        // đồng bộ lại nhưng final state vẫn là visible trước frame kế tiếp.
        Shell.SetTabBarIsVisible(
            currentPage,
            false);

        Shell.SetTabBarIsVisible(
            currentPage,
            true);
#endif
    }

#if WINDOWS
    private async Task CloseSettingsOnWindowsAsync(
        Page? sourcePage)
    {
        const int maxAttempts = 4;

        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            // Một PopAsync trước đó có thể đã hoàn tất phần logical của Shell
            // trước khi native layer ném lỗi. Nếu page detail không còn là
            // CurrentPage thì tuyệt đối không pop thêm lần nữa.
            if (!IsSettingsRouteOpen() ||
                (sourcePage is not null &&
                 !ReferenceEquals(
                     CurrentPage,
                     sourcePage)))
            {
                return;
            }

            if (Navigation.NavigationStack.Count <= 1)
            {
                RestoreSettingsPageVisualState(
                    sourcePage);

                System.Diagnostics.Debug.WriteLine(
                    "[Settings] Back skipped: navigation stack no longer contains a detail page.");

                return;
            }

            // Đừng bắt đầu PopAsync trong đúng frame mà Shell/Page handler đang
            // detach/reattach. Đây chỉ là pre-check; race vẫn được catch bên dưới.
            if (!IsSettingsNavigationPlatformReady(
                    sourcePage))
            {
                await DelaySettingsBackRetryAsync(
                    attempt);

                continue;
            }

            try
            {
                await Navigation.PopAsync(
                    animated: false);

                return;
            }
            catch (InvalidOperationException exception)
                when (IsPlatformViewNullException(
                    exception))
            {
                // Quan trọng: PopAsync của MAUI có thể đổi CurrentPage trước rồi
                // mới fail ở native WinUI cleanup. Sau một UI turn, kiểm tra lại
                // logical state trước khi quyết định retry.
                await DelaySettingsBackRetryAsync(
                    attempt);

                if (!IsSettingsRouteOpen() ||
                    (sourcePage is not null &&
                     !ReferenceEquals(
                         CurrentPage,
                         sourcePage)))
                {
                    System.Diagnostics.Debug.WriteLine(
                        $"[Settings] Suppressed WinUI PlatformView-null after logical back completed (attempt {attempt + 1}).");

                    return;
                }

                System.Diagnostics.Debug.WriteLine(
                    $"[Settings] WinUI PlatformView-null before back completed; retry {attempt + 1}/{maxAttempts}.");
            }
        }

        // Nếu handler không ổn định sau nhiều UI turns thì giữ nguyên detail page
        // thay vì crash hoặc pop một page khác. Exit animation đã làm content mờ,
        // nên restore visual state để người dùng có thể bấm Back lại.
        RestoreSettingsPageVisualState(
            sourcePage);

        System.Diagnostics.Debug.WriteLine(
            "[Settings] Back deferred: WinUI navigation handler did not become stable in time.");
    }

    private bool IsSettingsNavigationPlatformReady(
        Page? sourcePage)
    {
        if (Handler?.PlatformView is null ||
            Window?.Handler?.PlatformView is null)
        {
            return false;
        }

        if (sourcePage is not null &&
            sourcePage.Handler?.PlatformView is null)
        {
            return false;
        }

        return true;
    }

    private static bool IsPlatformViewNullException(
        InvalidOperationException exception)
    {
        const string platformViewNullMessage =
            "PlatformView cannot be null here";

        Exception? current =
            exception;

        while (current is not null)
        {
            if (current.Message.Contains(
                    platformViewNullMessage,
                    StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            current =
                current.InnerException;
        }

        return false;
    }

    private static async Task DelaySettingsBackRetryAsync(
        int attempt)
    {
        // 24/48/72/96 ms: đủ để qua ít nhất một WinUI composition/layout turn
        // nhưng không tạo cảm giác Back bị trễ đối với người dùng.
        int delayMilliseconds =
            24 * (attempt + 1);

        await Task.Delay(
            delayMilliseconds);
    }

    private static void RestoreSettingsPageVisualState(
        Page? sourcePage)
    {
        if (sourcePage is not ContentPage contentPage ||
            contentPage.Content is not VisualElement content)
        {
            return;
        }

        content.CancelAnimations();
        content.Opacity =
            1d;
        content.TranslationX =
            0d;
        content.TranslationY =
            0d;
        content.Scale =
            1d;
        content.InputTransparent =
            false;
    }
#endif

    private static bool IsSettingsRouteOpen()
    {
        string location =
            Shell.Current?.CurrentState.Location.OriginalString ??
            string.Empty;

        // AI authoring/review and PDF export share the settings/hardware chrome and Back
        // recovery, including hiding the floating Windows settings action.
        // Review/PDF are pushed as pages rather than through registered routes.
        return Shell.Current?.CurrentPage is QuizPdfPage or AiQuestionReviewPage or QuizAchievementsPage || location.Contains(
                   nameof(AiQuestionBankPage),
                   StringComparison.OrdinalIgnoreCase) ||
               location.Contains(
                   nameof(DataManagementPage),
                   StringComparison.OrdinalIgnoreCase) ||
               location.Contains(
                   nameof(PlayerProfilesPage),
                   StringComparison.OrdinalIgnoreCase) ||
               location.Contains(
                   nameof(SettingsPage),
                   StringComparison.OrdinalIgnoreCase) ||
               location.Contains(
                   nameof(HardwarePerformancePage),
                   StringComparison.OrdinalIgnoreCase) ||
               location.Contains(
                   nameof(AboutPage),
                   StringComparison.OrdinalIgnoreCase);
    }

    private string? GetSelectedMainRoute()
    {
        ShellSection? selectedSection =
            MainTabBar.CurrentItem;

        ShellContent? selectedContent =
            selectedSection?.CurrentItem;

        if (ReferenceEquals(
                selectedContent,
                CalculationShellContent))
        {
            return "CalculationPage";
        }

        if (ReferenceEquals(
                selectedContent,
                MathPuzzleShellContent))
        {
            return "MathPuzzlePage";
        }

        if (ReferenceEquals(
                selectedContent,
                FormulaShellContent))
        {
            return "FormulaPage";
        }

        if (ReferenceEquals(
                selectedContent,
                MultiplicationShellContent))
        {
            return "MultiplicationTablePage";
        }

        string candidateLocation =
            selectedContent?.Route ??
            selectedSection?.Route ??
            CurrentState.Location.OriginalString;

        return GetMainRoute(
            candidateLocation);
    }

    private static int GetMainRouteIndex(
        string route)
    {
        return route switch
        {
            "CalculationPage" => 0,
            "MathPuzzlePage" => 1,
            "FormulaPage" => 2,
            "MultiplicationTablePage" => 3,
            _ => -1
        };
    }

    private static string? GetMainRoute(
        string location)
    {
        string[] mainRoutes =
        [
            "CalculationPage",
            "MathPuzzlePage",
            "FormulaPage",
            "MultiplicationTablePage"
        ];

        foreach (string route in mainRoutes)
        {
            if (location.Contains(
                    route,
                    StringComparison.OrdinalIgnoreCase))
            {
                return route;
            }
        }

        return null;
    }
}
