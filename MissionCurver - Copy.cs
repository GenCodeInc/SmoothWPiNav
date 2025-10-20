//using System;
//using System.Linq;
//using System.Numerics;

//namespace SmoothWPiNav
//{
//    public sealed class MissionCurverOptions
//    {
//        public int ArcPtsPer90 { get; init; } = 6;
//        public double DefaultRadiusM { get; init; } = 15.0;
//        public double MinLegKeepM { get; init; } = 3.0;
//        public bool PreserveAltAtCorner { get; init; } = false;

//        public double MinTurnDeg { get; init; } = 20.0;
//        public double MaxTurnDeg { get; init; } = 160.0;
//        public double MaxArcFractionOfShortLeg { get; init; } = 0.35;
//    }

//    public static class MissionCurver
//    {
//        private static (Func<(double lat, double lon), Vector2> fwd, Func<Vector2, (double lat, double lon)> inv)
//            MakeLocalProjection(double lat0Deg, double lon0Deg)
//        {
//            double lat0 = Deg2Rad(lat0Deg);
//            double mPerDegX = Math.Cos(lat0) * 111_320.0;
//            double mPerDegY = 110_540.0;

//            (double lat, double lon) FInv(Vector2 xy)
//                => (lat0Deg + (xy.Y / mPerDegY),
//                    lon0Deg + (xy.X / mPerDegX));

//            Vector2 FFwd((double lat, double lon) ll)
//                => new((float)((ll.lon - lon0Deg) * mPerDegX),
//                       (float)((ll.lat - lat0Deg) * mPerDegY));

//            return (FFwd, FInv);
//        }

//        private static double Deg2Rad(double d) => d * Math.PI / 180.0;
//        private static double NormalizeAngle(double a)
//        {
//            while (a > Math.PI) a -= 2 * Math.PI;
//            while (a < -Math.PI) a += 2 * Math.PI;
//            return a;
//        }
//        private static double Lerp(double a, double b, double t) => a + (b - a) * Math.Clamp(t, 0.0, 1.0);

//        public static Mission Curveify(Mission src, MissionCurverOptions opt)
//        {
//            if (src.Items.Count == 0) return src;

//            var refIt = src.Items.FirstOrDefault(i => !double.IsNaN(i.Lat) && !double.IsNaN(i.Lon)) ?? src.Items[0];
//            var (fwd, inv) = MakeLocalProjection(refIt.Lat, refIt.Lon);

//            static Vector2 NormalizeSafe(Vector2 v)
//                => v.LengthSquared() > 1e-12f ? Vector2.Normalize(v) : new Vector2(1, 0);

//            var result = new Mission();

//            // Always start by copying the very first item
//            result.Items.Add(src.Items[0].Clone());

//            // Walk interior items
//            for (int i = 1; i <= src.Items.Count - 2; i++)
//            {
//                var prev = src.Items[i - 1];
//                var curr = src.Items[i];
//                var next = src.Items[i + 1];

//                bool isCornerTriple =
//                    prev.Action == ActionType.WAYPOINT &&
//                    curr.Action == ActionType.WAYPOINT &&
//                    next.Action == ActionType.WAYPOINT;

//                if (!isCornerTriple)
//                {
//                    // Not a candidate corner; keep item order
//                    result.Items.Add(curr.Clone());
//                    continue;
//                }

//                // Local XY positions
//                var pPrev = fwd((prev.Lat, prev.Lon));
//                var pCurr = fwd((curr.Lat, curr.Lon));
//                var pNext = fwd((next.Lat, next.Lon));

//                Vector2 vIn = pCurr - pPrev; // prev -> curr
//                Vector2 vOut = pNext - pCurr; // curr -> next
//                double L1 = vIn.Length();
//                double L2 = vOut.Length();

//                // Ensure legs aren’t tiny
//                if (L1 < opt.MinLegKeepM || L2 < opt.MinLegKeepM)
//                {
//                    result.Items.Add(curr.Clone());
//                    continue;
//                }

//                Vector2 eIn = NormalizeSafe(vIn);
//                Vector2 eOut = NormalizeSafe(vOut);

//                // Interior angle between inbound (-eIn) and outbound (eOut)
//                double dot = Math.Clamp(Vector2.Dot(-eIn, eOut), -1f, 1f);
//                double theta = Math.Acos(dot);
//                double thetaDeg = theta * 180.0 / Math.PI;

//                // Only treat this as a corner if within thresholds
//                if (thetaDeg < opt.MinTurnDeg || thetaDeg > opt.MaxTurnDeg)
//                {
//                    result.Items.Add(curr.Clone());
//                    continue;
//                }

//                // ---------- BABY STEP: insert diagnostic “+ center” ----------
//                // Inside angle bisector from the corner waypoint
//                Vector2 bis = NormalizeSafe((-eIn) + eOut);

//                // Use DefaultRadiusM only to place the diagnostic center
//                double R = Math.Max(0.1, opt.DefaultRadiusM);
//                double sinHalf = Math.Sin(theta / 2.0);
//                if (sinHalf < 1e-6)
//                {
//                    result.Items.Add(curr.Clone());
//                    continue;
//                }

//                // Distance from corner to the center along the bisector
//                double d = R / sinHalf;
//                Vector2 C = pCurr + bis * (float)d; // the “+” point (center)

//                // Sequence you asked for:
//                // ... -> curr (corner) -> center(+) -> curr (same corner again) -> ...
//                // Add the corner exactly once here (the first copy)
//                result.Items.Add(curr.Clone());

//                // Add the center (+) as the next waypoint
//                result.Items.Add(new MissionItem
//                {
//                    Action = ActionType.WAYPOINT,
//                    Lat = inv(C).lat,
//                    Lon = inv(C).lon,
//                    Alt = curr.Alt,
//                    P1 = curr.P1,
//                    P2 = curr.P2,
//                    P3 = curr.P3,
//                    ExtraAttrs = curr.ExtraAttrs
//                });

//                // Add the same corner again so the path returns back to it
//                result.Items.Add(curr.Clone());
//                // (On the next loop iteration, we’ll add `next` in order, so the path continues.)
//            }

//            // Add the last item
//            result.Items.Add(src.Items[^1].Clone());

//            // Re-number everything
//            for (int k = 0; k < result.Items.Count; k++)
//                result.Items[k].No = k + 1;

//            return result;
//        }
//    }
//}
