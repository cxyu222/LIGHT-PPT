using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;

namespace LightPPT
{
    /// <summary>
    /// Headless engine smoke test, run with: LightPPT.exe --selftest &lt;folder&gt;
    /// It is intentionally not part of the user interface.
    /// </summary>
    public static class SelfTest
    {
        public static int Run(string dir)
        {
            List<string> log = new List<string>();
            bool ok = true;
            try
            {
                if (string.IsNullOrEmpty(dir)) dir = Environment.CurrentDirectory;
                Directory.CreateDirectory(dir);
                string outPath = Path.Combine(dir, "selftest.pptx");
                string reportPath = Path.Combine(dir, "selftest-report.txt");
                PresentationModel pres = BuildSample();
                PptxIO.Save(pres, outPath);
                log.Add("Saved: " + outPath);

                List<string> parts = CheckPackage(outPath, log);
                CheckNativeAnimationExport(outPath, log, ref ok);
                PptxLoadResult loaded = PptxIO.Load(outPath);
                log.Add("Loaded: slides=" + loaded.Presentation.Slides.Count);
                if (loaded.Warnings.Count > 0) log.Add("Warnings: " + string.Join("; ", loaded.Warnings.ToArray()));

                Check(loaded.Presentation.Slides.Count == 3, "slide count", log, ref ok);
                Check(Math.Abs(loaded.Presentation.Width - 960) < 0.01 && Math.Abs(loaded.Presentation.Height - 540) < 0.01,
                    "slide size", log, ref ok);
                Check(loaded.Presentation.Slides[0].Elements.Count == 6, "slide 1 element count", log, ref ok);
                Check(loaded.Presentation.Slides[1].Elements.Count == 2, "slide 2 element count", log, ref ok);
                Check(loaded.Presentation.Slides[2].Elements.Count == 3, "slide 3 element count", log, ref ok);

                SlideModel s1 = loaded.Presentation.Slides[0];
                ElementModel text = s1.Elements.FirstOrDefault(delegate(ElementModel e) { return e.Kind == ElementKind.Text; });
                Check(text != null && text.Text == pres.Slides[0].Elements[0].Text, "text roundtrip", log, ref ok);
                Check(text != null && text.Bold && Math.Abs(text.FontSize - 40) < 0.01, "text formatting", log, ref ok);

                ElementModel round = s1.Elements.FirstOrDefault(delegate(ElementModel e) { return e.Kind == ElementKind.RoundedRect; });
                if (round != null) log.Add(string.Format("RoundRect: fill={0} stroke={1} width={2}", round.Fill, round.Stroke, round.StrokeWidth));
                Check(round != null && round.Fill == "#DBEAFE" && round.Stroke == "#2F6BFF" &&
                    Math.Abs(round.StrokeWidth - 2) < 0.01, "shape fill/stroke", log, ref ok);
                Check(round != null && round.Text == "圆角矩形", "shape text", log, ref ok);

                ElementModel line = s1.Elements.FirstOrDefault(delegate(ElementModel e) { return e.Kind == ElementKind.Line; });
                Check(line != null && Math.Abs(line.W - 640) < 0.5 && line.FlipH, "line geometry/flip", log, ref ok);

                ElementModel img = s1.Elements.FirstOrDefault(delegate(ElementModel e) { return e.Kind == ElementKind.Image; });
                Check(img != null && img.ImageData != null && img.ImageData.Length > 100, "image roundtrip", log, ref ok);

                ElementModel img2 = pres.Slides[0].Elements.FirstOrDefault(delegate(ElementModel e) { return e.Kind == ElementKind.Image; });
                if (img != null && img2 != null) Check(SequenceEqual(img.ImageData, img2.ImageData), "image bytes equal", log, ref ok);

                SlideModel s3 = loaded.Presentation.Slides[2];
                ElementModel chart = s3.Elements.FirstOrDefault(delegate(ElementModel e) { return e.Kind == ElementKind.Chart; });
                Check(chart != null && chart.ChartType == ChartKind.Column, "chart kind roundtrip", log, ref ok);
                Check(chart != null && chart.ChartTitle == "季度收入（万元）" && chart.ChartCategories.Count == 4, "chart title/categories", log, ref ok);
                Check(chart != null && chart.ChartSeries.Count == 2 &&
                    Math.Abs(chart.ChartSeries[0].Values[3] - 968) < 0.001, "chart series values", log, ref ok);

                ElementModel audio = s3.Elements.FirstOrDefault(delegate(ElementModel e) { return e.Kind == ElementKind.Audio; });
                Check(audio != null && audio.MediaData != null && audio.MediaData.Length > 1000, "audio roundtrip", log, ref ok);
                Check(audio != null && audio.MediaExt == "wav" && audio.MediaName == "提示音.wav", "audio metadata", log, ref ok);
                Check(audio != null && audio.ImageData != null && audio.ImageData.Length > 100, "audio poster", log, ref ok);
                Check(audio != null && !audio.AutoPlay && !audio.Loop, "audio flags", log, ref ok);

                Check(s3.Animations.Count == 3, "animation count", log, ref ok);
                if (s3.Animations.Count == 3)
                {
                    Check(s3.Animations[0].Effect == AnimationEffect.FadeIn && s3.Animations[0].Trigger == AnimationTrigger.Auto &&
                        s3.Animations[0].TargetElementId == (chart == null ? null : chart.Id), "auto element animation", log, ref ok);
                    Check(s3.Animations[1].Effect == AnimationEffect.FadeIn && s3.Animations[1].Trigger == AnimationTrigger.OnClick &&
                        s3.Animations[1].TargetElementId == (audio == null ? null : audio.Id), "click element animation", log, ref ok);
                    Check(s3.Animations[2].Effect == AnimationEffect.Fireworks && s3.Animations[2].IsSlideEffect, "fireworks special effect", log, ref ok);
                }

                // Simulate WPS Office, which strips slide-level p:extLst on save.
                // Native timing and the package-level custom XML part must preserve
                // object animations, special effects and chart editing data.
                string noExtPath = Path.Combine(dir, "selftest-noext.pptx");
                RemoveSlideExtensions(outPath, noExtPath);
                PptxLoadResult noExtLoaded = PptxIO.Load(noExtPath);
                SlideModel noExtSlide3 = noExtLoaded.Presentation.Slides.Count == 3
                    ? noExtLoaded.Presentation.Slides[2] : null;
                ElementModel noExtChart = noExtSlide3 == null ? null :
                    noExtSlide3.Elements.FirstOrDefault(delegate(ElementModel e) { return e.Kind == ElementKind.Chart; });
                Check(noExtSlide3 != null && noExtSlide3.Animations.Count == 3,
                    "no-ext animation count", log, ref ok);
                Check(noExtSlide3 != null && noExtSlide3.Animations.Any(delegate(AnimationModel a)
                    { return a.Effect == AnimationEffect.Fireworks; }), "no-ext special effect fallback", log, ref ok);
                Check(noExtChart != null && noExtChart.ChartCategories.Count == 4 &&
                    noExtChart.ChartSeries.Count == 2, "no-ext chart data fallback", log, ref ok);
                log.Add("Extensionless pass: " + noExtPath);

                // A standalone video roundtrip exercises video relationships and metadata.
                PresentationModel videoPres = new PresentationModel();
                videoPres.Width = 960;
                videoPres.Height = 540;
                SlideModel videoSlide = new SlideModel();
                ElementModel video = new ElementModel();
                video.Kind = ElementKind.Video;
                video.X = 100;
                video.Y = 100;
                video.W = 480;
                video.H = 270;
                video.MediaData = Encoding.UTF8.GetBytes("lightppt-video-roundtrip");
                video.MediaExt = "mp4";
                video.MediaName = "sample.mp4";
                video.AutoPlay = true;
                video.Loop = true;
                video.ImageData = MediaCardRenderer.RenderToPng(video);
                video.ImageExt = "png";
                videoSlide.Elements.Add(video);
                videoPres.Slides.Add(videoSlide);
                string videoPath = Path.Combine(dir, "selftest-video.pptx");
                PptxIO.Save(videoPres, videoPath);
                CheckNativeVideoExport(videoPath, log, ref ok);
                PptxLoadResult videoLoaded = PptxIO.Load(videoPath);
                ElementModel video2 = videoLoaded.Presentation.Slides.Count == 1 && videoLoaded.Presentation.Slides[0].Elements.Count == 1
                    ? videoLoaded.Presentation.Slides[0].Elements[0] : null;
                Check(video2 != null && video2.Kind == ElementKind.Video && video2.MediaExt == "mp4" &&
                    video2.AutoPlay && video2.Loop && video2.MediaName == "sample.mp4", "video roundtrip metadata", log, ref ok);
                Check(video2 != null && SequenceEqual(video2.MediaData, video.MediaData), "video roundtrip bytes", log, ref ok);
                log.Add("Video pass: " + videoPath);

                // Trigger, transition and motion-path roundtrip. The importer reads
                // these from the standard p:timing tree rather than from LightPPT's
                // extension, just as it must for a deck saved by WPS Office.
                PresentationModel advancedPres = new PresentationModel();
                advancedPres.Width = 960;
                advancedPres.Height = 540;
                SlideModel advancedSlide = new SlideModel();
                ElementModel advTarget1 = new ElementModel();
                advTarget1.Kind = ElementKind.Rect;
                advTarget1.X = 80;
                advTarget1.Y = 80;
                advTarget1.W = 220;
                advTarget1.H = 100;
                advTarget1.Fill = "#38BDF8";
                advTarget1.StrokeWidth = 0;
                advancedSlide.Elements.Add(advTarget1);
                ElementModel advTarget2 = new ElementModel();
                advTarget2.Kind = ElementKind.Rect;
                advTarget2.X = 500;
                advTarget2.Y = 220;
                advTarget2.W = 180;
                advTarget2.H = 90;
                advTarget2.Fill = "#F472B6";
                advTarget2.StrokeWidth = 0;
                advancedSlide.Elements.Add(advTarget2);
                AnimationModel advFade = new AnimationModel();
                advFade.TargetElementId = advTarget1.Id;
                advFade.Effect = AnimationEffect.FadeIn;
                advFade.Trigger = AnimationTrigger.Auto;
                advFade.DurationMs = 700;
                advancedSlide.Animations.Add(advFade);
                AnimationModel advPulse = new AnimationModel();
                advPulse.TargetElementId = advTarget1.Id;
                advPulse.Effect = AnimationEffect.Pulse;
                advPulse.Trigger = AnimationTrigger.WithPrevious;
                advPulse.DurationMs = 600;
                advancedSlide.Animations.Add(advPulse);
                AnimationModel advMotion = new AnimationModel();
                advMotion.TargetElementId = advTarget2.Id;
                advMotion.Effect = AnimationEffect.MotionPath;
                advMotion.Trigger = AnimationTrigger.OnClick;
                advMotion.DurationMs = 1000;
                advMotion.MotionPath = "M 0 0 L 0.25 0 E";
                advMotion.MotionPathEditMode = "relative";
                advMotion.MotionPathPresetId = 63;
                advancedSlide.Animations.Add(advMotion);
                advancedSlide.TransitionEffect = "fade";
                advancedSlide.TransitionDurationMs = 500;
                advancedPres.Slides.Add(advancedSlide);
                string advancedPath = Path.Combine(dir, "selftest-advanced.pptx");
                PptxIO.Save(advancedPres, advancedPath);
                PptxLoadResult advancedLoaded = PptxIO.Load(advancedPath);
                SlideModel advancedLoadedSlide = advancedLoaded.Presentation.Slides.Count == 1
                    ? advancedLoaded.Presentation.Slides[0] : null;
                Check(advancedLoadedSlide != null && advancedLoadedSlide.Animations.Count == 3,
                    "advanced animation count", log, ref ok);
                if (advancedLoadedSlide != null && advancedLoadedSlide.Animations.Count == 3)
                {
                    AnimationModel loadedFade = advancedLoadedSlide.Animations[0];
                    AnimationModel loadedPulse = advancedLoadedSlide.Animations[1];
                    AnimationModel loadedMotion = advancedLoadedSlide.Animations[2];
                    Check(loadedFade.Effect == AnimationEffect.FadeIn && loadedFade.Trigger == AnimationTrigger.Auto &&
                        loadedFade.DurationMs == 700, "native auto animation import", log, ref ok);
                    Check(loadedPulse.Effect == AnimationEffect.Pulse && loadedPulse.Trigger == AnimationTrigger.WithPrevious &&
                        loadedPulse.DurationMs == 600, "native with-previous animation import", log, ref ok);
                    Check(loadedMotion.Effect == AnimationEffect.MotionPath && loadedMotion.Trigger == AnimationTrigger.OnClick &&
                        loadedMotion.DurationMs == 1000 && loadedMotion.MotionPath == "M 0 0 L 0.25 0 E" &&
                        loadedMotion.MotionPathPresetId == 63, "native motion path import", log, ref ok);
                }
                Check(advancedLoadedSlide != null && advancedLoadedSlide.TransitionEffect == "fade" &&
                    advancedLoadedSlide.TransitionDurationMs == 500, "native slide transition import", log, ref ok);
                log.Add("Advanced pass: " + advancedPath);

                List<TemplateInfo> templates = TemplateCatalog.Create();
                Check(templates != null && templates.Count == 6, "template count", log, ref ok);
                bool templateSlidesOk = templates != null && templates.Count == 6;
                bool templateElementsOk = templateSlidesOk;
                if (templateSlidesOk)
                {
                    for (int i = 0; i < templates.Count; i++)
                    {
                        PresentationModel tp = templates[i].Presentation;
                        if (tp == null || tp.Slides.Count != 5)
                        {
                            templateSlidesOk = false;
                            templateElementsOk = false;
                            break;
                        }
                        for (int s = 0; s < tp.Slides.Count; s++)
                        {
                            if (tp.Slides[s].Elements.Count == 0) templateElementsOk = false;
                        }
                    }
                }
                Check(templateSlidesOk, "template slide count", log, ref ok);
                Check(templateElementsOk, "template editable elements", log, ref ok);
                PresentationModel templateClone = templates[0].Presentation.Clone();
                Check(templateClone.Slides.Count == 5 && templateClone.Slides[0].Elements.Count > 0,
                    "template clone", log, ref ok);
                log.Add("Template pass: " + templates.Count + " themes x 5 slides");

                // Save the loaded presentation again to exercise repeated roundtrips.
                string secondPath = Path.Combine(dir, "selftest-roundtrip.pptx");
                PptxIO.Save(loaded.Presentation, secondPath);
                PptxLoadResult loaded2 = PptxIO.Load(secondPath);
                Check(loaded2.Presentation.Slides.Count == 3, "second roundtrip slide count", log, ref ok);
                Check(loaded2.Presentation.Slides[2].Animations.Count == 3, "second roundtrip animations", log, ref ok);
                ElementModel chart2 = loaded2.Presentation.Slides[2].Elements.FirstOrDefault(delegate(ElementModel e) { return e.Kind == ElementKind.Chart; });
                Check(chart2 != null && chart2.ChartSeries.Count == 2 && chart2.ChartSeries[1].Name == "成本", "second roundtrip chart", log, ref ok);
                log.Add("Second pass: " + secondPath);

                log.Add(ok ? "RESULT: PASS" : "RESULT: FAIL");
                File.WriteAllLines(reportPath, log.ToArray(), new UTF8Encoding(false));
                return ok ? 0 : 1;
            }
            catch (Exception ex)
            {
                log.Add("EXCEPTION: " + ex);
                log.Add("RESULT: FAIL");
                try
                {
                    File.WriteAllLines(Path.Combine(string.IsNullOrEmpty(dir) ? Environment.CurrentDirectory : dir,
                        "selftest-report.txt"), log.ToArray(), new UTF8Encoding(false));
                }
                catch { }
                return 1;
            }
        }

