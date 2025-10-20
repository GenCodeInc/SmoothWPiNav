//using System;
//using System.Diagnostics.Metrics;
//using System.Globalization;
//using System.Linq;
//using System.Numerics;
//using System.Xml.Linq;

//namespace SmoothWPiNav
//{
//    public sealed class MissionCurverOptions
//    {
//        public int ArcPtsPer90 { get; init; } = 8;
//        public double DefaultRadiusM { get; init; } = 15.0;
//        public double MinLegKeepM { get; init; } = 3.0;
//        public bool PreserveAltAtCorner { get; init; } = false;

//        public double MinTurnDeg { get; init; } = 20.0;
//        public double MaxTurnDeg { get; init; } = 160.0;
//        public double MaxArcFractionOfShortLeg { get; init; } = 0.5;

//        // new: only influences acute (<90°) corners
//        public double AcuteTangentBoost { get; init; } = 0.8;   // 1.2–1.5 usually nice
//        public double MinTangentM { get; init; } = 4.0;         // floor to avoid tiny arcs
//        public bool Debug { get; init; } = false;               // keep your logger happy
//        public double AcuteMinSagittaM { get; init; } = 6.0;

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

//            // Reference for local ENU-ish projection
//            var refIt = src.Items.FirstOrDefault(i => !double.IsNaN(i.Lat) && !double.IsNaN(i.Lon)) ?? src.Items[0];
//            var (fwd, inv) = MakeLocalProjection(refIt.Lat, refIt.Lon);

//            // ---- local helpers (kept inside the method) ----
//            static Vector2 NormalizeSafe(Vector2 v) => v.LengthSquared() > 1e-12f ? Vector2.Normalize(v) : new Vector2(1, 0);
//            static double Ang(Vector2 c, Vector2 p) => Math.Atan2(p.Y - c.Y, p.X - c.X);
//            static Vector2 PerpLeft(Vector2 v) => new(-v.Y, v.X);    // +90°
//            static Vector2 PerpRight(Vector2 v) => new(v.Y, -v.X);   // -90°

//            // XAttribute[] convenience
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

//            // Solve Q1 + a*d1 = Q2 + b*d2  (returns false if parallel)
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
//            // ------------------------------------------------

//            // optional: tiny waypoint right after T2 to avoid the visual “jump”
//            const double leadOutM = 0.0; // set 0 to disable; try 2–5 for a gentle anchor

//            var result = new Mission();
//            result.Items.Add(src.Items[0].Clone()); // keep first original

//            for (int i = 1; i <= src.Items.Count - 2; i++)
//            {
//                var prev = src.Items[i - 1];
//                var curr = src.Items[i];
//                var next = src.Items[i + 1];

//                bool isCornerTriple =
//                    prev.Action == ActionType.WAYPOINT &&
//                    curr.Action == ActionType.WAYPOINT &&
//                    next.Action == ActionType.WAYPOINT;

//                if (!isCornerTriple) { result.Items.Add(curr.Clone()); continue; }

//                // Local XY
//                var pPrev = fwd((prev.Lat, prev.Lon));
//                var pCurr = fwd((curr.Lat, curr.Lon));
//                var pNext = fwd((next.Lat, next.Lon));

//                Vector2 vIn = pCurr - pPrev; double L1 = vIn.Length();
//                Vector2 vOut = pNext - pCurr; double L2 = vOut.Length();
//                if (L1 < opt.MinLegKeepM || L2 < opt.MinLegKeepM) { result.Items.Add(curr.Clone()); continue; }

//                Vector2 eIn = NormalizeSafe(vIn);
//                Vector2 eOut = NormalizeSafe(vOut);

//                // Interior angle between inbound (-eIn) and outbound (eOut)
//                double dot = Math.Clamp(Vector2.Dot(-eIn, eOut), -1f, 1f);
//                double theta = Math.Acos(dot);
//                double thetaDeg = theta * 180.0 / Math.PI;
//                if (thetaDeg < opt.MinTurnDeg || thetaDeg > opt.MaxTurnDeg) { result.Items.Add(curr.Clone()); continue; }
//                bool isAcute = thetaDeg < 90.0;

//                // Turn side: +1 left(CCW), -1 right(CW) for inbound→outbound
//                float crossEO = eIn.X * eOut.Y - eIn.Y * eOut.X;
//                int turnLR = crossEO >= 0 ? +1 : -1;

//                // ---------- Tangent sizing (acute-friendly) ----------
//                double shortLeg = Math.Min(L1, L2);

//                // Requested tangency from default radius
//                double tReq = opt.DefaultRadiusM * Math.Tan(theta / 2.0);
//                if (isAcute) tReq *= opt.AcuteTangentBoost; // give acute corners more reach

