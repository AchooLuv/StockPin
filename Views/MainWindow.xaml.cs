namespace StockPin.Views;

using System.Security.Cryptography;
using System.Windows.Interop;
using System.Windows.Media.Animation;

public partial class MainWindow : Window
{
    private static readonly SolidColorBrush ClickThrough = CreateClickThrough();

    private readonly MainViewModel _vm;
    private readonly AppConfig _config;
    private ContextMenu? _menu;
    private StockEntry? _ctxStock;
    private bool _allowClose;
    private bool _chromeVisible = true;
    private double? _verticalLeft;
    private double? _verticalTop;
    private UpdateInfo? _update;
    private bool _updateChecking;
    private bool _updating;
    private DispatcherTimer? _updateTimer;

    private int _backdropTheme = -1;
    private LinearGradientBrush? _plate;
    private GradientStop? _plateTop;
    private GradientStop? _plateBottom;
    private SolidColorBrush? _plateBorder;
    private Color _plateTopColor;
    private Color _plateBottomColor;
    private Color _plateBorderColor;

    public MainWindow(MainViewModel vm, AppConfig config)
    {
        InitializeComponent();
        _vm = vm;
        _config = config;
        DataContext = vm;

        Topmost = true;

        Loaded += OnLoaded;
        Closing += OnClosing;
        PreviewKeyDown += OnPreviewKeyDown;
        SizeChanged += (_, _) => ClampToScreen();
        BuildMenu();
    }

    private static App Host => App.Current;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ApplyWorkAreaLimits();

        if (_config.Left is double left && _config.Top is double top)
        {
            Left = left;
            Top = top;
            ClampToScreen();
        }
        else
        {
            MoveToDefaultPosition();
            Host.SavePanelPosition(Left, Top);
        }

        ApplyMode();

        if (!_config.Horizontal)
        {
            _verticalLeft = Left;
            _verticalTop = Top;
        }

        var src = PresentationSource.FromVisual(this);
        if (src?.CompositionTarget == null)
            Log.Warn("panel has no composition target; DPI scaling may be wrong");

        RefreshLockState();
        RefreshBackdrop();