        private static bool SequenceEqual(byte[] a, byte[] b)
        {
            if (a == null || b == null) return a == b;
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        private static void Check(bool condition, string name, List<string> log, ref bool ok)
        {
            if (condition)
            {
                log.Add("PASS: " + name);
            }
            else
            {
                log.Add("FAIL: " + name);
                ok = false;
            }
        }

        private static List<string> CheckPackage(string path, List<string> log)
        {
            List<string> names = new List<string>();
            using (ZipArchive zip = ZipFile.OpenRead(path))
            {
                HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (ZipArchiveEntry e in zip.Entries)
                {
                    if (set.Contains(e.FullName)) throw new InvalidOperationException("Duplicate zip entry: " + e.FullName);
                    set.Add(e.FullName);
                    names.Add(e.FullName);
                    if (e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) ||
                        e.FullName.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))
                    {
                        using (Stream s = e.Open())
                        {
                            System.Xml.Linq.XDocument.Load(s);
                        }
                    }
                }
            }
            string[] required = new string[]
            {
                "[Content_Types].xml", "_rels/.rels", "ppt/presentation.xml",
                "ppt/_rels/presentation.xml.rels", "ppt/slideMasters/slideMaster1.xml",
                "ppt/slideLayouts/slideLayout1.xml", "ppt/theme/theme1.xml",
                "ppt/slides/slide1.xml", "ppt/slides/slide2.xml", "ppt/slides/slide3.xml"
            };
            for (int i = 0; i < required.Length; i++)
            {
                if (!names.Contains(required[i])) throw new InvalidOperationException("Missing part: " + required[i]);
            }
            log.Add("Package parts: " + names.Count + " (all XML parsed)");
            return names;
        }

