using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

namespace LightPPT
{
    public class PptxLoadResult
    {
        public PresentationModel Presentation;
        public List<string> Warnings = new List<string>();
    }

    /// <summary>
    /// Minimal, dependency-free PPTX reader/writer. It focuses on shapes, text and
    /// pictures that the lightweight editor itself supports.
    /// </summary>
    public static partial class PptxIO
    {
        private static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";
        private static readonly XNamespace P = "http://schemas.openxmlformats.org/presentationml/2006/main";
        private static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private static readonly XNamespace RelNs = "http://schemas.openxmlformats.org/package/2006/relationships";
        private static readonly XNamespace CtNs = "http://schemas.openxmlformats.org/package/2006/content-types";
        private static readonly XNamespace Lppt = "urn:lightppt:ext:1";

        private const string RelSlideMaster = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideMaster";
        private const string RelSlideLayout = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideLayout";
        private const string RelTheme = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/theme";
        private const string RelImage = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";
        private const string RelVideo = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/video";
        private const string RelAudio = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/audio";
        private const string RelMedia = "http://schemas.microsoft.com/office/2007/relationships/media";
        private const string LightPPTExtUri = "{6E4A5F7B-3C2D-4A9E-8F11-2B6D8C9A7E31}";

        // ------------------------------------------------------------------
        // Public API
        // ------------------------------------------------------------------

