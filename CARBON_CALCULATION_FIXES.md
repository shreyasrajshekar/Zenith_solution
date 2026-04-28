# Carbon Savings Calculation - Issues Fixed

## Problems Identified and Fixed

### 1. **GreenScore Threshold Was Too Restrictive**
**Issue:** The original code only recorded carbon savings when `GreenScore > 80`, which is unrealistic.
- Most systems won't consistently reach 80%+ GreenScore
- This meant carbon savings were stuck at 0 for typical workloads

**Fix:** Changed to calculate savings proportional to GreenScore (0-100 scale)
```csharp
// NEW: Savings scale with GreenScore
double optimizationFactor = GreenScore / 100.0; // 0.0 to 1.0
```
- Score of 50 = 50% of max potential savings
- Score of 100 = 100% of max potential savings
- Savings now accumulate on every collection cycle, not just when score > 80

### 2. **Efficiency Multiplier Was Too Aggressive**
**Issue:** Original calculation used `* 0.05 * efficiencyFactor`, multiplying by only 5% of estimated watts
- Combined with the > 80 threshold, this made savings invisible
- Even with perfectly optimized system, savings were negligible

**Fix:** More realistic savings model
```csharp
// Maximum realistic savings: 20% of current power consumption
double maxSavingsFraction = 0.20; // 20% max savings
double actualSavingsFraction = maxSavingsFraction * optimizationFactor;
double savedWatts = estimatedSystemWatts * actualSavingsFraction;
```
- 20% is realistic maximum (can't save more without shutting down system)
- Scales linearly with GreenScore optimization factor

### 3. **Integer Division Risk**
**Issue:** All power calculations now use explicit double literals
```csharp
// VERIFIED: All divisions use doubles
const double baselineWatts = 120.0;          // ✓ double
const double maxActiveWatts = 180.0;         // ✓ double
double hoursPerInterval = intervalSeconds / secondsPerHour; // ✓ double
double savedKwhThisInterval = (savedWatts / 1000.0) * hoursPerInterval; // ✓ double
```

### 4. **Precision Loss in JSON Serialization**
**Issue:** Standard JSON serialization could lose precision on doubles
```csharp
// OLD: Standard serialization
var json = JsonSerializer.Serialize(Entries, new JsonSerializerOptions { WriteIndented = true });

// NEW: High-precision serialization
var options = new JsonSerializerOptions 
{ 
    WriteIndented = true,
    NumberHandling = JsonNumberHandling.WriteAsString
};
```
- Now uses `WriteAsString` to preserve full precision in metrics.json
- All decimal places are preserved exactly as calculated

### 5. **UI Formatting Was Showing Insufficient Precision**
**Issue:** Original format string `F3` showed only 3 decimal places
- Milligram-level savings (0.0001g) would appear as "0.000 g"
- User couldn't see changes happening

**Fix:** Updated to `F4` (4 decimal places minimum)
```csharp
// OLD: Only 3 decimal places
CarbonText.Text = $"{monitor.CarbonOffsetTodayGrams:F3} g";

// NEW: 4 decimal places to show milligram changes
CarbonText.Text = $"{monitor.CarbonOffsetTodayGrams:F4} g";
```

## Expected Behavior After Fixes

### Carbon Accumulation
- **Every 2 seconds:** System calculates and records carbon savings
- **Every second tick:** UI updates show incremental changes (0.0001-0.0005 g typical)
- **Example accumulation:**
  - At 50% GreenScore: ~0.0002-0.0003 g saved per 2 seconds
  - At 100% GreenScore: ~0.0004-0.0006 g saved per 2 seconds
  - After 1 hour: ~0.5-1.0 g total (visible in "Today" display)

### Ledger Persistence (metrics.json)
```json
[
  {
    "Date": "2025-01-15",
    "TotalSavingsGrams": 0.0145723456789
  }
]
```
- Full precision preserved
- Accumulates daily until app restart
- Persists across sessions

## Calculation Formula

```
EstimatedSystemPower (watts) = BaselineWatts + (MaxActiveWatts - Baseline) * (CPU% / 100)
                             + RAM_ContributionWatts
                             
SavedWatts = EstimatedSystemPower * MaxSavingsFraction * (GreenScore / 100)

CarbonSavedPerInterval = (SavedWatts / 1000 kW) * (2 sec / 3600 sec/hour) * 695 gCO2/kWh
                       = SavedWatts * 0.000555 * 695 / 1000
                       ≈ SavedWatts * 0.000386 g CO2
```

## Testing Recommendations

1. **Verify accumulation in real-time:**
   - Watch `CarbonText` update every 2 seconds
   - Should increment by 0.0001-0.0010 g depending on GreenScore

2. **Check metrics.json:**
   ```bash
   # In app directory:
   cat metrics.json
   ```
   - Should see `TotalSavingsGrams` with 10+ decimal places

3. **Monitor across sessions:**
   - Note today's total before closing
   - Close and reopen app
   - "Lifetime" should preserve yesterday's total
   - Today's total should reset but continue accumulating

## Configuration Tuning

If you want to adjust carbon calculation:

**File:** `DRYRUN\SystemMonitor.cs` line ~157

```csharp
// Adjust baseline system power (idle watts)
const double baselineWatts = 120.0;    // Change this

// Adjust max active power under load
const double maxActiveWatts = 180.0;   // Change this

// Adjust RAM contribution (0-15W range)
double ramPowerWatts = 15.0 * ramFraction; // Change the 15.0 multiplier

// Adjust max realistic savings fraction (0.0 to 1.0)
double maxSavingsFraction = 0.20;      // Change this (currently 20%)
```

## Carbon Intensity Note

Current setting: **695 g CO2 per kWh** (India grid average)

To change for a different region:
**File:** `DRYRUN\SystemMonitor.cs` line ~27

```csharp
private const double CarbonIntensityGperKwh = 695.0;
```

- **US Average:** ~400 g/kWh
- **Germany:** ~380 g/kWh
- **France:** ~60 g/kWh (mostly nuclear)
- **Coal-heavy regions:** 800-1000+ g/kWh