        private static string ReadZipText(string path, string entryName)
        {
            using (ZipArchive zip = ZipFile.OpenRead(path))
            {
                ZipArchiveEntry entry = zip.GetEntry(entryName);
                if (entry == null) return null;
                using (StreamReader reader = new StreamReader(entry.Open(), Encoding.UTF8))
                {
                    return reader.ReadToEnd();
                }
            }
        }

        private static void CheckTimingIdsAndTargets(XDocument slide, XElement timing, XNamespace p,
            string label, List<string> log, ref bool ok)
        {
            List<string> ids = timing.Descendants(p + "cTn")
                .Select(delegate(XElement c) { return (string)c.Attribute("id"); }).ToList();
            Check(ids.Count > 0 &&
                ids.All(delegate(string x) { return !string.IsNullOrEmpty(x); }) &&
                ids.Distinct().Count() == ids.Count, label + " ids unique", log, ref ok);

            HashSet<string> shapeIds = new HashSet<string>(
                slide.Descendants(p + "cNvPr")
                    .Select(delegate(XElement n) { return (string)n.Attribute("id"); })
                    .Where(delegate(string x) { return !string.IsNullOrEmpty(x); }),
                StringComparer.Ordinal);
            List<XElement> targets = timing.Descendants(p + "spTgt").ToList();
            Check(targets.Count > 0 && targets.All(delegate(XElement t)
                { return shapeIds.Contains((string)t.Attribute("spid")); }), label + " targets exist", log, ref ok);
        }

