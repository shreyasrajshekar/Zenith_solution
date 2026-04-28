using Microsoft.VisualBasic.Devices;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Management;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Threading;


namespace DRYRUN
{

    public class SystemMonitor
    {
        private readonly PerformanceCounter cpuCounter;
        private readonly PerformanceCounter ramCounter;
        private readonly string n8nWebhookUrl = "https://n8n.srv1090925.hstgr.cloud/webhook/greenloop-store";
        private readonly HttpClient httpClient = new HttpClient();
        private readonly GeminiOptimizer _ai = new GeminiOptimizer();
        private readonly LocalLedger _ledger = new LocalLedger();
        // Carbon intensity (India grid) gCO2 per kWh
        private const double CarbonIntensityGperKwh = 695.0;

        // ================= GREEN SYSTEM =================
        private int greenPoints = 0;
        private int dailyPointsEarned = 0;
        private const int MaxDailyPoints = 50;
        private DateTime lastPointAwardDate = DateTime.Today;
        // Add these with your other public properties
        public int MobileBrightness { get; private set; } = 0;
        public bool IsMobileSyncActive { get; private set; } = false;
        public string MobileAdbUptime { get; private set; } = "0h";
        // ================= PC BATTERY =================
        private readonly Queue<(float level, DateTime time)> batteryHistory = new();
        private const int historyMaxCount = 12;

        // ================= MOBILE =================
        public bool IsMobileConnected { get; private set; }
        public bool IsUsbUnstable { get; private set; }

        public float MobileBatteryLevel { get; private set; } = -1f;
        public float MobileBatteryTemp { get; private set; } = 0f;
        public float MobileBatteryVoltage { get; private set; } = 0f;
        public string MobileBatteryHealth { get; private set; } = "Unknown";

        public float MobileCpuUsage { get; private set; }
        public float MobileRamUsage { get; private set; }
        public float MobileRamPercent { get; private set; }
        public float MobileStorageUsed { get; private set; }
        public string MobileNetwork { get; private set; } = "Offline";

        // ================= PC METRICS =================
        public float CpuUsage { get; private set; }
        public double RamUsagePercent { get; private set; }
        public float BatteryLevel { get; private set; }
        public float BatteryWearPercent { get; private set; }
        public int GreenScore { get; private set; }
        public int BonusPoints => greenPoints;

        public double CarbonOffsetTodayGrams => _ledger.Entries.FirstOrDefault(e => e.Date.Date == DateTime.Today)?.TotalSavingsGrams ?? 0;
        public double LifetimeCarbonGrams => _ledger.LifetimeSavingsGrams;

        private int usbDisconnectCount = 0;
        private DateTime lastUsbCheck = DateTime.MinValue;

        private readonly StringBuilder logBuilder = new();
        public string GetLog() => logBuilder.ToString();

        // Suggestions
        public List<string> Suggestions { get; private set; } = new();

        public SystemMonitor()
        {

            cpuCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total");
            ramCounter = new PerformanceCounter("Memory", "Available MBytes");
            cpuCounter.NextValue();
           
        }

        private async Task PushMetricsToN8n()
        {
            try
            {
                var payload = new
                {
                    
                    cpuUsage = this.CpuUsage,
                    ramUsagePercent = this.RamUsagePercent,
                    greenScore = this.GreenScore,
                    isMobileConnected = this.IsMobileConnected,
                    mobileBatteryLevel = this.MobileBatteryLevel,
                    mobileBatteryTemp = this.MobileBatteryTemp,
                    mobileRamPercent = this.MobileRamPercent,
                    mobileStorageUsed = this.MobileStorageUsed,
                    mobileNetwork = this.MobileNetwork
                };
                
                string json = System.Text.Json.JsonSerializer.Serialize(payload);
                var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");

                var response = await httpClient.PostAsync(n8nWebhookUrl, content);

                // Log to file
                string logText = response.IsSuccessStatusCode
                    ? "Metrics sent to n8n successfully!\n"
                    : $"Failed to send to n8n: {response.StatusCode}\nContent: {await response.Content.ReadAsStringAsync()}\n";

                System.IO.File.AppendAllText("metrics_log.txt", $"{DateTime.Now}: {logText}");
            }
            catch (Exception ex)
            {
                System.IO.File.AppendAllText("metrics_log.txt", $"{DateTime.Now}: Error sending metrics: {ex.Message}\n");
            }
        }


