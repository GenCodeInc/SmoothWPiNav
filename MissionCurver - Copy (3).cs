//using System;
//using System.Globalization;
//using System.Linq;
//using System.Numerics;
//using System.Xml.Linq;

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

//        // new: only influences acute (<90°) corners
//        public double AcuteTangentBoost { get; init; } = 1.3;   // 1.2–1.5 usually nice
//        public double MinTangentM { get; init; } = 4.0;         // floor to avoid tiny arcs
//        public bool Debug { get; init; } = false;               // keep your logger happy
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
//            static double Ang(Vector2 c, Vector2 p) => Math.Atan2(p.Y - c.Y, p.X - c.X);
//            static Vector2 PerpLeft(Vector2 v) => new(-v.Y, v.X);   // CCW 90°
//            static Vector2 PerpRight(Vector2 v) => new(v.Y, -v.X);  // CW  90°

//            // XAttribute[] helpers
//            static System.Xml.Linq.XAttribute[] CloneAttrs(System.Xml.Linq.XAttribute[]? srcAttrs)
//            {
//                if (srcAttrs == null || srcAttrs.Length == 0) return Array.Empty<System.Xml.Linq.XAttribute>();
//                var copy = new System.Xml.Linq.XAttribute[srcAttrs.Length];
//                for (int i = 0; i < srcAttrs.Length; i++) copy[i] = new System.Xml.Linq.XAttribute(srcAttrs[i]);
//                return copy;
//            }
//            static System.Xml.Linq.XAttribute[] WithAttr(System.Xml.Linq.XAttribute[]? attrs, string key, string value)
//            {
//                if (attrs is null) return new[] { new System.Xml.Linq.XAttribute(key, value) };
//                for (int i = 0; i < attrs.Length; i++)
//                    if (attrs[i].Name.LocalName == key)
//                    {
//                        var c = CloneAttrs(attrs);
//                        c[i] = new System.Xml.Linq.XAttribute(key, value);
//                        return c;
//                    }
//                var grown = CloneAttrs(attrs);
//                Array.Resize(ref grown, grown.Length + 1);
//                grown[^1] = new System.Xml.Linq.XAttribute(key, value);
//                return grown;
//            }

//            // Solve Q1 + a*d1 = Q2 + b*d2
//            static bool LineLine(Vector2 Q1, Vector2 d1, Vector2 Q2, Vector2 d2, out double a, out double b)
//            {
//                double A11 = d1.X, A12 = -d2.X;
//                double A21 = d1.Y, A22 = -d2.Y;
//                double B1 = Q2.X - Q1.X;
//                double B2 = Q2.Y - Q1.Y;
//                double det = A11 * A22 - A12 * A21;
//                if (Math.Abs(det) < 1e-9) { a = b = 0; return false; }
//                a = (B1 * A22 - A12 * B2) / det;
//                b = (A11 * B2 - B1 * A21) / det;
//                return true;
//            }

//            var result = new Mission();
//            result.Items.Add(src.Items[0].Clone()); // keep first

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
//                    result.Items.Add(curr.Clone());
//                    continue;
//                }

//                // local XY
//                var pPrev = fwd((prev.Lat, prev.Lon));
//                var pCurr = fwd((curr.Lat, curr.Lon));
//                var pNext = fwd((next.Lat, next.Lon));

//                Vector2 vIn = pCurr - pPrev; double L1 = vIn.Length();
//                Vector2 vOut = pNext - pCurr; double L2 = vOut.Length();
//                if (L1 < opt.MinLegKeepM || L2 < opt.MinLegKeepM) { result.Items.Add(curr.Clone()); continue; }

//                Vector2 eIn = NormalizeSafe(vIn);
//                Vector2 eOut = NormalizeSafe(vOut);

//                // interior angle between inbound (-eIn) and outbound (eOut)
//                double dot = Math.Clamp(Vector2.Dot(-eIn, eOut), -1f, 1f);
//                double theta = Math.Acos(dot);
//                double thetaDeg = theta * 180.0 / Math.PI;
//                if (thetaDeg < opt.MinTurnDeg || thetaDeg > opt.MaxTurnDeg) { result.Items.Add(curr.Clone()); continue; }

//                // turn side: +1 left(CCW), -1 right(CW) for inbound->outbound
//                float crossEO = eIn.X * eOut.Y - eIn.Y * eOut.X;
//                int turnLR = crossEO >= 0 ? +1 : -1;

//                // choose tangent distance and radius
//                double shortLeg = Math.Min(L1, L2);

//                // required tangency from chosen radius
//                double tReq = opt.DefaultRadiusM * Math.Tan(theta / 2.0);

//                // --- tiny, safe boost ONLY for acute corners ---
//                // makes < 90° corners fuller without touching > 90° behavior
//                if (thetaDeg < 90.0)
//                {
//                    // scale t up a bit, but never exceed geometric cap
//                    tReq *= opt.AcuteTangentBoost;
//                }