        private static void CheckNativeAnimationExport(string path, List<string> log, ref bool ok)
        {
            XNamespace p = "http://schemas.openxmlformats.org/presentationml/2006/main";
            XNamespace a = "http://schemas.openxmlformats.org/drawingml/2006/main";
            XNamespace p14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
            XNamespace lppt = "urn:lightppt:ext:1";

            XDocument slide = XDocument.Parse(ReadZipText(path, "ppt/slides/slide3.xml"));
            XElement timing = slide.Root.Element(p + "timing");
            XElement extLst = slide.Root.Element(p + "extLst");
            Check(timing != null, "native slide timing", log, ref ok);
            Check(extLst != null && extLst.Descendants(lppt + "slideData").Any(),
                "LightPPT extension retained", log, ref ok);
            if (timing == null) return;

            List<XElement> rootChildren = slide.Root.Elements().ToList();
            int timingIndex = rootChildren.IndexOf(timing);
            int extIndex = extLst == null ? -1 : rootChildren.IndexOf(extLst);
            Check(extIndex >= 0 && timingIndex < extIndex, "native timing precedes extLst", log, ref ok);
            CheckTimingIdsAndTargets(slide, timing, p, "native slide timing", log, ref ok);

            XElement tnLst = timing.Element(p + "tnLst");
            XElement rootCtn = null;
            if (tnLst != null)
            {
                XElement rootPar = tnLst.Element(p + "par");
                if (rootPar != null) rootCtn = rootPar.Element(p + "cTn");
            }
            XElement childTnLst = rootCtn == null ? null : rootCtn.Element(p + "childTnLst");
            XElement seq = childTnLst == null ? null : childTnLst.Element(p + "seq");

            List<XElement> groups = new List<XElement>();
            if (seq != null)
            {
                XElement mainSeq = seq.Element(p + "cTn");
                if (mainSeq != null)
                {
                    XElement sequenceChildren = mainSeq.Element(p + "childTnLst");
                    if (sequenceChildren != null) groups = sequenceChildren.Elements(p + "par").ToList();
                }
            }
            Check(groups.Count >= 2, "native click groups present", log, ref ok);
            if (groups.Count >= 2)
            {
                XElement firstGroupCtn = groups[0].Element(p + "cTn");
                List<XElement> firstConditions = firstGroupCtn.Element(p + "stCondLst").Elements(p + "cond").ToList();
                Check(firstConditions.Any(delegate(XElement c) { return (string)c.Attribute("evt") == "onBegin"; }),
                    "native auto group starts on slide begin", log, ref ok);

                XElement secondGroupCtn = groups[1].Element(p + "cTn");
                List<XElement> secondConditions = secondGroupCtn.Element(p + "stCondLst").Elements(p + "cond").ToList();
                Check(secondConditions.Count == 1 && (string)secondConditions[0].Attribute("delay") == "indefinite",
                    "native click group waits for click", log, ref ok);

                XElement firstBeatCtn = firstGroupCtn.Element(p + "childTnLst").Element(p + "par").Element(p + "cTn");
                XElement firstRow = firstBeatCtn.Element(p + "childTnLst").Element(p + "par").Element(p + "cTn");
                Check((string)firstRow.Attribute("nodeType") == "afterEffect" &&
                    (string)firstRow.Attribute("presetClass") == "entr",
                    "native first effect is automatic", log, ref ok);
            }

            XElement audioNode = childTnLst == null ? null : childTnLst.Element(p + "audio");
            Check(audioNode != null, "native audio timing node", log, ref ok);
            if (audioNode != null)
            {
                XElement audioCtn = audioNode.Element(p + "cMediaNode").Element(p + "cTn");
                XElement audioCond = audioCtn.Element(p + "stCondLst").Element(p + "cond");
                Check((string)audioCond.Attribute("delay") == "indefinite",
                    "native click-only audio waits for click", log, ref ok);
            }

            XElement bldLst = timing.Element(p + "bldLst");
            Check(bldLst != null && bldLst.Elements(p + "bldP").Any(), "native shape build list", log, ref ok);
            Check(bldLst != null && bldLst.Elements(p + "bldP").All(delegate(XElement b)
                { return ((string)b.Attribute("spid")) != null; }), "native shape build references", log, ref ok);

            Check(slide.Descendants(a + "audioFile").Any(), "native audio marker", log, ref ok);
            Check(slide.Descendants(p14 + "media").Any(), "native audio media extension", log, ref ok);

            int generated = slide.Descendants(p + "cNvPr").Count(delegate(XElement n)
            {
                return ((string)n.Attribute("name") ?? "").StartsWith("LPPFX ", StringComparison.Ordinal);
            });
            Check(generated > 0, "native page effect shapes generated", log, ref ok);

            string rels = ReadZipText(path, "ppt/slides/_rels/slide3.xml.rels");
            Check(rels != null && rels.Contains("relationships/media") && rels.Contains("relationships/audio"),
                "native audio relationships", log, ref ok);
        }