//                // Cap relative to the shorter leg
//                double tCap = opt.MaxArcFractionOfShortLeg * shortLeg;
//                if (isAcute) tCap *= 1.15; // small relax for acute corners

//                // Clamp and keep inside both segments; also respect a minimum
//                double tMin = Math.Min(tCap, Math.Max(opt.MinTangentM, 1e-6));
//                double t = Math.Clamp(tReq, tMin, tCap);
//                t = Math.Min(t, shortLeg - 1e-6);
//                if (t <= 0) { result.Items.Add(curr.Clone()); continue; }

//                double R = t / Math.Tan(theta / 2.0);
//                if (!double.IsFinite(R) || R < 0.05) { result.Items.Add(curr.Clone()); continue; }

//                // Inside normals for each leg (point toward the turn)
//                Vector2 nIn = (turnLR > 0) ? PerpLeft(eIn) : PerpRight(eIn);
//                Vector2 nOut = (turnLR > 0) ? PerpLeft(eOut) : PerpRight(eOut);

//                // Offset original lines by +R toward inside, intersect → center
//                Vector2 Q1 = pPrev + nIn * (float)R;
//                Vector2 Q2 = pCurr + nOut * (float)R;

//                if (!LineLine(Q1, eIn, Q2, eOut, out double a1, out _))
//                {   // nearly parallel; bail
//                    result.Items.Add(curr.Clone());
//                    continue;
//                }

//                Vector2 C = Q1 + eIn * (float)a1;     // circle center
//                Vector2 T1 = C - nIn * (float)R;      // tangency on inbound
//                Vector2 T2 = C - nOut * (float)R;     // tangency on outbound

//                // Distances along each segment to the tangency points
//                double s1 = Vector2.Dot(T1 - pPrev, eIn);
//                double s2 = Vector2.Dot(T2 - pCurr, eOut);

//                // If tangencies fell outside the segments, rebuild using vertex-based t
//                if (s1 <= 1e-6 || s1 >= L1 - 1e-6 || s2 <= 1e-6 || s2 >= L2 - 1e-6)
//                {
//                    Vector2 T1v = pCurr - eIn * (float)t;  // from corner back along inbound
//                    Vector2 T2v = pCurr + eOut * (float)t; // from corner forward along outbound

//                    if (!LineLine(T1v, nIn, T2v, nOut, out double aT1, out _))
//                    {
//                        result.Items.Add(curr.Clone());
//                        continue;
//                    }
//                    Vector2 Cnew = T1v + nIn * (float)aT1;
//                    double Rnew = (Cnew - T1v).Length();

//                    C = Cnew; R = Rnew; T1 = T1v; T2 = T2v;
//                    s1 = Vector2.Dot(T1 - pPrev, eIn);
//                    s2 = Vector2.Dot(T2 - pCurr, eOut);
//                }

//                // Arc sweep from T1 to T2 with the correct direction (full smooth transition)
//                double aStart = Ang(C, T1);
//                double aEnd = Ang(C, T2);

//                // Compute signed delta, normalized to -PI..PI
//                double raw = aEnd - aStart;
//                while (raw <= -Math.PI) raw += 2 * Math.PI;
//                while (raw > Math.PI) raw -= 2 * Math.PI;

//                // Determine expected sign
//                int turnSign = (turnLR > 0) ? +1 : -1;

//                // If direction mismatched, wrap around full circle
//                if (Math.Sign(raw) != turnSign)
//                    raw += turnSign * 2 * Math.PI;

//                // NEW: use the *actual* subtended sweep based on geometry, not clamped to θ
//                // The previous 'maxMag = θ' was truncating arcs visually
//                double sweep = raw;

//                // Safety clamp: never go crazy beyond 180° in rare degenerates
//                if (Math.Abs(sweep) > Math.PI)
//                    sweep = turnSign * Math.PI;


//                // --------- FULL-SWEEP SAMPLING (fixes “bunched then jump”) ----------
//                double arcLen = R * Math.Abs(sweep);

//                // chord targets
//                double chordTarget = isAcute ? 2.0 : 3.2;

//                // segments from chord AND from angle (ArcPtsPer90)
//                int fromChord = Math.Max(3, (int)Math.Ceiling(arcLen / chordTarget));
//                int fromAngle = Math.Max(3, (int)Math.Ceiling(opt.ArcPtsPer90 * (theta / (Math.PI / 2.0))));
//                int nSegs = Math.Clamp(Math.Max(fromChord, fromAngle), 3, 200);

//                // we create nSegs segments: T1 + (nSegs-1) mids + T2
//                int nMids = nSegs - 1;