        // =========================================================
        public async Task CollectData()
        {
            Suggestions.Clear();

            await UpdateCpu();
            UpdateRam();
            AnalyzeBattery();
            await PushMetricsToN8n();


            await CheckMobileConnectionAsync();
            DetectUsbInstability();

            if (IsMobileConnected)
            {
                await GetMobileBatteryInfoAsync();
                await GetMobileCpuInfoAsync();
                await GetMobileRamInfoAsync();
                await GetMobileStorageInfoAsync();
                await GetMobileNetworkInfoAsync();
                await GetMobileBatteryInfoAsync();
                await GetMobileAdvancedOrchestrationAsync();
            }
            else
            {
                ResetMobileValues();
            }

            bool deviceErrorDetected = CheckDeviceErrors();
            GreenScore = CalculateGreenScore(deviceErrorDetected);

            // Carbon calculation: accumulate savings based on GreenScore
            CalculateAndRecordCarbonSavings();

            AwardDailyPoints();

            // AI-driven suggestions (fully asynchronous, structured telemetry)
            await GenerateSuggestionsAsync();

            LogStatus();
        }

        private void CalculateAndRecordCarbonSavings()
        {
            try
            {
                // Calculate savings based on how optimized the system is.
                // Score of 100 = perfectly optimized; Score of 0 = no optimization.
                // We credit carbon reduction proportional to GreenScore / 100.

                double optimizationFactor = GreenScore / 100.0; // 0.0 to 1.0

                // Baseline system power (watts). Assume a typical desktop system.
                // This represents the system's typical power consumption profile.
                const double baselineWatts = 120.0; // idle + system baseline
                const double maxActiveWatts = 180.0; // max active system power

                // Estimate current system power based on CPU and RAM usage
                double currentCpuFraction = CpuUsage / 100.0;
                double estimatedSystemWatts = baselineWatts + (maxActiveWatts - baselineWatts) * currentCpuFraction;

                // RAM contribution (minor): 0-15W depending on usage
                double ramFraction = RamUsagePercent / 100.0;
                double ramPowerWatts = 15.0 * ramFraction;
                estimatedSystemWatts += ramPowerWatts;

                // When the system is optimized (higher GreenScore), we assume proportional energy reduction.
                // For example: at 50% GreenScore we save 50% of potential savings.
                // Maximum realistic savings: ~20% of current power (can't save more without shutting down)
                double maxSavingsFraction = 0.20; // 20% max savings
                double actualSavingsFraction = maxSavingsFraction * optimizationFactor;
                double savedWatts = estimatedSystemWatts * actualSavingsFraction;

                // Convert watts saved to energy per collection interval.
                // CollectData is called every 2 seconds (0.000556 hours).
                const double intervalSeconds = 2.0;
                const double secondsPerHour = 3600.0;
                double hoursPerInterval = intervalSeconds / secondsPerHour;

                // Energy saved this interval (in kWh)
                double savedKwhThisInterval = (savedWatts / 1000.0) * hoursPerInterval;

                // Convert to CO2 grams using carbon intensity (695 g CO2 per kWh for India grid)
                // Use double-precision arithmetic: 695.0 / 1000.0
                double gramsCo2SavedThisInterval = savedKwhThisInterval * (695.0 / 1000.0) * CarbonIntensityGperKwh;

                // Persist to local ledger (only if non-zero to avoid logging noise)
                if (gramsCo2SavedThisInterval > 0.0)
                {
                    _ledger.AddSavings(gramsCo2SavedThisInterval);
                }
            }
            catch { }
        }

        // ================= CPU =================
        private async Task UpdateCpu()
        {
            await Task.Delay(500);
            CpuUsage = (float)Math.Round(cpuCounter.NextValue(), 1);
        }

