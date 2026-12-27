using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace LightPPT
{
    /// <summary>
    /// Reads animation, transition and media information from standard PowerPoint
    /// and WPS Office XML. LightPPT's own extension data is not the only source:
    /// WPS Office removes unknown slide-level extensions when it saves a deck, so
    /// the native p:timing tree must remain usable on its own.
    /// </summary>
    public static partial class PptxIO
    {
        private static readonly XNamespace P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
        private static readonly XNamespace Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";

        private sealed class NativeAnimationEntry
        {
            public AnimationModel Animation;
            public XElement Group;
            public string TargetShapeId;
            public string PresetClass;
            public int PresetId;
            public bool IsTextRange;
        }

        private static List<AnimationModel> ParseNativeAnimations(XDocument slideDoc, SlideModel slide,
            Dictionary<string, ElementModel> shapeById)
        {
            List<AnimationModel> result = new List<AnimationModel>();
            if (slideDoc == null || slideDoc.Root == null || slide == null) return result;
            XElement timing = slideDoc.Root.Element(P + "timing");
            if (timing == null) return result;

            XElement mainSeq = FindNativeMainSequence(timing);
            if (mainSeq == null) return result;
            XElement seqChildren = mainSeq.Element(P + "childTnLst");
            if (seqChildren == null) return result;

            List<NativeAnimationEntry> entries = new List<NativeAnimationEntry>();
            foreach (XElement group in seqChildren.Elements(P + "par"))
            {
                XElement groupCtn = group.Element(P + "cTn");
                if (groupCtn == null) continue;
                bool groupAuto = HasNativeAutoStart(groupCtn);
                int rowIndex = 0;
                foreach (XElement rowCtn in groupCtn.Descendants(P + "cTn"))
                {
                    string presetText = (string)rowCtn.Attribute("presetID");
                    if (presetText == null) continue;
                    int presetId;
                    if (!int.TryParse(presetText, NumberStyles.Integer, CultureInfo.InvariantCulture, out presetId))
                        continue;
                    bool isFirstRow = rowIndex == 0;
                    rowIndex++;

                    string targetShapeId;
                    ElementModel target;
                    bool isTextRange;
                    if (!TryFindNativeAnimationTarget(rowCtn, shapeById, out targetShapeId, out target, out isTextRange))
                        continue;
                    // The editor animates whole shapes. WPS often writes both a
                    // whole-shape row and a text-range row for the same effect; the
                    // text-range row is removed below when the whole-shape row exists.
                    if (isTextRange && string.IsNullOrEmpty(target.Text)) continue;

                    string presetClass = (string)rowCtn.Attribute("presetClass") ?? "";
                    int presetSubtype;
                    int.TryParse((string)rowCtn.Attribute("presetSubtype") ?? "",
                        NumberStyles.Integer, CultureInfo.InvariantCulture, out presetSubtype);

                    AnimationEffect effect;
                    if (!TryMapNativeAnimationEffect(presetClass, presetId, presetSubtype, rowCtn, out effect))
                        continue;

                    string motionPath = null;
                    string motionPathEditMode = "relative";
                    string motionPathOrigin = "layout";
                    if (effect == AnimationEffect.MotionPath)
                    {
                        XElement animMotion = rowCtn.Descendants(P + "animMotion").FirstOrDefault();
                        if (animMotion == null) continue;
                        motionPath = (string)animMotion.Attribute("path");
                        if (string.IsNullOrEmpty(motionPath)) continue;
                        motionPathEditMode = (string)animMotion.Attribute("pathEditMode");
                        if (string.IsNullOrEmpty(motionPathEditMode)) motionPathEditMode = "relative";
                        motionPathOrigin = (string)animMotion.Attribute("origin");
                        if (string.IsNullOrEmpty(motionPathOrigin)) motionPathOrigin = "layout";
                    }

                    AnimationTrigger trigger;
                    if (!TryMapNativeTrigger((string)rowCtn.Attribute("nodeType"), out trigger))
                    {
                        if (groupAuto) trigger = AnimationTrigger.Auto;
                        else trigger = isFirstRow ? AnimationTrigger.OnClick : AnimationTrigger.Auto;
                    }

                    AnimationModel animation = new AnimationModel();
                    animation.TargetElementId = target.Id;
                    animation.Effect = effect;
                    animation.Trigger = trigger;
                    animation.DurationMs = ReadNativeAnimationDuration(rowCtn);
                    if (effect == AnimationEffect.MotionPath)
                    {
                        animation.MotionPath = motionPath;
                        animation.MotionPathEditMode = motionPathEditMode;
                        animation.MotionPathOrigin = motionPathOrigin;
                        animation.MotionPathPresetId = presetId;
                        animation.MotionPathPresetSubtype = presetSubtype;
                    }

                    NativeAnimationEntry entry = new NativeAnimationEntry();
                    entry.Animation = animation;
                    entry.Group = groupCtn;
                    entry.TargetShapeId = targetShapeId;
                    entry.PresetClass = presetClass;
                    entry.PresetId = presetId;
                    entry.IsTextRange = isTextRange;
                    entries.Add(entry);
                }
            }

            // Drop text-range duplicates when a whole-shape row with the same
            // native preset exists in the same click group. Text-only animations
            // are still imported (as whole-shape animations) when no duplicate
            // whole-shape row exists.
            HashSet<NativeAnimationEntry> skipped = new HashSet<NativeAnimationEntry>();
            for (int i = 0; i < entries.Count; i++)
            {
                NativeAnimationEntry textEntry = entries[i];
                if (!textEntry.IsTextRange) continue;
                for (int j = 0; j < entries.Count; j++)
                {
                    NativeAnimationEntry wholeEntry = entries[j];
                    if (i == j || wholeEntry.IsTextRange) continue;
                    if (!ReferenceEquals(textEntry.Group, wholeEntry.Group)) continue;
                    if (!string.Equals(textEntry.TargetShapeId, wholeEntry.TargetShapeId, StringComparison.Ordinal)) continue;
                    if (textEntry.PresetId != wholeEntry.PresetId) continue;
                    if (!string.Equals(textEntry.PresetClass, wholeEntry.PresetClass, StringComparison.OrdinalIgnoreCase)) continue;
                    skipped.Add(textEntry);
                    break;
                }
            }

            for (int i = 0; i < entries.Count; i++)
            {
                if (!skipped.Contains(entries[i])) result.Add(entries[i].Animation);
            }
            return result;
        }

        private static XElement FindNativeMainSequence(XElement timing)
        {
            foreach (XElement seq in timing.Descendants(P + "seq"))
            {
                XElement ctn = seq.Element(P + "cTn");
                if (ctn != null && string.Equals((string)ctn.Attribute("nodeType"), "mainSeq", StringComparison.Ordinal))
                    return ctn;
            }
            return null;
        }

        private static bool HasNativeAutoStart(XElement groupCtn)
        {
            XElement stCondLst = groupCtn.Element(P + "stCondLst");
            if (stCondLst == null) return false;
            foreach (XElement cond in stCondLst.Elements(P + "cond"))
            {
                if (string.Equals((string)cond.Attribute("evt"), "onBegin", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static bool TryFindNativeAnimationTarget(XElement rowCtn, Dictionary<string, ElementModel> shapeById,
            out string shapeId, out ElementModel target, out bool isTextRange)
        {
            shapeId = null;
            target = null;
            isTextRange = false;
            ElementModel firstTextTarget = null;
            string firstTextShapeId = null;
            foreach (XElement spTgt in rowCtn.Descendants(P + "spTgt"))
            {
                string sid = (string)spTgt.Attribute("spid");
                if (string.IsNullOrEmpty(sid)) continue;
                ElementModel candidate;
                if (!shapeById.TryGetValue(sid, out candidate)) continue;
                bool textRange = spTgt.Element(P + "txEl") != null;
                if (!textRange)
                {
                    shapeId = sid;
                    target = candidate;
                    isTextRange = false;
                    return true;
                }
                if (firstTextTarget == null)
                {
                    firstTextTarget = candidate;
                    firstTextShapeId = sid;
                }
            }
            if (firstTextTarget != null)
            {
                shapeId = firstTextShapeId;
                target = firstTextTarget;
                isTextRange = true;
                return true;
            }
            return false;
        }

        private static bool TryMapNativeTrigger(string nodeType, out AnimationTrigger trigger)
        {
            trigger = AnimationTrigger.OnClick;
            if (string.IsNullOrEmpty(nodeType)) return false;
            if (string.Equals(nodeType, "clickEffect", StringComparison.OrdinalIgnoreCase))
            {
                trigger = AnimationTrigger.OnClick;
                return true;
            }
            if (string.Equals(nodeType, "withEffect", StringComparison.OrdinalIgnoreCase))
            {
                trigger = AnimationTrigger.WithPrevious;
                return true;
            }
            if (string.Equals(nodeType, "afterEffect", StringComparison.OrdinalIgnoreCase))
            {
                trigger = AnimationTrigger.Auto;
                return true;
            }
            return false;
        }

        private static bool TryMapNativeAnimationEffect(string presetClass, int presetId, int presetSubtype,
            XElement rowCtn, out AnimationEffect effect)
        {
            effect = AnimationEffect.FadeIn;
            string cls = (presetClass ?? "").Trim().ToLowerInvariant();
            if (cls == "entr")
            {
                if (presetId == 1) { effect = AnimationEffect.Appear; return true; }
                if (presetId == 2)
                {
                    if (presetSubtype == 1) effect = AnimationEffect.FlyInTop;
                    else if (presetSubtype == 2) effect = AnimationEffect.FlyInRight;
                    else if (presetSubtype == 8) effect = AnimationEffect.FlyInLeft;
                    else effect = AnimationEffect.FlyInBottom;
                    return true;
                }
                if (presetId == 10) { effect = AnimationEffect.FadeIn; return true; }
                if (presetId == 23 || presetId == 53) { effect = AnimationEffect.ZoomIn; return true; }
                // Wipe, split, wheel, box and other native entrance families:
                // use the closest lightweight entrance until they get dedicated
                // renderers in the lightweight editor.
                effect = AnimationEffect.FadeIn;
                return true;
            }
            if (cls == "exit")
            {
                if (presetId == 10) { effect = AnimationEffect.FadeOut; return true; }
                if (presetId == 23 || presetId == 53) { effect = AnimationEffect.ZoomOut; return true; }
                effect = AnimationEffect.FadeOut;
                return true;
            }
            if (cls == "emph")
            {
                if (presetId == 8) { effect = AnimationEffect.Spin; return true; }
                if (presetId == 6) { effect = AnimationEffect.Pulse; return true; }
                effect = AnimationEffect.Pulse;
                return true;
            }
            if (cls == "path")
            {
                effect = AnimationEffect.MotionPath;
                return true;
            }

            // Fall back to the XML behaviors when a producer omits presetClass.
            if (rowCtn.Descendants(P + "animScale").Any())
            {
                effect = AnimationEffect.Pulse;
                return true;
            }
            if (rowCtn.Descendants(P + "animRot").Any())
            {
                effect = AnimationEffect.Spin;
                return true;
            }
            foreach (XElement animEffect in rowCtn.Descendants(P + "animEffect"))
            {
                string transition = (string)animEffect.Attribute("transition");
                if (string.Equals(transition, "out", StringComparison.OrdinalIgnoreCase))
                {
                    effect = AnimationEffect.FadeOut;
                    return true;
                }
                if (string.Equals(transition, "in", StringComparison.OrdinalIgnoreCase))
                {
                    effect = AnimationEffect.FadeIn;
                    return true;
                }
            }
            if (rowCtn.Descendants(P + "set").Any())
            {
                effect = AnimationEffect.FadeIn;
                return true;
            }
            return false;
        }

        private static int ReadNativeAnimationDuration(XElement rowCtn)
        {
            int best = 0;
            int value;
            if (int.TryParse((string)rowCtn.Attribute("dur"), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out value) && value > best)
                best = value;
            foreach (XElement ctn in rowCtn.Descendants(P + "cTn"))
            {
                if (int.TryParse((string)ctn.Attribute("dur"), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out value) && value > best)
                    best = value;
            }
            if (best <= 0) best = 500;
            string autoRev = (string)rowCtn.Attribute("autoRev");
            if (string.Equals(autoRev, "1", StringComparison.Ordinal) ||
                string.Equals(autoRev, "true", StringComparison.OrdinalIgnoreCase))
                best *= 2;
            if (best < 100) best = 100;
            if (best > 60000) best = 60000;
            return best;
        }

        // ------------------------------------------------------------------
        // Native media and transition import
        // ------------------------------------------------------------------

        private static void ApplyNativeSlideTransition(XDocument slideDoc, SlideModel slide)
        {
            if (slideDoc == null || slideDoc.Root == null || slide == null) return;
            XElement transition = FindNativeSlideTransition(slideDoc);
            if (transition == null) return;
            XElement effect = null;
            foreach (XElement child in transition.Elements())
            {
                if (child.Name.Namespace != P) continue;
                if (child.Name.LocalName == "sndAc" || child.Name.LocalName == "extLst") continue;
                effect = child;
                break;
            }
            if (effect == null) return;
            string key = MapNativeTransitionKey(effect);
            if (key == null)
            {
                slide.TransitionEffect = SlideTransitionCatalog.Other;
                slide.TransitionRawEffect = effect.ToString(SaveOptions.DisableFormatting);
            }
            else
            {
                slide.TransitionEffect = key;
                slide.TransitionRawEffect = "";
            }
            slide.TransitionDurationMs = ParseNativeTransitionDuration(transition);
        }

        private static XElement FindNativeSlideTransition(XDocument slideDoc)
        {
            if (slideDoc == null || slideDoc.Root == null) return null;
            XElement direct = slideDoc.Root.Element(P + "transition");
            if (direct != null) return direct;
            foreach (XElement alt in slideDoc.Root.Elements(Mc + "AlternateContent"))
            {
                XElement choice = alt.Element(Mc + "Choice");
                if (choice != null)
                {
                    XElement transition = choice.Element(P + "transition");
                    if (transition != null) return transition;
                }
                XElement fallback = alt.Element(Mc + "Fallback");
                if (fallback != null)
                {
                    XElement transition = fallback.Element(P + "transition");
                    if (transition != null) return transition;
                }
            }
            return null;
        }

        private static string MapNativeTransitionKey(XElement effect)
        {
            string name = effect.Name.LocalName.ToLowerInvariant();
            if (name == "fade")
            {
                string thru = (string)effect.Attribute("thruBlk");
                return string.Equals(thru, "1", StringComparison.Ordinal) ||
                       string.Equals(thru, "true", StringComparison.OrdinalIgnoreCase)
                    ? "fade-black"
                    : "fade";
            }
            if (name == "push" || name == "wipe" || name == "cover" || name == "pull")
            {
                string direction = NativeTransitionDirection(effect, "l");
                if (direction == null) return null;
                if (name == "pull") return "reveal-" + direction;
                return name + "-" + direction;
            }
            if (name == "cut") return "cut";
            if (name == "dissolve") return "dissolve";
            if (name == "split")
            {
                string orient = ((string)effect.Attribute("orient") ?? "horz").ToLowerInvariant();
                if (orient != "horz" && orient != "vert") orient = "horz";
                string dir = ((string)effect.Attribute("dir") ?? "out").ToLowerInvariant();
                if (dir != "in" && dir != "out") dir = "out";
                return "split-" + (orient == "horz" ? "horizontal-" : "vertical-") + dir;
            }
            if (name == "zoom")
            {
                string dir = ((string)effect.Attribute("dir") ?? "in").ToLowerInvariant();
                if (dir != "in" && dir != "out") return null;
                return "zoom-" + dir;
            }
            return null;
        }

        private static string NativeTransitionDirection(XElement effect, string fallback)
        {
            string dir = ((string)effect.Attribute("dir") ?? fallback).ToLowerInvariant();
            if (dir == "l") return "left";
            if (dir == "r") return "right";
            if (dir == "u") return "up";
            if (dir == "d") return "down";
            return null;
        }

        private static int ParseNativeTransitionDuration(XElement transition)
        {
            int duration;
            if (int.TryParse((string)transition.Attribute(P14 + "dur"), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out duration))
            {
                if (duration < 100) duration = 100;
                if (duration > 10000) duration = 10000;
                return duration;
            }
            string spd = ((string)transition.Attribute("spd") ?? "").ToLowerInvariant();
            if (spd == "fast") return 500;
            if (spd == "med") return 750;
            if (spd == "slow") return 1000;
            return 700;
        }

        private static void AppendNativeSlideTransition(StringBuilder sb, SlideModel slide)
        {
            if (slide == null || string.IsNullOrEmpty(slide.TransitionEffect)) return;
            string key = slide.TransitionEffect;
            string speed = slide.TransitionDurationMs <= 600 ? "fast" :
                (slide.TransitionDurationMs <= 900 ? "med" : "slow");
            sb.Append("<p:transition spd=\"").Append(speed).Append("\">");
            if (string.Equals(key, SlideTransitionCatalog.Other, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrEmpty(slide.TransitionRawEffect))
            {
                sb.Append(slide.TransitionRawEffect);
            }
            else
            {
                sb.Append(BuildNativeTransitionEffect(key));
            }
            sb.Append("</p:transition>");
        }

        private static string BuildNativeTransitionEffect(string key)
        {
            key = string.IsNullOrEmpty(key) ? "fade" : key;
            switch (key)
            {
                case "fade": return "<p:fade/>";
                case "fade-black": return "<p:fade thruBlk=\"1\"/>";
                case "push-left": return "<p:push dir=\"l\"/>";
                case "push-right": return "<p:push dir=\"r\"/>";
                case "push-up": return "<p:push dir=\"u\"/>";
                case "push-down": return "<p:push dir=\"d\"/>";
                case "wipe-left": return "<p:wipe dir=\"l\"/>";
                case "wipe-right": return "<p:wipe dir=\"r\"/>";
                case "wipe-up": return "<p:wipe dir=\"u\"/>";
                case "wipe-down": return "<p:wipe dir=\"d\"/>";
                case "split-horizontal-in": return "<p:split orient=\"horz\" dir=\"in\"/>";
                case "split-horizontal-out": return "<p:split orient=\"horz\" dir=\"out\"/>";
                case "split-vertical-in": return "<p:split orient=\"vert\" dir=\"in\"/>";
                case "split-vertical-out": return "<p:split orient=\"vert\" dir=\"out\"/>";
                case "cover-left": return "<p:cover dir=\"l\"/>";
                case "cover-right": return "<p:cover dir=\"r\"/>";
                case "cover-up": return "<p:cover dir=\"u\"/>";
                case "cover-down": return "<p:cover dir=\"d\"/>";
                case "reveal-left": return "<p:pull dir=\"l\"/>";
                case "reveal-right": return "<p:pull dir=\"r\"/>";
                case "reveal-up": return "<p:pull dir=\"u\"/>";
                case "reveal-down": return "<p:pull dir=\"d\"/>";
                case "cut": return "<p:cut/>";
                case "dissolve": return "<p:dissolve/>";
                case "zoom-in": return "<p:zoom dir=\"in\"/>";
                case "zoom-out": return "<p:zoom dir=\"out\"/>";
                default: return "<p:fade/>";
            }
        }

        private static ElementModel TryParseNativeMediaPicture(XElement node, string slidePart,
            Dictionary<string, RelInfo> slideRels, LoadContext ctx)
        {
            XElement nvPicPr = node.Element(P + "nvPicPr");
            XElement nvPr = nvPicPr == null ? null : nvPicPr.Element(P + "nvPr");
            if (nvPr == null) return null;

            XElement mediaFile = nvPr.Element(A + "videoFile");
            ElementKind kind = ElementKind.Video;
            string linkId = null;
            if (mediaFile != null)
            {
                linkId = (string)mediaFile.Attribute(R + "link");
            }
            else
            {
                mediaFile = nvPr.Element(A + "audioFile");
                if (mediaFile == null) return null;
                kind = ElementKind.Audio;
                linkId = (string)mediaFile.Attribute(R + "link");
            }

            string embedId = null;
            XElement extLst = nvPr.Element(P + "extLst");
            if (extLst != null)
            {
                foreach (XElement ext in extLst.Elements(P + "ext"))
                {
                    if ((string)ext.Attribute("uri") != "{DAA4B4D4-6D71-4841-9C94-3DE7FCFB9230}") continue;
                    XElement media = ext.Element(P14 + "media");
                    if (media != null)
                    {
                        embedId = (string)media.Attribute(R + "embed");
                        break;
                    }
                }
            }

            RelInfo rawRel = null;
            string rawRelId = !string.IsNullOrEmpty(embedId) ? embedId : linkId;
            if (!string.IsNullOrEmpty(rawRelId) && slideRels.TryGetValue(rawRelId, out rawRel) && rawRel.External)
                rawRel = null;
            if (rawRel == null && !string.IsNullOrEmpty(linkId) &&
                slideRels.TryGetValue(linkId, out rawRel) && rawRel.External)
                rawRel = null;
            if (rawRel == null) return null;

            string mediaPart = NormalizePart(ResolveTarget(slidePart, rawRel.Target));
            byte[] rawBytes = GetEntryBytes(ctx.Zip, mediaPart);
            if (rawBytes == null || rawBytes.Length == 0) return null;

            XElement spPr = node.Element(P + "spPr");
            XElement xfrm = spPr == null ? null : spPr.Element(A + "xfrm");
            double x, y, w, h;
            bool flipH, flipV;
            if (!TryReadXfrm(xfrm, out x, out y, out w, out h, out flipH, out flipV)) return null;
            if (w <= 0 || h <= 0) return null;

            ElementModel e = new ElementModel();
            e.Kind = kind;
            e.X = x;
            e.Y = y;
            e.W = w;
            e.H = h;
            e.Fill = "";
            e.StrokeWidth = 0;
            e.MediaData = rawBytes;
            string mediaExt = MediaUtil.NormalizeExt(Path.GetExtension(mediaPart));
            e.MediaExt = mediaExt ?? "bin";
            e.MediaName = Path.GetFileName(mediaPart);
            e.AutoPlay = false;
            e.Loop = false;

            ExtractNativeMediaPoster(node, slidePart, slideRels, ctx, e);
            return e;
        }

        private static void ExtractNativeMediaPoster(XElement node, string slidePart,
            Dictionary<string, RelInfo> slideRels, LoadContext ctx, ElementModel e)
        {
            XElement blipFill = node.Element(P + "blipFill");
            XElement blip = blipFill == null ? null : blipFill.Element(A + "blip");
            string posterRelId = blip == null ? null : (string)blip.Attribute(R + "embed");
            if (!string.IsNullOrEmpty(posterRelId))
            {
                RelInfo rel;
                if (slideRels.TryGetValue(posterRelId, out rel) && !rel.External)
                {
                    string posterPart = NormalizePart(ResolveTarget(slidePart, rel.Target));
                    byte[] posterBytes = GetEntryBytes(ctx.Zip, posterPart);
                    byte[] normalized;
                    string posterExt;
                    int iw, ih;
                    if (posterBytes != null && ImageUtil.TryNormalize(posterBytes, out normalized, out posterExt, out iw, out ih))
                    {
                        e.ImageData = normalized;
                        e.ImageExt = posterExt;
                        return;
                    }
                }
            }
            try
            {
                e.ImageData = MediaCardRenderer.RenderToPng(e);
                e.ImageExt = "png";
            }
            catch
            {
                e.ImageData = null;
                e.ImageExt = "png";
            }
        }

        private static void ApplyNativeMediaTimingFlags(XDocument slideDoc, SlideModel slide,
            Dictionary<string, ElementModel> shapeById)
        {
            if (slideDoc == null || slideDoc.Root == null || slide == null) return;
            XElement timing = slideDoc.Root.Element(P + "timing");
            if (timing == null) return;
            foreach (XElement node in timing.Descendants())
            {
                if (node.Name != P + "video" && node.Name != P + "audio") continue;
                XElement media = node.Element(P + "cMediaNode");
                if (media == null) continue;
                XElement ctn = media.Element(P + "cTn");
                XElement target = media.Element(P + "tgtEl");
                if (ctn == null || target == null) continue;
                XElement spTgt = target.Element(P + "spTgt");
                if (spTgt == null) continue;
                string shapeId = (string)spTgt.Attribute("spid");
                ElementModel e;
                if (string.IsNullOrEmpty(shapeId) || !shapeById.TryGetValue(shapeId, out e) || !e.IsMedia) continue;

                bool autoPlay = false;
                XElement stCondLst = ctn.Element(P + "stCondLst");
                if (stCondLst != null)
                {
                    foreach (XElement cond in stCondLst.Elements(P + "cond"))
                    {
                        if (string.Equals((string)cond.Attribute("delay"), "0", StringComparison.Ordinal))
                        {
                            autoPlay = true;
                            break;
                        }
                    }
                }
                e.AutoPlay = autoPlay;
                e.Loop = string.Equals((string)ctn.Attribute("repeatCount"), "indefinite",
                    StringComparison.OrdinalIgnoreCase);
            }
        }
    }
}
