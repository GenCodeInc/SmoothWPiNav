using System;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text;
using System.Xml.Linq;

namespace SmoothWPiNav
{
    public enum AltitudeClampMode
    {
        Clip,   // force into [Min, Max]
        Error   // throw if outside range
    }

    public sealed class CsvExportOptions
    {
        public double AltitudeMinM { get; init; } = -200;
        public double AltitudeMaxM { get; init; } = 500;
        public AltitudeClampMode ClampMode { get; init; } = AltitudeClampMode.Clip;
        public bool Verbose { get; init; } = true;

        // Always WAYPOINT-only for your verification viewer
        public bool WaypointsOnly { get; init; } = true;

        // Extra safety: skip rows with invalid coords (like 0,0) instead of writing them
        public bool SkipInvalidPoints { get; init; } = true;
    }

    public static class CsvExporter
    {
        private const string Header =
            "latitude,longitude,altitude(m),heading(deg),curvesize(m),rotationdir,gimbalmode,gimbalpitchangle,altitudemode,speed(m/s),poi_latitude,poi_longitude,poi_altitude(m),poi_altitudemode,photo_timeinterval,photo_distinterval";
        public static void SaveToCsvWithCornerPoi(Mission mission, string path, double radiusM = 15.0)
        {
            const string Header =
                "latitude,longitude,altitude(m),heading(deg),curvesize(m),rotationdir,gimbalmode,gimbalpitchangle,altitudemode,speed(m/s),poi_latitude,poi_longitude,poi_altitude(m),poi_altitudemode,photo_timeinterval,photo_distinterval";

            var invC = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new System.Text.StringBuilder();
            sb.AppendLine(Header);

            const string headingDeg = "0";
            const string curveSizeM = "0.2";
            const string rotationDir = "0";
            const string gimbalMode = "0";
            const string gimbalPitch = "0";
            const string altitudeMode = "0";
            const string speedMps = "0";
            const string photoTime = "-1";
            const string photoDist = "-1";
            const string poiAltM = "1";
            const string poiAltMode = "0";

            static bool TryGetAttr(XAttribute[]? attrs, string key, out string value)
            {
                value = "";
                if (attrs != null)
                {
                    foreach (var a in attrs)
                    {
                        if (a.Name.LocalName == key) { value = a.Value; return true; }
                    }
                }
                return false;
            }

            foreach (var it in mission.Items)
            {
                if (it.Action != ActionType.WAYPOINT) continue;

                // Clamp altitude to viewer range
                double alt = Math.Max(-200, Math.Min(500, Math.Round(it.Alt)));

                // Default: NO POI for this row
                string poiLatStr = "0";
                string poiLonStr = "0";

                // Only put POI on the first fillet point (arc_role=t1)
                //if (TryGetAttr(it.ExtraAttrs, "is_arc", out var isArc) && isArc == "1" &&
                //    TryGetAttr(it.ExtraAttrs, "arc_role", out var role) && role == "t1" &&
                //    TryGetAttr(it.ExtraAttrs, "poi_lat", out var poiLatRaw) &&
                //    TryGetAttr(it.ExtraAttrs, "poi_lon", out var poiLonRaw))
                //{
                //    poiLatStr = poiLatRaw;
                //    poiLonStr = poiLonRaw;
                //}

                sb.Append(it.Lat.ToString("F15", invC)).Append(',')
                  .Append(it.Lon.ToString("F15", invC)).Append(',')
                  .Append(alt.ToString(invC)).Append(',')
                  .Append(headingDeg).Append(',')
                  .Append(curveSizeM).Append(',')
                  .Append(rotationDir).Append(',')
                  .Append(gimbalMode).Append(',')
                  .Append(gimbalPitch).Append(',')
                  .Append(altitudeMode).Append(',')
                  .Append(speedMps).Append(',')
                  .Append(poiLatStr).Append(',')
                  .Append(poiLonStr).Append(',')
                  .Append(poiAltM).Append(',')
                  .Append(poiAltMode).Append(',')
                  .Append(photoTime).Append(',')
                  .Append(photoDist).AppendLine();
            }

            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            System.IO.File.WriteAllText(path, sb.ToString(), new System.Text.UTF8Encoding(false));
        }