        // ================= RAM =================
        private void UpdateRam()
        {
            ComputerInfo ci = new ComputerInfo();
            double totalRamMb = ci.TotalPhysicalMemory / (1024.0 * 1024.0);
            double availableMb = ramCounter.NextValue();

            double usedPercent = ((totalRamMb - availableMb) / totalRamMb) * 100;
            RamUsagePercent = Math.Round(usedPercent, 1);
        }
        private void GenerateRamSuggestions()
        {
            try
            {
                // 1. Get all processes and immediately filter out System/Idle to avoid permission errors
                // 2. We use 'using System.Linq;' for OrderByDescending
                var topProcesses = System.Diagnostics.Process.GetProcesses()
                    .Where(p => {
                        try { return p.Id > 4 && !string.IsNullOrEmpty(p.ProcessName); }
                        catch { return false; } // Filter out processes we can't even touch
                    })
                    .OrderByDescending(p => {
                        try { return p.WorkingSet64; }
                        catch { return 0; }
                    })
                    .Take(5)
                    .ToList();

                if (topProcesses.Count == 0)
                {
                    Suggestions.Add($"High RAM usage ({RamUsagePercent:F1}%): Close unused apps.");
                    return;
                }

                foreach (var proc in topProcesses)
                {
                    try
                    {
                        string appName = proc.ProcessName;
                        long ramMb = proc.WorkingSet64 / (1024 * 1024);

                        // Now it catches devenv (Visual Studio), Chrome, etc.
                        if (ramMb > 500)
                            Suggestions.Add($"HIGH CONSUMPTION: {appName} is consuming {ramMb} MB.");
                        else
                            Suggestions.Add($"SUGGESTION: Close Tabs or Refresh Environments");
                    }
                    catch
                    {
                        // If a process closes while we are reading it, just skip it
                        continue;
                    }
                }
            }
            catch
            {
                Suggestions.Add($"RAM high ({RamUsagePercent:F1}%): Analyze Task Manager.");
            }
        }
        // ================= BATTERY =================
        private float maxObservedCharge = -1f; // start uninitialized

        private void AnalyzeBattery()
        {
            try
            {
                // Current battery level
                var battery = System.Windows.Forms.SystemInformation.PowerStatus;
                float currentLevel = (float)Math.Round(battery.BatteryLifePercent * 100f, 1);
                BatteryLevel = currentLevel;

                // Add to history
                batteryHistory.Enqueue((BatteryLevel, DateTime.Now));
                if (batteryHistory.Count > historyMaxCount)
                    batteryHistory.Dequeue();

                // Initialize maxObservedCharge on first run
                if (maxObservedCharge < 0f)
                    maxObservedCharge = currentLevel + 5f; // initially assume 5% wear

                // Update maxObservedCharge if we see a higher full charge
                if (currentLevel > maxObservedCharge)
                    maxObservedCharge = currentLevel;

                // Calculate battery wear based on difference from max observed
                BatteryWearPercent = (float)Math.Round(maxObservedCharge - currentLevel, 1);

                // Clamp between 5% and 100%
                BatteryWearPercent = Math.Clamp(BatteryWearPercent, 5f, 100f);
            }
            catch
            {
                BatteryWearPercent = 5f; // fallback minimum wear
            }
        }


