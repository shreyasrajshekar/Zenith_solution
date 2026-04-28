using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Animation;

namespace DRYRUN
{
    public partial class MainWindow : Window
    {
        private SystemMonitor monitor;
        private GeminiOptimizer Optimizer = new GeminiOptimizer();
        public ObservableCollection<SystemAlert> SystemLog { get; set; } = new ObservableCollection<SystemAlert>();

        public MainWindow()
        {
            InitializeComponent();
            monitor = new SystemMonitor();
            AlertFeedControl.ItemsSource = SystemLog;
            StartDeepScan();
        }

        private void TriggerAIPulse()
        {
            var sb = (Storyboard)FindResource("PulseStoryboard");
            sb?.Begin(GreenScoreBar, true);
        }

        private async void StartDeepScan()
        {
            while (true)
            {
                AdbWaitText.Text = "ZENITH AI IS ANALYZING...";
                AdbWaitText.Visibility = Visibility.Visible;

                // 1. Collect live hardware and process metrics
                await monitor.CollectData();

                // ===== PC METRICS UPDATE =====
                CpuText.Text = $"{monitor.CpuUsage}%";
                CpuBar.Value = monitor.CpuUsage;
                RamText.Text = $"{monitor.RamUsagePercent}%";
                RamBar.Value = monitor.RamUsagePercent;
                PcBatteryText.Text = $"{monitor.BatteryLevel}%";
                PcBatteryBar.Value = monitor.BatteryLevel;
                PcWearLabel.Text = $"WEAR: {monitor.BatteryWearPercent:F1}%";

                // ===== GREEN SCORE UPDATE =====
                GreenScoreText.Text = $"{monitor.GreenScore}%";
                GreenScoreBar.Value = monitor.GreenScore;

                // ===== DYNAMIC TOP 5 SUGGESTIONS =====
                // Assuming monitor.GetTopDirectives() returns a List<string>
                List<string> currentSuggestions = await Optimizer.GetTopDirectives(
                    monitor.CpuUsage,
                    monitor.RamUsagePercent,
                    monitor.MobileBatteryTemp,
                    monitor.GreenScore,
                    monitor.MobileBrightness,    // Pass the new Brightness data
                    monitor.IsMobileSyncActive
                );

                SystemLog.Clear();
                foreach (string sug in currentSuggestions)
                {
                    var parts = sug.Split(new[] { ':' }, 2);
                    SystemLog.Add(new SystemAlert
                    {
                        AlertMessage = parts[0].Trim().ToUpper() + ":",
                        SuggestionText = parts.Length > 1 ? parts[1].Trim() : ""
                    });
                }

                // UI Feedback: Pulse if there are active carbon offenders
                if (currentSuggestions.Count > 0)
                {
                    TriggerAIPulse();
                    AdbWaitText.Visibility = Visibility.Collapsed;
                }
                else
                {
                    var sb = (Storyboard)FindResource("PulseStoryboard");
                    sb?.Stop(GreenScoreBar);
                    AdbWaitText.Text = "SYSTEM OPTIMIZED";
                    AdbWaitText.Visibility = Visibility.Visible;
                }

                // ===== MOBILE METRICS (ADB) =====
                if (monitor.IsMobileConnected)
                {
                    MobileDataContainer.Opacity = 1.0;
                    MobileLevelText.Text = $"{monitor.MobileBatteryLevel}%";
                    MobileHealthText.Text = monitor.MobileBatteryHealth.ToUpper();
                    MobileTempText.Text = $"{monitor.MobileBatteryTemp:F1}°C";
                    MobileNetText.Text = monitor.MobileNetwork.ToUpper();
                    MobileStoreText.Text = $"{monitor.MobileStorageUsed}%";
                    MobileRamText.Text = $"{monitor.MobileRamUsage:F1} GB";
                    MobileRamBar.Value = monitor.MobileRamPercent;

                    int mobileScore = monitor.CalculateMobileGreenScore();
                    MobileGreenScoreText.Text = $"{mobileScore}%";
                    MobileGreenScoreBar.Value = mobileScore;
                }

                else
                {
                    MobileDataContainer.Opacity = 0.2;
                    MobileGreenScoreText.Text = "-";
                    MobileGreenScoreBar.Value = 0;
                }

                // ===== CARBON OFFSET & 24H PROJECTION =====
                CarbonText.Text = $"{monitor.CarbonOffsetTodayGrams:F4} g";
                LifetimeCarbonText.Text = $"Lifetime: {monitor.LifetimeCarbonGrams:F1} g";

                // High-precision projection logic
                // Calculate current hour fraction to avoid division by zero at midnight
                double hourOffset = DateTime.Now.Hour + (DateTime.Now.Minute / 60.0) + 0.01;
                double currentSavingsRate = monitor.CarbonOffsetTodayGrams / hourOffset;
                double projectedCo2In24Hours = currentSavingsRate * 24;

                PredictionText.Text = $"24H Projection: {projectedCo2In24Hours:F2} g CO2";

                await Task.Delay(2000); // 2-second heartbeat
            }
        }

        private void Window_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed) DragMove();
        }
        private void Close_Click(object sender, RoutedEventArgs e) => System.Windows.Application.Current.Shutdown();
        private void Minimize_Click(object sender, RoutedEventArgs e) => this.WindowState = WindowState.Minimized;
    }



    public class SystemAlert
    {
        public string AlertMessage { get; set; }
        public string SuggestionText { get; set; }
    }
}