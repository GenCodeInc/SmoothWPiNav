// Namespace: SmoothWPiNav // <---GPT CHANGE
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml.Linq;

namespace SmoothWPiNav // <---GPT CHANGE
{
    public enum ActionType
    {
        WAYPOINT,
        SET_POI,
        SET_HEAD,
        RTH,
        LAND,
        POSHOLD_TIME,
        JUMP,
        UNKNOWN
    }

    public sealed class MissionItem
    {
        public int No { get; set; }
        public ActionType Action { get; set; }
        public double Lat { get; set; }   // degrees
        public double Lon { get; set; }   // degrees
        public double Alt { get; set; }   // meters (normalized) // <---GPT CHANGE
        public double P1 { get; set; }    // for WAYPOINT: leg speed m/s (normalized) // <---GPT CHANGE
        public double P2 { get; set; }
        public double P3 { get; set; }

        // Pass-through for any extra attributes we don't explicitly model
        public XAttribute[] ExtraAttrs { get; set; } = Array.Empty<XAttribute>();

        public MissionItem Clone() => (MissionItem)MemberwiseClone();

        public static ActionType ParseAction(string s)
            => Enum.TryParse<ActionType>(s, true, out var act) ? act : ActionType.UNKNOWN;
    }

    public sealed class Mission
    {
        public List<MissionItem> Items { get; } = new();
    }

    internal static class XmlUtil
    {
        public static double ParseDoubleAttr(XElement e, string name, double def = 0)
            => double.TryParse((string?)e.Attribute(name), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : def;

        public static int ParseIntAttr(XElement e, string name, int def = 0)
            => int.TryParse((string?)e.Attribute(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : def;

        public static string GetAttr(XElement e, string name, string def = "0")
            => (string?)e.Attribute(name) ?? def;

        public static XAttribute[] ExtraAttributes(XElement e)
        {
            var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "no","action","lat","lon","alt","parameter1","parameter2","parameter3" };

            var extras = new List<XAttribute>();
            foreach (var a in e.Attributes())
                if (!known.Contains(a.Name.LocalName)) extras.Add(new XAttribute(a));

            return extras.ToArray();
        }
    }
}