        public static PptxLoadResult Load(string path)
        {
            PptxLoadResult result = new PptxLoadResult();
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Read, false, Encoding.UTF8))
                {
                    LoadInto(zip, result);
                }
            }
            catch (InvalidDataException ex)
            {
                throw new InvalidDataException("该文件不是有效的 .pptx 演示文稿，或已经损坏/加密。", ex);
            }
            return result;
        }

        public static void Save(PresentationModel pres, string path)
        {
            if (pres == null) throw new ArgumentNullException("pres");
            if (pres.Slides == null || pres.Slides.Count == 0)
                throw new InvalidOperationException("演示文稿至少需要一张幻灯片。");
            if (string.IsNullOrEmpty(path)) throw new ArgumentException("未指定保存路径。", "path");

            string full = Path.GetFullPath(path);
            string tmp = full + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                using (FileStream fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Create, false, Encoding.UTF8))
                {
                    WritePackage(zip, pres);
                }

                if (File.Exists(full))
                {
                    try
                    {
                        File.Replace(tmp, full, null);
                    }
                    catch
                    {
                        File.Copy(tmp, full, true);
                        File.Delete(tmp);
                    }
                }
                else
                {
                    File.Move(tmp, full);
                }
            }
            catch
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); }
                catch { }
                throw;
            }
        }

        // ------------------------------------------------------------------
        // Loading
        // ------------------------------------------------------------------

        private class RelInfo
        {
            public string Id;
            public string Type;
            public string Target;
            public bool External;
        }

        private class ThemeInfo
        {
            public Dictionary<string, string> Colors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public string MajorLatin = "Calibri";
            public string MajorEa = "Microsoft YaHei";
            public string MinorLatin = "Calibri";
            public string MinorEa = "Microsoft YaHei";

            public ThemeInfo()
            {
                Colors["dk1"] = "#000000";
                Colors["lt1"] = "#FFFFFF";
                Colors["dk2"] = "#1F497D";
                Colors["lt2"] = "#EEECE1";
                Colors["accent1"] = "#4F81BD";
                Colors["accent2"] = "#C0504D";
                Colors["accent3"] = "#9BBB59";
                Colors["accent4"] = "#8064A2";
                Colors["accent5"] = "#4BACC6";
                Colors["accent6"] = "#F79646";
                Colors["hlink"] = "#0000FF";
                Colors["folHlink"] = "#800080";
            }

            public string GetSchemeColor(string name)
            {
                if (string.IsNullOrEmpty(name)) return null;
                if (name == "tx1") name = "dk1";
                else if (name == "bg1") name = "lt1";
                else if (name == "tx2") name = "dk2";
                else if (name == "bg2") name = "lt2";
                string value;
                if (Colors.TryGetValue(name, out value)) return value;
                return null;
            }

            public string GetFont(bool major, bool eastAsia)
            {
                if (major)
                {
                    if (eastAsia && !string.IsNullOrEmpty(MajorEa)) return MajorEa;
                    if (!string.IsNullOrEmpty(MajorLatin)) return MajorLatin;
                    return "Microsoft YaHei";
                }
                if (eastAsia && !string.IsNullOrEmpty(MinorEa)) return MinorEa;
                if (!string.IsNullOrEmpty(MinorLatin)) return MinorLatin;
                return "Microsoft YaHei";
            }

            public string ResolveFontRef(string value, bool major)
            {
                if (string.IsNullOrEmpty(value)) return "";
                if (value == "+mj-lt") return MajorLatin;
                if (value == "+mj-ea") return MajorEa;
                if (value == "+mj-cs") return MajorLatin;
                if (value == "+mn-lt") return MinorLatin;
                if (value == "+mn-ea") return MinorEa;
                if (value == "+mn-cs") return MinorLatin;
                return value;
            }
        }

        private class PlaceholderSet
        {
            public Dictionary<string, XElement> ByType = new Dictionary<string, XElement>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, XElement> ByIdx = new Dictionary<string, XElement>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, XElement> ByTypeIdx = new Dictionary<string, XElement>(StringComparer.OrdinalIgnoreCase);
        }

        private class LoadContext
        {
            public ZipArchive Zip;
            public ThemeInfo Theme;
            public string MasterPart;
            public int SkippedGraphics;
            public int SkippedGroups;
            public int SkippedShapes;
            public int SkippedImages;
            private bool _masterLoaded;
            private string _masterBackground;
            private readonly Dictionary<string, string> _layoutBackgrounds = new Dictionary<string, string>();
            private readonly Dictionary<string, string> _masterBackgrounds = new Dictionary<string, string>();
            private readonly Dictionary<string, PlaceholderSet> _placeholdersByLayout = new Dictionary<string, PlaceholderSet>();
            private PlaceholderSet _masterOnlyPlaceholders;

            public XElement ResolvePlaceholderXfrm(string slidePart, Dictionary<string, RelInfo> slideRels,
                string phType, string phIdx)
            {
                PlaceholderSet set = GetPlaceholderSet(slidePart, slideRels);
                if (set == null) return null;
                XElement result = null;
                if (!string.IsNullOrEmpty(phType) && !string.IsNullOrEmpty(phIdx))
                {
                    set.ByTypeIdx.TryGetValue(phType + "|" + phIdx, out result);
                    if (result != null) return result;
                }
                if (!string.IsNullOrEmpty(phIdx))
                {
                    set.ByIdx.TryGetValue(phIdx, out result);
                    if (result != null) return result;
                }
                if (!string.IsNullOrEmpty(phType))
                {
                    set.ByType.TryGetValue(phType, out result);
                    if (result != null) return result;
                    string alternate = null;
                    if (phType == "title") alternate = "ctrTitle";
                    else if (phType == "ctrTitle") alternate = "title";
                    else if (phType == "obj") alternate = "body";
                    else if (phType == "body") alternate = "obj";
                    if (alternate != null)
                    {
                        set.ByType.TryGetValue(alternate, out result);
                        if (result != null) return result;
                    }
                }
                return null;
            }

            private PlaceholderSet GetPlaceholderSet(string slidePart, Dictionary<string, RelInfo> slideRels)
            {
                string layoutPart = FindTarget(slideRels, slidePart, "/slideLayout");
                if (layoutPart != null)
                {
                    PlaceholderSet cached;
                    if (_placeholdersByLayout.TryGetValue(layoutPart, out cached)) return cached;
                    PlaceholderSet merged = new PlaceholderSet();
                    XDocument layoutDoc = ReadXml(Zip, layoutPart);
                    if (layoutDoc != null) MergePlaceholderSets(merged, BuildPlaceholderSet(layoutDoc), true);
                    Dictionary<string, RelInfo> layoutRels = ReadRels(Zip, layoutPart);
                    string masterPart = FindTarget(layoutRels, layoutPart, "/slideMaster");
                    if (masterPart == null) masterPart = MasterPart;
                    if (masterPart != null)
                    {
                        XDocument masterDoc = ReadXml(Zip, masterPart);
                        if (masterDoc != null) MergePlaceholderSets(merged, BuildPlaceholderSet(masterDoc), false);
                    }
                    _placeholdersByLayout[layoutPart] = merged;
                    return merged;
                }
                if (_masterOnlyPlaceholders == null)
                {
                    _masterOnlyPlaceholders = new PlaceholderSet();
                    if (MasterPart != null)
                    {
                        XDocument masterDoc = ReadXml(Zip, MasterPart);
                        if (masterDoc != null) MergePlaceholderSets(_masterOnlyPlaceholders, BuildPlaceholderSet(masterDoc), true);
                    }
                }
                return _masterOnlyPlaceholders;
            }

            public string GetSlideBackground(XDocument slideDoc, string slidePart, Dictionary<string, RelInfo> slideRels)
            {
                string explicitBg = ParseBackground(slideDoc, Theme);
                if (explicitBg != null) return explicitBg;

                string layoutPart = FindTarget(slideRels, slidePart, "/slideLayout");
                if (layoutPart != null)
                {
                    string cached;
                    if (!_layoutBackgrounds.TryGetValue(layoutPart, out cached))
                    {
                        cached = null;
                        XDocument layoutDoc = ReadXml(Zip, layoutPart);
                        if (layoutDoc != null) cached = ParseBackground(layoutDoc, Theme);
                        if (cached == null)
                        {
                            Dictionary<string, RelInfo> layoutRels = ReadRels(Zip, layoutPart);
                            string masterPart = FindTarget(layoutRels, layoutPart, "/slideMaster");
                            if (masterPart != null) cached = GetMasterBackground(masterPart);
                        }
                        _layoutBackgrounds[layoutPart] = cached;
                    }
                    if (cached != null) return cached;
                }

                if (!_masterLoaded)
                {
                    _masterLoaded = true;
                    _masterBackground = GetMasterBackground(MasterPart);
                }
                if (_masterBackground != null) return _masterBackground;
                return "#FFFFFF";
            }

            private string GetMasterBackground(string masterPart)
            {
                if (masterPart == null) return null;
                string cached;
                if (_masterBackgrounds.TryGetValue(masterPart, out cached)) return cached;
                XDocument doc = ReadXml(Zip, masterPart);
                string bg = null;
                if (doc != null) bg = ParseBackground(doc, Theme);
                _masterBackgrounds[masterPart] = bg;
                return bg;
            }
        }

        private class TextInfo
        {
            public string Text = "";
            public string FontFamily = "Microsoft YaHei";
            public double FontSize = 18;
            public bool Bold;
            public bool Italic;
            public bool Underline;
            public string Color = "#000000";
            public HAlign HAlign = HAlign.Left;
            public VAlign VAlign = VAlign.Top;
            public double PadLeft = 7.2;
            public double PadRight = 7.2;
            public double PadTop = 3.6;
            public double PadBottom = 3.6;
        }

        private static void LoadInto(ZipArchive zip, PptxLoadResult result)
        {
            Dictionary<string, RelInfo> rootRels = ReadRels(zip, "");
            string presPart = FindTarget(rootRels, "", "/officeDocument");
            if (presPart == null) presPart = "ppt/presentation.xml";
            presPart = NormalizePart(presPart);
            XDocument presDoc = ReadXml(zip, presPart);
            if (presDoc == null || presDoc.Root == null)
                throw new InvalidDataException("找不到演示文稿主体内容。");
            Dictionary<string, RelInfo> presRels = ReadRels(zip, presPart);
            Dictionary<string, XElement> customXmlData = ReadLightPptCustomXmlData(zip, presPart, presRels);

            ThemeInfo theme = LoadTheme(zip, presPart, presRels);

            PresentationModel pres = new PresentationModel();
            XElement sldSz = presDoc.Root.Element(P + "sldSz");
            if (sldSz != null)
            {
                double cx = ReadDoubleAttr(sldSz, "cx", 0);
                double cy = ReadDoubleAttr(sldSz, "cy", 0);
                if (cx > 0) pres.Width = cx / 12700.0;
                if (cy > 0) pres.Height = cy / 12700.0;
                if (pres.Width < 100) pres.Width = 960;
                if (pres.Height < 100) pres.Height = 540;
            }

            LoadContext ctx = new LoadContext();
            ctx.Zip = zip;
            ctx.Theme = theme;
            ctx.MasterPart = FindTarget(presRels, presPart, "/slideMaster");

            XElement sldIdLst = presDoc.Root.Element(P + "sldIdLst");
            if (sldIdLst != null)
            {
                foreach (XElement sldId in sldIdLst.Elements(P + "sldId"))
                {
                    string rid = (string)sldId.Attribute(R + "id");
                    RelInfo rel;
                    if (rid == null || !presRels.TryGetValue(rid, out rel) || rel.External) continue;
                    string slidePart = NormalizePart(ResolveTarget(presPart, rel.Target));
                    XDocument slideDoc = ReadXml(zip, slidePart);
                    if (slideDoc == null) continue;
                    Dictionary<string, RelInfo> slideRels = ReadRels(zip, slidePart);
                    string slideId = (string)sldId.Attribute("id");
                    XElement fallbackData = null;
                    if (!string.IsNullOrEmpty(slideId)) customXmlData.TryGetValue(slideId, out fallbackData);
                    SlideModel slide = ParseSlide(slideDoc, slidePart, slideRels, ctx, fallbackData);
                    if (slide != null) pres.Slides.Add(slide);
                }
            }
            if (pres.Slides.Count == 0) pres.Slides.Add(new SlideModel());

            result.Presentation = pres;
            if (ctx.SkippedGraphics > 0)
                result.Warnings.Add(string.Format("已跳过 {0} 个图表、表格或 SmartArt 等复杂对象。", ctx.SkippedGraphics));
            if (ctx.SkippedGroups > 0)
                result.Warnings.Add(string.Format("已跳过 {0} 个组合对象（其中的元素未导入）。", ctx.SkippedGroups));
            if (ctx.SkippedShapes > 0)
                result.Warnings.Add(string.Format("已跳过 {0} 个当前不支持的形状（例如箭头、星形、流程图形状）。", ctx.SkippedShapes));
            if (ctx.SkippedImages > 0)
                result.Warnings.Add(string.Format("已跳过 {0} 张无法读取的图片。", ctx.SkippedImages));
        }

        private static ThemeInfo LoadTheme(ZipArchive zip, string presPart, Dictionary<string, RelInfo> presRels)
        {
            try
            {
                string themePart = FindTarget(presRels, presPart, "/theme");
                if (themePart == null)
                {
                    string masterPart = FindTarget(presRels, presPart, "/slideMaster");
                    if (masterPart != null)
                    {
                        Dictionary<string, RelInfo> masterRels = ReadRels(zip, masterPart);
                        themePart = FindTarget(masterRels, masterPart, "/theme");
                    }
                }
                if (themePart == null) return new ThemeInfo();
                XDocument doc = ReadXml(zip, themePart);
                if (doc == null || doc.Root == null) return new ThemeInfo();
                ThemeInfo info = new ThemeInfo();
                XElement elements = doc.Root.Element(A + "themeElements");
                if (elements == null) return info;

                XElement clrScheme = elements.Element(A + "clrScheme");
                if (clrScheme != null)
                {
                    foreach (XElement item in clrScheme.Elements())
                    {
                        string val = ReadThemeColorValue(item);
                        if (val != null) info.Colors[item.Name.LocalName] = val;
                    }
                }

                XElement fontScheme = elements.Element(A + "fontScheme");
                if (fontScheme != null)
                {
                    XElement major = fontScheme.Element(A + "majorFont");
                    XElement minor = fontScheme.Element(A + "minorFont");
                    if (major != null)
                    {
                        info.MajorLatin = ReadFontName(major, "latin", info.MajorLatin);
                        info.MajorEa = ReadEastAsianFont(major, info.MajorLatin);
                    }
                    if (minor != null)
                    {
                        info.MinorLatin = ReadFontName(minor, "latin", info.MinorLatin);
                        info.MinorEa = ReadEastAsianFont(minor, info.MinorLatin);
                    }
                }
                return info;
            }
            catch
            {
                return new ThemeInfo();
            }
        }

        private static string ReadThemeColorValue(XElement colorHolder)
        {
            foreach (XElement child in colorHolder.Elements())
            {
                if (child.Name.LocalName == "srgbClr")
                {
                    return ColorUtil.Normalize((string)child.Attribute("val"));
                }
                if (child.Name.LocalName == "sysClr")
                {
                    string last = (string)child.Attribute("lastClr");
                    if (!string.IsNullOrEmpty(last)) return ColorUtil.Normalize(last);
                    string val = (string)child.Attribute("val");
                    if (val == "windowText") return "#000000";
                    if (val == "window") return "#FFFFFF";
                }
            }
            return null;
        }

        private static string ReadFontName(XElement parent, string elementName, string fallback)
        {
            XElement el = parent.Element(A + elementName);
            if (el == null) return fallback;
            string typeface = (string)el.Attribute("typeface");
            return string.IsNullOrEmpty(typeface) ? fallback : typeface;
        }

        private static string ReadEastAsianFont(XElement parent, string fallback)
        {
            XElement ea = parent.Element(A + "ea");
            string value = ea == null ? "" : ((string)ea.Attribute("typeface") ?? "");
            if (!string.IsNullOrEmpty(value)) return value;
            foreach (XElement font in parent.Elements(A + "font"))
            {
                if ((string)font.Attribute("script") == "Hans")
                {
                    string hans = (string)font.Attribute("typeface");
                    if (!string.IsNullOrEmpty(hans)) return hans;
                }
            }
            return fallback;
        }

        private static PlaceholderSet BuildPlaceholderSet(XDocument doc)
        {
            PlaceholderSet set = new PlaceholderSet();
            if (doc == null || doc.Root == null) return set;
            XElement cSld = doc.Root.Element(P + "cSld");
            if (cSld == null) return set;
            XElement spTree = cSld.Element(P + "spTree");
            if (spTree == null) return set;
            foreach (XElement sp in spTree.Elements(P + "sp"))
            {
                XElement nvSpPr = sp.Element(P + "nvSpPr");
                XElement nvPr = nvSpPr == null ? null : nvSpPr.Element(P + "nvPr");
                XElement ph = nvPr == null ? null : nvPr.Element(P + "ph");
                if (ph == null) continue;
                XElement spPr = sp.Element(P + "spPr");
                XElement xfrm = spPr == null ? null : spPr.Element(A + "xfrm");
                if (xfrm == null) continue;
                XElement off = xfrm.Element(A + "off");
                XElement ext = xfrm.Element(A + "ext");
                if (off == null || ext == null) continue;

                string type = (string)ph.Attribute("type");
                string idx = (string)ph.Attribute("idx");
                if (string.IsNullOrEmpty(type)) type = "obj";
                if (!set.ByType.ContainsKey(type)) set.ByType[type] = xfrm;
                if (!string.IsNullOrEmpty(idx))
                {
                    if (!set.ByIdx.ContainsKey(idx)) set.ByIdx[idx] = xfrm;
                    string key = type + "|" + idx;
                    if (!set.ByTypeIdx.ContainsKey(key)) set.ByTypeIdx[key] = xfrm;
                }
            }
            return set;
        }

        private static void MergePlaceholderSets(PlaceholderSet target, PlaceholderSet source, bool overwrite)
        {
            MergePlaceholderMap(target.ByType, source.ByType, overwrite);
            MergePlaceholderMap(target.ByIdx, source.ByIdx, overwrite);
            MergePlaceholderMap(target.ByTypeIdx, source.ByTypeIdx, overwrite);
        }

        private static void MergePlaceholderMap(Dictionary<string, XElement> target,
            Dictionary<string, XElement> source, bool overwrite)
        {
            foreach (KeyValuePair<string, XElement> pair in source)
            {
                if (overwrite || !target.ContainsKey(pair.Key)) target[pair.Key] = pair.Value;
            }
        }

        private static Dictionary<string, RelInfo> ReadRels(ZipArchive zip, string partPath)
        {
            Dictionary<string, RelInfo> map = new Dictionary<string, RelInfo>();
            string relsPath = GetRelsPath(partPath);
            XDocument doc = ReadXml(zip, relsPath);
            if (doc == null || doc.Root == null) return map;
            foreach (XElement rel in doc.Root.Elements(RelNs + "Relationship"))
            {
                RelInfo info = new RelInfo();
                info.Id = (string)rel.Attribute("Id");
                info.Type = (string)rel.Attribute("Type");
                info.Target = (string)rel.Attribute("Target");
                info.External = string.Equals((string)rel.Attribute("TargetMode"), "External", StringComparison.OrdinalIgnoreCase);
                if (!string.IsNullOrEmpty(info.Id)) map[info.Id] = info;
            }
            return map;
        }

        private static string GetRelsPath(string partPath)
        {
            if (string.IsNullOrEmpty(partPath)) return "_rels/.rels";
            int slash = partPath.LastIndexOf('/');
            if (slash < 0) return "_rels/" + partPath + ".rels";
            return partPath.Substring(0, slash) + "/_rels/" + partPath.Substring(slash + 1) + ".rels";
        }

        private static string ResolveTarget(string partPath, string target)
        {
            if (string.IsNullOrEmpty(target)) return "";
            if (target.StartsWith("/")) return NormalizePart(target);
            string dir = "";
            if (!string.IsNullOrEmpty(partPath))
            {
                int slash = partPath.LastIndexOf('/');
                if (slash >= 0) dir = partPath.Substring(0, slash);
            }
            return NormalizePart(dir + "/" + target);
        }

        private static string NormalizePart(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            string p = path.Replace('\\', '/');
            while (p.StartsWith("/")) p = p.Substring(1);
            string[] segments = p.Split(new char[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            List<string> parts = new List<string>();
            for (int i = 0; i < segments.Length; i++)
            {
                string s = segments[i];
                if (s == ".") continue;
                if (s == "..")
                {
                    if (parts.Count > 0) parts.RemoveAt(parts.Count - 1);
                    continue;
                }
                try { s = Uri.UnescapeDataString(s); }
                catch { }
                parts.Add(s);
            }
            return string.Join("/", parts.ToArray());
        }

        private static string FindTarget(Dictionary<string, RelInfo> rels, string basePart, string typeSuffix)
        {
            foreach (RelInfo rel in rels.Values)
            {
                if (rel.External || rel.Type == null) continue;
                if (!rel.Type.EndsWith(typeSuffix, StringComparison.OrdinalIgnoreCase)) continue;
                return NormalizePart(ResolveTarget(basePart, rel.Target));
            }
            return null;
        }

        private static XDocument ReadXml(ZipArchive zip, string partPath)
        {
            if (string.IsNullOrEmpty(partPath)) return null;
            ZipArchiveEntry entry = zip.GetEntry(partPath);
            if (entry == null) return null;
            try
            {
                using (Stream stream = entry.Open())
                {
                    return XDocument.Load(stream);
                }
            }
            catch
            {
                return null;
            }
        }

        private static string GetEntryText(ZipArchive zip, string partPath)
        {
            ZipArchiveEntry entry = zip.GetEntry(partPath);
            if (entry == null) return null;
            try
            {
                using (Stream stream = entry.Open())
                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8, true))
                {
                    return reader.ReadToEnd();
                }
            }
            catch
            {
                return null;
            }
        }

        private static byte[] GetEntryBytes(ZipArchive zip, string partPath)
        {
            ZipArchiveEntry entry = zip.GetEntry(partPath);
            if (entry == null) return null;
            try
            {
                using (Stream stream = entry.Open())
                using (MemoryStream ms = new MemoryStream())
                {
                    stream.CopyTo(ms);
                    return ms.ToArray();
                }
            }
            catch
            {
                return null;
            }
        }

        private static SlideModel ParseSlide(XDocument slideDoc, string slidePart,
            Dictionary<string, RelInfo> slideRels, LoadContext ctx, XElement fallbackData)
        {
            SlideModel slide = new SlideModel();
            slide.Background = ctx.GetSlideBackground(slideDoc, slidePart, slideRels);
            if (slideDoc.Root == null) return slide;
            XElement cSld = slideDoc.Root.Element(P + "cSld");
            if (cSld == null) return slide;
            XElement spTree = cSld.Element(P + "spTree");
            if (spTree == null) return slide;

            Dictionary<string, ElementModel> shapeById = new Dictionary<string, ElementModel>(StringComparer.Ordinal);
            foreach (XElement node in spTree.Elements())
            {
                try
                {
                    string shapeName = ReadShapeName(node);
                    if (!string.IsNullOrEmpty(shapeName) &&
                        shapeName.StartsWith(NativeEffectShapePrefix, StringComparison.Ordinal))
                    {
                        // Native PowerPoint/WPS special-effect particles are generated
                        // by the exporter and are not user slide elements.
                        continue;
                    }
                    ElementModel parsed = null;
                    if (node.Name == P + "sp")
                    {
                        parsed = ParseShape(node, slidePart, slideRels, ctx);
                    }
                    else if (node.Name == P + "pic")
                    {
                        parsed = ParsePicture(node, slidePart, slideRels, ctx);
                    }
                    else if (node.Name == P + "cxnSp")
                    {
                        parsed = ParseConnector(node, slideRels, ctx);
                    }
                    else if (node.Name == P + "grpSp")
                    {
                        ctx.SkippedGroups++;
                    }
                    else if (node.Name == P + "graphicFrame")
                    {
                        ctx.SkippedGraphics++;
                    }
                    if (parsed != null)
                    {
                        slide.Elements.Add(parsed);
                        string shapeId = ReadShapeId(node);
                        if (!string.IsNullOrEmpty(shapeId)) shapeById[shapeId] = parsed;
                    }
                }
                catch
                {
                    ctx.SkippedShapes++;
                }
            }
            ApplyNativeSlideTransition(slideDoc, slide);
            ApplyNativeMediaTimingFlags(slideDoc, slide, shapeById);
            List<AnimationModel> nativeAnimations = ParseNativeAnimations(slideDoc, slide, shapeById);
            bool hasNativeAnimatedObjects = nativeAnimations.Count > 0;
            if (hasNativeAnimatedObjects)
            {
                for (int i = 0; i < nativeAnimations.Count; i++) slide.Animations.Add(nativeAnimations[i]);
            }
            ApplyLightPPTExtras(slideDoc, slide, slidePart, shapeById, slideRels, ctx,
                !hasNativeAnimatedObjects, true, fallbackData);
            return slide;
        }

        private static string ReadShapeId(XElement node)
        {
            XElement nv = null;
            if (node.Name == P + "sp") nv = node.Element(P + "nvSpPr");
            else if (node.Name == P + "pic") nv = node.Element(P + "nvPicPr");
            else if (node.Name == P + "cxnSp") nv = node.Element(P + "nvCxnSpPr");
            if (nv == null) return null;
            XElement cNvPr = nv.Element(P + "cNvPr");
            if (cNvPr == null) return null;
            return (string)cNvPr.Attribute("id");
        }

        private static string ReadShapeName(XElement node)
        {
            XElement nv = null;
            if (node.Name == P + "sp") nv = node.Element(P + "nvSpPr");
            else if (node.Name == P + "pic") nv = node.Element(P + "nvPicPr");
            else if (node.Name == P + "cxnSp") nv = node.Element(P + "nvCxnSpPr");
            if (nv == null) return null;
            XElement cNvPr = nv.Element(P + "cNvPr");
            if (cNvPr == null) return null;
            return (string)cNvPr.Attribute("name");
        }

        private static void ApplyLightPPTExtras(XDocument slideDoc, SlideModel slide, string slidePart,
            Dictionary<string, ElementModel> shapeById, Dictionary<string, RelInfo> slideRels, LoadContext ctx,
            bool loadObjectAnimations, bool loadSpecialEffects, XElement fallbackData)
        {
            if (slideDoc == null || slideDoc.Root == null || slide == null) return;
            XElement extLst = slideDoc.Root.Element(P + "extLst");
            XElement data = extLst == null ? null : extLst.Descendants(Lppt + "slideData").FirstOrDefault();
            if (data == null) data = fallbackData;
            if (data == null) return;

            foreach (XElement an in data.Elements(Lppt + "anim"))
            {
                AnimationEffect effect;
                if (!TryParseAnimationEffect((string)an.Attribute("effect"), out effect)) continue;
                AnimationTrigger trigger = AnimationTrigger.OnClick;
                string triggerText = (string)an.Attribute("trigger");
                if (string.Equals(triggerText, "Auto", StringComparison.OrdinalIgnoreCase)) trigger = AnimationTrigger.Auto;
                else if (string.Equals(triggerText, "WithPrevious", StringComparison.OrdinalIgnoreCase)) trigger = AnimationTrigger.WithPrevious;
                int duration = 600;
                int.TryParse((string)an.Attribute("duration"), NumberStyles.Integer, CultureInfo.InvariantCulture, out duration);
                duration = Math.Max(1, Math.Min(60000, duration));
                string targetText = (string)an.Attribute("target");
                string targetId = null;
                if (AnimationModel.IsSpecialEffect(effect))
                {
                    if (!loadSpecialEffects) continue;
                    targetId = null;
                }
                else
                {
                    if (!loadObjectAnimations) continue;
                    if (string.IsNullOrEmpty(targetText)) continue;
                    ElementModel target;
                    if (!shapeById.TryGetValue(targetText, out target)) continue;
                    targetId = target.Id;
                }
                AnimationModel model = new AnimationModel();
                model.TargetElementId = targetId;
                model.Effect = effect;
                model.Trigger = trigger;
                model.DurationMs = duration;
                if (effect == AnimationEffect.MotionPath)
                {
                    model.MotionPath = (string)an.Attribute("path") ?? "";
                    model.MotionPathEditMode = (string)an.Attribute("pathMode") ?? "relative";
                    model.MotionPathOrigin = (string)an.Attribute("pathOrigin") ?? "layout";
                    int presetId;
                    if (int.TryParse((string)an.Attribute("pathPreset"), NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out presetId) && presetId > 0)
                        model.MotionPathPresetId = presetId;
                    int presetSubtype;
                    int.TryParse((string)an.Attribute("pathSubtype"), NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out presetSubtype);
                    model.MotionPathPresetSubtype = presetSubtype;
                }
                slide.Animations.Add(model);
            }

            foreach (XElement chartNode in data.Elements(Lppt + "chart"))
            {
                string shapeId = (string)chartNode.Attribute("shape");
                ElementModel e;
                if (string.IsNullOrEmpty(shapeId) || !shapeById.TryGetValue(shapeId, out e)) continue;
                ChartKind kind;
                if (!TryParseChartKind((string)chartNode.Attribute("type"), out kind)) kind = ChartKind.Column;
                e.Kind = ElementKind.Chart;
                e.ChartType = kind;
                e.ChartTitle = (string)chartNode.Attribute("title") ?? "";
                e.ChartCategories = new List<string>();
                e.ChartSeries = new List<ChartSeries>();
                foreach (XElement cat in chartNode.Elements(Lppt + "cat")) e.ChartCategories.Add(cat.Value ?? "");
                foreach (XElement seriesNode in chartNode.Elements(Lppt + "series"))
                {
                    ChartSeries series = new ChartSeries();
                    series.Name = (string)seriesNode.Attribute("name") ?? "";
                    foreach (XElement v in seriesNode.Elements(Lppt + "v"))
                    {
                        double value;
                        if (!double.TryParse(v.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
                            !double.TryParse(v.Value, NumberStyles.Float, CultureInfo.CurrentCulture, out value))
                            value = 0;
                        series.Values.Add(value);
                    }
                    e.ChartSeries.Add(series);
                }
                e.ImageData = null;
                e.ImageExt = "png";
                e.StrokeWidth = 0;
                e.Fill = "";
                e.Text = "";
            }

            foreach (XElement mediaNode in data.Elements(Lppt + "media"))
            {
                string shapeId = (string)mediaNode.Attribute("shape");
                ElementModel e;
                if (string.IsNullOrEmpty(shapeId) || !shapeById.TryGetValue(shapeId, out e)) continue;
                string relId = (string)mediaNode.Attribute("rel");
                RelInfo rel;
                if (string.IsNullOrEmpty(relId) || !slideRels.TryGetValue(relId, out rel) || rel.External) continue;
                string mediaPart = NormalizePart(ResolveTarget(slidePart, rel.Target));
                byte[] bytes = GetEntryBytes(ctx.Zip, mediaPart);
                if (bytes == null || bytes.Length == 0)
                {
                    ctx.SkippedImages++;
                    continue;
                }
                string kindText = (string)mediaNode.Attribute("kind");
                string extAttr = (string)mediaNode.Attribute("ext");
                string ext = MediaUtil.NormalizeExt(extAttr);
                if (ext == null) ext = MediaUtil.NormalizeExt(Path.GetExtension(mediaPart));
                ElementKind kind = ElementKind.Video;
                if (string.Equals(kindText, "Audio", StringComparison.OrdinalIgnoreCase) || MediaUtil.IsAudioExtension(ext))
                    kind = ElementKind.Audio;
                e.Kind = kind;
                e.MediaData = bytes;
                e.MediaExt = ext ?? "bin";
                e.MediaName = (string)mediaNode.Attribute("name") ?? "";
                e.AutoPlay = (string)mediaNode.Attribute("autoplay") == "1";
                e.Loop = (string)mediaNode.Attribute("loop") == "1";
                e.StrokeWidth = 0;
                e.Fill = "";
                e.Text = "";
            }
        }

        private static bool TryParseAnimationEffect(string text, out AnimationEffect effect)
        {
            effect = AnimationEffect.FadeIn;
            if (string.IsNullOrEmpty(text)) return false;
            try
            {
                effect = (AnimationEffect)Enum.Parse(typeof(AnimationEffect), text, true);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool TryParseChartKind(string text, out ChartKind kind)
        {
            kind = ChartKind.Column;
            if (string.IsNullOrEmpty(text)) return false;
            try
            {
                kind = (ChartKind)Enum.Parse(typeof(ChartKind), text, true);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static ElementModel ParseShape(XElement node, string slidePart,
            Dictionary<string, RelInfo> slideRels, LoadContext ctx)
        {
            XElement nvSpPr = node.Element(P + "nvSpPr");
            XElement cNvSpPr = nvSpPr == null ? null : nvSpPr.Element(P + "cNvSpPr");
            XElement nvPr = nvSpPr == null ? null : nvSpPr.Element(P + "nvPr");
            XElement ph = nvPr == null ? null : nvPr.Element(P + "ph");
            string phType = ph == null ? null : (string)ph.Attribute("type");
            string phIdx = ph == null ? null : (string)ph.Attribute("idx");
            bool txBox = cNvSpPr != null && (string)cNvSpPr.Attribute("txBox") == "1";

            XElement spPr = node.Element(P + "spPr");
            XElement xfrm = spPr == null ? null : spPr.Element(A + "xfrm");
            double x, y, w, h;
            bool flipH, flipV;
            bool hasXfrm = TryReadXfrm(xfrm, out x, out y, out w, out h, out flipH, out flipV);
            if (!hasXfrm && ph != null)
            {
                // Placeholders frequently inherit their position and size from
                // the slide layout or even the slide master.
                XElement inherited = ctx.ResolvePlaceholderXfrm(slidePart, slideRels, phType, phIdx);
                if (inherited != null)
                {
                    hasXfrm = TryReadXfrm(inherited, out x, out y, out w, out h, out flipH, out flipV);
                }
            }
            if (!hasXfrm) return null;

            XElement style = node.Element(P + "style");
            string fill;
            TryParseFill(spPr, style, ctx.Theme, out fill);
            double lineWidth;
            string lineColor;
            ParseLine(spPr, style, ctx.Theme, out lineWidth, out lineColor);

            TextInfo ti = ParseText(node.Element(P + "txBody"), phType, ctx.Theme);
            bool hasText = !string.IsNullOrEmpty(ti.Text);

            string prst = null;
            XElement prstGeom = spPr == null ? null : spPr.Element(A + "prstGeom");
            if (prstGeom != null) prst = (string)prstGeom.Attribute("prst");

            ElementKind kind;
            if (txBox)
            {
                kind = ElementKind.Text;
            }
            else if (prst == "line")
            {
                kind = ElementKind.Line;
            }
            else if (prst == "rect" || prst == null)
            {
                if (ph != null && string.IsNullOrEmpty(fill) && lineWidth <= 0 && hasText)
                    kind = ElementKind.Text;
                else if (prst == null && !hasText)
                    return null;
                else
                    kind = ElementKind.Rect;
            }
            else if (prst == "roundRect") kind = ElementKind.RoundedRect;
            else if (prst == "ellipse") kind = ElementKind.Ellipse;
            else if (prst == "triangle" || prst == "rtTriangle") kind = ElementKind.Triangle;
            else
            {
                ctx.SkippedShapes++;
                return null;
            }

            bool visiblePaint = !string.IsNullOrEmpty(fill) || lineWidth > 0;
            if (kind == ElementKind.Line)
            {
                if (lineWidth <= 0) lineWidth = 1.25;
                if (string.IsNullOrEmpty(lineColor)) lineColor = "#334155";
                // Keep a tiny non-zero editing bounding box for perfectly
                // horizontal or vertical lines.
                w = Math.Max(2, w);
                h = Math.Max(2, h);
            }
            else if (w <= 0 || h <= 0)
            {
                return null;
            }
            else if (!hasText && !visiblePaint)
            {
                // Empty placeholders and invisible helper shapes are not useful in
                // the lightweight editor.
                return null;
            }

            ElementModel e = new ElementModel();
            e.Kind = kind;
            e.X = x;
            e.Y = y;
            e.W = w;
            e.H = h;
            e.FlipH = flipH;
            e.FlipV = flipV;
            e.PadLeft = ti.PadLeft;
            e.PadRight = ti.PadRight;
            e.PadTop = ti.PadTop;
            e.PadBottom = ti.PadBottom;

            if (kind == ElementKind.Text)
            {
                e.Fill = string.IsNullOrEmpty(fill) ? "" : fill;
                e.Stroke = lineWidth > 0 ? lineColor : "#334155";
                e.StrokeWidth = lineWidth > 0 ? lineWidth : 0;
            }
            else if (kind == ElementKind.Line)
            {
                e.Fill = "";
                e.Stroke = string.IsNullOrEmpty(lineColor) ? "#334155" : lineColor;
                e.StrokeWidth = lineWidth;
            }
            else
            {
                e.Fill = string.IsNullOrEmpty(fill) ? "" : fill;
                e.Stroke = lineColor;
                e.StrokeWidth = lineWidth;
            }

            e.Text = ti.Text;
            e.FontFamily = ti.FontFamily;
            e.FontSize = ti.FontSize;
            e.Bold = ti.Bold;
            e.Italic = ti.Italic;
            e.Underline = ti.Underline;
            e.TextColor = ti.Color;
            e.HAlign = ti.HAlign;
            e.VAlign = ti.VAlign;
            return e;
        }

        private static ElementModel ParseConnector(XElement node, Dictionary<string, RelInfo> slideRels, LoadContext ctx)
        {
            XElement spPr = node.Element(P + "spPr");
            XElement xfrm = spPr == null ? null : spPr.Element(A + "xfrm");
            double x, y, w, h;
            bool flipH, flipV;
            if (!TryReadXfrm(xfrm, out x, out y, out w, out h, out flipH, out flipV)) return null;
            XElement style = node.Element(P + "style");
            double lineWidth;
            string lineColor;
            ParseLine(spPr, style, ctx.Theme, out lineWidth, out lineColor);
            if (lineWidth <= 0) lineWidth = 1.25;
            if (lineColor == null) lineColor = "#334155";

            ElementModel e = new ElementModel();
            e.Kind = ElementKind.Line;
            e.X = x;
            e.Y = y;
            e.W = Math.Max(2, w);
            e.H = Math.Max(2, h);
            e.Fill = "";
            e.Stroke = lineColor;
            e.StrokeWidth = lineWidth;
            e.FlipH = flipH;
            e.FlipV = flipV;
            return e;
        }

        private static ElementModel ParsePicture(XElement node, string slidePart,
            Dictionary<string, RelInfo> slideRels, LoadContext ctx)
        {
            ElementModel nativeMedia = TryParseNativeMediaPicture(node, slidePart, slideRels, ctx);
            if (nativeMedia != null) return nativeMedia;

            XElement spPr = node.Element(P + "spPr");
            XElement xfrm = spPr == null ? null : spPr.Element(A + "xfrm");
            double x, y, w, h;
            bool flipH, flipV;
            if (!TryReadXfrm(xfrm, out x, out y, out w, out h, out flipH, out flipV)) return null;
            if (w <= 0 || h <= 0) return null;
            XElement blipFill = node.Element(P + "blipFill");
            XElement blip = blipFill == null ? null : blipFill.Element(A + "blip");
            string rid = blip == null ? null : (string)blip.Attribute(R + "embed");
            RelInfo rel;
            if (rid == null || !slideRels.TryGetValue(rid, out rel) || rel.External) return null;
            string mediaPart = NormalizePart(ResolveTarget(slidePart, rel.Target));
            byte[] bytes = GetEntryBytes(ctx.Zip, mediaPart);
            byte[] normalized;
            string ext;
            int iw, ih;
            if (!ImageUtil.TryNormalize(bytes, out normalized, out ext, out iw, out ih))
            {
                ctx.SkippedImages++;
                return null;
            }

            ElementModel e = new ElementModel();
            e.Kind = ElementKind.Image;
            e.X = x;
            e.Y = y;
            e.W = w;
            e.H = h;
            e.Fill = "";
            e.StrokeWidth = 0;
            e.ImageData = normalized;
            e.ImageExt = ext;
            return e;
        }

        private static bool TryReadXfrm(XElement xfrm, out double x, out double y, out double w, out double h,
            out bool flipH, out bool flipV)
        {
            x = y = w = h = 0;
            flipH = flipV = false;
            if (xfrm == null) return false;
            XElement off = xfrm.Element(A + "off");
            XElement ext = xfrm.Element(A + "ext");
            if (off == null || ext == null) return false;
            double ox = ReadDoubleAttr(off, "x", double.NaN);
            double oy = ReadDoubleAttr(off, "y", double.NaN);
            double cx = ReadDoubleAttr(ext, "cx", double.NaN);
            double cy = ReadDoubleAttr(ext, "cy", double.NaN);
            if (double.IsNaN(ox) || double.IsNaN(oy) || double.IsNaN(cx) || double.IsNaN(cy)) return false;
            if (cx < 0 || cy < 0) return false;
            if (cx == 0 && cy == 0) return false;
            x = ox / 12700.0;
            y = oy / 12700.0;
            w = cx / 12700.0;
            h = cy / 12700.0;
            flipH = (string)xfrm.Attribute("flipH") == "1" || (string)xfrm.Attribute("flipH") == "true";
            flipV = (string)xfrm.Attribute("flipV") == "1" || (string)xfrm.Attribute("flipV") == "true";
            return true;
        }

        private static TextInfo ParseText(XElement txBody, string phType, ThemeInfo theme)
        {
            TextInfo info = new TextInfo();
            if (txBody == null) return info;

            XElement bodyPr = txBody.Element(A + "bodyPr");
            if (bodyPr != null)
            {
                double l, t, r, b;
                if (TryReadInset(bodyPr, "lIns", out l)) info.PadLeft = l;
                if (TryReadInset(bodyPr, "rIns", out r)) info.PadRight = r;
                if (TryReadInset(bodyPr, "tIns", out t)) info.PadTop = t;
                if (TryReadInset(bodyPr, "bIns", out b)) info.PadBottom = b;
                string anchor = (string)bodyPr.Attribute("anchor");
                if (anchor == "ctr") info.VAlign = VAlign.Middle;
                else if (anchor == "b") info.VAlign = VAlign.Bottom;
                else if (anchor == "t") info.VAlign = VAlign.Top;
            }

            bool isTitle = phType == "title" || phType == "ctrTitle";
            bool isCenterTitle = phType == "ctrTitle" || phType == "subTitle";
            if (bodyPr == null || bodyPr.Attribute("anchor") == null)
            {
                info.VAlign = (isTitle || phType == "subTitle") ? VAlign.Middle : VAlign.Top;
            }

            XElement lstStyle = txBody.Element(A + "lstStyle");
            XElement lstDefRPr = null;
            if (lstStyle != null)
            {
                XElement lvl1 = lstStyle.Element(A + "lvl1pPr");
                if (lvl1 != null) lstDefRPr = lvl1.Element(A + "defRPr");
            }

            List<string> lines = new List<string>();
            XElement firstRunRPr = null;
            XElement firstParaDefRPr = null;
            XElement firstEndParaRPr = null;
            string firstAlgn = null;
            bool firstParagraph = true;
            foreach (XElement para in txBody.Elements(A + "p"))
            {
                XElement pPr = para.Element(A + "pPr");
                if (firstParagraph)
                {
                    firstAlgn = pPr == null ? null : (string)pPr.Attribute("algn");
                    firstParaDefRPr = pPr == null ? null : pPr.Element(A + "defRPr");
                }

                StringBuilder line = new StringBuilder();
                XElement endParaRPr = para.Element(A + "endParaRPr");
                if (firstEndParaRPr == null && endParaRPr != null) firstEndParaRPr = endParaRPr;
                foreach (XElement child in para.Elements())
                {
                    if (child.Name == A + "r" || child.Name == A + "fld")
                    {
                        XElement tEl = child.Element(A + "t");
                        string value = tEl == null ? "" : tEl.Value;
                        if (!string.IsNullOrEmpty(value))
                        {
                            line.Append(value);
                            if (firstRunRPr == null) firstRunRPr = child.Element(A + "rPr");
                        }
                    }
                    else if (child.Name == A + "br")
                    {
                        line.Append("\n");
                    }
                }
                lines.Add(line.ToString());
                firstParagraph = false;
            }

            info.Text = string.Join("\n", lines.ToArray());

            if (firstAlgn == "ctr") info.HAlign = HAlign.Center;
            else if (firstAlgn == "r") info.HAlign = HAlign.Right;
            else if (firstAlgn == "l" || firstAlgn == "just" || firstAlgn == "dist") info.HAlign = HAlign.Left;
            else info.HAlign = isCenterTitle ? HAlign.Center : HAlign.Left;

            List<XElement> sources = new List<XElement>();
            if (firstRunRPr != null) sources.Add(firstRunRPr);
            if (firstParaDefRPr != null) sources.Add(firstParaDefRPr);
            if (lstDefRPr != null) sources.Add(lstDefRPr);
            if (firstEndParaRPr != null) sources.Add(firstEndParaRPr);

            double size = DefaultPlaceholderFontSize(phType);
            foreach (XElement src in sources)
            {
                string sz = (string)src.Attribute("sz");
                if (!string.IsNullOrEmpty(sz))
                {
                    double parsed = ParseDouble(sz, 0);
                    if (parsed > 0) { size = parsed / 100.0; break; }
                }
            }
            info.FontSize = Math.Max(4, Math.Min(400, size));

            foreach (XElement src in sources)
            {
                string b = (string)src.Attribute("b");
                if (b != null) { info.Bold = IsOn(b); break; }
            }
            foreach (XElement src in sources)
            {
                string it = (string)src.Attribute("i");
                if (it != null) { info.Italic = IsOn(it); break; }
            }
            foreach (XElement src in sources)
            {
                string u = (string)src.Attribute("u");
                if (u != null) { info.Underline = !string.Equals(u, "none", StringComparison.OrdinalIgnoreCase); break; }
            }

            foreach (XElement src in sources)
            {
                string color = ReadTextColor(src, theme);
                if (color != null) { info.Color = color; break; }
            }

            string latinRaw = null;
            string eaRaw = null;
            foreach (XElement src in sources)
            {
                if (latinRaw == null)
                {
                    XElement latin = src.Element(A + "latin");
                    if (latin != null) latinRaw = (string)latin.Attribute("typeface");
                }
                if (eaRaw == null)
                {
                    XElement ea = src.Element(A + "ea");
                    if (ea != null) eaRaw = (string)ea.Attribute("typeface");
                }
                if (!string.IsNullOrEmpty(latinRaw) && !string.IsNullOrEmpty(eaRaw)) break;
            }

            bool hasCjk = ContainsCjk(info.Text);
            string chosen;
            if (hasCjk)
            {
                if (!string.IsNullOrEmpty(eaRaw)) chosen = theme.ResolveFontRef(eaRaw, isTitle);
                else if (!string.IsNullOrEmpty(latinRaw) && !latinRaw.StartsWith("+")) chosen = latinRaw;
                else chosen = theme.GetFont(isTitle, true);
            }
            else
            {
                if (!string.IsNullOrEmpty(latinRaw)) chosen = theme.ResolveFontRef(latinRaw, isTitle);
                else if (!string.IsNullOrEmpty(eaRaw)) chosen = theme.ResolveFontRef(eaRaw, isTitle);
                else chosen = theme.GetFont(isTitle, false);
            }
            if (string.IsNullOrEmpty(chosen)) chosen = theme.GetFont(isTitle, hasCjk);
            info.FontFamily = chosen;
            return info;
        }

        private static string ReadTextColor(XElement rPr, ThemeInfo theme)
        {
            XElement fill = rPr.Element(A + "solidFill");
            if (fill == null) return null;
            return ResolveColorElement(fill, theme);
        }

        private static bool TryReadInset(XElement bodyPr, string attr, out double points)
        {
            string v = (string)bodyPr.Attribute(attr);
            if (string.IsNullOrEmpty(v)) { points = 0; return false; }
            double emu = ParseDouble(v, 0);
            points = emu / 12700.0;
            return true;
        }

        private static double DefaultPlaceholderFontSize(string phType)
        {
            if (phType == "ctrTitle") return 44;
            if (phType == "title") return 40;
            if (phType == "subTitle") return 28;
            if (phType == "body") return 24;
            return 18;
        }

        private static bool ContainsCjk(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if ((c >= 0x2E80 && c <= 0x9FFF) || (c >= 0xF900 && c <= 0xFAFF) ||
                    (c >= 0x3000 && c <= 0x303F) || (c >= 0xFF00 && c <= 0xFFEF))
                    return true;
            }
            return false;
        }

        private static void TryParseFill(XElement spPr, XElement style, ThemeInfo theme, out string fill)
        {
            fill = null;
            if (spPr != null)
            {
                foreach (XElement child in spPr.Elements())
                {
                    string name = child.Name.LocalName;
                    if (name == "noFill" || name == "blipFill")
                    {
                        fill = null;
                        return;
                    }
                    if (name == "solidFill")
                    {
                        fill = ResolveColorElement(child, theme);
                        return;
                    }
                    if (name == "gradFill")
                    {
                        fill = ResolveFirstGradientColor(child, theme);
                        return;
                    }
                    if (name == "pattFill")
                    {
                        XElement fg = child.Element(A + "fgClr");
                        fill = fg == null ? null : ResolveColorElement(fg, theme);
                        return;
                    }
                }
            }

            XElement fillRef = style == null ? null : style.Element(A + "fillRef");
            if (fillRef != null)
            {
                int idx = (int)ParseDouble((string)fillRef.Attribute("idx"), 0);
                if (idx <= 0) { fill = null; return; }
                fill = ResolveColorElement(fillRef, theme);
                if (fill == null) fill = theme.GetSchemeColor("accent1");
                return;
            }
            fill = null;
        }

        private static string ResolveFirstGradientColor(XElement gradFill, ThemeInfo theme)
        {
            XElement gsLst = gradFill.Element(A + "gsLst");
            if (gsLst == null) return null;
            XElement first = gsLst.Element(A + "gs");
            if (first == null) return null;
            return ResolveColorElement(first, theme);
        }

        private static void ParseLine(XElement spPr, XElement style, ThemeInfo theme, out double width, out string color)
        {
            width = 0;
            color = "#334155";
            XElement ln = spPr == null ? null : spPr.Element(A + "ln");
            XElement lnRef = style == null ? null : style.Element(A + "lnRef");
            if (ln != null)
            {
                string wAttr = (string)ln.Attribute("w");
                if (!string.IsNullOrEmpty(wAttr)) width = ParseDouble(wAttr, 9525) / 12700.0;
                else width = 0.75;
                if (ln.Element(A + "noFill") != null)
                {
                    width = 0;
                    return;
                }
                string c = null;
                XElement lnFill = ln.Element(A + "solidFill");
                if (lnFill != null) c = ResolveColorElement(lnFill, theme);
                if (c == null && lnRef != null) c = ResolveColorElement(lnRef, theme);
                color = c ?? "#000000";
                if (width < 0) width = 0;
                return;
            }

            if (lnRef != null)
            {
                int idx = (int)ParseDouble((string)lnRef.Attribute("idx"), 0);
                if (idx > 0)
                {
                    width = 1.0;
                    string c = ResolveColorElement(lnRef, theme);
                    color = c ?? theme.GetSchemeColor("accent1") ?? "#334155";
                }
            }
        }

        private static string ResolveColorElement(XElement container, ThemeInfo theme)
        {
            if (container == null) return null;
            foreach (XElement child in container.Elements())
            {
                string n = child.Name.LocalName;
                if (n == "srgbClr" || n == "schemeClr" || n == "sysClr" || n == "prstClr" ||
                    n == "scrgbClr" || n == "hslClr")
                {
                    return ResolveColorNode(child, theme);
                }
            }
            return null;
        }

        private static string ResolveColorNode(XElement node, ThemeInfo theme)
        {
            string name = node.Name.LocalName;
            string hex = null;
            if (name == "srgbClr")
            {
                hex = ColorUtil.Normalize((string)node.Attribute("val"));
            }
            else if (name == "schemeClr")
            {
                string val = (string)node.Attribute("val");
                if (val == "phClr") return null;
                hex = theme.GetSchemeColor(val);
            }
            else if (name == "sysClr")
            {
                hex = ColorUtil.Normalize((string)node.Attribute("lastClr"));
                if (hex == "") hex = ((string)node.Attribute("val")) == "windowText" ? "#000000" : "#FFFFFF";
            }
            else if (name == "prstClr")
            {
                hex = PresetColor((string)node.Attribute("val"));
            }
            else if (name == "scrgbClr")
            {
                hex = null;
            }
            else if (name == "hslClr")
            {
                hex = null;
            }
            if (hex == null || hex == "") return null;

            // Apply tint / shade / luminance modifiers in document order.
            double r = Convert.ToInt32(hex.Substring(1, 2), 16) / 255.0;
            double g = Convert.ToInt32(hex.Substring(3, 2), 16) / 255.0;
            double b = Convert.ToInt32(hex.Substring(5, 2), 16) / 255.0;
            foreach (XElement mod in node.Elements())
            {
                string mn = mod.Name.LocalName;
                double v = ParseDouble((string)mod.Attribute("val"), 100000);
                if (mn == "tint")
                {
                    double f = Math.Max(0, Math.Min(1, v / 100000.0));
                    r = r + (1 - r) * (1 - f);
                    g = g + (1 - g) * (1 - f);
                    b = b + (1 - b) * (1 - f);
                }
                else if (mn == "shade")
                {
                    double f = Math.Max(0, Math.Min(1, v / 100000.0));
                    r *= f; g *= f; b *= f;
                }
                else if (mn == "lumMod" || mn == "lumOff")
                {
                    double[] hsl = RgbToHsl(r, g, b);
                    if (mn == "lumMod") hsl[2] = Math.Max(0, Math.Min(1, hsl[2] * v / 100000.0));
                    else hsl[2] = Math.Max(0, Math.Min(1, hsl[2] + v / 100000.0));
                    double[] rgb = HslToRgb(hsl[0], hsl[1], hsl[2]);
                    r = rgb[0]; g = rgb[1]; b = rgb[2];
                }
            }
            return "#" + ToHex(Clamp(r)) + ToHex(Clamp(g)) + ToHex(Clamp(b));
        }

        private static double Clamp(double v)
        {
            if (v < 0) return 0;
            if (v > 1) return 1;
            return v;
        }

        private static string ToHex(double v)
        {
            int n = (int)Math.Round(Clamp(v) * 255.0);
            return n.ToString("X2", CultureInfo.InvariantCulture);
        }

        private static double[] RgbToHsl(double r, double g, double b)
        {
            double max = Math.Max(r, Math.Max(g, b));
            double min = Math.Min(r, Math.Min(g, b));
            double h = 0, s = 0;
            double l = (max + min) / 2.0;
            if (max != min)
            {
                double d = max - min;
                s = l > 0.5 ? d / (2.0 - max - min) : d / (max + min);
                if (max == r) h = (g - b) / d + (g < b ? 6 : 0);
                else if (max == g) h = (b - r) / d + 2;
                else h = (r - g) / d + 4;
                h /= 6.0;
            }
            return new double[] { h, s, l };
        }

        private static double[] HslToRgb(double h, double s, double l)
        {
            if (s == 0)
            {
                double v = l;
                return new double[] { v, v, v };
            }
            double q = l < 0.5 ? l * (1 + s) : l + s - l * s;
            double p = 2 * l - q;
            return new double[] { HueToRgb(p, q, h + 1.0 / 3.0), HueToRgb(p, q, h), HueToRgb(p, q, h - 1.0 / 3.0) };
        }

        private static double HueToRgb(double p, double q, double t)
        {
            if (t < 0) t += 1;
            if (t > 1) t -= 1;
            if (t < 1.0 / 6.0) return p + (q - p) * 6 * t;
            if (t < 0.5) return q;
            if (t < 2.0 / 3.0) return p + (q - p) * (2.0 / 3.0 - t) * 6;
            return p;
        }

        private static string PresetColor(string name)
        {
            if (name == null) return null;
            switch (name.ToLowerInvariant())
            {
                case "black": return "#000000";
                case "white": return "#FFFFFF";
                case "red": return "#FF0000";
                case "green": return "#008000";
                case "blue": return "#0000FF";
                case "yellow": return "#FFFF00";
                case "gray":
                case "grey": return "#808080";
                case "orange": return "#FFA500";
                case "purple": return "#800080";
                case "pink": return "#FFC0CB";
                case "cyan": return "#00FFFF";
                case "magenta": return "#FF00FF";
                case "brown": return "#A52A2A";
                case "navy": return "#000080";
                case "teal": return "#008080";
                case "lime": return "#00FF00";
                case "maroon": return "#800000";
                case "olive": return "#808000";
                case "silver": return "#C0C0C0";
                case "gold": return "#FFD700";
                case "darkblue": return "#00008B";
                case "darkred": return "#8B0000";
                case "darkgreen": return "#006400";
                case "lightgray":
                case "lightgrey": return "#D3D3D3";
                default: return null;
            }
        }

        private static string ParseBackground(XDocument doc, ThemeInfo theme)
        {
            if (doc == null || doc.Root == null) return null;
            XElement cSld = doc.Root.Element(P + "cSld");
            if (cSld == null) return null;
            XElement bg = cSld.Element(P + "bg");
            if (bg == null) return null;
            XElement bgPr = bg.Element(P + "bgPr");
            if (bgPr != null)
            {
                foreach (XElement child in bgPr.Elements())
                {
                    string n = child.Name.LocalName;
                    if (n == "solidFill")
                    {
                        string c = ResolveColorElement(child, theme);
                        return c ?? "#FFFFFF";
                    }
                    if (n == "gradFill")
                    {
                        string c = ResolveFirstGradientColor(child, theme);
                        return c ?? "#FFFFFF";
                    }
                    if (n == "pattFill")
                    {
                        XElement fg = child.Element(A + "fgClr");
                        string c = fg == null ? null : ResolveColorElement(fg, theme);
                        return c ?? "#FFFFFF";
                    }
                    if (n == "noFill" || n == "blipFill") return "#FFFFFF";
                }
            }
            XElement bgRef = bg.Element(P + "bgRef");
            if (bgRef != null)
            {
                string c = ResolveColorElement(bgRef, theme);
                return c ?? theme.GetSchemeColor("bg1") ?? "#FFFFFF";
            }
            return "#FFFFFF";
        }

        private static bool IsOn(string value)
        {
            if (string.IsNullOrEmpty(value)) return false;
            return value == "1" || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
        }

        private static double ReadDoubleAttr(XElement el, string name, double fallback)
        {
            string v = (string)el.Attribute(name);
            if (string.IsNullOrEmpty(v)) return fallback;
            return ParseDouble(v, fallback);
        }

        private static double ParseDouble(string value, double fallback)
        {
            if (string.IsNullOrEmpty(value)) return fallback;
            double d;
            if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
            return fallback;
        }

        // ------------------------------------------------------------------
        // Saving
        // ------------------------------------------------------------------

        private class MediaItem
        {
            public string Name;
            public string Ext;
            public byte[] Data;
        }

        private class SlidePlan
        {
            public SlideModel Slide;
            public List<string> ImageNames = new List<string>();
            public Dictionary<string, string> ElementMediaName = new Dictionary<string, string>();
            public Dictionary<string, string> MediaRelIdByName = new Dictionary<string, string>();
            public Dictionary<string, string> ElementRelId = new Dictionary<string, string>();
            public List<string> RawMediaNames = new List<string>();
            public Dictionary<string, string> ElementRawMediaName = new Dictionary<string, string>();
            public Dictionary<string, string> ElementRawRelId = new Dictionary<string, string>();
            public Dictionary<string, string> RawRelIdByName = new Dictionary<string, string>();
            public Dictionary<string, string> ElementRawEmbedRelId = new Dictionary<string, string>();
            public Dictionary<string, string> RawEmbedRelIdByName = new Dictionary<string, string>();
            public Dictionary<string, string> RawRelTypeByName = new Dictionary<string, string>();
            public double PageWidth = 960;
            public double PageHeight = 540;
        }

        private static void WritePackage(ZipArchive zip, PresentationModel pres)
        {
            List<MediaItem> images = new List<MediaItem>();
            List<MediaItem> rawMedia = new List<MediaItem>();
            List<SlidePlan> plans = CollectMedia(pres, images, rawMedia);

            List<string> slideXmls = new List<string>();
            for (int i = 0; i < plans.Count; i++) slideXmls.Add(BuildSlideXml(plans[i]));
            string customXmlStore = BuildLightPptCustomXmlStore(slideXmls);
            bool hasCustomXml = !string.IsNullOrEmpty(customXmlStore);

            StringBuilder ct = new StringBuilder();
            ct.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            ct.Append("<Types xmlns=\"").Append(CtNs.NamespaceName).Append("\">");
            ct.Append("<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>");
            ct.Append("<Default Extension=\"xml\" ContentType=\"application/xml\"/>");
            ct.Append("<Default Extension=\"png\" ContentType=\"image/png\"/>");
            ct.Append("<Default Extension=\"jpg\" ContentType=\"image/jpeg\"/>");
            ct.Append("<Default Extension=\"jpeg\" ContentType=\"image/jpeg\"/>");
            ct.Append("<Default Extension=\"gif\" ContentType=\"image/gif\"/>");
            ct.Append("<Default Extension=\"bmp\" ContentType=\"image/bmp\"/>");
            ct.Append("<Default Extension=\"mp4\" ContentType=\"video/mp4\"/>");
            ct.Append("<Default Extension=\"m4v\" ContentType=\"video/mp4\"/>");
            ct.Append("<Default Extension=\"wmv\" ContentType=\"video/x-ms-wmv\"/>");
            ct.Append("<Default Extension=\"avi\" ContentType=\"video/x-msvideo\"/>");
            ct.Append("<Default Extension=\"mov\" ContentType=\"video/quicktime\"/>");
            ct.Append("<Default Extension=\"mp3\" ContentType=\"audio/mpeg\"/>");
            ct.Append("<Default Extension=\"wav\" ContentType=\"audio/wav\"/>");
            ct.Append("<Default Extension=\"wma\" ContentType=\"audio/x-ms-wma\"/>");
            ct.Append("<Default Extension=\"m4a\" ContentType=\"audio/mp4\"/>");
            ct.Append("<Default Extension=\"aac\" ContentType=\"audio/aac\"/>");
            ct.Append("<Default Extension=\"bin\" ContentType=\"application/octet-stream\"/>");
            ct.Append("<Override PartName=\"/ppt/presentation.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml\"/>");
            ct.Append("<Override PartName=\"/ppt/slideMasters/slideMaster1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.slideMaster+xml\"/>");
            ct.Append("<Override PartName=\"/ppt/slideLayouts/slideLayout1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.slideLayout+xml\"/>");
            ct.Append("<Override PartName=\"/ppt/theme/theme1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.theme+xml\"/>");
            ct.Append("<Override PartName=\"/ppt/presProps.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.presProps+xml\"/>");
            ct.Append("<Override PartName=\"/ppt/viewProps.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.viewProps+xml\"/>");
            ct.Append("<Override PartName=\"/ppt/tableStyles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.tableStyles+xml\"/>");
            for (int i = 0; i < plans.Count; i++)
            {
                ct.Append(string.Format(CultureInfo.InvariantCulture,
                    "<Override PartName=\"/ppt/slides/slide{0}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.slide+xml\"/>", i + 1));
            }
            ct.Append("<Override PartName=\"/docProps/core.xml\" ContentType=\"application/vnd.openxmlformats-package.core-properties+xml\"/>");
            ct.Append("<Override PartName=\"/docProps/app.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.extended-properties+xml\"/>");
            if (hasCustomXml)
            {
                ct.Append("<Override PartName=\"/customXml/lightppt1.xml\" ContentType=\"application/xml\"/>");
                ct.Append("<Override PartName=\"/customXml/itemProps1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.customXmlProperties+xml\"/>");
            }
            ct.Append("</Types>");
            AddXml(zip, "[Content_Types].xml", ct.ToString());

            AddXml(zip, "_rels/.rels",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<Relationships xmlns=\"" + RelNs.NamespaceName + "\">" +
                "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"ppt/presentation.xml\"/>" +
                "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties\" Target=\"docProps/core.xml\"/>" +
                "<Relationship Id=\"rId3\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/extended-properties\" Target=\"docProps/app.xml\"/>" +
                "</Relationships>");

            AddXml(zip, "docProps/app.xml", BuildAppXml(plans.Count));
            AddXml(zip, "docProps/core.xml", BuildCoreXml());

            AddXml(zip, "ppt/presentation.xml", BuildPresentationXml(pres, plans.Count));
            AddXml(zip, "ppt/_rels/presentation.xml.rels", BuildPresentationRels(plans.Count, hasCustomXml));
            AddXml(zip, "ppt/presProps.xml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<p:presentationPr xmlns:a=\"" + A.NamespaceName + "\" xmlns:r=\"" + R.NamespaceName +
                "\" xmlns:p=\"" + P.NamespaceName + "\"/>");
            AddXml(zip, "ppt/viewProps.xml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<p:viewPr xmlns:a=\"" + A.NamespaceName + "\" xmlns:r=\"" + R.NamespaceName +
                "\" xmlns:p=\"" + P.NamespaceName + "\"><p:normalViewPr><p:restoredLeft sz=\"15620\"/><p:restoredTop sz=\"94660\"/></p:normalViewPr>" +
                "<p:slideViewPr><p:cSldViewPr snapToGrid=\"0\" snapToObjects=\"1\"><p:cViewPr varScale=\"1\"><p:scale><a:sx n=\"100\" d=\"100\"/><a:sy n=\"100\" d=\"100\"/></p:scale><p:origin x=\"0\" y=\"0\"/></p:cViewPr></p:cSldViewPr></p:slideViewPr></p:viewPr>");
            AddXml(zip, "ppt/tableStyles.xml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<a:tblStyleLst xmlns:a=\"" + A.NamespaceName + "\" def=\"{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}\"/>");

            string themeXml = GetThemeXml();
            AddXml(zip, "ppt/theme/theme1.xml", themeXml);

            AddXml(zip, "ppt/slideMasters/slideMaster1.xml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<p:sldMaster xmlns:a=\"" + A.NamespaceName + "\" xmlns:r=\"" + R.NamespaceName +
                "\" xmlns:p=\"" + P.NamespaceName + "\"><p:cSld><p:bg><p:bgRef idx=\"1001\"><a:schemeClr val=\"bg1\"/></p:bgRef></p:bg><p:spTree>" +
                GroupShapeTreeXml() + "</p:spTree></p:cSld>" +
                "<p:clrMap bg1=\"lt1\" tx1=\"dk1\" bg2=\"lt2\" tx2=\"dk2\" accent1=\"accent1\" accent2=\"accent2\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/>" +
                "<p:sldLayoutIdLst><p:sldLayoutId id=\"2147483649\" r:id=\"rId1\"/></p:sldLayoutIdLst></p:sldMaster>");
            AddXml(zip, "ppt/slideMasters/_rels/slideMaster1.xml.rels",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<Relationships xmlns=\"" + RelNs.NamespaceName + "\">" +
                "<Relationship Id=\"rId1\" Type=\"" + RelSlideLayout + "\" Target=\"../slideLayouts/slideLayout1.xml\"/>" +
                "<Relationship Id=\"rId2\" Type=\"" + RelTheme + "\" Target=\"../theme/theme1.xml\"/>" +
                "</Relationships>");

            AddXml(zip, "ppt/slideLayouts/slideLayout1.xml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<p:sldLayout xmlns:a=\"" + A.NamespaceName + "\" xmlns:r=\"" + R.NamespaceName +
                "\" xmlns:p=\"" + P.NamespaceName + "\" type=\"blank\" preserve=\"1\"><p:cSld name=\"空白\"><p:spTree>" +
                GroupShapeTreeXml() + "</p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:sldLayout>");
            AddXml(zip, "ppt/slideLayouts/_rels/slideLayout1.xml.rels",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<Relationships xmlns=\"" + RelNs.NamespaceName + "\">" +
                "<Relationship Id=\"rId1\" Type=\"" + RelSlideMaster + "\" Target=\"../slideMasters/slideMaster1.xml\"/>" +
                "</Relationships>");

            for (int i = 0; i < plans.Count; i++)
            {
                SlidePlan plan = plans[i];
                AddXml(zip, string.Format(CultureInfo.InvariantCulture, "ppt/slides/slide{0}.xml", i + 1),
                    slideXmls[i]);
                AddXml(zip, string.Format(CultureInfo.InvariantCulture, "ppt/slides/_rels/slide{0}.xml.rels", i + 1),
                    BuildSlideRels(plan));
            }
            if (hasCustomXml) WriteLightPptCustomXmlParts(zip, customXmlStore);

            for (int i = 0; i < images.Count; i++)
            {
                AddBinary(zip, "ppt/media/" + images[i].Name, images[i].Data);
            }
            for (int i = 0; i < rawMedia.Count; i++)
            {
                AddBinary(zip, "ppt/media/" + rawMedia[i].Name, rawMedia[i].Data);
            }
        }

        private static List<SlidePlan> CollectMedia(PresentationModel pres, List<MediaItem> images, List<MediaItem> rawMedia)
        {
            List<SlidePlan> plans = new List<SlidePlan>();
            Dictionary<string, MediaItem> imageByKey = new Dictionary<string, MediaItem>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, MediaItem> rawByKey = new Dictionary<string, MediaItem>(StringComparer.OrdinalIgnoreCase);
            foreach (SlideModel slide in pres.Slides)
            {
                SlidePlan plan = new SlidePlan();
                plan.Slide = slide;
                plan.PageWidth = pres.Width;
                plan.PageHeight = pres.Height;
                foreach (ElementModel e in slide.Elements)
                {
                    if (e == null) continue;
                    byte[] poster;
                    string posterExt;
                    if (TryGetPoster(e, out poster, out posterExt))
                    {
                        string key = posterExt + ":" + Sha1Hex(poster);
                        MediaItem imageItem;
                        if (!imageByKey.TryGetValue(key, out imageItem))
                        {
                            imageItem = new MediaItem();
                            imageItem.Ext = posterExt;
                            imageItem.Data = poster;
                            imageItem.Name = "image" + (images.Count + 1).ToString(CultureInfo.InvariantCulture) + "." + posterExt;
                            images.Add(imageItem);
                            imageByKey[key] = imageItem;
                        }
                        plan.ElementMediaName[e.Id] = imageItem.Name;
                        if (!plan.ImageNames.Contains(imageItem.Name)) plan.ImageNames.Add(imageItem.Name);
                    }

                    if (e.Kind == ElementKind.Video || e.Kind == ElementKind.Audio)
                    {
                        if (e.MediaData == null || e.MediaData.Length == 0) continue;
                        string rawExt = MediaUtil.NormalizeExt(e.MediaExt);
                        if (rawExt == null) rawExt = "bin";
                        string rawKey = (e.Kind == ElementKind.Video ? "video:" : "audio:") + rawExt + ":" + Sha1Hex(e.MediaData);
                        MediaItem rawItem;
                        if (!rawByKey.TryGetValue(rawKey, out rawItem))
                        {
                            rawItem = new MediaItem();
                            rawItem.Ext = rawExt;
                            rawItem.Data = e.MediaData;
                            rawItem.Name = "media" + (rawMedia.Count + 1).ToString(CultureInfo.InvariantCulture) + "." + rawExt;
                            rawMedia.Add(rawItem);
                            rawByKey[rawKey] = rawItem;
                        }
                        plan.ElementRawMediaName[e.Id] = rawItem.Name;
                        if (!plan.RawMediaNames.Contains(rawItem.Name)) plan.RawMediaNames.Add(rawItem.Name);
                        plan.RawRelTypeByName[rawItem.Name] = e.Kind == ElementKind.Video ? RelVideo : RelAudio;
                    }
                }
                plans.Add(plan);
            }

            foreach (SlidePlan plan in plans)
            {
                int rid = 2;
                foreach (string imageName in plan.ImageNames)
                {
                    plan.MediaRelIdByName[imageName] = "rId" + rid.ToString(CultureInfo.InvariantCulture);
                    rid++;
                }
                foreach (string rawName in plan.RawMediaNames)
                {
                    plan.RawRelIdByName[rawName] = "rId" + rid.ToString(CultureInfo.InvariantCulture);
                    rid++;
                    plan.RawEmbedRelIdByName[rawName] = "rId" + rid.ToString(CultureInfo.InvariantCulture);
                    rid++;
                }
                foreach (ElementModel e in plan.Slide.Elements)
                {
                    string imageName;
                    if (plan.ElementMediaName.TryGetValue(e.Id, out imageName))
                    {
                        string relId;
                        if (plan.MediaRelIdByName.TryGetValue(imageName, out relId)) plan.ElementRelId[e.Id] = relId;
                    }
                    string rawName;
                    if (plan.ElementRawMediaName.TryGetValue(e.Id, out rawName))
                    {
                        string rawRelId;
                        if (plan.RawRelIdByName.TryGetValue(rawName, out rawRelId)) plan.ElementRawRelId[e.Id] = rawRelId;
                        string rawEmbedRelId;
                        if (plan.RawEmbedRelIdByName.TryGetValue(rawName, out rawEmbedRelId)) plan.ElementRawEmbedRelId[e.Id] = rawEmbedRelId;
                    }
                }
            }
            return plans;
        }

        private static bool TryGetPoster(ElementModel e, out byte[] data, out string ext)
        {
            data = null;
            ext = null;
            if (e == null) return false;
            if (e.Kind == ElementKind.Image)
            {
                if (e.ImageData == null || e.ImageData.Length == 0) return false;
                ext = NormalizeImageExtFor(e.ImageData, e.ImageExt);
                if (ext == null) return false;
                data = e.ImageData;
                return true;
            }
            if (e.Kind == ElementKind.Video || e.Kind == ElementKind.Audio)
            {
                if (e.ImageData != null && e.ImageData.Length > 0)
                {
                    ext = NormalizeImageExtFor(e.ImageData, e.ImageExt);
                    if (ext != null)
                    {
                        data = e.ImageData;
                        return true;
                    }
                }
                data = MediaCardRenderer.RenderToPng(e);
                ext = "png";
                return true;
            }
            if (e.Kind == ElementKind.Chart)
            {
                data = ChartRenderer.RenderToPng(e);
                ext = "png";
                return true;
            }
            return false;
        }

        private static string NormalizeImageExtFor(byte[] data, string extIn)
        {
            string ext = (extIn ?? "").Trim().TrimStart('.').ToLowerInvariant();
            if (ext == "jpeg") ext = "jpg";
            if (ext == "png" || ext == "jpg" || ext == "gif" || ext == "bmp") return ext;
            string detected = ImageUtil.DetectFormat(data);
            if (detected == "png" || detected == "jpg" || detected == "gif" || detected == "bmp") return detected;
            return null;
        }

        private static string NormalizeImageExt(ElementModel e)
        {
            string ext = (e.ImageExt ?? "").Trim().TrimStart('.').ToLowerInvariant();
            if (ext == "jpeg") ext = "jpg";
            if (ext == "png" || ext == "jpg" || ext == "gif" || ext == "bmp") return ext;
            string detected = ImageUtil.DetectFormat(e.ImageData);
            if (detected == "png" || detected == "jpg" || detected == "gif" || detected == "bmp") return detected;
            return null;
        }

        private static string Sha1Hex(byte[] data)
        {
            using (SHA1 sha = SHA1.Create())
            {
                byte[] hash = sha.ComputeHash(data);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        private static string BuildAppXml(int slideCount)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/extended-properties\" xmlns:vt=\"http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes\">");
            sb.Append("<Application>LightPPT</Application>");
            sb.Append("<PresentationFormat>On-screen Show</PresentationFormat>");
            sb.Append("<Slides>").Append(slideCount.ToString(CultureInfo.InvariantCulture)).Append("</Slides>");
            sb.Append("<Notes>0</Notes><HiddenSlides>0</HiddenSlides><MMClips>0</MMClips>");
            sb.Append("<ScaleCrop>false</ScaleCrop><Company></Company><LinksUpToDate>false</LinksUpToDate><SharedDoc>false</SharedDoc><HyperlinksChanged>false</HyperlinksChanged><AppVersion>1.0000</AppVersion>");
            sb.Append("</Properties>");
            return sb.ToString();
        }

        private static string BuildCoreXml()
        {
            string now = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
            return "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\" " +
                "xmlns:dc=\"http://purl.org/dc/elements/1.1/\" xmlns:dcterms=\"http://purl.org/dc/terms/\" " +
                "xmlns:dcmitype=\"http://purl.org/dc/dcmitype/\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\">" +
                "<dc:title></dc:title><dc:subject></dc:subject><dc:creator>LightPPT</dc:creator>" +
                "<cp:keywords></cp:keywords><dc:description>Created with LightPPT</dc:description>" +
                "<cp:lastModifiedBy>LightPPT</cp:lastModifiedBy><cp:revision>1</cp:revision>" +
                "<dcterms:created xsi:type=\"dcterms:W3CDTF\">" + now + "</dcterms:created>" +
                "<dcterms:modified xsi:type=\"dcterms:W3CDTF\">" + now + "</dcterms:modified>" +
                "<cp:category></cp:category></cp:coreProperties>";
        }

        private static string BuildPresentationXml(PresentationModel pres, int slideCount)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<p:presentation xmlns:a=\"").Append(A.NamespaceName).Append("\" xmlns:r=\"").Append(R.NamespaceName)
                .Append("\" xmlns:p=\"").Append(P.NamespaceName).Append("\" saveSubsetFonts=\"1\">");
            sb.Append("<p:sldMasterIdLst><p:sldMasterId id=\"2147483648\" r:id=\"rId1\"/></p:sldMasterIdLst>");
            sb.Append("<p:sldIdLst>");
            for (int i = 0; i < slideCount; i++)
            {
                sb.Append("<p:sldId id=\"").Append((256 + i).ToString(CultureInfo.InvariantCulture))
                    .Append("\" r:id=\"rId").Append((i + 2).ToString(CultureInfo.InvariantCulture)).Append("\"/>");
            }
            sb.Append("</p:sldIdLst>");
            sb.Append("<p:sldSz cx=\"").Append(Emu(pres.Width).ToString(CultureInfo.InvariantCulture))
                .Append("\" cy=\"").Append(Emu(pres.Height).ToString(CultureInfo.InvariantCulture)).Append("\"");
            if (Math.Abs(pres.Width - 960) < 0.5 && Math.Abs(pres.Height - 540) < 0.5) sb.Append(" type=\"screen16x9\"");
            else if (Math.Abs(pres.Width - 720) < 0.5 && Math.Abs(pres.Height - 540) < 0.5) sb.Append(" type=\"screen4x3\"");
            sb.Append("/>");
            sb.Append("<p:notesSz cx=\"6858000\" cy=\"9144000\"/>");
            sb.Append("</p:presentation>");
            return sb.ToString();
        }

        private static string BuildPresentationRels(int slideCount, bool includeCustomXml)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<Relationships xmlns=\"").Append(RelNs.NamespaceName).Append("\">");
            sb.Append("<Relationship Id=\"rId1\" Type=\"").Append(RelSlideMaster).Append("\" Target=\"slideMasters/slideMaster1.xml\"/>");
            for (int i = 0; i < slideCount; i++)
            {
                sb.Append("<Relationship Id=\"rId").Append((i + 2).ToString(CultureInfo.InvariantCulture))
                    .Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide\" Target=\"slides/slide")
                    .Append((i + 1).ToString(CultureInfo.InvariantCulture)).Append(".xml\"/>");
            }
            int next = slideCount + 2;
            sb.Append("<Relationship Id=\"rId").Append(next.ToString(CultureInfo.InvariantCulture))
                .Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/presProps\" Target=\"presProps.xml\"/>");
            sb.Append("<Relationship Id=\"rId").Append((next + 1).ToString(CultureInfo.InvariantCulture))
                .Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/viewProps\" Target=\"viewProps.xml\"/>");
            sb.Append("<Relationship Id=\"rId").Append((next + 2).ToString(CultureInfo.InvariantCulture))
                .Append("\" Type=\"").Append(RelTheme).Append("\" Target=\"theme/theme1.xml\"/>");
            sb.Append("<Relationship Id=\"rId").Append((next + 3).ToString(CultureInfo.InvariantCulture))
                .Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/tableStyles\" Target=\"tableStyles.xml\"/>");
            if (includeCustomXml)
            {
                sb.Append("<Relationship Id=\"rId").Append((next + 4).ToString(CultureInfo.InvariantCulture))
                    .Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/customXml\" Target=\"../customXml/lightppt1.xml\"/>");
            }
            sb.Append("</Relationships>");
            return sb.ToString();
        }

        private static string GroupShapeTreeXml()
        {
            return "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>" +
                   "<p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>";
        }

        private static string BuildSlideXml(SlidePlan plan)
        {
            SlideModel slide = plan.Slide;
            NativeSlideEffects nativeEffects = BuildNativeSlideEffects(plan);
            StringBuilder sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<p:sld xmlns:a=\"").Append(A.NamespaceName).Append("\" xmlns:r=\"").Append(R.NamespaceName)
                .Append("\" xmlns:p=\"").Append(P.NamespaceName).Append("\">");
            sb.Append("<p:cSld>");
            sb.Append("<p:bg><p:bgPr><a:solidFill><a:srgbClr val=\"")
                .Append(ColorHexOr(slide.Background, "FFFFFF")).Append("\"/></a:solidFill><a:effectLst/></p:bgPr></p:bg>");
            sb.Append("<p:spTree>");
            sb.Append(GroupShapeTreeXml());

            for (int i = 0; i < slide.Elements.Count; i++)
            {
                ElementModel e = slide.Elements[i];
                if (e == null) continue;
                int shapeId = 2 + i;
                if (e.Kind == ElementKind.Image || e.Kind == ElementKind.Video ||
                    e.Kind == ElementKind.Audio || e.Kind == ElementKind.Chart)
                {
                    string relId;
                    if (!plan.ElementRelId.TryGetValue(e.Id, out relId)) continue;
                    string rawRelId = null;
                    string rawEmbedRelId = null;
                    if (e.Kind == ElementKind.Video || e.Kind == ElementKind.Audio)
                    {
                        plan.ElementRawRelId.TryGetValue(e.Id, out rawRelId);
                        plan.ElementRawEmbedRelId.TryGetValue(e.Id, out rawEmbedRelId);
                    }
                    sb.Append(BuildPictureXml(e, shapeId, relId, rawRelId, rawEmbedRelId));
                }
                else if (e.Kind == ElementKind.Line)
                {
                    sb.Append(BuildShapeXml(e, shapeId, false));
                }
                else if (e.Kind == ElementKind.Text)
                {
                    sb.Append(BuildShapeXml(e, shapeId, true));
                }
                else
                {
                    sb.Append(BuildShapeXml(e, shapeId, false));
                }
            }
            if (nativeEffects != null && nativeEffects.ShapesXml.Length > 0)
            {
                sb.Append(nativeEffects.ShapesXml.ToString());
            }
            sb.Append("</p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr>");
            AppendNativeSlideTransition(sb, slide);
            AppendNativeTiming(sb, plan, nativeEffects);
            AppendLightPPTExtras(sb, plan);
            sb.Append("</p:sld>");
            return sb.ToString();
        }

        private static void AppendLightPPTExtras(StringBuilder sb, SlidePlan plan)
        {
            if (plan == null || plan.Slide == null) return;
            SlideModel slide = plan.Slide;
            StringBuilder inner = new StringBuilder();

            for (int i = 0; i < slide.Animations.Count; i++)
            {
                AnimationModel a = slide.Animations[i];
                if (a == null) continue;
                int shapeId = 0;
                if (!string.IsNullOrEmpty(a.TargetElementId))
                {
                    int index = slide.FindIndexById(a.TargetElementId);
                    if (index < 0) continue;
                    shapeId = 2 + index;
                }
                inner.Append("<lppt:anim");
                if (shapeId > 0) inner.Append(" target=\"").Append(shapeId.ToString(CultureInfo.InvariantCulture)).Append("\"");
                inner.Append(" effect=\"").Append(a.Effect.ToString()).Append("\"");
                inner.Append(" trigger=\"").Append(a.Trigger.ToString()).Append("\"");
                inner.Append(" duration=\"").Append(Math.Max(1, a.DurationMs).ToString(CultureInfo.InvariantCulture)).Append("\"");
                if (a.Effect == AnimationEffect.MotionPath)
                {
                    inner.Append(" path=\"").Append(XmlEscape(a.MotionPath ?? "")).Append("\"");
                    inner.Append(" pathMode=\"").Append(XmlEscape(string.IsNullOrEmpty(a.MotionPathEditMode) ? "relative" : a.MotionPathEditMode)).Append("\"");
                    inner.Append(" pathOrigin=\"").Append(XmlEscape(string.IsNullOrEmpty(a.MotionPathOrigin) ? "layout" : a.MotionPathOrigin)).Append("\"");
                    inner.Append(" pathPreset=\"").Append(Math.Max(0, a.MotionPathPresetId).ToString(CultureInfo.InvariantCulture)).Append("\"");
                    inner.Append(" pathSubtype=\"").Append(a.MotionPathPresetSubtype.ToString(CultureInfo.InvariantCulture)).Append("\"");
                }
                inner.Append("/>");
            }

            for (int i = 0; i < slide.Elements.Count; i++)
            {
                ElementModel e = slide.Elements[i];
                if (e == null || e.Kind != ElementKind.Chart) continue;
                string relId;
                if (!plan.ElementRelId.TryGetValue(e.Id, out relId)) continue;
                inner.Append("<lppt:chart shape=\"").Append((2 + i).ToString(CultureInfo.InvariantCulture))
                    .Append("\" type=\"").Append(e.ChartType.ToString()).Append("\" title=\"")
                    .Append(XmlEscape(e.ChartTitle ?? "")).Append("\">");
                if (e.ChartCategories != null)
                {
                    for (int c = 0; c < e.ChartCategories.Count; c++)
                        inner.Append("<lppt:cat>").Append(XmlEscape(e.ChartCategories[c] ?? "")).Append("</lppt:cat>");
                }
                if (e.ChartSeries != null)
                {
                    for (int s = 0; s < e.ChartSeries.Count; s++)
                    {
                        ChartSeries cs = e.ChartSeries[s];
                        if (cs == null) continue;
                        inner.Append("<lppt:series name=\"").Append(XmlEscape(cs.Name ?? "")).Append("\">");
                        for (int v = 0; v < cs.Values.Count; v++)
                        {
                            inner.Append("<lppt:v>").Append(cs.Values[v].ToString("R", CultureInfo.InvariantCulture)).Append("</lppt:v>");
                        }
                        inner.Append("</lppt:series>");
                    }
                }
                inner.Append("</lppt:chart>");
            }

            for (int i = 0; i < slide.Elements.Count; i++)
            {
                ElementModel e = slide.Elements[i];
                if (e == null || (e.Kind != ElementKind.Video && e.Kind != ElementKind.Audio)) continue;
                string rawRelId;
                if (!plan.ElementRawRelId.TryGetValue(e.Id, out rawRelId)) continue;
                if (!plan.ElementRelId.ContainsKey(e.Id)) continue;
                inner.Append("<lppt:media shape=\"").Append((2 + i).ToString(CultureInfo.InvariantCulture))
                    .Append("\" kind=\"").Append(e.Kind.ToString()).Append("\" rel=\"").Append(XmlEscape(rawRelId))
                    .Append("\" autoplay=\"").Append(e.AutoPlay ? "1" : "0")
                    .Append("\" loop=\"").Append(e.Loop ? "1" : "0")
                    .Append("\" name=\"").Append(XmlEscape(e.MediaName ?? ""))
                    .Append("\" ext=\"").Append(XmlEscape(MediaUtil.NormalizeExt(e.MediaExt) ?? "bin")).Append("\"/>");
            }

            if (inner.Length == 0) return;
            sb.Append("<p:extLst><p:ext uri=\"").Append(LightPPTExtUri).Append("\"><lppt:slideData xmlns:lppt=\"")
                .Append(Lppt.NamespaceName).Append("\">").Append(inner.ToString()).Append("</lppt:slideData></p:ext></p:extLst>");
        }

        private static string BuildSlideRels(SlidePlan plan)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<Relationships xmlns=\"").Append(RelNs.NamespaceName).Append("\">");
            sb.Append("<Relationship Id=\"rId1\" Type=\"").Append(RelSlideLayout).Append("\" Target=\"../slideLayouts/slideLayout1.xml\"/>");
            foreach (string imageName in plan.ImageNames)
            {
                string rid = plan.MediaRelIdByName[imageName];
                sb.Append("<Relationship Id=\"").Append(rid).Append("\" Type=\"").Append(RelImage)
                    .Append("\" Target=\"../media/").Append(XmlEscape(imageName)).Append("\"/>");
            }
            foreach (string rawName in plan.RawMediaNames)
            {
                string rid;
                if (!plan.RawRelIdByName.TryGetValue(rawName, out rid)) continue;
                string relType;
                if (!plan.RawRelTypeByName.TryGetValue(rawName, out relType)) relType = RelVideo;
                sb.Append("<Relationship Id=\"").Append(rid).Append("\" Type=\"").Append(relType)
                    .Append("\" Target=\"../media/").Append(XmlEscape(rawName)).Append("\"/>");
                string embedRid;
                if (plan.RawEmbedRelIdByName.TryGetValue(rawName, out embedRid))
                {
                    sb.Append("<Relationship Id=\"").Append(embedRid).Append("\" Type=\"").Append(RelMedia)
                        .Append("\" Target=\"../media/").Append(XmlEscape(rawName)).Append("\"/>");
                }
            }
            sb.Append("</Relationships>");
            return sb.ToString();
        }

        private static string BuildPictureXml(ElementModel e, int shapeId, string relId, string rawRelId, string rawEmbedRelId)
        {
            string label = "Picture";
            bool media = false;
            bool video = false;
            if (e.Kind == ElementKind.Chart) label = "Chart";
            else if (e.Kind == ElementKind.Video) { label = "Video"; media = !string.IsNullOrEmpty(rawRelId) && !string.IsNullOrEmpty(rawEmbedRelId); video = true; }
            else if (e.Kind == ElementKind.Audio) { label = "Audio"; media = !string.IsNullOrEmpty(rawRelId) && !string.IsNullOrEmpty(rawEmbedRelId); }
            StringBuilder sb = new StringBuilder();
            sb.Append("<p:pic><p:nvPicPr><p:cNvPr id=\"").Append(shapeId.ToString(CultureInfo.InvariantCulture))
                .Append("\" name=\"").Append(label).Append(" ").Append(shapeId.ToString(CultureInfo.InvariantCulture)).Append("\">");
            if (media) sb.Append("<a:hlinkClick r:id=\"\" action=\"ppaction://media\"/>");
            sb.Append("</p:cNvPr><p:cNvPicPr><a:picLocks noChangeAspect=\"1\"/></p:cNvPicPr><p:nvPr>");
            if (media)
            {
                sb.Append("<a:").Append(video ? "videoFile" : "audioFile").Append(" r:link=\"").Append(XmlEscape(rawRelId)).Append("\"/>");
                sb.Append("<p:extLst><p:ext uri=\"{DAA4B4D4-6D71-4841-9C94-3DE7FCFB9230}\">");
                sb.Append("<p14:media xmlns:p14=\"http://schemas.microsoft.com/office/powerpoint/2010/main\" r:embed=\"")
                    .Append(XmlEscape(rawEmbedRelId)).Append("\"/>");
                sb.Append("</p:ext></p:extLst>");
            }
            sb.Append("</p:nvPr></p:nvPicPr>");
            sb.Append("<p:blipFill><a:blip r:embed=\"").Append(XmlEscape(relId)).Append("\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill>");
            sb.Append("<p:spPr>");
            AppendXfrm(sb, e);
            sb.Append("<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:pic>");
            return sb.ToString();
        }

        private static string BuildShapeXml(ElementModel e, int shapeId, bool isTextBox)
        {
            StringBuilder sb = new StringBuilder();
            string prst = "rect";
            string name = "Shape";
            if (e.Kind == ElementKind.Text) { prst = "rect"; name = "TextBox"; }
            else if (e.Kind == ElementKind.Rect) { prst = "rect"; name = "Rectangle"; }
            else if (e.Kind == ElementKind.RoundedRect) { prst = "roundRect"; name = "Rounded Rectangle"; }
            else if (e.Kind == ElementKind.Ellipse) { prst = "ellipse"; name = "Oval"; }
            else if (e.Kind == ElementKind.Triangle) { prst = "triangle"; name = "Triangle"; }
            else if (e.Kind == ElementKind.Line) { prst = "line"; name = "Straight Line"; }

            sb.Append("<p:sp><p:nvSpPr><p:cNvPr id=\"").Append(shapeId.ToString(CultureInfo.InvariantCulture))
                .Append("\" name=\"").Append(XmlEscape(name + " " + shapeId.ToString(CultureInfo.InvariantCulture))).Append("\"/>");
            sb.Append("<p:cNvSpPr");
            if (isTextBox) sb.Append(" txBox=\"1\"");
            sb.Append("/><p:nvPr/></p:nvSpPr><p:spPr>");
            AppendXfrm(sb, e);
            sb.Append("<a:prstGeom prst=\"").Append(prst).Append("\"><a:avLst/></a:prstGeom>");

            string fill = ColorUtil.Normalize(e.Fill);
            if (e.Kind != ElementKind.Line && fill != "")
            {
                sb.Append("<a:solidFill><a:srgbClr val=\"").Append(fill.Substring(1)).Append("\"/></a:solidFill>");
            }
            else
            {
                sb.Append("<a:noFill/>");
            }

            string stroke = ColorUtil.Normalize(e.Stroke);
            if (e.StrokeWidth > 0 && stroke != "")
            {
                sb.Append("<a:ln w=\"").Append(Emu(e.StrokeWidth).ToString(CultureInfo.InvariantCulture))
                    .Append("\"><a:solidFill><a:srgbClr val=\"").Append(stroke.Substring(1))
                    .Append("\"/></a:solidFill><a:prstDash val=\"solid\"/></a:ln>");
            }
            else
            {
                sb.Append("<a:ln><a:noFill/></a:ln>");
            }
            sb.Append("</p:spPr>");

            if (e.Kind != ElementKind.Line)
            {
                AppendTextBody(sb, e);
            }
            sb.Append("</p:sp>");
            return sb.ToString();
        }

        private static void AppendXfrm(StringBuilder sb, ElementModel e)
        {
            sb.Append("<a:xfrm");
            if (e.Kind == ElementKind.Line)
            {
                if (e.FlipH) sb.Append(" flipH=\"1\"");
                if (e.FlipV) sb.Append(" flipV=\"1\"");
            }
            sb.Append("><a:off x=\"").Append(Emu(e.X).ToString(CultureInfo.InvariantCulture))
                .Append("\" y=\"").Append(Emu(e.Y).ToString(CultureInfo.InvariantCulture))
                .Append("\"/><a:ext cx=\"").Append(Emu(Math.Max(1, e.W)).ToString(CultureInfo.InvariantCulture))
                .Append("\" cy=\"").Append(Emu(Math.Max(1, e.H)).ToString(CultureInfo.InvariantCulture))
                .Append("\"/></a:xfrm>");
        }

        private static void AppendTextBody(StringBuilder sb, ElementModel e)
        {
            string anchor = "t";
            if (e.VAlign == VAlign.Middle) anchor = "ctr";
            else if (e.VAlign == VAlign.Bottom) anchor = "b";
            long l = Emu(Math.Max(0, e.PadLeft));
            long t = Emu(Math.Max(0, e.PadTop));
            long r = Emu(Math.Max(0, e.PadRight));
            long b = Emu(Math.Max(0, e.PadBottom));

            sb.Append("<p:txBody><a:bodyPr wrap=\"square\" lIns=\"").Append(l.ToString(CultureInfo.InvariantCulture))
                .Append("\" tIns=\"").Append(t.ToString(CultureInfo.InvariantCulture))
                .Append("\" rIns=\"").Append(r.ToString(CultureInfo.InvariantCulture))
                .Append("\" bIns=\"").Append(b.ToString(CultureInfo.InvariantCulture))
                .Append("\" anchor=\"").Append(anchor).Append("\"><a:noAutofit/></a:bodyPr><a:lstStyle/>");

            string algn = "l";
            if (e.HAlign == HAlign.Center) algn = "ctr";
            else if (e.HAlign == HAlign.Right) algn = "r";

            string text = (e.Text ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
            string[] lines = text.Split('\n');
            if (lines.Length == 0) lines = new string[] { "" };
            string font = XmlEscape(string.IsNullOrEmpty(e.FontFamily) ? "Microsoft YaHei" : e.FontFamily);
            long sz = (long)Math.Round(Math.Max(1, Math.Min(4000, e.FontSize)) * 100.0);
            string color = ColorHexOr(e.TextColor, "1F2937");

            for (int i = 0; i < lines.Length; i++)
            {
                sb.Append("<a:p><a:pPr algn=\"").Append(algn).Append("\"/>");
                string line = lines[i];
                if (line.Length > 0)
                {
                    sb.Append("<a:r><a:rPr lang=\"zh-CN\" sz=\"").Append(sz.ToString(CultureInfo.InvariantCulture)).Append("\"");
                    if (e.Bold) sb.Append(" b=\"1\"");
                    if (e.Italic) sb.Append(" i=\"1\"");
                    if (e.Underline) sb.Append(" u=\"sng\"");
                    sb.Append(" dirty=\"0\"><a:solidFill><a:srgbClr val=\"").Append(color).Append("\"/></a:solidFill>");
                    sb.Append("<a:latin typeface=\"").Append(font).Append("\"/><a:ea typeface=\"").Append(font).Append("\"/></a:rPr>");
                    sb.Append("<a:t xml:space=\"preserve\">").Append(XmlEscape(line)).Append("</a:t></a:r>");
                }
                sb.Append("</a:p>");
            }
            sb.Append("</p:txBody>");
        }

        private static string ColorHexOr(string color, string fallback)
        {
            string c = ColorUtil.Normalize(color);
            if (c == "") return fallback;
            return c.Substring(1);
        }

        private static long Emu(double points)
        {
            return (long)Math.Round(points * 12700.0);
        }

        private static void AddXml(ZipArchive zip, string entryName, string content)
        {
            ZipArchiveEntry entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
            using (Stream stream = entry.Open())
            using (StreamWriter writer = new StreamWriter(stream, new UTF8Encoding(false)))
            {
                writer.Write(content);
            }
        }

        private static void AddBinary(ZipArchive zip, string entryName, byte[] data)
        {
            ZipArchiveEntry entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
            using (Stream stream = entry.Open())
            {
                stream.Write(data, 0, data.Length);
            }
        }

        private static string GetThemeXml()
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream stream = asm.GetManifestResourceStream("LightPPT.Resources.theme1.xml"))
            {
                if (stream == null) throw new InvalidOperationException("缺少内置主题资源。");
                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                {
                    return reader.ReadToEnd();
                }
            }
        }

        private static string XmlEscape(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            StringBuilder sb = new StringBuilder(text.Length + 16);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '&') sb.Append("&amp;");
                else if (c == '<') sb.Append("&lt;");
                else if (c == '>') sb.Append("&gt;");
                else if (c == '"') sb.Append("&quot;");
                else if (c == '\'') sb.Append("&apos;");
                else if (c == '\t' || c == '\n' || c == '\r') sb.Append(c);
                else if (c >= 0x20 && c != 0xFFFE && c != 0xFFFF) sb.Append(c);
                // Other control characters are not legal in XML 1.0 and are dropped.
            }
            return sb.ToString();
        }
    }
}