        private static void CheckNativeVideoExport(string path, List<string> log, ref bool ok)
        {
            XNamespace p = "http://schemas.openxmlformats.org/presentationml/2006/main";
            XNamespace a = "http://schemas.openxmlformats.org/drawingml/2006/main";
            XNamespace p14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
            XNamespace lppt = "urn:lightppt:ext:1";

            XDocument slide = XDocument.Parse(ReadZipText(path, "ppt/slides/slide1.xml"));
            XElement timing = slide.Root.Element(p + "timing");
            XElement extLst = slide.Root.Element(p + "extLst");
            Check(timing != null, "native video timing", log, ref ok);
            Check(extLst != null && extLst.Descendants(lppt + "slideData").Any(),
                "video LightPPT extension retained", log, ref ok);
            if (timing == null) return;

            List<XElement> rootChildren = slide.Root.Elements().ToList();
            int timingIndex = rootChildren.IndexOf(timing);
            int extIndex = extLst == null ? -1 : rootChildren.IndexOf(extLst);
            Check(extIndex >= 0 && timingIndex < extIndex, "video timing precedes extLst", log, ref ok);
            CheckTimingIdsAndTargets(slide, timing, p, "native video timing", log, ref ok);

            XElement rootCtn = timing.Element(p + "tnLst").Element(p + "par").Element(p + "cTn");
            XElement videoNode = rootCtn.Element(p + "childTnLst").Element(p + "video");
            Check(videoNode != null, "native video timing node", log, ref ok);
            if (videoNode != null)
            {
                XElement videoCtn = videoNode.Element(p + "cMediaNode").Element(p + "cTn");
                XElement videoCond = videoCtn.Element(p + "stCondLst").Element(p + "cond");
                Check((string)videoCond.Attribute("delay") == "0" &&
                    (string)videoCtn.Attribute("repeatCount") == "indefinite",
                    "native video autoplay and loop", log, ref ok);
            }

            Check(slide.Descendants(a + "videoFile").Any(), "native video marker", log, ref ok);
            Check(slide.Descendants(p14 + "media").Any(), "native video media extension", log, ref ok);
            Check(slide.Descendants(a + "hlinkClick").Any(delegate(XElement h)
                { return (string)h.Attribute("action") == "ppaction://media"; }), "native video media action", log, ref ok);

            string rels = ReadZipText(path, "ppt/slides/_rels/slide1.xml.rels");
            Check(rels != null && rels.Contains("relationships/media") && rels.Contains("relationships/video"),
                "native video relationships", log, ref ok);
        }

