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
            /* 기존 선택 모니터 ID 기억 (새로고침/적용 후 선택 유지) */
            string? previousInstanceId = SelectedMonitor?.InstanceId;

            /* 모니터 정보 목록 불러오기 */
            var monitors = DisplayService.GetDisplayInfos();
            string modifiedTag = _res.GetString("State_Modified");

            var items = monitors.Select(m => new MonitorComboItem(
                m,
                $"{m.Name} [{m.HardwareId}] ({m.Inches:0.0}\" / {m.WidthCm}×{m.HeightCm}cm)" +
                (m.IsOverridden ? $" [{modifiedTag}]" : "")
            )).ToList();

            MonitorCombo.ItemsSource = items;
            TextBlockDetected.Text = String.Format(_res.GetString("DetectedMonitorCount"), monitors.Count);

            /* 모니터 있을 때만 활성화 */
            if (monitors.Count > 0)
            {
                ButtonApply.IsEnabled = true;
                NumberBoxTargetInches.IsEnabled = true;
                SetPresetButtonsEnabled(true);

                int targetIndex = previousInstanceId is not null
                    ? items.FindIndex(item => item.Info.InstanceId == previousInstanceId)
                    : -1;
                MonitorCombo.SelectedIndex = targetIndex >= 0 ? targetIndex : 0;
            }
            else
            {
                ClearMonitorComponents();
                ButtonApply.IsEnabled = false;
                ButtonRestore.IsEnabled = false;
                NumberBoxTargetInches.IsEnabled = false;
                SetPresetButtonsEnabled(false);
            }
        }

        private void OnMonitorChanged(object sender, SelectionChangedEventArgs e)
        {
            var monitor = SelectedMonitor;
            if (monitor is null) return;

            ButtonRestore.IsEnabled = monitor.IsOverridden;
            TextBlockCurrentMonitor.Text = (MonitorCombo.SelectedIndex + 1).ToString();

            SetLeftBoxComponents(monitor);

            SetBottomBoxComponents(monitor);

            double initialInches = monitor.Inches > 0
                ? Math.Clamp(Math.Round(monitor.Inches), NumberBoxTargetInches.Minimum, NumberBoxTargetInches.Maximum)
                : 13;
            NumberBoxTargetInches.Value = initialInches;
            SetRightBoxComponents(monitor, NumberBoxTargetInches.Value);
        }

        private void OnPresetClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            if (sender is Button btn && double.TryParse(btn.Tag?.ToString(), out double inches))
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
            TextBlockRatio.Text = $"{monitor.RatioString}";
        }

        private void SetRightBoxComponents(DisplayInfo currentMonitor, double targetInches)
        {
            int widthPx = currentMonitor.WidthPx;
            int heightPx = currentMonitor.HeightPx;
            TargetSize size = DisplayService.GetTargetSize(targetInches, widthPx, heightPx);

            TextBlockPreviewInches.Text = String.Format(_res.GetString("Inches"), size.Inches);
            TextBlockPreviewCm.Text = $"{size.WidthCm}cm x {size.HeightCm}cm";

            TextBlockCalculatedRatio.Text = DisplayService.GetRatioString(size.WidthCm, size.HeightCm);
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
                bool preserveScale = CheckBoxPreserveScale.IsChecked == true;
                DisplayOperationResult opResult;
                SetBusy(true);
                try
                {
                    opResult = await Task.Run(() => DisplayService.ApplyEdid(
                        instanceId,
                        widthCm,
                        heightCm,
                        preserveScale)
                    );
                }
                finally
                {
                    SetBusy(false);
                }

                await ShowResultDialogAsync(opResult);
                if (opResult.IsSuccess || opResult.Status == DisplayOperationStatus.RestartFailed)
                {
                    LoadMonitors();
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
                bool preserveScale = CheckBoxPreserveScale.IsChecked == true;
                DisplayOperationResult opResult;
                SetBusy(true);
                try
                {
                    opResult = await Task.Run(() => DisplayService.RestoreEdid(instanceId, preserveScale));
                } finally
                {
                    SetBusy(false);
                }

                await ShowResultDialogAsync(opResult);
                if (opResult.IsSuccess || opResult.Status == DisplayOperationStatus.RestartFailed)
                {
                    LoadMonitors();
                }
            }

            
        }

        private async Task ShowResultDialogAsync(DisplayOperationResult result)
        {
            string title = result.IsSuccess
                ? _res.GetString("dialog_Success")
                : _res.GetString("dialog_Fail");

            string content = result.Status switch
            {
                DisplayOperationStatus.Success => _res.GetString("dialogSuccess_Content"),
                DisplayOperationStatus.RebootRequired => _res.GetString("dialogRebootRequired_Content"),
                DisplayOperationStatus.AccessDenied => _res.GetString("dialogFail_AccessDenied"),
                DisplayOperationStatus.DisplayNotFound => _res.GetString("dialogFail_DisplayNotFound"),
                DisplayOperationStatus.InvalidEdid => _res.GetString("dialogFail_InvalidEdid"),
                DisplayOperationStatus.BackupNotFound => _res.GetString("dialogFail_BackupNotFound"),
                DisplayOperationStatus.RestartFailed => _res.GetString("dialogFail_RestartFailed"),
                _ => _res.GetString("dialogFail_Unknown")
            };

            if (!string.IsNullOrWhiteSpace(result.Detail))
            {
                content += $"\n{result.Detail}";
            }

            var dialog = new ContentDialog
            {
                Title = title,
                Content = content,
                CloseButtonText = _res.GetString("dialog_Ok"),
                XamlRoot = this.XamlRoot
            };
            await dialog.ShowAsync();
        }

        private void ClearMonitorComponents()
        {
            TextBlockState.Text = "";
            TextBlockCurrentMonitor.Text = "-";
            TextBoxMonitorName.Text = _res.GetString("MonitorNotFound");
            TextBoxCurrentInches.Text = "-";
            TextBoxCurrentCm.Text = "-";
            TextBlockCurrentResolution.Text = "-";
            TextBlockRatio.Text = "-";

            TextBlockPreviewInches.Text = "-";
            TextBlockPreviewCm.Text = "-";
            TextBlockCalculatedRatio.Text = "-";

            TextBoxHardwareId.Text = "-";
            TextBoxInstanceId.Text = "-";
            TextBoxRegistryAddress.Text = "-";
        }

        private void SetPresetButtonsEnabled(bool isEnabled)
        {
            foreach (var btn in PresetGrid.Children.OfType<Button>())
            {
                btn.IsEnabled = isEnabled;
            }
        }

        private void SetBusy(bool isBusy)
        {
            bool hasMonitor = SelectedMonitor is not null;
            MonitorCombo.IsEnabled = !isBusy;
            NumberBoxTargetInches.IsEnabled = !isBusy && hasMonitor;
            SetPresetButtonsEnabled(!isBusy && hasMonitor);
            CheckBoxPreserveScale.IsEnabled = !isBusy;
            ButtonRefresh.IsEnabled = !isBusy;
            ButtonApply.IsEnabled = !isBusy && hasMonitor;
            ButtonRestore.IsEnabled = !isBusy && (SelectedMonitor?.IsOverridden ?? false);
        }
    }
}
