using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace LightPPT
{
    /// <summary>
    /// Writes PowerPoint-native media markers and animation timing in addition to
    /// the LightPPT extension data. The custom extension remains the source for
    /// LightPPT's own editor; the standard nodes make media playable and object
    /// animations playable in Microsoft PowerPoint and WPS Office.
    /// </summary>
    public static partial class PptxIO
    {
        private enum NativeTriggerKind
        {
            Click,
            WithPrevious,
            AfterPrevious
        }

        private abstract class NativeEffectSpec
        {
            public int ShapeId;
            public bool IsShape;
            public string NodeType;
            public bool AutoReverse;
            public abstract int PresetId { get; }
            public abstract string PresetClass { get; }
            public abstract int PresetSubtype { get; }
            public abstract int NativeDurationMs { get; }
            public abstract void AppendBehaviors(StringBuilder sb, ref int nextId);
        }

        private sealed class NativeObjectEffectSpec : NativeEffectSpec
        {
            public AnimationEffect EffectType;
            public int RequestedDurationMs;
            public int MotionPathPresetId = 63;
            public int MotionPathPresetSubtype = 0;
            public string MotionPathData = "";
            public string MotionPathEditMode = "relative";
            public string MotionPathOrigin = "layout";

            public NativeObjectEffectSpec(int shapeId, bool isShape, AnimationEffect effect, int durationMs)
            {
                ShapeId = shapeId;
                IsShape = isShape;
                EffectType = effect;
                RequestedDurationMs = Math.Max(1, Math.Min(60000, durationMs));
                AutoReverse = effect == AnimationEffect.Pulse;
            }

            public override int PresetId
            {
                get
                {
                    switch (EffectType)
                    {
                        case AnimationEffect.Appear: return 1;
                        case AnimationEffect.FadeIn: return 10;
                        case AnimationEffect.FlyInLeft:
                        case AnimationEffect.FlyInRight:
                        case AnimationEffect.FlyInTop:
                        case AnimationEffect.FlyInBottom: return 2;
                        case AnimationEffect.ZoomIn: return 53;
                        case AnimationEffect.Pulse: return 6;
                        case AnimationEffect.Spin: return 8;
                        case AnimationEffect.FadeOut: return 10;
                        case AnimationEffect.ZoomOut: return 53;
                        case AnimationEffect.MotionPath: return MotionPathPresetId;
                        default: return 1;
                    }
                }
            }

            public override string PresetClass
            {
                get
                {
                    if (EffectType == AnimationEffect.MotionPath) return "path";
                    if (AnimationModel.IsEntrance(EffectType)) return "entr";
                    if (AnimationModel.IsExit(EffectType)) return "exit";
                    return "emph";
                }
            }

            public override int PresetSubtype
            {
                get
                {
                    switch (EffectType)
                    {
                        case AnimationEffect.FlyInTop: return 1;
                        case AnimationEffect.FlyInRight: return 2;
                        case AnimationEffect.FlyInBottom: return 4;
                        case AnimationEffect.FlyInLeft: return 8;
                        case AnimationEffect.ZoomIn: return 16;
                        case AnimationEffect.ZoomOut: return 32;
                        case AnimationEffect.MotionPath: return MotionPathPresetSubtype;
                        default: return 0;
                    }
                }
            }

            public override int NativeDurationMs
            {
                get
                {
                    if (EffectType == AnimationEffect.Appear) return 0;
                    return RequestedDurationMs;
                }
            }

            public override void AppendBehaviors(StringBuilder sb, ref int nextId)
            {
                int d = RequestedDurationMs;
                switch (EffectType)
                {
                    case AnimationEffect.Appear:
                        AppendNativeVisibilitySet(sb, ref nextId, ShapeId, "visible", 1, 0);
                        break;

                    case AnimationEffect.FadeIn:
                        AppendNativeVisibilitySet(sb, ref nextId, ShapeId, "visible", 1, 0);
                        AppendNativeAnimEffect(sb, ref nextId, ShapeId, true, "fade", d);
                        break;

                    case AnimationEffect.FlyInLeft:
                        AppendNativeVisibilitySet(sb, ref nextId, ShapeId, "visible", 1, 0);
                        AppendNativeAnim(sb, ref nextId, ShapeId, "ppt_x", "0-#ppt_w/2", "#ppt_x", d, true);
                        AppendNativeAnim(sb, ref nextId, ShapeId, "ppt_y", "#ppt_y", "#ppt_y", d, true);
                        break;

                    case AnimationEffect.FlyInRight:
                        AppendNativeVisibilitySet(sb, ref nextId, ShapeId, "visible", 1, 0);
                        AppendNativeAnim(sb, ref nextId, ShapeId, "ppt_x", "1+#ppt_w/2", "#ppt_x", d, true);
                        AppendNativeAnim(sb, ref nextId, ShapeId, "ppt_y", "#ppt_y", "#ppt_y", d, true);
                        break;

                    case AnimationEffect.FlyInTop:
                        AppendNativeVisibilitySet(sb, ref nextId, ShapeId, "visible", 1, 0);
                        AppendNativeAnim(sb, ref nextId, ShapeId, "ppt_x", "#ppt_x", "#ppt_x", d, true);
                        AppendNativeAnim(sb, ref nextId, ShapeId, "ppt_y", "0-#ppt_h/2", "#ppt_y", d, true);
                        break;

                    case AnimationEffect.FlyInBottom:
                        AppendNativeVisibilitySet(sb, ref nextId, ShapeId, "visible", 1, 0);
                        AppendNativeAnim(sb, ref nextId, ShapeId, "ppt_x", "#ppt_x", "#ppt_x", d, true);
                        AppendNativeAnim(sb, ref nextId, ShapeId, "ppt_y", "1+#ppt_h/2", "#ppt_y", d, true);
                        break;

                    case AnimationEffect.ZoomIn:
                        AppendNativeVisibilitySet(sb, ref nextId, ShapeId, "visible", 1, 0);
                        AppendNativeAnim(sb, ref nextId, ShapeId, "ppt_w", "#ppt_w", "#ppt_w", d, false, true, false);
                        AppendNativeAnim(sb, ref nextId, ShapeId, "ppt_h", "#ppt_h", "#ppt_h", d, false, true, false);
                        AppendNativeAnimEffect(sb, ref nextId, ShapeId, true, "fade", d);
                        break;

                    case AnimationEffect.Pulse:
                        AppendNativeAnimScale(sb, ref nextId, ShapeId, 114000, Math.Max(1, d / 2));
                        break;

                    case AnimationEffect.Spin:
                        AppendNativeAnimRot(sb, ref nextId, ShapeId, 21600000, d);
                        break;

                    case AnimationEffect.FadeOut:
                        AppendNativeAnimEffect(sb, ref nextId, ShapeId, false, "fade", d);
                        AppendNativeVisibilitySet(sb, ref nextId, ShapeId, "hidden", 1, Math.Max(0, d - 1));
                        break;

                    case AnimationEffect.ZoomOut:
                        AppendNativeAnim(sb, ref nextId, ShapeId, "ppt_w", "ppt_w", "0", d, false, false, true);
                        AppendNativeAnim(sb, ref nextId, ShapeId, "ppt_h", "ppt_h", "0", d, false, false, true);
                        AppendNativeAnimEffect(sb, ref nextId, ShapeId, false, "fade", d);
                        AppendNativeVisibilitySet(sb, ref nextId, ShapeId, "hidden", 1, Math.Max(0, d - 1));
                        break;

                    case AnimationEffect.MotionPath:
                        AppendNativeAnimMotion(sb, ref nextId, ShapeId, MotionPathOrigin, MotionPathData,
                            MotionPathEditMode, d);
                        break;

                    default:
                        AppendNativeVisibilitySet(sb, ref nextId, ShapeId, "visible", 1, 0);
                        break;
                }
            }
        }

        private sealed class NativeTimingBeat
        {
            public int Delay;
            public int End;
            public List<NativeEffectSpec> Rows = new List<NativeEffectSpec>();
        }

        private sealed class NativeTimingGroup
        {
            public bool Click;
            public List<NativeTimingBeat> Beats = new List<NativeTimingBeat>();
        }

        private sealed class NativeTimingBuilder
        {
            private readonly List<NativeTimingGroup> _groups = new List<NativeTimingGroup>();
            private readonly HashSet<int> _buildShapeIds = new HashSet<int>();

            public void Add(NativeEffectSpec spec, NativeTriggerKind trigger)
            {
                if (spec == null) return;
                NativeTimingGroup group;
                NativeTimingBeat beat;
                if (_groups.Count == 0)
                {
                    group = new NativeTimingGroup();
                    group.Click = trigger == NativeTriggerKind.Click;
                    _groups.Add(group);
                    beat = new NativeTimingBeat();
                    group.Beats.Add(beat);
                    spec.NodeType = trigger == NativeTriggerKind.Click
                        ? "clickEffect"
                        : (trigger == NativeTriggerKind.WithPrevious ? "withEffect" : "afterEffect");
                }
                else
                {
                    group = _groups[_groups.Count - 1];
                    if (trigger == NativeTriggerKind.Click)
                    {
                        group = new NativeTimingGroup();
                        group.Click = true;
                        _groups.Add(group);
                        beat = new NativeTimingBeat();
                        group.Beats.Add(beat);
                        spec.NodeType = "clickEffect";
                    }
                    else if (trigger == NativeTriggerKind.AfterPrevious)
                    {
                        beat = new NativeTimingBeat();
                        NativeTimingBeat previous = group.Beats[group.Beats.Count - 1];
                        beat.Delay = previous.End;
                        beat.End = beat.Delay;
                        group.Beats.Add(beat);
                        spec.NodeType = "afterEffect";
                    }
                    else
                    {
                        beat = group.Beats[group.Beats.Count - 1];
                        spec.NodeType = "withEffect";
                    }
                }
                beat.Rows.Add(spec);
                int end = beat.Delay + spec.NativeDurationMs;
                if (end > beat.End) beat.End = end;
                if (spec.IsShape) _buildShapeIds.Add(spec.ShapeId);
            }

            public string Render(SlidePlan plan)
            {
                bool hasGroups = _groups.Count > 0;
                StringBuilder rootChildren = new StringBuilder();
                int nextId = 2;
                if (hasGroups)
                {
                    // ids: root=1, main sequence=2; nested nodes start at 3
                    nextId = 3;
                    rootChildren.Append(BuildMainSequence(ref nextId));
                }
                int mediaCount = AppendMediaTimingNodes(rootChildren, plan, ref nextId);
                if (!hasGroups && mediaCount == 0) return "";

                StringBuilder sb = new StringBuilder();
                sb.Append("<p:timing><p:tnLst><p:par><p:cTn id=\"1\" dur=\"indefinite\" restart=\"never\" nodeType=\"tmRoot\">");
                sb.Append("<p:childTnLst>").Append(rootChildren.ToString()).Append("</p:childTnLst></p:cTn></p:par></p:tnLst>");
                if (_buildShapeIds.Count > 0)
                {
                    List<int> ids = new List<int>(_buildShapeIds);
                    ids.Sort();
                    sb.Append("<p:bldLst>");
                    for (int i = 0; i < ids.Count; i++)
                    {
                        sb.Append("<p:bldP spid=\"").Append(ids[i].ToString(CultureInfo.InvariantCulture))
                            .Append("\" grpId=\"0\" bldLvl=\"0\" animBg=\"1\" build=\"allAtOnce\"/>");
                    }
                    sb.Append("</p:bldLst>");
                }
                sb.Append("</p:timing>");
                return sb.ToString();
            }

            private string BuildMainSequence(ref int nextId)
            {
                StringBuilder groups = new StringBuilder();
                for (int g = 0; g < _groups.Count; g++)
                {
                    NativeTimingGroup group = _groups[g];
                    int groupId = nextId++;
                    StringBuilder beats = new StringBuilder();
                    for (int b = 0; b < group.Beats.Count; b++)
                    {
                        NativeTimingBeat beat = group.Beats[b];
                        int beatId = nextId++;
                        StringBuilder rows = new StringBuilder();
                        for (int r = 0; r < beat.Rows.Count; r++)
                        {
                            NativeEffectSpec spec = beat.Rows[r];
                            int rowId = nextId++;
                            rows.Append(BuildEffectRow(spec, rowId, ref nextId));
                        }
                        beats.Append("<p:par><p:cTn id=\"").Append(beatId.ToString(CultureInfo.InvariantCulture))
                            .Append("\" fill=\"hold\"><p:stCondLst><p:cond delay=\"")
                            .Append(beat.Delay.ToString(CultureInfo.InvariantCulture))
                            .Append("\"/></p:stCondLst><p:childTnLst>").Append(rows.ToString())
                            .Append("</p:childTnLst></p:cTn></p:par>");
                    }
                    groups.Append("<p:par><p:cTn id=\"").Append(groupId.ToString(CultureInfo.InvariantCulture))
                        .Append("\" fill=\"hold\"><p:stCondLst>");
                    if (group.Click)
                    {
                        groups.Append("<p:cond delay=\"indefinite\"/>");
                    }
                    else
                    {
                        groups.Append("<p:cond delay=\"indefinite\"/><p:cond evt=\"onBegin\" delay=\"0\"><p:tn val=\"2\"/></p:cond>");
                    }
                    groups.Append("</p:stCondLst><p:childTnLst>").Append(beats.ToString())
                        .Append("</p:childTnLst></p:cTn></p:par>");
                }
                return "<p:seq concurrent=\"1\" nextAc=\"seek\"><p:cTn id=\"2\" dur=\"indefinite\" nodeType=\"mainSeq\">" +
                       "<p:childTnLst>" + groups.ToString() + "</p:childTnLst></p:cTn>" +
                       "<p:prevCondLst><p:cond evt=\"onPrev\" delay=\"0\"><p:tgtEl><p:sldTgt/></p:tgtEl></p:cond></p:prevCondLst>" +
                       "<p:nextCondLst><p:cond evt=\"onNext\" delay=\"0\"><p:tgtEl><p:sldTgt/></p:tgtEl></p:cond></p:nextCondLst></p:seq>";
            }

            private string BuildEffectRow(NativeEffectSpec spec, int rowId, ref int nextId)
            {
                StringBuilder sb = new StringBuilder();
                sb.Append("<p:par><p:cTn id=\"").Append(rowId.ToString(CultureInfo.InvariantCulture))
                    .Append("\" presetID=\"").Append(spec.PresetId.ToString(CultureInfo.InvariantCulture))
                    .Append("\" presetClass=\"").Append(spec.PresetClass)
                    .Append("\" presetSubtype=\"").Append(spec.PresetSubtype.ToString(CultureInfo.InvariantCulture))
                    .Append("\" fill=\"hold\"");
                if (spec.IsShape) sb.Append(" grpId=\"0\"");
                if (spec.AutoReverse) sb.Append(" autoRev=\"1\"");
                sb.Append(" nodeType=\"").Append(spec.NodeType ?? "clickEffect").Append("\">");
                sb.Append("<p:stCondLst><p:cond delay=\"0\"/></p:stCondLst><p:childTnLst>");
                spec.AppendBehaviors(sb, ref nextId);
                sb.Append("</p:childTnLst></p:cTn></p:par>");
                return sb.ToString();
            }

            private int AppendMediaTimingNodes(StringBuilder sb, SlidePlan plan, ref int nextId)
            {
                if (plan == null || plan.Slide == null) return 0;
                int count = 0;
                for (int i = 0; i < plan.Slide.Elements.Count; i++)
                {
                    ElementModel e = plan.Slide.Elements[i];
                    if (e == null || (e.Kind != ElementKind.Video && e.Kind != ElementKind.Audio)) continue;
                    if (!plan.ElementRelId.ContainsKey(e.Id)) continue;
                    if (!plan.ElementRawRelId.ContainsKey(e.Id)) continue;
                    if (!plan.ElementRawEmbedRelId.ContainsKey(e.Id)) continue;
                    int shapeId = 2 + i;
                    int id = nextId++;
                    string tag = e.Kind == ElementKind.Audio ? "audio" : "video";
                    sb.Append("<p:").Append(tag).Append("><p:cMediaNode vol=\"100000\"><p:cTn id=\"")
                        .Append(id.ToString(CultureInfo.InvariantCulture)).Append("\" fill=\"hold\" display=\"0\"");
                    if (e.Loop) sb.Append(" repeatCount=\"indefinite\"");
                    sb.Append("><p:stCondLst><p:cond delay=\"").Append(e.AutoPlay ? "0" : "indefinite")
                        .Append("\"/></p:stCondLst></p:cTn><p:tgtEl><p:spTgt spid=\"")
                        .Append(shapeId.ToString(CultureInfo.InvariantCulture)).Append("\"/></p:tgtEl></p:cMediaNode></p:")
                        .Append(tag).Append(">");
                    count++;
                }
                return count;
            }
        }

        private static void AppendNativeTiming(StringBuilder sb, SlidePlan plan, NativeSlideEffects nativeEffects)
        {
            if (plan == null || plan.Slide == null) return;
            NativeTimingBuilder builder = new NativeTimingBuilder();
            SlideModel slide = plan.Slide;
            for (int i = 0; i < slide.Animations.Count; i++)
            {
                AnimationModel a = slide.Animations[i];
                if (a == null) continue;
                NativeTriggerKind trigger = a.Trigger == AnimationTrigger.Auto
                    ? NativeTriggerKind.AfterPrevious
                    : (a.Trigger == AnimationTrigger.WithPrevious ? NativeTriggerKind.WithPrevious : NativeTriggerKind.Click);

                if (AnimationModel.IsSpecialEffect(a.Effect))
                {
                    NativePageEffectPlan pageEffect;
                    if (nativeEffects != null && nativeEffects.ByAnimation.TryGetValue(a, out pageEffect))
                    {
                        AppendNativePageEffectRows(builder, pageEffect, trigger);
                    }
                    continue;
                }
                if (a.IsSlideEffect) continue;
                int index = slide.FindIndexById(a.TargetElementId);
                if (index < 0) continue;
                ElementModel target = slide.Elements[index];
                if (target == null) continue;
                bool isPicture = target.Kind == ElementKind.Image || target.Kind == ElementKind.Chart ||
                    target.Kind == ElementKind.Video || target.Kind == ElementKind.Audio;
                if (isPicture && !plan.ElementRelId.ContainsKey(target.Id)) continue;
                NativeObjectEffectSpec spec = new NativeObjectEffectSpec(2 + index, !isPicture, a.Effect, a.DurationMs);
                if (a.Effect == AnimationEffect.MotionPath)
                {
                    if (string.IsNullOrEmpty(a.MotionPath)) continue;
                    spec.MotionPathData = a.MotionPath;
                    spec.MotionPathEditMode = string.IsNullOrEmpty(a.MotionPathEditMode) ? "relative" : a.MotionPathEditMode;
                    spec.MotionPathOrigin = string.IsNullOrEmpty(a.MotionPathOrigin) ? "layout" : a.MotionPathOrigin;
                    spec.MotionPathPresetId = a.MotionPathPresetId > 0 ? a.MotionPathPresetId : 63;
                    spec.MotionPathPresetSubtype = a.MotionPathPresetSubtype;
                }
                builder.Add(spec, trigger);
            }
            string timing = builder.Render(plan);
            if (!string.IsNullOrEmpty(timing)) sb.Append(timing);
        }

        private static void AppendNativeVisibilitySet(StringBuilder sb, ref int nextId, int shapeId, string visibility, int duration, int delay)
        {
            int id = nextId++;
            sb.Append("<p:set><p:cBhvr><p:cTn id=\"").Append(id.ToString(CultureInfo.InvariantCulture))
                .Append("\" dur=\"").Append(Math.Max(1, duration).ToString(CultureInfo.InvariantCulture))
                .Append("\" fill=\"hold\"><p:stCondLst><p:cond delay=\"")
                .Append(Math.Max(0, delay).ToString(CultureInfo.InvariantCulture))
                .Append("\"/></p:stCondLst></p:cTn><p:tgtEl><p:spTgt spid=\"")
                .Append(shapeId.ToString(CultureInfo.InvariantCulture))
                .Append("\"/></p:tgtEl><p:attrNameLst><p:attrName>style.visibility</p:attrName></p:attrNameLst></p:cBhvr><p:to><p:strVal val=\"")
                .Append(visibility).Append("\"/></p:to></p:set>");
        }

        private static void AppendNativeAnimEffect(StringBuilder sb, ref int nextId, int shapeId, bool inEffect, string filter, int duration)
        {
            int id = nextId++;
            sb.Append("<p:animEffect transition=\"").Append(inEffect ? "in" : "out").Append("\" filter=\"").Append(filter)
                .Append("\"><p:cBhvr><p:cTn id=\"").Append(id.ToString(CultureInfo.InvariantCulture))
                .Append("\" dur=\"").Append(Math.Max(1, duration).ToString(CultureInfo.InvariantCulture))
                .Append("\"/><p:tgtEl><p:spTgt spid=\"").Append(shapeId.ToString(CultureInfo.InvariantCulture))
                .Append("\"/></p:tgtEl></p:cBhvr></p:animEffect>");
        }

        private static void AppendNativeAnim(StringBuilder sb, ref int nextId, int shapeId, string attribute, string fromValue, string toValue, int duration, bool additiveBase)
        {
            AppendNativeAnim(sb, ref nextId, shapeId, attribute, fromValue, toValue, duration, additiveBase, false, false);
        }

        private static void AppendNativeAnim(StringBuilder sb, ref int nextId, int shapeId, string attribute, string fromValue, string toValue, int duration, bool additiveBase, bool fromZeroConstant, bool toZeroConstant)
        {
            int id = nextId++;
            sb.Append("<p:anim calcmode=\"lin\" valueType=\"num\"><p:cBhvr");
            if (additiveBase) sb.Append(" additive=\"base\"");
            sb.Append("><p:cTn id=\"").Append(id.ToString(CultureInfo.InvariantCulture)).Append("\" dur=\"")
                .Append(Math.Max(1, duration).ToString(CultureInfo.InvariantCulture))
                .Append("\" fill=\"hold\"/><p:tgtEl><p:spTgt spid=\"")
                .Append(shapeId.ToString(CultureInfo.InvariantCulture))
                .Append("\"/></p:tgtEl><p:attrNameLst><p:attrName>").Append(attribute)
                .Append("</p:attrName></p:attrNameLst></p:cBhvr><p:tavLst><p:tav tm=\"0\"><p:val>");
            if (fromZeroConstant)
            {
                sb.Append("<p:fltVal val=\"0\"/>");
            }
            else
            {
                sb.Append("<p:strVal val=\"").Append(fromValue).Append("\"/>");
            }
            sb.Append("</p:val></p:tav><p:tav tm=\"100000\"><p:val>");
            if (toZeroConstant)
            {
                sb.Append("<p:fltVal val=\"0\"/>");
            }
            else
            {
                sb.Append("<p:strVal val=\"").Append(toValue).Append("\"/>");
            }
            sb.Append("</p:val></p:tav></p:tavLst></p:anim>");
        }

        private static void AppendNativeAnimScale(StringBuilder sb, ref int nextId, int shapeId, int by, int duration)
        {
            int id = nextId++;
            sb.Append("<p:animScale><p:cBhvr><p:cTn id=\"").Append(id.ToString(CultureInfo.InvariantCulture))
                .Append("\" dur=\"").Append(Math.Max(1, duration).ToString(CultureInfo.InvariantCulture))
                .Append("\" fill=\"hold\"/><p:tgtEl><p:spTgt spid=\"").Append(shapeId.ToString(CultureInfo.InvariantCulture))
                .Append("\"/></p:tgtEl></p:cBhvr><p:by x=\"").Append(by.ToString(CultureInfo.InvariantCulture))
                .Append("\" y=\"").Append(by.ToString(CultureInfo.InvariantCulture)).Append("\"/></p:animScale>");
        }

        private static void AppendNativeAnimMotion(StringBuilder sb, ref int nextId, int shapeId,
            string origin, string pathData, string editMode, int duration)
        {
            int id = nextId++;
            sb.Append("<p:animMotion origin=\"").Append(XmlEscape(origin ?? "layout"))
                .Append("\" path=\"").Append(XmlEscape(pathData ?? ""))
                .Append("\" pathEditMode=\"").Append(XmlEscape(editMode ?? "relative"))
                .Append("\" ptsTypes=\"\"><p:cBhvr><p:cTn id=\"").Append(id.ToString(CultureInfo.InvariantCulture))
                .Append("\" dur=\"").Append(Math.Max(1, duration).ToString(CultureInfo.InvariantCulture))
                .Append("\" fill=\"hold\"/><p:tgtEl><p:spTgt spid=\"").Append(shapeId.ToString(CultureInfo.InvariantCulture))
                .Append("\"/></p:tgtEl><p:attrNameLst><p:attrName>ppt_x</p:attrName><p:attrName>ppt_y</p:attrName></p:attrNameLst></p:cBhvr></p:animMotion>");
        }

        private static void AppendNativeAnimRot(StringBuilder sb, ref int nextId, int shapeId, int by, int duration)
        {
            int id = nextId++;
            sb.Append("<p:animRot by=\"").Append(by.ToString(CultureInfo.InvariantCulture))
                .Append("\"><p:cBhvr><p:cTn id=\"").Append(id.ToString(CultureInfo.InvariantCulture))
                .Append("\" dur=\"").Append(Math.Max(1, duration).ToString(CultureInfo.InvariantCulture))
                .Append("\" fill=\"hold\"/><p:tgtEl><p:spTgt spid=\"").Append(shapeId.ToString(CultureInfo.InvariantCulture))
                .Append("\"/></p:tgtEl><p:attrNameLst><p:attrName>r</p:attrName></p:attrNameLst></p:cBhvr></p:animRot>");
        }
    }
}
