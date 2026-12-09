using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;

namespace BarcodePrint.Services
{
    /// <summary>
    /// 프로그램 전체 라이트 / 다크 테마를 관리하고, 열린 모든 WPF 창에 실시간 적용하는 싱글톤 서비스
    /// </summary>
    public class ThemeService : INotifyPropertyChanged
    {
        private static readonly Lazy<ThemeService> _instance = new Lazy<ThemeService>(() => new ThemeService());
        public static ThemeService Instance => _instance.Value;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

        private static readonly HashSet<string> ExcludedCanvasNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "GlobalPreviewCanvas",
            "canvas",
            "GridPreviewCtrl",
            "ImgLeftPreview",
            "ImgRightPreview",
            "ImgCardPreview",
            "ImgGenPreview",
            "ImgSingleCellPreview"
        };

        private static readonly object UnsetMarker = new object();
        private static readonly object ExpressionMarker = new object();

        private static readonly DependencyProperty IsCapturedProperty =
            DependencyProperty.RegisterAttached("IsCaptured", typeof(bool), typeof(ThemeService), new PropertyMetadata(false));

        private static readonly DependencyProperty OrigBgProperty =
            DependencyProperty.RegisterAttached("OrigBg", typeof(object), typeof(ThemeService), new PropertyMetadata(null));

        private static readonly DependencyProperty OrigFgProperty =
            DependencyProperty.RegisterAttached("OrigFg", typeof(object), typeof(ThemeService), new PropertyMetadata(null));

        private static readonly DependencyProperty OrigBorderProperty =
            DependencyProperty.RegisterAttached("OrigBorder", typeof(object), typeof(ThemeService), new PropertyMetadata(null));

        private static readonly DependencyProperty OrigEffBgProperty =
            DependencyProperty.RegisterAttached("OrigEffBg", typeof(object), typeof(ThemeService), new PropertyMetadata(null));

        private static readonly DependencyProperty OrigEffFgProperty =
            DependencyProperty.RegisterAttached("OrigEffFg", typeof(object), typeof(ThemeService), new PropertyMetadata(null));

        private static readonly DependencyProperty OrigEffBorderProperty =
            DependencyProperty.RegisterAttached("OrigEffBorder", typeof(object), typeof(ThemeService), new PropertyMetadata(null));

        private static readonly DependencyProperty OrigFillProperty =
            DependencyProperty.RegisterAttached("OrigFill", typeof(object), typeof(ThemeService), new PropertyMetadata(null));

        private static readonly DependencyProperty OrigStrokeProperty =
            DependencyProperty.RegisterAttached("OrigStroke", typeof(object), typeof(ThemeService), new PropertyMetadata(null));

        private static readonly DependencyProperty OrigEffFillProperty =
            DependencyProperty.RegisterAttached("OrigEffFill", typeof(object), typeof(ThemeService), new PropertyMetadata(null));

        private static readonly DependencyProperty OrigEffStrokeProperty =
            DependencyProperty.RegisterAttached("OrigEffStroke", typeof(object), typeof(ThemeService), new PropertyMetadata(null));

        private static readonly DependencyProperty IsPopupHookedProperty =
            DependencyProperty.RegisterAttached("IsPopupHooked", typeof(bool), typeof(ThemeService), new PropertyMetadata(false));

        private bool _isDarkTheme;
        private bool _isInitialized;
        private Application _app;
        private ResourceDictionary _darkDict;

