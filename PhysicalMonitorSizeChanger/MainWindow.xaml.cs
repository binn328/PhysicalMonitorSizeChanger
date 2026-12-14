using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;
using Windows.Win32;
using Windows.Win32.Foundation;
using WinRT.Interop;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace PhysicalMonitorSizeChanger
{
    /// <summary>
    /// The application window. This hosts a Frame that displays pages. Add your
    /// UI and logic to MainPage.xaml / MainPage.xaml.cs instead of here so you
    /// can use Page features such as navigation events and the Loaded lifecycle.
    /// </summary>
    public sealed partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();

            ExtendsContentIntoTitleBar = true;
            SetTitleBar(AppTitleBar);

            AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));

            // 1. 현재 창의 실제 DPI 배율 조회
            double scale = GetWindowScale();

            // 2. 창 기본 크기 및 최소 크기 지정
            AppWindow.Resize(new SizeInt32(
                (int)Math.Round(860 * scale),
                (int)Math.Round(600 * scale)));
            UpdateMinWindowSize(scale);

            // 3. 다른 배율의 모니터로 창 이동 시 최소 크기 자동 갱신
            RootFrame.Loaded += OnRootFrameLoaded;

            // Navigate the root frame to the main page on startup.
            RootFrame.Navigate(typeof(MainPage));
        }

        private void OnRootFrameLoaded(object sender, RoutedEventArgs e)
        {
            RootFrame.Loaded -= OnRootFrameLoaded;
            if (RootFrame.XamlRoot is { } xamlRoot)
            {
                xamlRoot.Changed += (root, _) => UpdateMinWindowSize(root.RasterizationScale);
            }
        }

        private double GetWindowScale()
        {
            IntPtr hwnd = WindowNative.GetWindowHandle(this);
            uint dpi = PInvoke.GetDpiForWindow(new HWND(hwnd));
            return dpi > 0 ? dpi / 96.0 : 1.0;
        }

        private void UpdateMinWindowSize(double scale)
        {
            if (AppWindow.Presenter is OverlappedPresenter presenter)
            {
                presenter.PreferredMinimumWidth = (int)Math.Round(820 * scale);
                presenter.PreferredMinimumHeight = (int)Math.Round(500 * scale);
            }
        }
    }
}