        _ = CheckForUpdatesAsync();
        _updateTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(24) };
        _updateTimer.Tick += async (_, _) => await CheckForUpdatesAsync(force: true);
        _updateTimer.Start();
    }

    /// <summary>
    /// Paints the translucent plate behind the text. 0% keeps the pure-text look;
    /// higher values guarantee readability over games / busy wallpapers.
    /// </summary>
    public void RefreshBackdrop()
    {
        var palette = ThemeManager.CurrentPalette;
        double strength = Math.Clamp(_config.Backdrop, 0, 100) / 100.0;

        if (strength <= 0.005)
        {
            Root.Background = ClickThrough;
            Root.BorderThickness = new Thickness(0);
            Root.CornerRadius = new CornerRadius(0);
            return;
        }

        // Build the plate once per theme, then only mutate the alpha values while
        // the backdrop slider moves. This avoids a new brush per slider tick.
        if (_plate == null || _backdropTheme != ThemeManager.Current)
        {
            _backdropTheme = ThemeManager.Current;
            _plateTopColor = ThemePalette.Parse(palette.BgTop);
            _plateBottomColor = ThemePalette.Parse(palette.BgBottom);
            _plateBorderColor = ThemePalette.Parse(palette.Border);

            _plateTop = new GradientStop(WithAlpha(_plateTopColor, 255), 0);
            _plateBottom = new GradientStop(WithAlpha(_plateBottomColor, 255), 1);
            _plate = new LinearGradientBrush(new GradientStopCollection { _plateTop, _plateBottom },
                new Point(0, 0), new Point(0.55, 1));
            _plateBorder = new SolidColorBrush(WithAlpha(_plateBorderColor, 255));
        }

        byte alpha = (byte)Math.Round(255 * strength);
        _plateTop!.Color = WithAlpha(_plateTopColor, alpha);
        _plateBottom!.Color = WithAlpha(_plateBottomColor, alpha);
        _plateBorder!.Color = WithAlpha(_plateBorderColor, (byte)Math.Min(255, 150 + 105 * strength));

        Root.Background = _plate;
        Root.BorderBrush = _plateBorder;
        Root.BorderThickness = new Thickness(1);
        Root.CornerRadius = new CornerRadius(12);
    }

    private static SolidColorBrush CreateClickThrough()
    {
        var brush = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
        brush.Freeze();
        return brush;
    }

    private static Color WithAlpha(Color color, byte alpha)
        => Color.FromArgb(alpha, color.R, color.G, color.B);

    private void ApplyWorkAreaLimits()
    {
        var area = WorkArea();
        MaxHeight = Math.Max(240, area.Height - 48);
        StockScroll.MaxHeight = Math.Max(150, area.Height * 0.56);
    }

    public void RefreshLockState()
    {
        var buttonBg = TryFindResource("ButtonBg") as Brush ?? Brushes.White;
        var buttonText = TryFindResource("ButtonText") as Brush ?? Brushes.Black;
        var muted = TryFindResource("TextMuted") as Brush ?? Brushes.Gray;

        // Pinned: upright pin on a solid chip. Unpinned: lying pin, muted, no chip.
        string glyph = _config.Locked ? "\uE840" : "\uE718";
        string tip = _config.Locked ? "取消固定" : "固定面板位置";
        LockGlyph.Text = glyph;
        HLockGlyph.Text = glyph;
        LockButton.ToolTip = tip;
        HLockButton.ToolTip = tip;
        LockGlyph.Foreground = _config.Locked ? buttonText : muted;
        HLockGlyph.Foreground = _config.Locked ? buttonText : muted;
        LockButton.Background = _config.Locked ? buttonBg : Brushes.Transparent;
        HLockButton.Background = _config.Locked ? buttonBg : Brushes.Transparent;
        Root.Cursor = _config.Locked ? Cursors.Arrow : Cursors.SizeAll;
    }

    /// <summary>Switches between the vertical card and the one-row horizontal strip.</summary>
    private void ApplyMode()
    {
        bool horizontal = _config.Horizontal;
        VerticalLayout.Visibility = horizontal ? Visibility.Collapsed : Visibility.Visible;
        HorizontalLayout.Visibility = horizontal ? Visibility.Visible : Visibility.Collapsed;

        if (horizontal)
        {
            SizeToContent = SizeToContent.WidthAndHeight;
            Width = double.NaN;
            Height = double.NaN;
            MaxWidth = Math.Max(360, WorkArea().Width - 32);
            MaxHeight = 120;
        }
        else
        {
            SizeToContent = SizeToContent.Height;
            Width = 330;
            Height = double.NaN;
            MaxWidth = 330;
            MaxHeight = Math.Max(240, WorkArea().Height - 48);
            StockScroll.MaxHeight = Math.Max(150, WorkArea().Height * 0.56);
        }

        UpdateLayout();
        ClampToScreen();
        UpdateLayoutGlyphs();
    }

    private void UpdateLayoutGlyphs()
    {
        bool horizontal = _config.Horizontal;
        string glyph = horizontal ? "\u21C5" : "\u21C4";
        string tip = horizontal ? "切换回纵向小窗" : "切换横向小窗";
        LayoutGlyph.Text = glyph;
        HLayoutGlyph.Text = glyph;
        LayoutButton.ToolTip = tip;
        HLayoutButton.ToolTip = tip;
    }

    private void Layout_Click(object sender, RoutedEventArgs e)
    {
        if (!_config.Horizontal)
        {
            _verticalLeft = Left;
            _verticalTop = Top;
        }

        _config.Horizontal = !_config.Horizontal;

        if (!_config.Horizontal && _verticalLeft is double left && _verticalTop is double top)
        {
            Left = left;
            Top = top;
        }

        ApplyMode();
        Host.SavePanelPosition(Left, Top);
        Host.ApplySettings();
    }

    // ------------------------------------------------------------------ updates

    private async Task CheckForUpdatesAsync(bool force = false)
    {
        if (!Host.PersistEnabled) return;
        if (_updateChecking) return;

        var now = DateTimeOffset.Now;
        if (!force && _config.UpdateCheckedAt is DateTimeOffset last && now - last < TimeSpan.FromHours(24))
        {
            if (_config.UpdateLatestTag.Length > 0) ApplyCachedUpdate();
            return;
        }

        _updateChecking = true;
        try
        {
            var info = await UpdateService.CheckAsync(CancellationToken.None);
            _config.UpdateCheckedAt = now;

            if (info != null)
            {
                _config.UpdateLatestTag = info.Tag;
                _config.UpdateReleaseUrl = info.ReleaseUrl;
                _config.UpdateFullUrl = info.Full?.Url ?? "";
                _config.UpdateFullDigest = info.Full?.Digest ?? "";
                _config.UpdateLiteUrl = info.Lite?.Url ?? "";
                _config.UpdateLiteDigest = info.Lite?.Digest ?? "";
                ConfigService.ScheduleSave(_config);
                ApplyUpdate(info);
            }
            else
            {
                ConfigService.ScheduleSave(_config);
                if (_config.UpdateLatestTag.Length > 0) ApplyCachedUpdate();
            }
        }
        catch (Exception ex)
        {
            Log.Warn("update check failed: " + ex.Message);
            _config.UpdateCheckedAt = now;
            ConfigService.ScheduleSave(_config);
            if (_config.UpdateLatestTag.Length > 0) ApplyCachedUpdate();
        }
        finally
        {
            _updateChecking = false;
        }
    }

    private void ApplyCachedUpdate()
    {
        if (!Version.TryParse(_config.UpdateLatestTag.TrimStart('v', 'V'), out var version)) return;

        var full = _config.UpdateFullUrl.Length > 0
            ? new UpdateAsset("StockPin.exe", 0, _config.UpdateFullUrl, _config.UpdateFullDigest)
            : null;
        var lite = _config.UpdateLiteUrl.Length > 0
            ? new UpdateAsset("StockPin-lite.exe", 0, _config.UpdateLiteUrl, _config.UpdateLiteDigest)
            : null;

        ApplyUpdate(new UpdateInfo(version, _config.UpdateLatestTag, _config.UpdateReleaseUrl, full, lite));
    }

    private void ApplyUpdate(UpdateInfo? info)
    {
        bool newer = info != null
            && info.Version.CompareTo(UpdateService.CurrentVersion) > 0
            && ((info.Full?.Url.Length ?? 0) > 0 || (info.Lite?.Url.Length ?? 0) > 0);

        _update = newer ? info : null;
        UpdateButton.Visibility = newer ? Visibility.Visible : Visibility.Collapsed;
        HUpdateButton.Visibility = newer ? Visibility.Visible : Visibility.Collapsed;

        if (newer)
        {
            SetUpdateText("新版本");
            string tip = $"发现新版本 {info!.Tag}，点击下载更新";
            UpdateButton.ToolTip = tip;
            HUpdateButton.ToolTip = tip;
        }

        HorizontalButtons.BeginAnimation(WidthProperty, null);
        HorizontalButtons.Width = _chromeVisible ? (newer ? 188 : 138) : 0;

        if (newer) ShowChrome(true);
    }

    private void SetUpdateText(string text)
    {
        UpdateText.Text = text;
        HUpdateText.Text = text;
    }

    private async void Update_Click(object sender, RoutedEventArgs e)
    {
        if (_update == null || _updating) return;

        var result = MessageBox.Show(
            $"发现新版本 {_update.Tag}，是否下载并更新？\n\n更新完成后 StockPin 会自动重启。",
            "StockPin 更新", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        await DownloadAndUpdateAsync(_update);
    }

    private async Task DownloadAndUpdateAsync(UpdateInfo info)
    {
        _updating = true;
        try
        {
            var currentExe = Environment.ProcessPath;
            bool lite = false;
            try
            {
                if (!string.IsNullOrEmpty(currentExe) && File.Exists(currentExe))
                    lite = new FileInfo(currentExe).Length < 2 * 1024 * 1024;
            }
            catch
            {
                // ignore
            }

            var asset = lite ? info.Lite : info.Full;
            asset ??= info.Full ?? info.Lite;
            if (asset == null || asset.Url.Length == 0)
            {
                MessageBox.Show("这个版本没有可用的更新包，请到 GitHub Releases 下载。",
                    "StockPin 更新", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var dir = Path.Combine(Path.GetTempPath(), "StockPin");
            Directory.CreateDirectory(dir);
            var temp = Path.Combine(dir, $"StockPin-update-{info.Version}.exe");

            SetUpdateText("更新 0%");
            ShowChrome(true);

            using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) })
            {
                http.DefaultRequestHeaders.UserAgent.ParseAdd("StockPin-Updater");
                using var response = await http.GetAsync(asset.Url, HttpCompletionOption.ResponseHeadersRead);
                response.EnsureSuccessStatusCode();

                long total = response.Content.Headers.ContentLength ?? asset.Size;
                await using var source = await response.Content.ReadAsStreamAsync();
                await using (var target = File.Create(temp))
                {
                    var buffer = new byte[81920];
                    long readTotal = 0;
                    int lastPct = -1;
                    int read;
                    while ((read = await source.ReadAsync(buffer)) > 0)
                    {
                        await target.WriteAsync(buffer.AsMemory(0, read));
                        readTotal += read;
                        if (total > 0)
                        {
                            int pct = (int)(readTotal * 100 / total);
                            if (pct != lastPct)
                            {
                                lastPct = pct;
                                SetUpdateText($"更新 {pct}%");
                            }
                        }
                    }
                }
            }

            if (!string.IsNullOrEmpty(asset.Digest) &&
                asset.Digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
            {
                await using var fs = File.OpenRead(temp);
                var hash = await SHA256.HashDataAsync(fs);
                var hex = Convert.ToHexString(hash).ToLowerInvariant();
                if (!hex.Equals(asset.Digest[7..], StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("更新包 SHA-256 校验失败");
            }

            if (string.IsNullOrEmpty(currentExe) || !File.Exists(currentExe))
                throw new InvalidOperationException("无法定位当前程序文件");

            var script = Path.Combine(dir, "apply-update.ps1");
            await File.WriteAllTextAsync(script, """
                param([int]$TargetPid, [string]$Source, [string]$Target)
                try { Wait-Process -Id $TargetPid -ErrorAction SilentlyContinue } catch {}
                Start-Sleep -Milliseconds 700
                Copy-Item -LiteralPath $Source -Destination $Target -Force
                Start-Process -FilePath $Target
                Remove-Item -LiteralPath $Source -Force -ErrorAction SilentlyContinue
                Remove-Item -LiteralPath $PSCommandPath -Force -ErrorAction SilentlyContinue
                """);

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-ExecutionPolicy");
            psi.ArgumentList.Add("Bypass");
            psi.ArgumentList.Add("-WindowStyle");
            psi.ArgumentList.Add("Hidden");
            psi.ArgumentList.Add("-File");
            psi.ArgumentList.Add(script);
            psi.ArgumentList.Add("-TargetPid");
            psi.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
            psi.ArgumentList.Add("-Source");
            psi.ArgumentList.Add(temp);
            psi.ArgumentList.Add("-Target");
            psi.ArgumentList.Add(currentExe);

            Process.Start(psi);

            MessageBox.Show("下载完成，StockPin 将重启并完成更新。",
                "StockPin 更新", MessageBoxButton.OK, MessageBoxImage.Information);
            Host.ExitApp();
        }
        catch (Exception ex)
        {
            MessageBox.Show("更新失败：" + ex.Message, "StockPin 更新",
                MessageBoxButton.OK, MessageBoxImage.Error);
            SetUpdateText("新版本");
            _updating = false;
        }
    }

    public void MoveToDefaultPosition()
    {
        var area = WorkArea();
        double width = ActualWidth > 0 ? ActualWidth : (double.IsNaN(Width) ? 330 : Width);
        Left = Math.Max(area.Left, area.Right - width - 28);
        Top = area.Top + 80;
        ClampToScreen();
    }

    public void CloseForExit()
    {
        _allowClose = true;
        Close();
    }

    // ------------------------------------------------------------------ window drag

    private void Root_MouseEnter(object sender, MouseEventArgs e)
        => ShowChrome(true);

    private void Root_MouseLeave(object sender, MouseEventArgs e)
    {
        if (_updating) return;
        ShowChrome(false);
    }

    /// <summary>Fades/collapses the vertical title bar and the horizontal button bar.</summary>
    private void ShowChrome(bool show, bool animate = true)
    {
        if (_chromeVisible == show) return;
        _chromeVisible = show;

        var duration = TimeSpan.FromMilliseconds(animate ? 180 : 0);
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        double buttons = _update != null ? 188 : 138;

        Header.BeginAnimation(HeightProperty,
            new DoubleAnimation(show ? 34 : 0, duration) { EasingFunction = ease });
        Header.BeginAnimation(OpacityProperty,
            new DoubleAnimation(show ? 1 : 0, duration) { EasingFunction = ease });
        HorizontalButtons.BeginAnimation(WidthProperty,
            new DoubleAnimation(show ? buttons : 0, duration) { EasingFunction = ease });
        HorizontalButtons.BeginAnimation(OpacityProperty,
            new DoubleAnimation(show ? 1 : 0, duration) { EasingFunction = ease });
    }

    private void Root_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_config.Locked) return;
        if (IsInsideButton(e.OriginalSource as DependencyObject)) return;

        // Let Windows run its own move loop. Doing this by hand while the window
        // follows the cursor causes a move → mouse-move → move feedback loop.
        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            return;
        }

        SnapToEdges();
        ClampToScreen();
        Host.SavePanelPosition(Left, Top);
    }

    private void SnapToEdges()
    {
        var area = WorkArea();
        const double gap = 6;
        const double threshold = 14;

        if (Math.Abs(Left - area.Left) <= threshold) Left = area.Left + gap;
        else if (Math.Abs(Left + ActualWidth - area.Right) <= threshold) Left = area.Right - ActualWidth - gap;

        if (Math.Abs(Top - area.Top) <= threshold) Top = area.Top + gap;
        else if (Math.Abs(Top + ActualHeight - area.Bottom) <= threshold) Top = area.Bottom - ActualHeight - gap;
    }

    private void ClampToScreen()
    {
        double minLeft = SystemParameters.VirtualScreenLeft;
        double minTop = SystemParameters.VirtualScreenTop;
        double maxLeft = minLeft + SystemParameters.VirtualScreenWidth;
        double maxTop = minTop + SystemParameters.VirtualScreenHeight;

        double keepVisibleX = Math.Min(120, ActualWidth > 0 ? ActualWidth : (double.IsNaN(Width) ? 330 : Width));
        double keepVisibleY = 60;
        double width = ActualWidth > 0 ? ActualWidth : (double.IsNaN(Width) ? 330 : Width);

        if (Left < minLeft - width + keepVisibleX || Left > maxLeft - keepVisibleX ||
            Top < minTop - 8 || Top > maxTop - keepVisibleY)
        {
            MoveToDefaultPosition();
            return;
        }

        if (width <= maxLeft - minLeft)
            Left = Math.Clamp(Left, minLeft, maxLeft - width);
        else
            Left = Math.Clamp(Left, minLeft - width + keepVisibleX, maxLeft - keepVisibleX);

        double height = ActualHeight > 0 ? ActualHeight : (double.IsNaN(Height) ? 200 : Height);
        if (height <= maxTop - minTop)
            Top = Math.Clamp(Top, minTop, maxTop - height);
        else
            Top = Math.Clamp(Top, minTop - height + keepVisibleY, maxTop - keepVisibleY);
    }

    private Rect WorkArea()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        double scaleX = 1, scaleY = 1;
        var source = PresentationSource.FromVisual(this);
        if (source?.CompositionTarget != null)
        {
            scaleX = source.CompositionTarget.TransformToDevice.M11;
            scaleY = source.CompositionTarget.TransformToDevice.M22;
        }

        var screen = hwnd != IntPtr.Zero
            ? System.Windows.Forms.Screen.FromHandle(hwnd)
            : System.Windows.Forms.Screen.PrimaryScreen;

        if (screen == null) return SystemParameters.WorkArea;

        var r = screen.WorkingArea;
        if (scaleX <= 0) scaleX = 1;
        if (scaleY <= 0) scaleY = 1;

        return new Rect(r.Left / scaleX, r.Top / scaleY, r.Width / scaleX, r.Height / scaleY);
    }

    private static bool IsInsideButton(DependencyObject? source)
    {
        while (source != null)
        {
            if (source is System.Windows.Controls.Primitives.ButtonBase) return true;
            if (source is System.Windows.Controls.Primitives.ScrollBar) return true;
            if (source is System.Windows.Controls.Primitives.Thumb) return true;
            source = source is Visual ? VisualTreeHelper.GetParent(source) : null;
        }
        return false;
    }

    // ------------------------------------------------------------------ header buttons

    private void Lock_Click(object sender, RoutedEventArgs e) => ToggleLock();

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        await _vm.RefreshNowAsync();
    }

    private void Add_Click(object sender, RoutedEventArgs e) => Host.ShowSettings();

    private void Settings_Click(object sender, RoutedEventArgs e) => Host.ShowSettings();

    private void Hide_Click(object sender, RoutedEventArgs e) => Host.HidePanel();

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Host.HidePanel();
            e.Handled = true;
        }
    }

    // ------------------------------------------------------------------ context menu

    private void BuildMenu()
    {
        _menu = new ContextMenu();
        _menu.Closed += (_, _) => _ctxStock = null;
        Root.ContextMenu = _menu;
        Root.ContextMenuOpening += (_, _) => PopulateMenu();
    }

    private void PopulateMenu()
    {
        if (_menu == null) return;
        _menu.Items.Clear();

        var stock = _ctxStock;
        if (stock != null)
        {
            _menu.Items.Add(Item($"删除「{stock.DisplayName}」", () => _vm.RemoveStock(stock)));
            _menu.Items.Add(Item("上移", () => _vm.MoveStockBy(stock, -1)));
            _menu.Items.Add(Item("下移", () => _vm.MoveStockBy(stock, 1)));
            _menu.Items.Add(new Separator());
        }

        _menu.Items.Add(Item("添加股票…", Host.ShowSettings));
        _menu.Items.Add(Item("设置…", Host.ShowSettings));
        _menu.Items.Add(new Separator());

        var lockItem = new MenuItem
        {
            Header = "固定面板位置",
            IsCheckable = true,
            IsChecked = _config.Locked
        };
        lockItem.Click += (_, _) => ToggleLock();
        _menu.Items.Add(lockItem);

        _menu.Items.Add(new Separator());
        _menu.Items.Add(Item("隐藏面板", Host.HidePanel));
        _menu.Items.Add(Item("退出 StockPin", Host.ExitApp));
    }

    private static MenuItem Item(string header, Action action)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => action();
        return item;
    }

    private void StockRow_RightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: StockEntry entry }) _ctxStock = entry;
    }

    private void ToggleLock()
    {
        _config.Locked = !_config.Locked;
        RefreshLockState();
        Host.ApplySettings();
    }

    // ------------------------------------------------------------------ closing

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_allowClose || Host.IsExiting) return;

        e.Cancel = true;
        Hide();
        Host.Vm.SetPaused(true);
    }
}