        private static PresentationModel BuildSample()
        {
            PresentationModel pres = new PresentationModel();
            pres.Width = 960;
            pres.Height = 540;

            SlideModel s1 = new SlideModel();
            s1.Background = "#F5F7FB";

            ElementModel title = new ElementModel();
            title.Kind = ElementKind.Text;
            title.X = 80;
            title.Y = 54;
            title.W = 740;
            title.H = 120;
            title.Text = "欢迎使用轻PPT\n轻量演示编辑器";
            title.FontFamily = "Microsoft YaHei";
            title.FontSize = 40;
            title.Bold = true;
            title.TextColor = "#0F172A";
            title.VAlign = VAlign.Top;
            s1.Elements.Add(title);

            ElementModel rr = new ElementModel();
            rr.Kind = ElementKind.RoundedRect;
            rr.X = 80;
            rr.Y = 230;
            rr.W = 250;
            rr.H = 120;
            rr.Fill = "#DBEAFE";
            rr.Stroke = "#2F6BFF";
            rr.StrokeWidth = 2;
            rr.Text = "圆角矩形";
            rr.FontSize = 22;
            rr.Bold = true;
            rr.HAlign = HAlign.Center;
            rr.VAlign = VAlign.Middle;
            rr.TextColor = "#1E3A8A";
            s1.Elements.Add(rr);

            ElementModel ellipse = new ElementModel();
            ellipse.Kind = ElementKind.Ellipse;
            ellipse.X = 370;
            ellipse.Y = 230;
            ellipse.W = 150;
            ellipse.H = 150;
            ellipse.Fill = "#FDE68A";
            ellipse.Stroke = "#F59E0B";
            ellipse.StrokeWidth = 1.5;
            ellipse.Text = "椭圆";
            ellipse.FontSize = 22;
            ellipse.HAlign = HAlign.Center;
            ellipse.VAlign = VAlign.Middle;
            s1.Elements.Add(ellipse);

            ElementModel tri = new ElementModel();
            tri.Kind = ElementKind.Triangle;
            tri.X = 560;
            tri.Y = 235;
            tri.W = 160;
            tri.H = 130;
            tri.Fill = "#FCE7F3";
            tri.Stroke = "#DB2777";
            tri.StrokeWidth = 1.5;
            tri.Text = "三角形";
            tri.FontSize = 20;
            tri.HAlign = HAlign.Center;
            tri.VAlign = VAlign.Bottom;
            s1.Elements.Add(tri);

            ElementModel line = new ElementModel();
            line.Kind = ElementKind.Line;
            line.X = 80;
            line.Y = 410;
            line.W = 640;
            line.H = 2;
            line.FlipH = true;
            line.Stroke = "#334155";
            line.StrokeWidth = 3;
            s1.Elements.Add(line);

            ElementModel img = new ElementModel();
            img.Kind = ElementKind.Image;
            img.X = 760;
            img.Y = 330;
            img.W = 150;
            img.H = 94;
            img.ImageData = CreateSamplePng();
            img.ImageExt = "png";
            s1.Elements.Add(img);
            pres.Slides.Add(s1);

            SlideModel s2 = new SlideModel();
            s2.Background = "#0F172A";
            ElementModel body = new ElementModel();
            body.Kind = ElementKind.Text;
            body.X = 100;
            body.Y = 100;
            body.W = 760;
            body.H = 250;
            body.Text = "第二页\n• 支持项目符号与自动换行\n• 图片会被嵌入 .pptx 文件\n• 保存后可用 PowerPoint / WPS 继续编辑";
            body.FontSize = 30;
            body.TextColor = "#F8FAFC";
            body.HAlign = HAlign.Left;
            body.VAlign = VAlign.Middle;
            s2.Elements.Add(body);

            ElementModel bar = new ElementModel();
            bar.Kind = ElementKind.Rect;
            bar.X = 100;
            bar.Y = 400;
            bar.W = 760;
            bar.H = 12;
            bar.Fill = "#38BDF8";
            bar.StrokeWidth = 0;
            s2.Elements.Add(bar);
            pres.Slides.Add(s2);

            SlideModel s3 = new SlideModel();
            s3.Background = "#FFFFFF";

            ElementModel chart = new ElementModel();
            chart.Kind = ElementKind.Chart;
            chart.X = 64;
            chart.Y = 62;
            chart.W = 520;
            chart.H = 330;
            chart.ChartType = ChartKind.Column;
            chart.ChartTitle = "季度收入（万元）";
            chart.ChartCategories = new List<string>(new string[] { "Q1", "Q2", "Q3", "Q4" });
            chart.ChartSeries = new List<ChartSeries>();
            ChartSeries income = new ChartSeries();
            income.Name = "收入";
            income.Values = new List<double>(new double[] { 640, 705, 820, 968 });
            chart.ChartSeries.Add(income);
            ChartSeries cost = new ChartSeries();
            cost.Name = "成本";
            cost.Values = new List<double>(new double[] { 420, 460, 510, 580 });
            chart.ChartSeries.Add(cost);
            s3.Elements.Add(chart);

            ElementModel audio = new ElementModel();
            audio.Kind = ElementKind.Audio;
            audio.X = 636;
            audio.Y = 96;
            audio.W = 260;
            audio.H = 84;
            audio.MediaData = CreateSampleWav();
            audio.MediaExt = "wav";
            audio.MediaName = "提示音.wav";
            audio.AutoPlay = false;
            audio.Loop = false;
            audio.ImageData = MediaCardRenderer.RenderToPng(audio);
            audio.ImageExt = "png";
            s3.Elements.Add(audio);

            ElementModel caption = new ElementModel();
            caption.Kind = ElementKind.Text;
            caption.X = 64;
            caption.Y = 418;
            caption.W = 820;
            caption.H = 70;
            caption.Text = "图表可在属性面板中编辑；音频在放映时点击播放。\n动画、媒体与页面特效会同时写入 PowerPoint/WPS 原生可播放结构。";
            caption.FontSize = 20;
            caption.TextColor = "#475569";
            caption.HAlign = HAlign.Left;
            caption.VAlign = VAlign.Middle;
            s3.Elements.Add(caption);

            AnimationModel chartIn = new AnimationModel();
            chartIn.TargetElementId = chart.Id;
            chartIn.Effect = AnimationEffect.FadeIn;
            chartIn.Trigger = AnimationTrigger.Auto;
            chartIn.DurationMs = 700;
            s3.Animations.Add(chartIn);
            AnimationModel audioIn = new AnimationModel();
            audioIn.TargetElementId = audio.Id;
            audioIn.Effect = AnimationEffect.FadeIn;
            audioIn.Trigger = AnimationTrigger.OnClick;
            audioIn.DurationMs = 500;
            s3.Animations.Add(audioIn);
            AnimationModel fireworks = new AnimationModel();
            fireworks.TargetElementId = null;
            fireworks.Effect = AnimationEffect.Fireworks;
            fireworks.Trigger = AnimationTrigger.OnClick;
            fireworks.DurationMs = 3500;
            s3.Animations.Add(fireworks);
            pres.Slides.Add(s3);
            return pres;
        }

