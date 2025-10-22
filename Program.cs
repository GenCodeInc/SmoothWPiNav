using System;
using System.IO;

namespace SmoothWPiNav
{
    public static class Program
    {
        // dotnet run -- [arcPtsPer90=6] [defaultRadiusM=15] [unitMode=Auto|Meters|Centimeters] [debug=false]
        // Reads:  Missions\*.mission
        // Skips:  *-smooth.mission
        // Writes: Missions\*-smooth.mission  (curved)
        //         Missions\*-smooth.csv      (WAYPOINT-only, POI columns hold the X/center)
        public static void Main(string[] args)
        {
            int arcPtsPer90 = args.Length >= 1 && int.TryParse(args[0], out var ap) ? ap : 6;
            double defaultRadiusM = args.Length >= 2 && double.TryParse(args[1], out var r) ? r : 15.0;
            var unitMode = args.Length >= 3 && Enum.TryParse<UnitMode>(args[2], true, out var m) ? m : UnitMode.Auto;
            bool debug = args.Length >= 4 && bool.TryParse(args[3], out var dbg) ? dbg : false;

            string missionDir = Path.Combine(AppContext.BaseDirectory, "Missions");
            if (!Directory.Exists(missionDir))
            {
                Console.Error.WriteLine($"Mission directory not found: {missionDir}");
                Environment.Exit(2);
            }

            var files = Directory.GetFiles(missionDir, "*.mission", SearchOption.TopDirectoryOnly);
            if (files.Length == 0)
            {
                Console.Error.WriteLine($"No mission files found in: {missionDir}");
                return;
            }

            Console.WriteLine($"Processing {files.Length} mission(s)...");
            foreach (var srcPath in files)
            {
                var fileName = Path.GetFileNameWithoutExtension(srcPath);

                if (fileName.EndsWith("-smooth", StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine($"   Skipping already-smoothed: {fileName}.mission");
                    continue;
                }

                try
                {
                    Console.WriteLine($"→ {fileName}.mission");

                    var mission = MissionParser.LoadFromXml(srcPath);

                    // Normalize units
                    //UnitNormalizer.NormalizeInPlace(mission, new UnitNormalizationOptions
                    //{
                    //    Mode = unitMode,
                    //    Verbose = debug
                    //});

                    // Curve generation (THIS actually inserts T1/arc/T2 waypoints)
                    var options = new MissionCurverOptions
                    {
                        ArcPtsPer90 = arcPtsPer90,
                        DefaultRadiusM = defaultRadiusM,
                        MinLegKeepM = 3.0,
                        PreserveAltAtCorner = false,
                        MinTurnDeg = 20.0,
                        MaxTurnDeg = 160.0,
                        MaxArcFractionOfShortLeg = 0.35,
                        Debug = true,

                    };

                    int before = mission.Items.Count;
                    var curved = MissionCurver.Curveify(mission, options);
                    int after = curved.Items.Count;

                    if (debug)
                        Console.WriteLine($"   Waypoints: before={before}, after={after}, added={after - before}");

                    // Destinations
                    var destMission = Path.Combine(missionDir, $"{fileName}-smooth.mission");
                    var destCsv = Path.Combine(missionDir, $"{fileName}-smooth.csv");

                    // Save mission XML (curved)
                    MissionParser.SaveToXml(curved, destMission);

                    // Save CSV with POI columns set to the X/center for each corner (for your visual ref)
                    CsvExporter.SaveToCsvWithCornerPoi(curved, destCsv, radiusM: defaultRadiusM);

                    Console.WriteLine($"   Saved: {Path.GetFileName(destMission)} & {Path.GetFileName(destCsv)}");
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"   Error processing {Path.GetFileName(srcPath)}: {ex.Message}");
                }
            }

            Console.WriteLine("\nAll missions processed.");
        }
    }
}
