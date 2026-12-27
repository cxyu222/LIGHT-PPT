using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;

namespace LightPPT
{
    /// <summary>
    /// WPS Office removes unknown slide-level p:extLst entries when it saves.
    /// A package-level custom XML part is preserved by WPS and PowerPoint, so the
    /// same LightPPT editing data is mirrored there as a recovery source.
    /// </summary>
    public static partial class PptxIO
    {
        private static string BuildLightPptCustomXmlStore(List<string> slideXmls)
        {
            if (slideXmls == null || slideXmls.Count == 0) return null;
            XElement store = new XElement(Lppt + "store");
            for (int i = 0; i < slideXmls.Count; i++)
            {
                if (string.IsNullOrEmpty(slideXmls[i])) continue;
                XElement data = null;
                try
                {
                    XDocument slide = XDocument.Parse(slideXmls[i]);
                    XElement extLst = slide.Root == null ? null : slide.Root.Element(P + "extLst");
                    if (extLst != null) data = extLst.Descendants(Lppt + "slideData").FirstOrDefault();
                }
                catch
                {
                    data = null;
                }
                if (data == null) continue;
                XElement entry = new XElement(Lppt + "slide",
                    new XAttribute("sldId", (256 + i).ToString(CultureInfo.InvariantCulture)),
                    new XElement(data));
                store.Add(entry);
            }
            if (!store.HasElements) return null;
            return "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                   store.ToString(SaveOptions.DisableFormatting);
        }

        private static void WriteLightPptCustomXmlParts(ZipArchive zip, string storeXml)
        {
            if (string.IsNullOrEmpty(storeXml)) return;
            AddXml(zip, "customXml/lightppt1.xml", storeXml);
            string itemId = "{" + Guid.NewGuid().ToString("B").ToUpperInvariant() + "}";
            AddXml(zip, "customXml/itemProps1.xml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<ds:datastoreItem xmlns:ds=\"http://schemas.openxmlformats.org/officeDocument/2006/customXml\" ds:itemID=\"" +
                itemId + "\"><ds:schemaRefs/></ds:datastoreItem>");
            AddXml(zip, "customXml/_rels/lightppt1.xml.rels",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<Relationships xmlns=\"" + RelNs.NamespaceName + "\">" +
                "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/customXmlProps\" Target=\"itemProps1.xml\"/>" +
                "</Relationships>");
        }

        private static Dictionary<string, XElement> ReadLightPptCustomXmlData(ZipArchive zip, string presPart,
            Dictionary<string, RelInfo> presRels)
        {
            Dictionary<string, XElement> result = new Dictionary<string, XElement>(StringComparer.Ordinal);
            if (zip == null || presRels == null) return result;
            foreach (RelInfo rel in presRels.Values)
            {
                if (rel == null || rel.External || string.IsNullOrEmpty(rel.Type)) continue;
                if (!rel.Type.EndsWith("/customXml", StringComparison.OrdinalIgnoreCase)) continue;
                string part = NormalizePart(ResolveTarget(presPart, rel.Target));
                XDocument doc = ReadXml(zip, part);
                if (doc == null || doc.Root == null || doc.Root.Name != Lppt + "store") continue;
                foreach (XElement slide in doc.Root.Elements(Lppt + "slide"))
                {
                    string slideId = (string)slide.Attribute("sldId");
                    XElement data = slide.Element(Lppt + "slideData");
                    if (!string.IsNullOrEmpty(slideId) && data != null) result[slideId] = data;
                }
            }
            return result;
        }
    }
}