        private static byte[] CreateSampleWav()
        {
            const int sampleRate = 22050;
            const int seconds = 1;
            const short channels = 1;
            const short bits = 16;
            int samples = sampleRate * seconds;
            int dataSize = samples * channels * bits / 8;
            using (MemoryStream ms = new MemoryStream())
            using (BinaryWriter w = new BinaryWriter(ms))
            {
                w.Write(Encoding.ASCII.GetBytes("RIFF"));
                w.Write(36 + dataSize);
                w.Write(Encoding.ASCII.GetBytes("WAVE"));
                w.Write(Encoding.ASCII.GetBytes("fmt "));
                w.Write(16);
                w.Write((short)1);
                w.Write(channels);
                w.Write(sampleRate);
                w.Write(sampleRate * channels * bits / 8);
                w.Write((short)(channels * bits / 8));
                w.Write(bits);
                w.Write(Encoding.ASCII.GetBytes("data"));
                w.Write(dataSize);
                for (int i = 0; i < samples; i++)
                {
                    double t = i / (double)sampleRate;
                    double edge = Math.Min(1.0, Math.Min(i / 400.0, (samples - i) / 400.0));
                    double value = Math.Sin(2.0 * Math.PI * 440.0 * t) * 0.22 * edge;
                    w.Write((short)(value * short.MaxValue));
                }
                w.Flush();
                return ms.ToArray();
            }
        }