        // ================= ADB (ASYNC) =================
        public async Task GetMobileAdvancedOrchestrationAsync()
        {
            try
            {
                // Pulls actual screen brightness (0-255)
                string bRaw = await RunAdbCommandAsync("shell settings get system screen_brightness");
                if (int.TryParse(bRaw.Trim(), out int b)) MobileBrightness = b;

                // Checks if Master Sync is draining battery in the background
                string sRaw = await RunAdbCommandAsync("shell settings get global auto_time");
                IsMobileSyncActive = sRaw.Trim() == "1";

                // Pulls device uptime to check for "Reboot Optimization"
                string uRaw = await RunAdbCommandAsync("shell uptime");
                MobileAdbUptime = uRaw.Split(',')[0].Trim();
            }
            catch { }
        }
        private async Task<string> RunAdbCommandAsync(string arguments, CancellationToken ct = default)
        {
            try
            {
                var tcs = new TaskCompletionSource<string>();

                var psi = new ProcessStartInfo
                {
                    FileName = "adb",
                    Arguments = arguments,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                using (var process = new Process { StartInfo = psi, EnableRaisingEvents = true })
                {
                    var outputBuilder = new StringBuilder();

                    process.OutputDataReceived += (s, e) => { if (e.Data != null) outputBuilder.AppendLine(e.Data); };
                    process.ErrorDataReceived += (s, e) => { if (e.Data != null) outputBuilder.AppendLine(e.Data); };

                    process.Start();
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();

                    using (ct.Register(() => {
                        try { if (!process.HasExited) process.Kill(); } catch { }
                    }))
                    {
                        await process.WaitForExitAsync(ct);
                    }

                    return outputBuilder.ToString();
                }
            }
            catch
            {
                return string.Empty;
            }
        }

        private async Task CheckMobileConnectionAsync()
        {
            string output = await RunAdbCommandAsync("devices");

            if (string.IsNullOrWhiteSpace(output))
            {
                IsMobileConnected = false;
                return;
            }

            IsMobileConnected = output
                .Split('\n')
                .Any(line => line.Trim().EndsWith("device"));
        }

        private void DetectUsbInstability()
        {
            // Avoid checking too frequently
            if (DateTime.Now - lastUsbCheck < TimeSpan.FromSeconds(10))
                return;

            lastUsbCheck = DateTime.Now;

            // Increment counter if mobile disconnected
            if (!IsMobileConnected)
            {
                usbDisconnectCount++;
            }
            else
            {
                // Reset counter on successful connection
                usbDisconnectCount = 0;
            }

            // Flag as unstable if disconnected 3+ times in a row
            IsUsbUnstable = usbDisconnectCount >= 3;
        }
        private void ResetMobileValues()
        {
            MobileBatteryLevel = -1f;
            MobileBatteryTemp = 0f;
            MobileBatteryVoltage = 0f;
            MobileBatteryHealth = "Unknown";

            MobileCpuUsage = 0f;
            MobileRamUsage = 0f;
            MobileRamPercent = 0f;
            MobileStorageUsed = 0f;
            MobileNetwork = "Offline";
        }

        // ================= MOBILE INFO (ASYNC) =================
        public async Task GetMobileBatteryInfoAsync()
        {
            try
            {
                // Reset values
                MobileBatteryLevel = -1f;
                MobileBatteryTemp = 0f;
                MobileBatteryVoltage = 0f;
                MobileBatteryHealth = "Unknown";

                string output = await RunAdbCommandAsync("shell dumpsys battery");
                if (string.IsNullOrEmpty(output)) return;

                foreach (var rawLine in output.Split('\n'))
                {
                    var line = rawLine.Trim().ToLower();

                    // Battery level
                    if (line.StartsWith("level:") && float.TryParse(line.Replace("level:", "").Trim(), out float level))
                        MobileBatteryLevel = level;

                    // Battery temperature
                    if (line.StartsWith("temperature:") && float.TryParse(line.Replace("temperature:", "").Trim(), out float temp))
                        MobileBatteryTemp = temp / 10f; // Convert to °C

                    // Battery voltage
                    if (line.StartsWith("voltage:") && float.TryParse(line.Replace("voltage:", "").Trim(), out float voltage))
                        MobileBatteryVoltage = voltage / 1000f; // Convert to volts

                    // Standard health field
                    if (line.StartsWith("health:") && int.TryParse(new string(line.Where(char.IsDigit).ToArray()), out int health))
                    {
                        MobileBatteryHealth = health switch
                        {
                            1 => "Unknown",
                            2 => "Good",
                            3 => "Overheat",
                            4 => "Dead",
                            5 => "Overvoltage",
                            6 => "Failure",
                            7 => "Cold",
                            _ => "Unknown"
                        };
                    }

                    // Samsung / OEM Battery SOH
                    if (line.StartsWith("msavedbatterybsoh:") || line.StartsWith("msavedbatterymaxbsoh:"))
                    {
                        string valueStr = line.Split(':')[1].Trim();
                        if (float.TryParse(valueStr, out float soh))
                            MobileBatteryHealth = $"{soh:F1}%"; // Show as percentage
                    }
                }

                // Fallback: risk-based estimate if still unknown
                if (MobileBatteryHealth == "Unknown")
                {
                    if (MobileBatteryTemp > 40 || MobileBatteryLevel < 20)
                        MobileBatteryHealth = "At Risk";
                    else
                        MobileBatteryHealth = "Good";
                }
            }
            catch
            {
                ResetMobileValues();
            }
        }
       

        public async Task GetMobileCpuInfoAsync()
        {
            string output = await RunAdbCommandAsync("shell dumpsys cpuinfo");
            if (string.IsNullOrEmpty(output)) return;

            var totalLine = output.Split('\n').FirstOrDefault(l => l.ToLower().Contains("total"));
            if (totalLine != null)
            {
                string digits = new string(totalLine.Split('%')[0].Where(char.IsDigit).ToArray());
                if (float.TryParse(digits, out float cpu))
                    MobileCpuUsage = cpu;
            }
        }

        public async Task GetMobileRamInfoAsync()
        {
            string output = await RunAdbCommandAsync("shell cat /proc/meminfo");
            if (string.IsNullOrEmpty(output)) return;

            float totalKb = 0f, availableKb = 0f;

            foreach (var line in output.Split('\n'))
            {
                if (line.StartsWith("MemTotal"))
                    totalKb = ExtractKb(line);
                if (line.StartsWith("MemAvailable"))
                    availableKb = ExtractKb(line);
            }

            if (totalKb > 0)
            {
                float usedKb = totalKb - availableKb;
                MobileRamUsage = (float)Math.Round(usedKb / 1024f, 1);
                MobileRamPercent = (float)Math.Round((usedKb / totalKb) * 100f, 1);
            }
        }

        public async Task GetMobileStorageInfoAsync()
        {
            string output = await RunAdbCommandAsync("shell df /data");
            if (string.IsNullOrEmpty(output)) return;

            var lines = output.Split('\n');
            if (lines.Length > 1)
            {
                var parts = lines[1].Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 5 && float.TryParse(parts[4].Replace("%", ""), out float storage))
                    MobileStorageUsed = storage;
            }
        }

