// Namespace: SmoothWPiNav // <---GPT CHANGE
using System;
using System.Globalization;
using System.Xml.Linq;

namespace SmoothWPiNav // <---GPT CHANGE
{
    public static class MissionParser
    {
        public static Mission LoadFromXml(string path)
        {
            var doc = XDocument.Load(path);
            var root = doc.Root ?? throw new InvalidOperationException("No <mission> root element.");
            var mission = new Mission();

            foreach (var mi in root.Elements("missionitem"))
            {
                var item = new MissionItem
                {
                    No = XmlUtil.ParseIntAttr(mi, "no"),
                    Action = MissionItem.ParseAction(XmlUtil.GetAttr(mi, "action", "WAYPOINT")),
                    Lat = XmlUtil.ParseDoubleAttr(mi, "lat"),
                    Lon = XmlUtil.ParseDoubleAttr(mi, "lon"),
                    Alt = XmlUtil.ParseDoubleAttr(mi, "alt"),
                    P1 = XmlUtil.ParseDoubleAttr(mi, "parameter1"),
                    P2 = XmlUtil.ParseDoubleAttr(mi, "parameter2"),
                    P3 = XmlUtil.ParseDoubleAttr(mi, "parameter3"),
                    //ExtraAttrs = XmlUtil.ExtraAttributes(mi)
                    ExtraAttrs = XmlUtil.ExtraAttributes(mi) ?? Array.Empty<XAttribute>()

                };
                mission.Items.Add(item);
            }
            return mission;
        }

        public static void SaveToXml(Mission mission, string path)
        {
            var root = new XElement("mission");
            int no = 1;

            foreach (var it in mission.Items)
            {
                var e = new XElement("missionitem",
                    new XAttribute("no", no++),
                    new XAttribute("action", it.Action.ToString()),
                    new XAttribute("lat", it.Lat.ToString(CultureInfo.InvariantCulture)),
                    new XAttribute("lon", it.Lon.ToString(CultureInfo.InvariantCulture)),
                    new XAttribute("alt", Math.Round(it.Alt).ToString(CultureInfo.InvariantCulture)), // integer meters // <---GPT CHANGE
                    new XAttribute("parameter1", it.P1.ToString(CultureInfo.InvariantCulture)),        // m/s // <---GPT CHANGE
                    new XAttribute("parameter2", it.P2.ToString(CultureInfo.InvariantCulture)),
                    new XAttribute("parameter3", it.P3.ToString(CultureInfo.InvariantCulture))
                );

                if (it.ExtraAttrs is { Length: > 0 })
                {
                    foreach (var extra in it.ExtraAttrs)
                        e.Add(new XAttribute(extra));
                }

                root.Add(e);
            }

            var doc = new XDocument(new XDeclaration("1.0", "utf-8", "yes"), root);
            doc.Save(path);
        }
    }
}
