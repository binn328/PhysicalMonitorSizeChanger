using Microsoft.UI.Xaml.Controls;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace PhysicalMonitorSizeChanger
{
    /// <summary>
    /// The main content page displayed inside the application window.
    /// Add your UI logic, event handlers, and data binding here.
    /// </summary>
    public sealed partial class MainPage : Page
    {
        public MainPage()
        {
            InitializeComponent();
            LoadMonitors();
        }

        
        private DisplayInfo? SelectedMonitor => MonitorCombo.SelectedItem as DisplayInfo;
        private void LoadMonitors()
        {
            /* 모니터 정보 목록 불러오기 */
            var monitors = DisplayService.GetDisplayInfos();
            MonitorCombo.ItemsSource = monitors;

            /* 모니터 없으면 비활성화 */
            if (monitors.Count > 0)
            {
                MonitorCombo.SelectedIndex = 0;
                TextBlockDetected.Text = $"{monitors.Count}개 감지됨";
            }
            else
            {
                TextBlockDetected.Text = $"{monitors.Count}개 감지됨";
                TextBoxMonitorName.Text = "Monitor Not Found";
                ButtonApply.IsEnabled = false;
                ButtonRestore.IsEnabled = false;
            }
        }

        private void OnMonitorChanged(object sender, SelectionChangedEventArgs e)
        {
            var monitor = SelectedMonitor;
            if (monitor is null) return;

            string stateTag = monitor.IsOverridden ? "수정됨" : "기본값";
            TextBlockStage.Text = stateTag;
            TextBoxMonitorName.Text = $"{monitor.Name} ({monitor.HardwareId})";
            TextBoxCurrentInches.Text = $"{monitor.Inches} 인치";
            TextBoxCurrentCm.Text = $"{monitor.WidthCm}cm x {monitor.HeightCm}cm";
            TextBlockCurrentResolution.Text = $"{monitor.WidthPx} x {monitor.HeightPx} px";
            TextBlockRatio.Text = $"{monitor.ratioString}";

            TextBoxHardwareId.Text = $"{monitor.HardwareId}";
            TextBoxInstanceId.Text = $"{monitor.InstanceId}";
            TextBoxRegistryAddress.Text = $"{monitor.RegistryAddress}";

            NumberBoxTargetInches.Value = monitor.Inches;
        }

        private void OnPresetClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            if (sender is Button btn && double.TryParse(btn?.Tag.ToString(), out double inches))
            {
                NumberBoxTargetInches.Value = inches;
            }
        }

        private void OnTargetInchesChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
        {
            DisplayInfo currentMonitor = SelectedMonitor;
            if (currentMonitor is null) return;

            int widthPx = currentMonitor.WidthPx;
            int heightPx = currentMonitor.HeightPx;
            TargetSize size = DisplayService.GetTargetSize(sender.Value, widthPx, heightPx);

            TextBlockPreviewInches.Text = $"{size.Inches} 인치";
            TextBlockPreviewCm.Text = $"{size.WidthCm}cm x {size.HeightCm}cm";
        }

        private void UpdateStatusAndPreview() 
        {
            var monitor = SelectedMonitor;
            if (monitor is null) return;

            string stateTag = monitor.IsOverridden ? "수정됨" : "기본값";
            TextBoxMonitorName.Text = $"{monitor.Name} ({monitor.HardwareId})";
                //$"현재크기: {monitor.Inches:0.0}인치 ({monitor.WidthCm}cm x {monitor.HeightCm}cm) | 상태: {stateTag}";

            //double targetInches = double.IsNaN(TargetInchesBox.Value) ? 13.0 : TargetInchesBox.Value;
            //var calc = DisplayService.GetTargetSize(targetInches, monitor.WidthPx, monitor.HeightPx);
            //PreviewText.Text = $"변경될 크기 => {calc.Inches:0.0}인치";
        }


        private void OnRefreshClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {

        }

        

        

        private void OnApplyClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {

        }

        private void OnRestoreClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {

        }
    }
}