//                // Altitudes blended to the tangency points
//                double altT1 = opt.PreserveAltAtCorner ? curr.Alt :
//                               (L1 > 0 ? prev.Alt + (curr.Alt - prev.Alt) * (s1 / L1) : curr.Alt);
//                double altT2 = opt.PreserveAltAtCorner ? curr.Alt :
//                               (L2 > 0 ? curr.Alt + (next.Alt - curr.Alt) * (s2 / L2) : curr.Alt);

//                // Emit T1 (carry POI=center only here so CSV knows the arc’s center)
//                var t1 = new MissionItem
//                {
//                    Action = ActionType.WAYPOINT,
//                    Lat = inv(T1).lat,
//                    Lon = inv(T1).lon,
//                    Alt = altT1,
//                    P1 = curr.P1,
//                    P2 = curr.P2,
//                    P3 = curr.P3,
//                    ExtraAttrs = CloneAttrs(curr.ExtraAttrs)
//                };
//                var Cll = inv(C);
//                t1.ExtraAttrs = WithAttr(t1.ExtraAttrs, "is_arc", "1");
//                t1.ExtraAttrs = WithAttr(t1.ExtraAttrs, "arc_role", "t1");
//                t1.ExtraAttrs = WithAttr(t1.ExtraAttrs, "poi_lat", Cll.lat.ToString(CultureInfo.InvariantCulture));
//                t1.ExtraAttrs = WithAttr(t1.ExtraAttrs, "poi_lon", Cll.lon.ToString(CultureInfo.InvariantCulture));
//                result.Items.Add(t1);

//                // Midpoints at equal-angle fractions of the sweep (this covers the WHOLE arc)
//                for (int k = 1; k <= nMids; k++)
//                {
//                    double frac = (double)k / nSegs;                 // NOTE: divide by nSegs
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

//                // Emit T2
//                var t2Item = new MissionItem
//                {
//                    Action = ActionType.WAYPOINT,
//                    Lat = inv(T2).lat,
//                    Lon = inv(T2).lon,
//                    Alt = altT2,
//                    P1 = curr.P1,
//                    P2 = curr.P2,
//                    P3 = curr.P3,
//                    ExtraAttrs = WithAttr(CloneAttrs(curr.ExtraAttrs), "is_arc", "1")
//                };
//                t2Item.ExtraAttrs = WithAttr(t2Item.ExtraAttrs, "arc_role", "t2");
//                result.Items.Add(t2Item);

//                // Optional short lead-out after T2 (purely cosmetic)
//                if (leadOutM > 0.0)
//                {
//                    var Plead = new Vector2((float)(T2.X + eOut.X * leadOutM),
//                                            (float)(T2.Y + eOut.Y * leadOutM));
//                    var lead = new MissionItem
//                    {
//                        Action = ActionType.WAYPOINT,
//                        Lat = inv(Plead).lat,
//                        Lon = inv(Plead).lon,
//                        Alt = altT2,
//                        P1 = curr.P1,
//                        P2 = curr.P2,
//                        P3 = curr.P3,
//                        ExtraAttrs = WithAttr(CloneAttrs(curr.ExtraAttrs), "is_arc", "1")
//                    };
//                    lead.ExtraAttrs = WithAttr(lead.ExtraAttrs, "arc_role", "post");
//                    result.Items.Add(lead);
//                }

//                // ---------- Debug ----------
//                if (opt.Debug)
//                {
//                    var aPrev = Math.Atan2(pCurr.Y - pPrev.Y, pCurr.X - pPrev.X) * 180 / Math.PI;
//                    var aNext = Math.Atan2(pNext.Y - pCurr.Y, pNext.X - pCurr.X) * 180 / Math.PI;
//                    string turnStr = (turnLR > 0) ? "LEFT" : "RIGHT";
//                    Console.WriteLine(
//                        $"    arcLen={arcLen:F2} m, nSegs={nSegs}, chord={(arcLen / nSegs):F2} m, acute={(isAcute ? "yes" : "no")}");
//                    Console.WriteLine(
//                        $"corner@#{curr.No}: θ={thetaDeg:F1}°, turn={turnStr}, sweep={(sweep * 180 / Math.PI):F1}°, " +
//                        $"R={R:F2}m, t={t:F2} (req={tReq:F2}, cap={tCap:F2}), nSegs={nSegs}, " +
//                        $"C=({Cll.lat:F7},{Cll.lon:F7})");
//                    Console.WriteLine(
//                        $"  legs L1={L1:F1}m, L2={L2:F1}m, short={shortLeg:F1}m | s1={s1:F2}, s2={s2:F2} | " +
//                        $"prev→curr={aPrev:F1}°, curr→next={aNext:F1}°");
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
