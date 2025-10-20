// Namespace: SmoothWPiNav // <---GPT CHANGE
using System;
using System.Linq;

namespace SmoothWPiNav // <---GPT CHANGE
{
    public enum UnitMode
    {
        Auto,       // detect & convert if needed // <---GPT CHANGE
        Meters,     // trust alt in meters; speeds in m/s
        Centimeters // alt in cm; speeds in cm/s -> convert to meters/m/s // <---GPT CHANGE
    }

    public sealed class UnitNormalizationOptions // <---GPT CHANGE
    {
        public UnitMode Mode { get; init; } = UnitMode.Auto;
        public double AltitudeMetersHardMax { get; init; } = 3000; // if most > this, likely cm // <---GPT CHANGE
        public double SpeedMpsHardMax { get; init; } = 40;        // if most > this, likely cm/s // <---GPT CHANGE
        public double AutoMajorityThreshold { get; init; } = 0.7; // fraction to trigger scaling // <---GPT CHANGE
        public bool Verbose { get; init; } = true;
    }

    public static class UnitNormalizer // <---GPT CHANGE
    {
        public static void NormalizeInPlace(Mission mission, UnitNormalizationOptions opt)
        {
            if (mission.Items.Count == 0) return;

            bool altIsCm = false;
            bool spdIsCms = false;

            if (opt.Mode == UnitMode.Centimeters)
            {
                altIsCm = spdIsCms = true;
            }
            else if (opt.Mode == UnitMode.Auto)
            {
                var alts = mission.Items.Where(i => i.Alt > 0).Select(i => i.Alt).ToList();
                if (alts.Count > 0)
                {
                    double fracTooHigh = alts.Count(a => a > opt.AltitudeMetersHardMax) / (double)alts.Count;
                    altIsCm = fracTooHigh >= opt.AutoMajorityThreshold;
                }

                var p1s = mission.Items
                    .Where(i => i.Action == ActionType.WAYPOINT && Math.Abs(i.P1) > 0 && Math.Abs(i.P1) != 1)
                    .Select(i => Math.Abs(i.P1)).ToList();

                if (p1s.Count > 0)
                {
                    double fracTooHigh = p1s.Count(p => p > opt.SpeedMpsHardMax) / (double)p1s.Count;
                    spdIsCms = fracTooHigh >= opt.AutoMajorityThreshold;
                }

                if (opt.Verbose)
                    Console.WriteLine($"[UnitNormalizer] Auto detect → altIsCm={altIsCm}, spdIsCms={spdIsCms}"); // <---GPT CHANGE
            }

            if (altIsCm)
            {
                foreach (var it in mission.Items)
                    if (it.Alt != 0) it.Alt = it.Alt / 100.0; // cm -> m // <---GPT CHANGE
            }

            if (spdIsCms)
            {
                foreach (var it in mission.Items)
                    if (it.Action == ActionType.WAYPOINT && it.P1 != 0 && it.P1 != -1)
                        it.P1 = Math.Round(it.P1 / 100.0, 1); // cm/s -> m/s // <---GPT CHANGE
            }
        }
    }
}
