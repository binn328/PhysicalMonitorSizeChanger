using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.ApplicationModel.Resources;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace PhysicalMonitorSizeChanger
{
    public sealed record MonitorComboItem(DisplayInfo Info, string DisplayLabel);
    /// <summary>
    /// The main content page displayed inside the application window.
    /// Add your UI logic, event handlers, and data binding here.
    /// </summary>
    public sealed partial class MainPage : Page
    {
        private readonly ResourceLoader _res = new();
        public MainPage()
        {
            InitializeComponent();
            LoadMonitors();
        }

        
        private DisplayInfo? SelectedMonitor => (MonitorCombo.SelectedItem as MonitorComboItem)?.Info;
        private void LoadMonitors()
        {
            /* 모니터 정보 목록 불러오기 */
            var monitors = DisplayService.GetDisplayInfos();
            string modifiedTag = _res.GetString("State_Modified");

            var items = monitors.Select(m => new MonitorComboItem(
                m,
                $"{m.Name} [{m.HardwareId}] ({m.Inches:0.0}\" / {m.WidthCm}×{m.HeightCm}cm)" +
                (m.IsOverridden ? $" [{modifiedTag}]" : "")
            )).ToList();

            MonitorCombo.ItemsSource = items;

            /* 모니터 있을 때만 활성화 */
            if (monitors.Count > 0)
            {
                ButtonApply.IsEnabled = true;
                MonitorCombo.SelectedIndex = 0;
                TextBlockDetected.Text = String.Format(_res.GetString("DetectedMonitorCount"), monitors.Count);
            }
            else
            {
                TextBlockDetected.Text = String.Format(_res.GetString("DetectedMonitorCount"), monitors.Count);
                TextBoxMonitorName.Text = _res.GetString("MonitorNotFound");
                ButtonApply.IsEnabled = false;
                ButtonRestore.IsEnabled = false;
            }
        }

        private void OnMonitorChanged(object sender, SelectionChangedEventArgs e)
        {
            var monitor = SelectedMonitor;
            if (monitor is null) return;

            ButtonRestore.IsEnabled = monitor.IsOverridden;

            SetLeftBoxComponents(monitor);

            SetBottomBoxComponents(monitor);

            NumberBoxTargetInches.Value = Math.Round(monitor.Inches);
            SetRightBoxComponents(monitor, NumberBoxTargetInches.Value);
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
            double oldValue = args.OldValue;
            double newValue = args.NewValue;

            /* 공백 등 유효하지 않은 값이 온 경우 이전 값으로 되돌림. 이전값도 유효하지 않으면 8로 초기화 */
            if (double.IsNaN(newValue))
            {
                sender.Value = double.IsNaN(oldValue) ? 8 : oldValue;
            } else
            {
                sender.Value = Math.Round(newValue);
            }

            DisplayInfo? currentMonitor = SelectedMonitor;
            if (currentMonitor is null) return;

            SetRightBoxComponents(currentMonitor, sender.Value);
           
        }

        private void SetLeftBoxComponents(DisplayInfo monitor)
        {
            string stateTag = monitor.IsOverridden ? _res.GetString("State_Modified") : _res.GetString("State_Default");
            TextBlockState.Text = stateTag;
            TextBoxMonitorName.Text = $"{monitor.Name} ({monitor.HardwareId})";
            TextBoxCurrentInches.Text = String.Format(_res.GetString("Inches"), monitor.Inches);
            TextBoxCurrentCm.Text = $"{monitor.WidthCm}cm x {monitor.HeightCm}cm";
            TextBlockCurrentResolution.Text = $"{monitor.WidthPx} x {monitor.HeightPx} px";
            TextBlockRatio.Text = $"{monitor.ratioString}";
        }

        private void SetRightBoxComponents(DisplayInfo currentMonitor, double targetInches)
        {
            int widthPx = currentMonitor.WidthPx;
            int heightPx = currentMonitor.HeightPx;
            TargetSize size = DisplayService.GetTargetSize(targetInches, widthPx, heightPx);

            TextBlockPreviewInches.Text = String.Format(_res.GetString("Inches"), size.Inches);
            TextBlockPreviewCm.Text = $"{size.WidthCm}cm x {size.HeightCm}cm";

            TextBlockCalculatedRatio.Text = DisplayService.getRatioString(size.WidthCm, size.HeightCm);
        }

        private void SetBottomBoxComponents(DisplayInfo monitor)
        {
            TextBoxHardwareId.Text = $"{monitor.HardwareId}";
            TextBoxInstanceId.Text = $"{monitor.InstanceId}";
            TextBoxRegistryAddress.Text = $"{monitor.RegistryAddress}";
        }

        private void OnRefreshClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            LoadMonitors();
        }

        private async void OnApplyClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            var currentMonitor = SelectedMonitor;
            if (currentMonitor is null) return;

            var targetSize = DisplayService.GetTargetSize(
                NumberBoxTargetInches.Value,
                currentMonitor.WidthPx,
                currentMonitor.HeightPx);

            var dialog = new ContentDialog
            {
                Title = _res.GetString("dialogApply_Title"),
                Content = String.Format(_res.GetString("dialogApply_Content"), currentMonitor.Name, targetSize.Inches, targetSize.WidthCm, targetSize.HeightCm),
                PrimaryButtonText = _res.GetString("dialog_Ok"),
                CloseButtonText = _res.GetString("dialog_Cancel"),
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = this.XamlRoot
            };

            var result = await dialog.ShowAsync();

            if (result is ContentDialogResult.Primary)
            {
                string instanceId = currentMonitor.InstanceId;
                int widthCm = targetSize.WidthCm;
                int heightCm = targetSize.HeightCm;
                bool success;
                SetBusy(true);
                try
                {
                    success = await Task.Run(() => DisplayService.ApplyEdid(
                        instanceId,
                        widthCm,
                        heightCm)
                    );
                }
                finally
                {
                    SetBusy(false);
                }

                if (success)
                {
                    var sucessDialog = new ContentDialog
                    {
                        Title = _res.GetString("dialog_Success"),
                        Content = _res.GetString("dialogSuccess_Content"),
                        CloseButtonText = _res.GetString("dialog_Ok"),
                        XamlRoot = this.XamlRoot
                    };
                    await sucessDialog.ShowAsync();
                    LoadMonitors();
                } else
                {
                    var errorDialog = new ContentDialog
                    {
                        Title = _res.GetString("dialog_Fail"),
                        Content = _res.GetString("dialogFail_Content"),
                        CloseButtonText = _res.GetString("dialog_Ok"),
                        XamlRoot = this.XamlRoot
                    };
                    await errorDialog.ShowAsync();
                }
            }
        }

        private async void OnRestoreClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            var currentMonitor = SelectedMonitor;
            if (currentMonitor is null) return;
            if (!currentMonitor.IsOverridden) return;

            var dialog = new ContentDialog
            {
                Title = _res.GetString("dialogRestore_Title"),
                Content = String.Format(_res.GetString("dialogRestore_Content"), currentMonitor.Name),
                PrimaryButtonText = _res.GetString("dialog_Ok"),
                CloseButtonText = _res.GetString("dialog_Cancel"),
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = this.XamlRoot
            };

            var result = await dialog.ShowAsync();

            if (result is ContentDialogResult.Primary)
            {
                string instanceId = currentMonitor.InstanceId;
                bool success;
                SetBusy(true);
                try
                {
                   success = await Task.Run(() => DisplayService.RestoreEdid(instanceId));
                } finally
                {
                    SetBusy(false);
                }
                if (success)
                {
                    var sucessDialog = new ContentDialog
                    {
                        Title = _res.GetString("dialog_Success"),
                        Content = _res.GetString("dialogSuccess_Content"),
                        CloseButtonText = _res.GetString("dialog_Ok"),
                        XamlRoot = this.XamlRoot
                    };
                    await sucessDialog.ShowAsync();
                    LoadMonitors();
                } else
                {
                    var errorDialog = new ContentDialog
                    {
                        Title = _res.GetString("dialog_Fail"),
                        Content = _res.GetString("dialogFail_Content"),
                        CloseButtonText = _res.GetString("dialog_Ok"),
                        XamlRoot = this.XamlRoot
                    };
                    await errorDialog.ShowAsync();
                }
            }

            
        }

        private void SetBusy(bool isBusy)
        {
            MonitorCombo.IsEnabled = !isBusy;
            NumberBoxTargetInches.IsEnabled = !isBusy;
            ButtonRefresh.IsEnabled = !isBusy;
            ButtonApply.IsEnabled = !isBusy && SelectedMonitor is not null;
            ButtonRestore.IsEnabled = !isBusy && (SelectedMonitor?.IsOverridden ?? false);
            
        }
    }
}