//                // clamp t inside [MinTangentM, cap] and inside leg
//                double tCap = opt.MaxArcFractionOfShortLeg * shortLeg;
//                double tMin = Math.Min(tCap, Math.Max(opt.MinTangentM, 1e-6)); // don’t exceed cap with the floor
//                double t = Math.Clamp(tReq, tMin, tCap);
//                t = Math.Min(t, shortLeg - 1e-6);

//                if (t <= 0)
//                {
//                    result.Items.Add(curr.Clone());
//                    continue;
//                }

//                // keep the rest of your logic the same:
//                double R = t / Math.Tan(theta / 2.0);
//                if (!double.IsFinite(R) || R < 0.05)
//                {
//                    result.Items.Add(curr.Clone());
//                    continue;
//                }

//                if (!double.IsFinite(R) || R < 0.05) { result.Items.Add(curr.Clone()); continue; }




//                // inside unit normals for each leg
//                Vector2 nIn = (turnLR > 0) ? PerpLeft(eIn) : PerpRight(eIn);
//                Vector2 nOut = (turnLR > 0) ? PerpLeft(eOut) : PerpRight(eOut);

//                // offset original *lines* by +R toward inside; intersect => true fillet center
//                // inbound line goes through pPrev along eIn; outbound through pCurr along eOut
//                Vector2 Q1 = pPrev + nIn * (float)R;
//                Vector2 Q2 = pCurr + nOut * (float)R;

//                if (!LineLine(Q1, eIn, Q2, eOut, out double a1, out double a2))
//                {
//                    // parallel or nearly so — keep the sharp corner
//                    result.Items.Add(curr.Clone());
//                    continue;
//                }

//                Vector2 C = Q1 + eIn * (float)a1;      // center
//                                                       // Tangency points are the feet from C onto each original line:
//                Vector2 T1 = C - nIn * (float)R;      // on inbound line
//                Vector2 T2 = C - nOut * (float)R;      // on outbound line

//                // IMPORTANT: clamp tangency to segment interior (avoid overshoot)
//                double s1 = Vector2.Dot(T1 - pPrev, eIn);   // pos along inbound segment
//                double s2 = Vector2.Dot(T2 - pCurr, eOut);  // pos along outbound segment
//                if (s1 <= 1e-6 || s1 >= L1 - 1e-6 || s2 <= 1e-6 || s2 >= L2 - 1e-6)
//                {
//                    // Rebuild fillet using vertex-based tangency points so clamping is exact.
//                    // Choose t limited by default radius, fraction of short leg, and segment length.
//                    double tFromR = opt.DefaultRadiusM * Math.Tan(theta / 2.0);
//                    double tFromFrac = opt.MaxArcFractionOfShortLeg * Math.Min(L1, L2);
//                    double tFromSeg = Math.Min(L1, L2) - 1e-6;
//                    double tNew = Math.Max(1e-6, Math.Min(Math.Min(tFromR, tFromFrac), tFromSeg));

//                    // Tangency points measured from the CORNER along the legs:
//                    Vector2 T1v = pCurr - eIn * (float)tNew;  // back along inbound
//                    Vector2 T2v = pCurr + eOut * (float)tNew;  // forward along outbound

//                    // New center = intersection of the normals at the tangency points.
//                    if (!LineLine(T1v, nIn, T2v, nOut, out double aT1, out double aT2))
//                    {
//                        // Nearly parallel normals? give up on smoothing this one.
//                        result.Items.Add(curr.Clone());
//                        continue;
//                    }

//                    Vector2 Cnew = T1v + nIn * (float)aT1;      // aT1 ≈ R
//                    double Rnew = (Cnew - T1v).Length();

//                    // Adopt the rebuilt geometry
//                    C = Cnew; R = Rnew; T1 = T1v; T2 = T2v;

//                    // refresh distances along segments for altitude blending
//                    s1 = Vector2.Dot(T1 - pPrev, eIn);
//                    s2 = Vector2.Dot(T2 - pCurr, eOut);
//                }


//                // ----- Arc generation: force sweep = turnSign * theta -----
//                double aStart = Ang(C, T1);
//                int turnSign = (turnLR > 0) ? +1 : -1;
//                double sweep = turnSign * theta;

//                // how many samples along the enforced sweep
//                int nPts = Math.Max(1, (int)Math.Ceiling(opt.ArcPtsPer90 * (Math.Abs(sweep) / (Math.PI / 2.0))));

//                // altitudes blended along the legs up to the tangency points we actually use
//                double altT1 = opt.PreserveAltAtCorner ? curr.Alt :
//                               (L1 > 0 ? prev.Alt + (curr.Alt - prev.Alt) * (s1 / L1) : curr.Alt);
//                double altT2 = opt.PreserveAltAtCorner ? curr.Alt :
//                               (L2 > 0 ? curr.Alt + (next.Alt - curr.Alt) * (s2 / L2) : curr.Alt);

