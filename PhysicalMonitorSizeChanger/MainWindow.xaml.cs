using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;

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

            AppWindow.SetIcon("Assets/AppIcon.ico");

            // 1. 현재 화면의 배율 (기본값 1.5)
            double scale = Content.XamlRoot?.RasterizationScale ?? 1.5;

            // 2. 창 기본 크기 지정
            int width = (int)(860 * scale);
            int height = (int)(600 * scale);
            AppWindow.Resize(new SizeInt32(width, height));

            // 3. 창 최대, 최소 크기 지정
            if (AppWindow.Presenter is OverlappedPresenter presenter)
            {
                presenter.PreferredMinimumWidth = (int)(820 * scale);
                presenter.PreferredMinimumHeight= (int)(500 * scale);
                
                //presenter.PreferredMaximumWidth = (int)(900 * scale);
                //presenter.PreferredMaximumHeight = (int)(800 * scale);
                
            }

            // Navigate the root frame to the main page on startup.
            RootFrame.Navigate(typeof(MainPage));
        }
    }
}