        public async Task GetMobileNetworkInfoAsync()
        {
            string output = await RunAdbCommandAsync("shell dumpsys connectivity");
            if (string.IsNullOrEmpty(output))
            {
                MobileNetwork = "Offline";
                return;
            }

            if (output.ToLower().Contains("wifi"))
                MobileNetwork = "WiFi";
            else if (output.ToLower().Contains("mobile"))
                MobileNetwork = "Mobile Data";
            else
                MobileNetwork = "Unknown";
        }

        private float ExtractKb(string line)
        {
            string digits = new string(line.Where(char.IsDigit).ToArray());
            return float.TryParse(digits, out float value) ? value : 0f;
        }

        // ================= GREEN SCORE =================
        public int CalculateGreenScore(bool deviceError)
        {
            // ===== PC Metrics =====
            double cpuImpact = (CpuUsage / 100.0) * 30;             // max 30 points
            double ramImpact = (RamUsagePercent / 100.0) * 25;      // max 25 points
            double batteryImpact = (BatteryWearPercent / 100.0) * 15; // max 15 points
            double errorImpact = deviceError ? 15 : 0;             // max 15 points

            // ===== Mobile Metrics =====
            double mobileBatteryImpact = 0;
            double mobileRamImpact = 0;
            double mobileTempImpact = 0;
            double mobileNetworkImpact = 0;

            if (IsMobileConnected)
            {
                // Battery low -> bigger penalty
                mobileBatteryImpact = MobileBatteryLevel < 20
                    ? 10
                    : (MobileBatteryLevel < 50 ? 5 : 0);

                // Mobile RAM high usage
                mobileRamImpact = MobileRamPercent > 80
                    ? 5
                    : 0;

                // Mobile temperature high
                mobileTempImpact = MobileBatteryTemp > 45
                    ? 5
                    : 0;

                // Mobile network offline
                mobileNetworkImpact = MobileNetwork == "Offline" ? 5 : 0;
            }

            // Total deduction
            double totalDeduction = cpuImpact + ramImpact + batteryImpact + errorImpact
                                    + mobileBatteryImpact + mobileRamImpact
                                    + mobileTempImpact + mobileNetworkImpact;

            // Clamp and return
            int greenScore = (int)Math.Max(100 - totalDeduction, 0);
            return greenScore;
        }