//                // Emit T1 (also stash center as POI for CSV viewers)
//                var t1 = new MissionItem
//                {
//                    Action = ActionType.WAYPOINT,
//                    Lat = inv(T1).lat,
//                    Lon = inv(T1).lon,
//                    Alt = altT1,
//                    P1 = curr.P1,
//                    P2 = curr.P2,
//                    P3 = curr.P3,
//                    ExtraAttrs = WithAttr(CloneAttrs(curr.ExtraAttrs), "is_arc", "1")
//                };
//                var Cll = inv(C);
//                t1.ExtraAttrs = WithAttr(t1.ExtraAttrs, "arc_role", "t1");
//                t1.ExtraAttrs = WithAttr(t1.ExtraAttrs, "poi_lat", Cll.lat.ToString(CultureInfo.InvariantCulture));
//                t1.ExtraAttrs = WithAttr(t1.ExtraAttrs, "poi_lon", Cll.lon.ToString(CultureInfo.InvariantCulture));
//                result.Items.Add(t1);

//                // mid points along enforced sweep
//                for (int k = 1; k < nPts; k++)
//                {
//                    double frac = (double)k / nPts;
//                    double ang = aStart + sweep * frac;

//                    var P = new Vector2((float)(C.X + R * Math.Cos(ang)),
//                                        (float)(C.Y + R * Math.Sin(ang)));
//                    double alt = opt.PreserveAltAtCorner ? curr.Alt : (altT1 + (altT2 - altT1) * frac);

//                    var mid = new MissionItem
//                    {
//                        Action = ActionType.WAYPOINT,
//                        Lat = inv(P).lat,
//                        Lon = inv(P).lon,
//                        Alt = alt,
//                        P1 = curr.P1,
//                        P2 = curr.P2,
//                        P3 = curr.P3,
//                        ExtraAttrs = WithAttr(CloneAttrs(curr.ExtraAttrs), "is_arc", "1")
//                    };
//                    mid.ExtraAttrs = WithAttr(mid.ExtraAttrs, "arc_role", "mid");
//                    result.Items.Add(mid);
//                }

//                // compute enforced end by angle (don’t trust geometric T2’s angle choice)
//                double aEnd = aStart + sweep;
//                var T2enf = new Vector2((float)(C.X + R * Math.Cos(aEnd)),
//                                        (float)(C.Y + R * Math.Sin(aEnd)));

//                // Emit enforced T2
//                var t2 = new MissionItem
//                {
//                    Action = ActionType.WAYPOINT,
//                    Lat = inv(T2enf).lat,
//                    Lon = inv(T2enf).lon,
//                    Alt = altT2,
//                    P1 = curr.P1,
//                    P2 = curr.P2,
//                    P3 = curr.P3,
//                    ExtraAttrs = WithAttr(CloneAttrs(curr.ExtraAttrs), "is_arc", "1")
//                };
//                t2.ExtraAttrs = WithAttr(t2.ExtraAttrs, "arc_role", "t2");
//                result.Items.Add(t2);

//                // Debug
//                if (opt.Debug)
//                {
//                    var aPrev = Math.Atan2(pCurr.Y - pPrev.Y, pCurr.X - pPrev.X);
//                    var aNext = Math.Atan2(pNext.Y - pCurr.Y, pNext.X - pCurr.X);
//                    Console.WriteLine(
//                        $"corner@#{curr.No}: θ={thetaDeg:F1}°, turn={(turnLR > 0 ? "LEFT" : "RIGHT")}, " +
//                        $"sweep={(sweep * 180 / Math.PI):F1}°, R={R:F2}m, t={t:F2}m, pts={nPts + 1}, " +
//                        $"C=({Cll.lat:F7},{Cll.lon:F7})");
//                    Console.WriteLine(
//                        $"  raw prev→curr={aPrev * 180 / Math.PI:F1}°, curr→next={aNext * 180 / Math.PI:F1}°");
//                }



//                // Debug print
//                if (opt.Debug)
//                {
//                    var aPrev = Math.Atan2(pCurr.Y - pPrev.Y, pCurr.X - pPrev.X);
//                    var aNext = Math.Atan2(pNext.Y - pCurr.Y, pNext.X - pCurr.X);
//                    var aT1C = Math.Atan2(C.Y - T1.Y, C.X - T1.X);
//                    var aCT2 = Math.Atan2(T2.Y - C.Y, T2.X - C.X);
//                    var turnDir = (turnLR > 0) ? "LEFT" : "RIGHT";

//                    Console.WriteLine(
//                        $"corner@#{curr.No}: θ={thetaDeg:F1}°, turn={turnDir}, sweep={(sweep * 180 / Math.PI):F1}°, " +
//                        $"R={R:F2}m, t={t:F2}m, pts={nPts + 1}, C=({Cll.lat:F7},{Cll.lon:F7})"
//                    );
//                    Console.WriteLine(
//                        $"  raw prev→curr={aPrev * 180 / Math.PI:F1}°, curr→next={aNext * 180 / Math.PI:F1}°, " +
//                        $"T1→C={aT1C * 180 / Math.PI:F1}°, C→T2={aCT2 * 180 / Math.PI:F1}°"
//                    );
//                }
//            }

//            // keep last original waypoint
//            result.Items.Add(src.Items[^1].Clone());

//            // renumber
//            for (int k = 0; k < result.Items.Count; k++)
//                result.Items[k].No = k + 1;

//            return result;
//        }



//    }
//}
