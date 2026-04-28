using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace DRYRUN
{
    public class CarbonEntry
    {
        public DateTime Date { get; set; }
        public double TotalSavingsGrams { get; set; } // Savings in grams of CO2
    }

    public class LocalLedger
    {
        private readonly string _filePath = "metrics.json";
        private readonly object _lock = new();

        public List<CarbonEntry> Entries { get; private set; } = new List<CarbonEntry>();

        public LocalLedger()
        {
            Load();
        }

        private void Load()
        {
            try
            {
                lock (_lock)
                {
                    if (!File.Exists(_filePath))
                    {
                        Entries = new List<CarbonEntry>();
                        return;
                    }

                    var json = File.ReadAllText(_filePath);
                    Entries = JsonSerializer.Deserialize<List<CarbonEntry>>(json) ?? new List<CarbonEntry>();
                }
            }
            catch
            {
                Entries = new List<CarbonEntry>();
            }
        }

        public void AddSavings(double grams)
        {
            try
            {
                lock (_lock)
                {
                    var today = DateTime.Today;
                    var existing = Entries.FirstOrDefault(e => e.Date.Date == today);
                    if (existing == null)
                    {
                        existing = new CarbonEntry { Date = today, TotalSavingsGrams = 0 };
                        Entries.Add(existing);
                    }

                    existing.TotalSavingsGrams += grams;
                    Save();
                }
            }
            catch { }
        }

        private void Save()
        {
            try
            {
                lock (_lock)
                {
                    // Use high-precision JSON serialization to preserve all decimal places
                    var options = new JsonSerializerOptions 
                    { 
                        WriteIndented = true,
                        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.WriteAsString
                    };
                    var json = JsonSerializer.Serialize(Entries, options);
                    File.WriteAllText(_filePath, json);
                }
            }
            catch { }
        }

        public double LifetimeSavingsGrams => Entries.Sum(e => e.TotalSavingsGrams);
    }
}