        public static void SaveToCsv(Mission mission, string path, CsvExportOptions? options = null)
        {
            var opt = options ?? new CsvExportOptions();

            var sb = new StringBuilder();
            sb.AppendLine(Header);

            // Neutral defaults for non-essential columns (kept for viewer compatibility)
            const string headingDeg = "0";
            const string curveSizeM = "0.2";
            const string rotationDir = "0";
            const string gimbalMode = "0";
            const string gimbalPitch = "0";
            const string altitudeMode = "0";
            const string speedMps = "0";
            const string poiLat = "0";
            const string poiLon = "0";
            const string poiAltM = "0";
            const string poiAltMode = "0";
            const string photoTime = "-1";
            const string photoDist = "-1";

            int inIdx = 0;
            int outIdx = 0;
            foreach (var it in mission.Items)
            {
                inIdx++;

                if (opt.WaypointsOnly && it.Action != ActionType.WAYPOINT)
                    continue;

                // Validate coordinates
                if (!IsValidCoord(it.Lat, it.Lon))
                {
                    if (opt.SkipInvalidPoints && opt.Verbose)
                        Console.WriteLine($"[CSV] Skipping invalid coord at input item #{inIdx}: lat={it.Lat}, lon={it.Lon}");
                    if (opt.SkipInvalidPoints) continue;
                }

                // Round & clamp altitude to viewer’s required range
                double altM = Math.Round(it.Alt);
                if (altM < opt.AltitudeMinM || altM > opt.AltitudeMaxM)
                {
                    if (opt.ClampMode == AltitudeClampMode.Error)
                        throw new InvalidDataException($"CSV altitude out of range at input item #{inIdx}: {altM} m (valid {opt.AltitudeMinM}..{opt.AltitudeMaxM})");

                    double clamped = Math.Max(opt.AltitudeMinM, Math.Min(opt.AltitudeMaxM, altM));
                    if (opt.Verbose)
                        Console.WriteLine($"[CSV] Clamped altitude at input item #{inIdx} from {altM} m to {clamped} m");
                    altM = clamped;
                }

                // Fixed-point formatting so decimals never “disappear”
                string lat = it.Lat.ToString("F15", CultureInfo.InvariantCulture); // e.g., 27.925305350000000
                string lon = it.Lon.ToString("F15", CultureInfo.InvariantCulture);
                string alt = altM.ToString(CultureInfo.InvariantCulture);

                sb.Append(lat).Append(',')
                  .Append(lon).Append(',')
                  .Append(alt).Append(',')
                  .Append(headingDeg).Append(',')
                  .Append(curveSizeM).Append(',')
                  .Append(rotationDir).Append(',')
                  .Append(gimbalMode).Append(',')
                  .Append(gimbalPitch).Append(',')
                  .Append(altitudeMode).Append(',')
                  .Append(speedMps).Append(',')
                  .Append(poiLat).Append(',')
                  .Append(poiLon).Append(',')
                  .Append(poiAltM).Append(',')
                  .Append(poiAltMode).Append(',')
                  .Append(photoTime).Append(',')
                  .Append(photoDist).AppendLine();

                outIdx++;
            }

            if (opt.Verbose)
                Console.WriteLine($"[CSV] Wrote {outIdx} row(s) to {Path.GetFileName(path)}");

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        private static bool IsValidCoord(double lat, double lon)
        {
            if (double.IsNaN(lat) || double.IsNaN(lon)) return false;
            if (Math.Abs(lat) < 1e-12 && Math.Abs(lon) < 1e-12) return false; // protect against 0,0
            if (lat < -90 || lat > 90) return false;
            if (lon < -180 || lon > 180) return false;
            return true;
        }
    }
}