        public bool IsDarkTheme
        {
            get => _isDarkTheme;
            private set
            {
                if (_isDarkTheme != value)
                {
                    _isDarkTheme = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(IsLightTheme));
                    OnPropertyChanged(nameof(ThemeMode));
                    NotifyBrushesChanged();
                }
            }
        }

        public bool IsLightTheme => !_isDarkTheme;
        public string ThemeMode => _isDarkTheme ? "Dark" : "Light";

        // XAML 바인딩용 시맨틱 브러시
        public Brush WindowBgBrush => CreateBrush(_isDarkTheme ? Color.FromRgb(15, 23, 42) : Color.FromRgb(234, 240, 246));
        public Brush CardBgBrush => CreateBrush(_isDarkTheme ? Color.FromRgb(30, 41, 59) : Colors.White);
        public Brush SubCardBgBrush => CreateBrush(_isDarkTheme ? Color.FromRgb(22, 32, 50) : Color.FromRgb(241, 245, 249));
        public Brush BorderBrush => CreateBrush(_isDarkTheme ? Color.FromRgb(51, 65, 85) : Color.FromRgb(203, 213, 225));
        public Brush TextPrimaryBrush => CreateBrush(_isDarkTheme ? Color.FromRgb(248, 250, 252) : Color.FromRgb(15, 23, 42));
        public Brush TextSecondaryBrush => CreateBrush(_isDarkTheme ? Color.FromRgb(148, 163, 184) : Color.FromRgb(71, 85, 105));
        public Brush InputBgBrush => CreateBrush(_isDarkTheme ? Color.FromRgb(15, 23, 42) : Colors.White);
        public Brush InputBorderBrush => CreateBrush(_isDarkTheme ? Color.FromRgb(71, 85, 105) : Color.FromRgb(148, 163, 184));
        public Brush AccentBgBrush => CreateBrush(_isDarkTheme ? Color.FromRgb(30, 58, 138) : Color.FromRgb(219, 234, 254));
        public Brush AccentTextBrush => CreateBrush(_isDarkTheme ? Color.FromRgb(96, 165, 250) : Color.FromRgb(29, 78, 216));
        public Brush HoverBgBrush => CreateBrush(_isDarkTheme ? Color.FromRgb(51, 65, 85) : Color.FromRgb(226, 232, 240));
        public Brush PressedBgBrush => CreateBrush(_isDarkTheme ? Color.FromRgb(71, 85, 105) : Color.FromRgb(203, 213, 225));
        public Brush AccentHoverBgBrush => CreateBrush(_isDarkTheme ? Color.FromRgb(30, 58, 138) : Color.FromRgb(219, 234, 254));
        public Brush AccentPressedBgBrush => CreateBrush(_isDarkTheme ? Color.FromRgb(29, 78, 216) : Color.FromRgb(191, 219, 254));
        public Brush AccentBorderBrush => CreateBrush(_isDarkTheme ? Color.FromRgb(96, 165, 250) : Color.FromRgb(59, 130, 246));

        private static SolidColorBrush CreateBrush(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public void Initialize(Application app)
        {
            if (_isInitialized || app == null) return;
            _app = app;
            _isInitialized = true;

            EventManager.RegisterClassHandler(
                typeof(Window),
                FrameworkElement.LoadedEvent,
                new RoutedEventHandler(OnAnyWindowLoaded),
                true);

            EventManager.RegisterClassHandler(
                typeof(TabControl),
                Selector.SelectionChangedEvent,
                new SelectionChangedEventHandler(OnAnyTabSelectionChanged),
                true);
        }

        private void OnAnyPopupOpened(object sender, EventArgs e)
        {
            if (sender is Popup popup && popup.Child != null)
            {
                popup.Child.Dispatcher.BeginInvoke((Action)(() =>
                {
                    try { ApplyElementRecursive(popup.Child, _isDarkTheme); } catch { }
                }), System.Windows.Threading.DispatcherPriority.Loaded);
            }
        }

        private void OnAnyTabSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isDarkTheme) return;
            if (sender is DependencyObject dobj)
            {
                var win = Window.GetWindow(dobj);
                if (win != null && !IsExcludedWindow(win))
                {
                    win.Dispatcher.BeginInvoke((Action)(() => ApplyThemeToWindow(win, _isDarkTheme)),
                        System.Windows.Threading.DispatcherPriority.Loaded);
                }
            }
        }

        public void SetThemeMode(string mode)
        {
            bool dark = string.Equals(mode, "Dark", StringComparison.OrdinalIgnoreCase);
            SetTheme(dark);
        }

        public void SetTheme(bool isDark)
        {
            IsDarkTheme = isDark;
            ApplyToApplication();
        }

        public void RefreshWindowTheme(Window win)
        {
            if (win == null || IsExcludedWindow(win)) return;
            ApplyThemeToWindow(win, _isDarkTheme);
        }

        public void RefreshElementTheme(DependencyObject root)
        {
            if (root == null) return;
            try { ApplyElementRecursive(root, _isDarkTheme); } catch { }
        }

        private void OnAnyWindowLoaded(object sender, RoutedEventArgs e)
        {
            if (sender is Window win)
            {
                if (IsExcludedWindow(win)) return;
                ApplyThemeToWindow(win, _isDarkTheme);
            }
        }

        private static bool IsExcludedWindow(Window win)
        {
            string typeName = win.GetType().Name;
            return string.Equals(typeName, "SplashScreenWindow", StringComparison.Ordinal);
        }

        private void ApplyToApplication()
        {
            var app = _app ?? Application.Current;
            if (app == null) return;

            void RunOnUi()
            {
                UpdateMergedDictionary(app);
                foreach (Window win in app.Windows)
                {
                    if (win == null || IsExcludedWindow(win)) continue;
                    ApplyThemeToWindow(win, _isDarkTheme);
                }
            }

            if (app.Dispatcher.CheckAccess()) RunOnUi();
            else app.Dispatcher.BeginInvoke((Action)RunOnUi);
        }

        private void UpdateMergedDictionary(Application app)
        {
            try
            {
                if (_isDarkTheme)
                {
                    if (_darkDict == null) _darkDict = BuildDarkResourceDictionary();
                    if (!app.Resources.MergedDictionaries.Contains(_darkDict))
                        app.Resources.MergedDictionaries.Add(_darkDict);
                }
                else
                {
                    if (_darkDict != null && app.Resources.MergedDictionaries.Contains(_darkDict))
                        app.Resources.MergedDictionaries.Remove(_darkDict);
                }
            }
            catch { }
        }

        private void ApplyThemeToWindow(Window win, bool isDark)
        {
            try
            {
                ApplyTitleBarTheme(win, isDark);
                ApplyElementRecursive(win, isDark);
            }
            catch { }
        }

        private static void ApplyTitleBarTheme(Window win, bool isDark)
        {
            try
            {
                var hwnd = new WindowInteropHelper(win).Handle;
                if (hwnd == IntPtr.Zero) return;
                int useDark = isDark ? 1 : 0;
                if (DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, ref useDark, sizeof(int));
                }
            }
            catch { }
        }

        private void ApplyElementRecursive(DependencyObject obj, bool isDark)
        {
            if (obj == null) return;

            if (obj is FrameworkElement fe)
            {
                if (!string.IsNullOrEmpty(fe.Name) && ExcludedCanvasNames.Contains(fe.Name))
                {
                    // 흰색 라벨/미리보기 캔버스 내부 텍스트가 Window의 다크 Foreground를 상속받지 않도록 검은색 고정
                    if (isDark) System.Windows.Documents.TextElement.SetForeground(fe, Brushes.Black);
                    else fe.ClearValue(System.Windows.Documents.TextElement.ForegroundProperty);
                    return;
                }
                if (fe.Tag is string tagStr && string.Equals(tagStr, "KeepLightTheme", StringComparison.OrdinalIgnoreCase))
                {
                    if (isDark) System.Windows.Documents.TextElement.SetForeground(fe, Brushes.Black);
                    else fe.ClearValue(System.Windows.Documents.TextElement.ForegroundProperty);
                    return;
                }
            }

            try
            {
                CaptureOriginalBrushes(obj);

                if (isDark)
                {
                    ApplyDarkBrushes(obj);
                }
                else
                {
                    RestoreOriginalBrushes(obj);
                }
            }
            catch { }

            int count = VisualTreeHelper.GetChildrenCount(obj);
            for (int i = 0; i < count; i++)
            {
                ApplyElementRecursive(VisualTreeHelper.GetChild(obj, i), isDark);
            }

            if (obj is Panel || obj is Decorator || obj is ContentControl)
            {
                foreach (var child in LogicalTreeHelper.GetChildren(obj))
                {
                    if (child is Popup popup && !(bool)popup.GetValue(IsPopupHookedProperty))
                    {
                        popup.SetValue(IsPopupHookedProperty, true);
                        popup.Opened += OnAnyPopupOpened;
                    }
                }
            }
        }

        private static object ReadLocalOrMarker(DependencyObject obj, DependencyProperty dp)
        {
            object val = obj.ReadLocalValue(dp);
            if (val == DependencyProperty.UnsetValue) return UnsetMarker;
            if (val is System.Windows.Expression) return ExpressionMarker;
            return val;
        }

        private static void CaptureOriginalBrushes(DependencyObject obj)
        {
            if ((bool)obj.GetValue(IsCapturedProperty)) return;
            obj.SetValue(IsCapturedProperty, true);

            if (obj is Control ctrl)
            {
                obj.SetValue(OrigBgProperty, ReadLocalOrMarker(ctrl, Control.BackgroundProperty));
                obj.SetValue(OrigFgProperty, ReadLocalOrMarker(ctrl, Control.ForegroundProperty));
                obj.SetValue(OrigBorderProperty, ReadLocalOrMarker(ctrl, Control.BorderBrushProperty));
                obj.SetValue(OrigEffBgProperty, ctrl.GetValue(Control.BackgroundProperty));
                obj.SetValue(OrigEffFgProperty, ctrl.GetValue(Control.ForegroundProperty));
                obj.SetValue(OrigEffBorderProperty, ctrl.GetValue(Control.BorderBrushProperty));
            }
            else if (obj is Border bdr)
            {
                obj.SetValue(OrigBgProperty, ReadLocalOrMarker(bdr, Border.BackgroundProperty));
                obj.SetValue(OrigBorderProperty, ReadLocalOrMarker(bdr, Border.BorderBrushProperty));
                obj.SetValue(OrigEffBgProperty, bdr.GetValue(Border.BackgroundProperty));
                obj.SetValue(OrigEffBorderProperty, bdr.GetValue(Border.BorderBrushProperty));
            }
            else if (obj is Panel pnl)
            {
                obj.SetValue(OrigBgProperty, ReadLocalOrMarker(pnl, Panel.BackgroundProperty));
                obj.SetValue(OrigEffBgProperty, pnl.GetValue(Panel.BackgroundProperty));
            }
            else if (obj is TextBlock tb)
            {
                obj.SetValue(OrigFgProperty, ReadLocalOrMarker(tb, TextBlock.ForegroundProperty));
                obj.SetValue(OrigEffFgProperty, tb.GetValue(TextBlock.ForegroundProperty));
            }
            else if (obj is System.Windows.Shapes.Shape shp)
            {
                obj.SetValue(OrigFillProperty, ReadLocalOrMarker(shp, System.Windows.Shapes.Shape.FillProperty));
                obj.SetValue(OrigStrokeProperty, ReadLocalOrMarker(shp, System.Windows.Shapes.Shape.StrokeProperty));
                obj.SetValue(OrigEffFillProperty, shp.GetValue(System.Windows.Shapes.Shape.FillProperty));
                obj.SetValue(OrigEffStrokeProperty, shp.GetValue(System.Windows.Shapes.Shape.StrokeProperty));
            }
        }

        private static void RestoreOriginalBrushes(DependencyObject obj)
        {
            if (!(bool)obj.GetValue(IsCapturedProperty)) return;

            if (obj is Control ctrl)
            {
                RestoreProp(ctrl, Control.BackgroundProperty, obj.GetValue(OrigBgProperty));
                RestoreProp(ctrl, Control.ForegroundProperty, obj.GetValue(OrigFgProperty));
                RestoreProp(ctrl, Control.BorderBrushProperty, obj.GetValue(OrigBorderProperty));
            }
            else if (obj is Border bdr)
            {
                RestoreProp(bdr, Border.BackgroundProperty, obj.GetValue(OrigBgProperty));
                RestoreProp(bdr, Border.BorderBrushProperty, obj.GetValue(OrigBorderProperty));
            }
            else if (obj is Panel pnl)
            {
                RestoreProp(pnl, Panel.BackgroundProperty, obj.GetValue(OrigBgProperty));
            }
            else if (obj is TextBlock tb)
            {
                RestoreProp(tb, TextBlock.ForegroundProperty, obj.GetValue(OrigFgProperty));
            }
            else if (obj is System.Windows.Shapes.Shape shp)
            {
                RestoreProp(shp, System.Windows.Shapes.Shape.FillProperty, obj.GetValue(OrigFillProperty));
                RestoreProp(shp, System.Windows.Shapes.Shape.StrokeProperty, obj.GetValue(OrigStrokeProperty));
            }
        }

        private static void RestoreProp(DependencyObject target, DependencyProperty dp, object origValue)
        {
            if (ReferenceEquals(origValue, ExpressionMarker)) return;
            if (origValue == null || ReferenceEquals(origValue, UnsetMarker) || origValue == DependencyProperty.UnsetValue)
                target.ClearValue(dp);
            else
                target.SetValue(dp, origValue);
        }

        private static bool IsExpression(DependencyObject obj, DependencyProperty origProp)
        {
            return ReferenceEquals(obj.GetValue(origProp), ExpressionMarker);
        }

        private static void ApplyDarkBrushes(DependencyObject obj)
        {
            if (obj is Window win)
            {
                if (!IsExpression(win, OrigBgProperty))
                    RemapBackground(win, Control.BackgroundProperty, obj.GetValue(OrigEffBgProperty), Color.FromRgb(15, 23, 42), forceFallbackIfNull: true);
                if (!IsExpression(win, OrigFgProperty))
                    RemapForeground(win, Control.ForegroundProperty, obj.GetValue(OrigEffFgProperty));
            }
            else if (obj is TextBoxBase || obj is PasswordBox || obj is ComboBox)
            {
                if (!IsExpression(obj, OrigBgProperty))
                    RemapBackground(obj, Control.BackgroundProperty, obj.GetValue(OrigEffBgProperty), Color.FromRgb(15, 23, 42), forceFallbackIfNull: true);
                if (!IsExpression(obj, OrigFgProperty))
                    RemapForeground(obj, Control.ForegroundProperty, obj.GetValue(OrigEffFgProperty));
                if (!IsExpression(obj, OrigBorderProperty))
                    RemapBorder(obj, Control.BorderBrushProperty, obj.GetValue(OrigEffBorderProperty));
            }
            else if (obj is Control ctrl)
            {
                if (!IsExpression(ctrl, OrigBgProperty))
                    RemapBackground(ctrl, Control.BackgroundProperty, obj.GetValue(OrigEffBgProperty), Color.FromRgb(30, 41, 59), forceFallbackIfNull: false);
                if (!IsExpression(ctrl, OrigFgProperty))
                    RemapForeground(ctrl, Control.ForegroundProperty, obj.GetValue(OrigEffFgProperty));
                if (!IsExpression(ctrl, OrigBorderProperty))
                    RemapBorder(ctrl, Control.BorderBrushProperty, obj.GetValue(OrigEffBorderProperty));
            }
            else if (obj is Border bdr)
            {
                if (!IsExpression(bdr, OrigBgProperty))
                    RemapBackground(bdr, Border.BackgroundProperty, obj.GetValue(OrigEffBgProperty), Color.FromRgb(30, 41, 59), forceFallbackIfNull: false);
                if (!IsExpression(bdr, OrigBorderProperty))
                    RemapBorder(bdr, Border.BorderBrushProperty, obj.GetValue(OrigEffBorderProperty));
            }
            else if (obj is Panel pnl)
            {
                if (!IsExpression(pnl, OrigBgProperty))
                    RemapBackground(pnl, Panel.BackgroundProperty, obj.GetValue(OrigEffBgProperty), Color.FromRgb(15, 23, 42), forceFallbackIfNull: false);
            }
            else if (obj is TextBlock tb)
            {
                if (!IsExpression(tb, OrigFgProperty))
                    RemapForeground(tb, TextBlock.ForegroundProperty, obj.GetValue(OrigEffFgProperty));
            }
            else if (obj is System.Windows.Shapes.Shape shp)
            {
                if (!IsExpression(shp, OrigFillProperty))
                    RemapShapeBrush(shp, System.Windows.Shapes.Shape.FillProperty, obj.GetValue(OrigEffFillProperty));
                if (!IsExpression(shp, OrigStrokeProperty))
                    RemapShapeBrush(shp, System.Windows.Shapes.Shape.StrokeProperty, obj.GetValue(OrigEffStrokeProperty));
            }
        }

        private static void RemapShapeBrush(DependencyObject target, DependencyProperty dp, object effVal)
        {
            if (!(effVal is SolidColorBrush scb)) return;
            Color c = scb.Color;
            if (c.A == 0) return;
            int max = Math.Max(c.R, Math.Max(c.G, c.B));
            int min = Math.Min(c.R, Math.Min(c.G, c.B));
            int lum = (c.R + c.G + c.B) / 3;
            if (max - min <= 36 && lum < 145)
            {
                target.SetValue(dp, CreateBrush(Color.FromRgb(226, 232, 240)));
            }
        }

        private static void RemapBackground(DependencyObject target, DependencyProperty dp, object effVal, Color fallbackDark, bool forceFallbackIfNull)
        {
            if (effVal == null || ReferenceEquals(effVal, UnsetMarker) || effVal == DependencyProperty.UnsetValue)
            {
                if (forceFallbackIfNull) target.SetValue(dp, CreateBrush(fallbackDark));
                return;
            }

            if (effVal is LinearGradientBrush lgb && lgb.GradientStops.Count > 0)
            {
                Color c0 = lgb.GradientStops[0].Color;
                if (c0.A > 0)
                {
                    if (IsNeutralLight(c0))
                    {
                        int lum = (c0.R + c0.G + c0.B) / 3;
                        Color mapped = lum >= 250
                            ? Color.FromRgb(30, 41, 59)
                            : Color.FromRgb(15, 23, 42);
                        target.SetValue(dp, CreateBrush(mapped));
                    }
                    else if (IsSoftBlueTint(c0))
                    {
                        target.SetValue(dp, CreateBrush(Color.FromRgb(30, 41, 59)));
                    }
                }
                return;
            }

            if (!(effVal is SolidColorBrush scb)) return;
            Color c = scb.Color;
            if (c.A == 0) return;

            if (IsNeutralLight(c))
            {
                int lum = (c.R + c.G + c.B) / 3;
                Color mapped = lum >= 250
                    ? Color.FromRgb(30, 41, 59)
                    : lum >= 235
                        ? Color.FromRgb(15, 23, 42)
                        : Color.FromRgb(51, 65, 85);
                target.SetValue(dp, CreateBrush(mapped));
            }
            else if (IsSoftBlueTint(c))
            {
                target.SetValue(dp, CreateBrush(Color.FromRgb(30, 58, 138)));
            }
        }

        private static void RemapBorder(DependencyObject target, DependencyProperty dp, object effVal)
        {
            if (!(effVal is SolidColorBrush scb)) return;
            Color c = scb.Color;
            if (c.A == 0) return;
            if (IsNeutralLight(c) || IsSoftBlueTint(c))
            {
                target.SetValue(dp, CreateBrush(Color.FromRgb(71, 85, 105)));
            }
        }

        private static void RemapForeground(DependencyObject target, DependencyProperty dp, object effVal)
        {
            if (effVal == null || ReferenceEquals(effVal, UnsetMarker) || effVal == DependencyProperty.UnsetValue)
            {
                if (target is Control && !(target is Button))
                    target.SetValue(dp, CreateBrush(Color.FromRgb(241, 245, 249)));
                return;
            }
            if (!(effVal is SolidColorBrush scb)) return;
            Color c = scb.Color;
            if (c.A == 0) return;

            int max = Math.Max(c.R, Math.Max(c.G, c.B));
            int min = Math.Min(c.R, Math.Min(c.G, c.B));
            int lum = (c.R + c.G + c.B) / 3;

            // 중립 검정/회색 텍스트 밝게 반전
            if (max - min <= 36 && lum < 155)
            {
                Color mapped = lum < 55
                    ? Color.FromRgb(248, 250, 252)
                    : lum < 105
                        ? Color.FromRgb(203, 213, 225)
                        : Color.FromRgb(148, 163, 184);
                target.SetValue(dp, CreateBrush(mapped));
                return;
            }

            // 어두운 블루/인디고 계열 텍스트(#1D4ED8, #1E3A8A 등) 보정
            if (c.B >= 140 && c.R < 90 && c.G < 115 && lum < 145)
            {
                target.SetValue(dp, CreateBrush(Color.FromRgb(147, 197, 253)));
                return;
            }

            // 어두운 그린(#15803D, #166534 등) 보정
            if (c.G >= 100 && c.R < 80 && c.B < 100 && lum < 140)
            {
                target.SetValue(dp, CreateBrush(Color.FromRgb(74, 222, 128)));
                return;
            }

            // 어두운 레드(#991B1B, #B91C1C, #DC2626 등) 보정
            if (c.R >= 140 && c.G < 80 && c.B < 80 && lum < 145)
            {
                target.SetValue(dp, CreateBrush(Color.FromRgb(252, 165, 165)));
            }
        }

        private static bool IsNeutralLight(Color c)
        {
            int max = Math.Max(c.R, Math.Max(c.G, c.B));
            int min = Math.Min(c.R, Math.Min(c.G, c.B));
            int lum = (c.R + c.G + c.B) / 3;
            return (max - min) <= 28 && lum >= 195;
        }

        private static bool IsSoftBlueTint(Color c)
        {
            return c.R >= 200 && c.G >= 215 && c.B >= 245 && (c.B - c.R) >= 16 && (c.B - c.R) <= 60;
        }

        private static ResourceDictionary BuildDarkResourceDictionary()
        {
            var dict = new ResourceDictionary();
            var bgDark = CreateBrush(Color.FromRgb(15, 23, 42));
            var bgCard = CreateBrush(Color.FromRgb(30, 41, 59));
            var borderDark = CreateBrush(Color.FromRgb(71, 85, 105));
            var fgLight = CreateBrush(Color.FromRgb(241, 245, 249));
            var hoverBg = CreateBrush(Color.FromRgb(51, 65, 85));

            dict[SystemColors.WindowBrushKey] = bgCard;
            dict[SystemColors.ControlBrushKey] = bgCard;
            dict[SystemColors.WindowTextBrushKey] = fgLight;
            dict[SystemColors.ControlTextBrushKey] = fgLight;
            dict[SystemColors.MenuBrushKey] = bgCard;
            dict[SystemColors.MenuBarBrushKey] = bgCard;
            dict[SystemColors.MenuTextBrushKey] = fgLight;
            dict[SystemColors.MenuHighlightBrushKey] = hoverBg;
            dict[SystemColors.HighlightBrushKey] = CreateBrush(Color.FromRgb(37, 99, 235));
            dict[SystemColors.HighlightTextBrushKey] = CreateBrush(Colors.White);
            dict[SystemColors.GrayTextBrushKey] = CreateBrush(Color.FromRgb(100, 116, 139));

            var textBoxStyle = new Style(typeof(TextBox));
            textBoxStyle.Setters.Add(new Setter(Control.BackgroundProperty, bgDark));
            textBoxStyle.Setters.Add(new Setter(Control.ForegroundProperty, fgLight));
            textBoxStyle.Setters.Add(new Setter(Control.BorderBrushProperty, borderDark));
            textBoxStyle.Setters.Add(new Setter(TextBoxBase.CaretBrushProperty, fgLight));
            dict[typeof(TextBox)] = textBoxStyle;

            // ComboBox가 기본 Aero 흰색 크롬 대신 다크 배경/화살표로 렌더링되도록 ControlTemplate 지정
            var comboStyle = new Style(typeof(ComboBox));
            comboStyle.Setters.Add(new Setter(Control.BackgroundProperty, bgDark));
            comboStyle.Setters.Add(new Setter(Control.ForegroundProperty, fgLight));
            comboStyle.Setters.Add(new Setter(Control.BorderBrushProperty, borderDark));
            comboStyle.Setters.Add(new Setter(Control.TemplateProperty, BuildDarkComboBoxTemplate(bgDark, bgCard, borderDark, fgLight)));
            dict[typeof(ComboBox)] = comboStyle;

            var comboItemStyle = new Style(typeof(ComboBoxItem));
            comboItemStyle.Setters.Add(new Setter(Control.BackgroundProperty, bgCard));
            comboItemStyle.Setters.Add(new Setter(Control.ForegroundProperty, fgLight));
            var comboHoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            comboHoverTrigger.Setters.Add(new Setter(Control.BackgroundProperty, hoverBg));
            comboItemStyle.Triggers.Add(comboHoverTrigger);
            dict[typeof(ComboBoxItem)] = comboItemStyle;

            var menuStyle = new Style(typeof(Menu));
            menuStyle.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            menuStyle.Setters.Add(new Setter(Control.ForegroundProperty, fgLight));
            dict[typeof(Menu)] = menuStyle;

            try
            {
                const string menuDictXaml = @"
<ResourceDictionary xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation""
                    xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"">
    <ControlTemplate x:Key=""DarkCtxMenuTpl"" TargetType=""{x:Type ContextMenu}"">
        <Border Background=""#1E293B"" BorderBrush=""#475569"" BorderThickness=""1"" CornerRadius=""6"" Padding=""4"">
            <StackPanel IsItemsHost=""True"" KeyboardNavigation.DirectionalNavigation=""Cycle""/>
        </Border>
    </ControlTemplate>
    <Style TargetType=""{x:Type ContextMenu}"">
        <Setter Property=""Foreground"" Value=""#F1F5F9""/>
        <Setter Property=""Template"" Value=""{StaticResource DarkCtxMenuTpl}""/>
    </Style>
    <ControlTemplate x:Key=""DarkTopHeaderTpl"" TargetType=""{x:Type MenuItem}"">
        <Border x:Name=""Bd"" Background=""Transparent"" CornerRadius=""5"" Padding=""8,4"">
            <Grid>
                <ContentPresenter ContentSource=""Header"" RecognizesAccessKey=""True"" VerticalAlignment=""Center""/>
                <Popup x:Name=""PART_Popup"" AllowsTransparency=""True"" Placement=""Bottom"" Focusable=""False"" PopupAnimation=""Fade""
                       IsOpen=""{Binding IsSubmenuOpen, RelativeSource={RelativeSource TemplatedParent}}"">
                    <Border Background=""#1E293B"" BorderBrush=""#475569"" BorderThickness=""1"" CornerRadius=""6"" Padding=""4"" MinWidth=""170"">
                        <ScrollViewer VerticalScrollBarVisibility=""Auto"">
                            <ItemsPresenter KeyboardNavigation.DirectionalNavigation=""Cycle""/>
                        </ScrollViewer>
                    </Border>
                </Popup>
            </Grid>
        </Border>
        <ControlTemplate.Triggers>
            <Trigger Property=""IsHighlighted"" Value=""True"">
                <Setter TargetName=""Bd"" Property=""Background"" Value=""#334155""/>
            </Trigger>
            <Trigger Property=""IsSubmenuOpen"" Value=""True"">
                <Setter TargetName=""Bd"" Property=""Background"" Value=""#334155""/>
            </Trigger>
        </ControlTemplate.Triggers>
    </ControlTemplate>
    <ControlTemplate x:Key=""DarkTopItemTpl"" TargetType=""{x:Type MenuItem}"">
        <Border x:Name=""Bd"" Background=""Transparent"" CornerRadius=""5"" Padding=""8,4"">
            <ContentPresenter ContentSource=""Header"" RecognizesAccessKey=""True"" VerticalAlignment=""Center""/>
        </Border>
        <ControlTemplate.Triggers>
            <Trigger Property=""IsHighlighted"" Value=""True"">
                <Setter TargetName=""Bd"" Property=""Background"" Value=""#334155""/>
            </Trigger>
        </ControlTemplate.Triggers>
    </ControlTemplate>
    <ControlTemplate x:Key=""DarkSubmenuItemTpl"" TargetType=""{x:Type MenuItem}"">
        <Border x:Name=""Bd"" Background=""Transparent"" CornerRadius=""4"" Padding=""8,5,10,5"">
            <DockPanel LastChildFill=""True"">
                <TextBlock x:Name=""CheckMark"" Text=""✓"" FontWeight=""Bold"" Foreground=""#60A5FA"" Width=""20"" Visibility=""Collapsed"" VerticalAlignment=""Center""/>
                <TextBlock DockPanel.Dock=""Right"" Text=""{TemplateBinding InputGestureText}"" Foreground=""#94A3B8"" Margin=""16,0,0,0"" VerticalAlignment=""Center""/>
                <ContentPresenter ContentSource=""Header"" RecognizesAccessKey=""True"" VerticalAlignment=""Center""/>
            </DockPanel>
        </Border>
        <ControlTemplate.Triggers>
            <Trigger Property=""IsHighlighted"" Value=""True"">
                <Setter TargetName=""Bd"" Property=""Background"" Value=""#334155""/>
            </Trigger>
            <Trigger Property=""IsChecked"" Value=""True"">
                <Setter TargetName=""CheckMark"" Property=""Visibility"" Value=""Visible""/>
            </Trigger>
        </ControlTemplate.Triggers>
    </ControlTemplate>
    <ControlTemplate x:Key=""DarkSubmenuHeaderTpl"" TargetType=""{x:Type MenuItem}"">
        <Border x:Name=""Bd"" Background=""Transparent"" CornerRadius=""4"" Padding=""8,5,10,5"">
            <DockPanel LastChildFill=""True"">
                <TextBlock Width=""20""/>
                <TextBlock DockPanel.Dock=""Right"" Text=""▸"" Foreground=""#94A3B8"" Margin=""12,0,0,0"" VerticalAlignment=""Center""/>
                <ContentPresenter ContentSource=""Header"" RecognizesAccessKey=""True"" VerticalAlignment=""Center""/>
                <Popup x:Name=""PART_Popup"" AllowsTransparency=""True"" Placement=""Right"" Focusable=""False""
                       IsOpen=""{Binding IsSubmenuOpen, RelativeSource={RelativeSource TemplatedParent}}"">
                    <Border Background=""#1E293B"" BorderBrush=""#475569"" BorderThickness=""1"" CornerRadius=""6"" Padding=""4"" MinWidth=""160"">
                        <ItemsPresenter KeyboardNavigation.DirectionalNavigation=""Cycle""/>
                    </Border>
                </Popup>
            </DockPanel>
        </Border>
        <ControlTemplate.Triggers>
            <Trigger Property=""IsHighlighted"" Value=""True"">
                <Setter TargetName=""Bd"" Property=""Background"" Value=""#334155""/>
            </Trigger>
        </ControlTemplate.Triggers>
    </ControlTemplate>
    <Style TargetType=""{x:Type MenuItem}"">
        <Setter Property=""Foreground"" Value=""#F1F5F9""/>
        <Setter Property=""Background"" Value=""Transparent""/>
        <Style.Triggers>
            <Trigger Property=""Role"" Value=""TopLevelHeader"">
                <Setter Property=""Template"" Value=""{StaticResource DarkTopHeaderTpl}""/>
            </Trigger>
            <Trigger Property=""Role"" Value=""TopLevelItem"">
                <Setter Property=""Template"" Value=""{StaticResource DarkTopItemTpl}""/>
            </Trigger>
            <Trigger Property=""Role"" Value=""SubmenuHeader"">
                <Setter Property=""Template"" Value=""{StaticResource DarkSubmenuHeaderTpl}""/>
            </Trigger>
            <Trigger Property=""Role"" Value=""SubmenuItem"">
                <Setter Property=""Template"" Value=""{StaticResource DarkSubmenuItemTpl}""/>
            </Trigger>
            <Trigger Property=""IsEnabled"" Value=""False"">
                <Setter Property=""Foreground"" Value=""#64748B""/>
            </Trigger>
        </Style.Triggers>
    </Style>
</ResourceDictionary>";
                var menuRd = (ResourceDictionary)System.Windows.Markup.XamlReader.Parse(menuDictXaml);
                dict.MergedDictionaries.Add(menuRd);
            }
            catch { }

            var sepStyle = new Style(typeof(Separator));
            sepStyle.Setters.Add(new Setter(Control.BackgroundProperty, borderDark));
            sepStyle.Setters.Add(new Setter(FrameworkElement.HeightProperty, 1.0));
            sepStyle.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(4, 3, 4, 3)));
            dict[typeof(Separator)] = sepStyle;

            var listBoxStyle = new Style(typeof(ListBox));
            listBoxStyle.Setters.Add(new Setter(Control.BackgroundProperty, bgDark));
            listBoxStyle.Setters.Add(new Setter(Control.ForegroundProperty, fgLight));
            listBoxStyle.Setters.Add(new Setter(Control.BorderBrushProperty, borderDark));
            dict[typeof(ListBox)] = listBoxStyle;

            var listBoxItemStyle = new Style(typeof(ListBoxItem));
            listBoxItemStyle.Setters.Add(new Setter(Control.ForegroundProperty, fgLight));
            dict[typeof(ListBoxItem)] = listBoxItemStyle;

            var dataGridStyle = new Style(typeof(DataGrid));
            dataGridStyle.Setters.Add(new Setter(Control.BackgroundProperty, bgDark));
            dataGridStyle.Setters.Add(new Setter(Control.ForegroundProperty, fgLight));
            dataGridStyle.Setters.Add(new Setter(Control.BorderBrushProperty, borderDark));
            dataGridStyle.Setters.Add(new Setter(DataGrid.RowBackgroundProperty, bgCard));
            dataGridStyle.Setters.Add(new Setter(DataGrid.AlternatingRowBackgroundProperty, CreateBrush(Color.FromRgb(22, 32, 50))));
            dataGridStyle.Setters.Add(new Setter(DataGrid.HorizontalGridLinesBrushProperty, borderDark));
            dataGridStyle.Setters.Add(new Setter(DataGrid.VerticalGridLinesBrushProperty, borderDark));
            dict[typeof(DataGrid)] = dataGridStyle;

            var dgHeaderStyle = new Style(typeof(DataGridColumnHeader));
            dgHeaderStyle.Setters.Add(new Setter(Control.BackgroundProperty, bgDark));
            dgHeaderStyle.Setters.Add(new Setter(Control.ForegroundProperty, fgLight));
            dgHeaderStyle.Setters.Add(new Setter(Control.BorderBrushProperty, borderDark));
            dgHeaderStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0, 0, 1, 1)));
            dgHeaderStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 5, 8, 5)));
            dict[typeof(DataGridColumnHeader)] = dgHeaderStyle;

            var checkBoxStyle = new Style(typeof(CheckBox));
            checkBoxStyle.Setters.Add(new Setter(Control.ForegroundProperty, fgLight));
            dict[typeof(CheckBox)] = checkBoxStyle;

            var radioStyle = new Style(typeof(RadioButton));
            radioStyle.Setters.Add(new Setter(Control.ForegroundProperty, fgLight));
            dict[typeof(RadioButton)] = radioStyle;

            var tooltipStyle = new Style(typeof(ToolTip));
            tooltipStyle.Setters.Add(new Setter(Control.BackgroundProperty, bgCard));
            tooltipStyle.Setters.Add(new Setter(Control.ForegroundProperty, fgLight));
            tooltipStyle.Setters.Add(new Setter(Control.BorderBrushProperty, borderDark));
            dict[typeof(ToolTip)] = tooltipStyle;

            return dict;
        }

        private static ControlTemplate BuildDarkComboBoxTemplate(Brush bgDark, Brush bgCard, Brush borderDark, Brush fgLight)
        {
            var tpl = new ControlTemplate(typeof(ComboBox));
            var grid = new FrameworkElementFactory(typeof(Grid));

            var toggle = new FrameworkElementFactory(typeof(ToggleButton), "ToggleButton");
            toggle.SetValue(Control.FocusableProperty, false);
            toggle.SetValue(ToggleButton.ClickModeProperty, ClickMode.Press);
            toggle.SetBinding(ToggleButton.IsCheckedProperty, new System.Windows.Data.Binding("IsDropDownOpen")
            {
                Mode = System.Windows.Data.BindingMode.TwoWay,
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)
            });

            var toggleTpl = new ControlTemplate(typeof(ToggleButton));
            var toggleBorder = new FrameworkElementFactory(typeof(Border));
            toggleBorder.SetValue(Border.BackgroundProperty, bgDark);
            toggleBorder.SetValue(Border.BorderBrushProperty, borderDark);
            toggleBorder.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            toggleBorder.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));

            var arrow = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path));
            arrow.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right);
            arrow.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            arrow.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 8, 0));
            arrow.SetValue(System.Windows.Shapes.Shape.FillProperty, fgLight);
            arrow.SetValue(System.Windows.Shapes.Path.DataProperty, Geometry.Parse("M 0 0 L 4 4 L 8 0 Z"));
            toggleBorder.AppendChild(arrow);
            toggleTpl.VisualTree = toggleBorder;
            toggle.SetValue(Control.TemplateProperty, toggleTpl);
            grid.AppendChild(toggle);

            var contentPresenter = new FrameworkElementFactory(typeof(ContentPresenter), "ContentSite");
            contentPresenter.SetValue(UIElement.IsHitTestVisibleProperty, false);
            contentPresenter.SetValue(FrameworkElement.MarginProperty, new Thickness(8, 2, 24, 2));
            contentPresenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            contentPresenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            contentPresenter.SetBinding(ContentPresenter.ContentProperty, new System.Windows.Data.Binding("SelectionBoxItem")
            {
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)
            });
            contentPresenter.SetBinding(ContentPresenter.ContentTemplateProperty, new System.Windows.Data.Binding("SelectionBoxItemTemplate")
            {
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)
            });
            contentPresenter.SetBinding(ContentPresenter.ContentTemplateSelectorProperty, new System.Windows.Data.Binding("ItemTemplateSelector")
            {
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)
            });
            contentPresenter.SetBinding(ContentPresenter.ContentStringFormatProperty, new System.Windows.Data.Binding("SelectionBoxItemStringFormat")
            {
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)
            });
            grid.AppendChild(contentPresenter);

            var editableBox = new FrameworkElementFactory(typeof(TextBox), "PART_EditableTextBox");
            editableBox.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
            editableBox.SetValue(Control.BackgroundProperty, Brushes.Transparent);
            editableBox.SetValue(Control.ForegroundProperty, fgLight);
            editableBox.SetValue(TextBoxBase.CaretBrushProperty, fgLight);
            editableBox.SetValue(Control.BorderThicknessProperty, new Thickness(0));
            editableBox.SetValue(FrameworkElement.MarginProperty, new Thickness(6, 2, 24, 2));
            editableBox.SetValue(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center);
            editableBox.SetValue(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Left);
            editableBox.SetValue(Control.FocusableProperty, true);
            grid.AppendChild(editableBox);

            var editableTrigger = new Trigger { Property = ComboBox.IsEditableProperty, Value = true };
            editableTrigger.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "PART_EditableTextBox"));
            editableTrigger.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Collapsed, "ContentSite"));
            tpl.Triggers.Add(editableTrigger);

            var popup = new FrameworkElementFactory(typeof(Popup), "Popup");
            popup.SetValue(Popup.PlacementProperty, PlacementMode.Bottom);
            popup.SetValue(Popup.AllowsTransparencyProperty, true);
            popup.SetValue(UIElement.FocusableProperty, false);
            popup.SetValue(Popup.PopupAnimationProperty, PopupAnimation.Slide);
            popup.SetBinding(Popup.IsOpenProperty, new System.Windows.Data.Binding("IsDropDownOpen")
            {
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)
            });

            var dropBorder = new FrameworkElementFactory(typeof(Border));
            dropBorder.SetValue(Border.BackgroundProperty, bgCard);
            dropBorder.SetValue(Border.BorderBrushProperty, borderDark);
            dropBorder.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            dropBorder.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            dropBorder.SetValue(FrameworkElement.MaxHeightProperty, 320.0);
            dropBorder.SetBinding(FrameworkElement.MinWidthProperty, new System.Windows.Data.Binding("ActualWidth")
            {
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)
            });

            var sv = new FrameworkElementFactory(typeof(ScrollViewer));
            sv.SetValue(UIElement.SnapsToDevicePixelsProperty, true);
            var itemsPresenter = new FrameworkElementFactory(typeof(ItemsPresenter));
            sv.AppendChild(itemsPresenter);
            dropBorder.AppendChild(sv);
            popup.AppendChild(dropBorder);
            grid.AppendChild(popup);

            tpl.VisualTree = grid;
            return tpl;
        }

        private void NotifyBrushesChanged()
        {
            OnPropertyChanged(nameof(WindowBgBrush));
            OnPropertyChanged(nameof(CardBgBrush));
            OnPropertyChanged(nameof(SubCardBgBrush));
            OnPropertyChanged(nameof(BorderBrush));
            OnPropertyChanged(nameof(TextPrimaryBrush));
            OnPropertyChanged(nameof(TextSecondaryBrush));
            OnPropertyChanged(nameof(InputBgBrush));
            OnPropertyChanged(nameof(InputBorderBrush));
            OnPropertyChanged(nameof(AccentBgBrush));
            OnPropertyChanged(nameof(AccentTextBrush));
            OnPropertyChanged(nameof(HoverBgBrush));
            OnPropertyChanged(nameof(PressedBgBrush));
            OnPropertyChanged(nameof(AccentHoverBgBrush));
            OnPropertyChanged(nameof(AccentPressedBgBrush));
            OnPropertyChanged(nameof(AccentBorderBrush));
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}