        public int CalculateMobileGreenScore()
        {
            double batteryImpact = 0;
            double ramImpact = 0;
            double tempImpact = 0;
            double networkImpact = 0;

            if (IsMobileConnected)
            {
                batteryImpact = MobileBatteryLevel < 20 ? 40 :
                                (MobileBatteryLevel < 50 ? 20 : 0);

                ramImpact = MobileRamPercent > 80 ? 30 : 0;
                tempImpact = MobileBatteryTemp > 45 ? 20 : 0;
                networkImpact = MobileNetwork == "Offline" ? 10 : 0;
            }

            double totalDeduction = batteryImpact + ramImpact + tempImpact + networkImpact;
            return (int)Math.Max(100 - totalDeduction, 0);
        }

        private void AwardDailyPoints()
        {
            if (lastPointAwardDate.Date != DateTime.Today)
            {
                dailyPointsEarned = 0;
                lastPointAwardDate = DateTime.Today;
            }

            if (dailyPointsEarned < MaxDailyPoints)
            {
                greenPoints += 5;
                dailyPointsEarned += 5;
            }
        }

        public bool CheckDeviceErrors()
        {
            try
            {
                var searcher = new ManagementObjectSearcher("SELECT * FROM Win32_PnPEntity");
                foreach (var device in searcher.Get())
                    if (device["ConfigManagerErrorCode"] != null && Convert.ToInt32(device["ConfigManagerErrorCode"]) != 0)
                        return true;
            }
            catch { }

            return false;
        }

        // ================= SUGGESTIONS (AI-DRIVEN) =================
        private async Task GenerateSuggestionsAsync()
        {
            try
            {
                // Build structured telemetry JSON payload
                var telemetry = new
                {
                    pc_metrics = new
                    {
                        cpu_percent = Math.Round(CpuUsage, 1),
                        ram_percent = Math.Round(RamUsagePercent, 1),
                        battery_wear_percent = Math.Round(BatteryWearPercent, 1),
                        device_errors = CheckDeviceErrors()
                    },
                    mobile_metrics = new
                    {
                        battery_temp_celsius = Math.Round(MobileBatteryTemp, 1),
                        battery_level_percent = MobileBatteryLevel >= 0 ? Math.Round(MobileBatteryLevel, 1) : -1,
                        network_status = MobileNetwork ?? "Offline",
                        adb_stability = IsUsbUnstable ? "unstable" : "stable",
                        is_mobile_connected = IsMobileConnected
                    },
                    environment = new
                    {
                        green_score = GreenScore,
                        carbon_offset_today_grams = Math.Round(CarbonOffsetTodayGrams, 4),
                        carbon_lifetime_grams = Math.Round(LifetimeCarbonGrams, 2)
                    }
                };

                // Serialize telemetry to JSON string
                string telemetryJson = System.Text.Json.JsonSerializer.Serialize(telemetry, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });

                // Get AI-driven tactical directive
                string tacticalDirective = await _ai.GenerateTacticalDirectiveFromTelemetry(telemetryJson);

                // Populate Suggestions list exclusively with AI reasoning
                Suggestions.Clear();
                Suggestions.Add(tacticalDirective);
            }
            catch
            {
                // Safety fallback: if anything fails, return stable status
                Suggestions.Clear();
                Suggestions.Add("System Status: Stable");
            }
        }


        private void LogStatus()
        {
            logBuilder.AppendLine($"CPU: {CpuUsage:F1}% | RAM: {RamUsagePercent:F1}% | Battery Wear: {BatteryWearPercent:F1}%");
            logBuilder.AppendLine($"Green Score: {GreenScore} | Bonus Points: {greenPoints}");

            if (IsMobileConnected)
                logBuilder.AppendLine($"Mobile: {MobileBatteryLevel}% | Temp: {MobileBatteryTemp:F1}°C | RAM: {MobileRamPercent:F1}% | Storage: {MobileStorageUsed}% | Network: {MobileNetwork}");
            else
                logBuilder.AppendLine("Mobile: Not Connected");

            if (Suggestions.Count > 0)
            {
                logBuilder.AppendLine("Suggestions:");
                foreach (var suggestion in Suggestions)
                    logBuilder.AppendLine($"- {suggestion}");
            }

            logBuilder.AppendLine("--------------------------------");

            if (logBuilder.Length > 8000)
                logBuilder.Clear();
        }
    }
}