        private static void RemoveSlideExtensions(string source, string dest)
        {
            XNamespace ps = "http://schemas.openxmlformats.org/presentationml/2006/main";
            if (File.Exists(dest)) File.Delete(dest);
            using (ZipArchive input = ZipFile.OpenRead(source))
            using (ZipArchive output = ZipFile.Open(dest, ZipArchiveMode.Create))
            {
                for (int i = 0; i < input.Entries.Count; i++)
                {
                    ZipArchiveEntry entry = input.Entries[i];
                    ZipArchiveEntry target = output.CreateEntry(entry.FullName);
                    using (Stream inStream = entry.Open())
                    using (Stream outStream = target.Open())
                    {
                        if (entry.FullName.StartsWith("ppt/slides/slide", StringComparison.OrdinalIgnoreCase) &&
                            entry.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                        {
                            XDocument doc = XDocument.Load(inStream);
                            XElement ext = doc.Root == null ? null : doc.Root.Element(ps + "extLst");
                            if (ext != null) ext.Remove();
                            doc.Save(outStream);
                        }
                        else
                        {
                            inStream.CopyTo(outStream);
                        }
                    }
                }
            }
        }

        private static byte[] CreateSamplePng()
        {
            const int w = 320;
            const int h = 200;
            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                LinearGradientBrush grad = new LinearGradientBrush();
                grad.StartPoint = new Point(0, 0);
                grad.EndPoint = new Point(1, 1);
                grad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#60A5FA"), 0));
                grad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#7C3AED"), 1));
                dc.DrawRectangle(grad, null, new Rect(0, 0, w, h));
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)), null,
                    new Point(270, 40), 80, 80);
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)), null,
                    new Point(40, 175), 70, 70);
                FormattedText ft = new FormattedText("LitePPT", CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, new Typeface("Segoe UI"), 42, Brushes.White, 1.0);
                dc.DrawText(ft, new Point(28, 72));
            }
            RenderTargetBitmap bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(dv);
            PngBitmapEncoder enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using (MemoryStream ms = new MemoryStream())
            {
                enc.Save(ms);
                return ms.ToArray();
            }
        }
    }
}
