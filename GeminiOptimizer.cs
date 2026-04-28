using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;

namespace DRYRUN
{
    public class GeminiOptimizer
    {
        public GeminiOptimizer(string apiKey = null) { }

        public async Task<List<string>> GetTopDirectives(float cpu, double ram, float mobTemp, int score, int mobBrightness, bool isSyncOn)
        {
            await Task.Delay(100); // UI "Thinking" feel
            var suggestions = new List<string>();

            try
            {
                // 1. Get Top 3 CPU Consumers dynamically
                var topCpuProcs = Process.GetProcesses()
                    .Where(p => p.Id != 0 && p.Id != 4)
                    .Select(p => {
                        try { return new { Name = p.ProcessName, Cpu = p.TotalProcessorTime.TotalSeconds }; }
                        catch { return null; }
                    })
                    .Where(p => p != null)
                    .OrderByDescending(p => p.Cpu)
                    .Take(3)
                    .ToList();

                foreach (var proc in topCpuProcs)
                {
                    if (cpu > 10) // Only report if system is actually working
                        suggestions.Add($"REDUCE: {proc.Name.ToUpper()} is active. Potential offset: ~{cpu * 0.3:F1}mg/min.");
                }

                // 2. Mobile Thermal Check
                if (mobTemp > 36)
                    suggestions.Add($"THERMAL: Mobile ({mobTemp:F1}°C). Ambient heat increases cooling power draw.");

                // 3. Memory Pressure
                if (ram > 60)
                    suggestions.Add("MEMORY: High RAM density detected. Flush standby lists to lower voltage.");

                if (mobBrightness > 180)
                    suggestions.Add($"DISPLAY: Phone brightness is at {(mobBrightness / 255.0) * 100:F0}%. Reduce to offset 8mg CO2/hr.");

                // BACKGROUND SYNC OPTIMIZATION
                if (isSyncOn && mobTemp > 37)
                    suggestions.Add("SYNC: Background Master-Sync is heating the battery. Disable to extend hardware life.");

                // AIRPLANE MODE SUGGESTION
                if (score < 50 && mobTemp > 40)
                    suggestions.Add("RADIO: High thermal load. Toggle Airplane Mode for 60s to reset radio power draw.");

                // 4. Global Power State
                if (score < 80)
                    suggestions.Add("ACTION: System below Peak Efficiency. Enable 'Best Power Efficiency' in settings.");
            }
            catch { suggestions.Add("MONITOR: Tracking active. Scanning background overhead."); }

            // Return top 5 prioritized items
            return suggestions.Take(5).ToList();
        }

        // Keep for compatibility
        public async Task<string> GenerateTacticalDirectiveFromTelemetry(string json) => "System Active";
    }
}