using System;
using System.Collections.Generic;
using System.Linq;

namespace LightPPT
{
    public enum ElementKind
    {
        Text,
        Rect,
        RoundedRect,
        Ellipse,
        Triangle,
        Line,
        Image,
        Video,
        Audio,
        Chart
    }

    public enum EditorTool
    {
        Select,
        Text,
        Rect,
        RoundedRect,
        Ellipse,
        Triangle,
        Line
    }

    public enum HAlign
    {
        Left,
        Center,
        Right
    }

    public enum VAlign
    {
        Top,
        Middle,
        Bottom
    }

    public enum ChartKind
    {
        Column,
        Bar,
        Line,
        Pie
    }

    public enum AnimationEffect
    {
        Appear,
        FadeIn,
        FlyInLeft,
        FlyInRight,
        FlyInTop,
        FlyInBottom,
        ZoomIn,
        Pulse,
        Spin,
        FadeOut,
        ZoomOut,
        Fireworks,
        Confetti,
        MotionPath
    }

    public enum AnimationTrigger
    {
        OnClick,
        Auto,
        WithPrevious
    }

    /// <summary>
    /// One chart data series. Values correspond to the categories in
    /// ElementModel.ChartCategories.
    /// </summary>
    public class ChartSeries
    {
        public string Name = "系列";
        public List<double> Values = new List<double>();

        public ChartSeries Clone()
        {
            ChartSeries copy = new ChartSeries();
            copy.Name = Name;
            copy.Values = new List<double>(Values ?? new List<double>());
            return copy;
        }
    }

    /// <summary>
    /// A lightweight animation entry. A null TargetElementId means the animation
    /// is a slide-wide special effect such as full-screen fireworks.
    /// </summary>
    public class AnimationModel
    {
        public string Id;
        public string TargetElementId;
        public AnimationEffect Effect = AnimationEffect.FadeIn;
        public AnimationTrigger Trigger = AnimationTrigger.OnClick;
        public int DurationMs = 600;
        public string MotionPath = "";
        public string MotionPathEditMode = "relative";
        public string MotionPathOrigin = "layout";
        public int MotionPathPresetId = 63;
        public int MotionPathPresetSubtype = 0;

        public AnimationModel()
        {
            Id = Guid.NewGuid().ToString("N");
        }

        public bool IsSlideEffect
        {
            get { return string.IsNullOrEmpty(TargetElementId); }
        }

        public AnimationModel Clone(bool newId)
        {
            AnimationModel copy = new AnimationModel();
            if (!newId) copy.Id = Id;
            copy.TargetElementId = TargetElementId;
            copy.Effect = Effect;
            copy.Trigger = Trigger;
            copy.DurationMs = DurationMs;
            copy.MotionPath = MotionPath;
            copy.MotionPathEditMode = MotionPathEditMode;
            copy.MotionPathOrigin = MotionPathOrigin;
            copy.MotionPathPresetId = MotionPathPresetId;
            copy.MotionPathPresetSubtype = MotionPathPresetSubtype;
            return copy;
        }

        public static bool IsEntrance(AnimationEffect effect)
        {
            return effect == AnimationEffect.Appear || effect == AnimationEffect.FadeIn ||
                   effect == AnimationEffect.FlyInLeft || effect == AnimationEffect.FlyInRight ||
                   effect == AnimationEffect.FlyInTop || effect == AnimationEffect.FlyInBottom ||
                   effect == AnimationEffect.ZoomIn;
        }

        public static bool IsExit(AnimationEffect effect)
        {
            return effect == AnimationEffect.FadeOut || effect == AnimationEffect.ZoomOut;
        }

        public static bool IsSpecialEffect(AnimationEffect effect)
        {
            return effect == AnimationEffect.Fireworks || effect == AnimationEffect.Confetti;
        }
    }

    /// <summary>
    /// One object on a slide. Coordinates and font sizes use "slide points":
    /// the slide is 960 x 540 for 16:9 and one unit maps to one point in PPTX.
    /// For media elements ImageData holds the generated poster image.
    /// </summary>
    public class ElementModel
    {
        public string Id;
        public ElementKind Kind;
        public double X;
        public double Y;
        public double W;
        public double H;

        public string Fill = "";              // empty string means no fill
        public string Stroke = "#334155";
        public double StrokeWidth = 0;
        public bool FlipH;
        public bool FlipV;

        public string Text = "";
        public string FontFamily = "Microsoft YaHei";
        public double FontSize = 24;
        public bool Bold;
        public bool Italic;
        public bool Underline;
        public string TextColor = "#1F2937";
        public HAlign HAlign = HAlign.Left;
        public VAlign VAlign = VAlign.Middle;
        public double PadLeft = 7.2;
        public double PadRight = 7.2;
        public double PadTop = 3.6;
        public double PadBottom = 3.6;

        // Raster image for Image elements; generated poster for Video/Audio.
        public byte[] ImageData;
        public string ImageExt = "png";

        // Embedded media (Video and Audio elements).
        public byte[] MediaData;
        public string MediaExt = "";
        public string MediaName = "";
        public bool AutoPlay;
        public bool Loop;

        // Chart data (Chart elements).
        public ChartKind ChartType = ChartKind.Column;
        public string ChartTitle = "";
        public List<string> ChartCategories = new List<string>();
        public List<ChartSeries> ChartSeries = new List<ChartSeries>();

        public ElementModel()
        {
            Id = Guid.NewGuid().ToString("N");
        }

        public bool SupportsText
        {
            get
            {
                return Kind == ElementKind.Text || Kind == ElementKind.Rect ||
                       Kind == ElementKind.RoundedRect || Kind == ElementKind.Ellipse ||
                       Kind == ElementKind.Triangle;
            }
        }

        public bool IsMedia
        {
            get { return Kind == ElementKind.Video || Kind == ElementKind.Audio; }
        }

        public bool IsShape
        {
            get
            {
                return Kind == ElementKind.Rect || Kind == ElementKind.RoundedRect ||
                       Kind == ElementKind.Ellipse || Kind == ElementKind.Triangle ||
                       Kind == ElementKind.Line;
            }
        }

        public ElementModel Clone()
        {
            // Binary image/media buffers are treated as immutable and shared.
            ElementModel copy = (ElementModel)MemberwiseClone();
            if (ChartCategories != null) copy.ChartCategories = new List<string>(ChartCategories);
            if (ChartSeries != null)
            {
                copy.ChartSeries = new List<ChartSeries>();
                for (int i = 0; i < ChartSeries.Count; i++)
                {
                    copy.ChartSeries.Add(ChartSeries[i] == null ? new ChartSeries() : ChartSeries[i].Clone());
                }
            }
            return copy;
        }

        public ElementModel CloneWithNewId()
        {
            ElementModel copy = Clone();
            copy.Id = Guid.NewGuid().ToString("N");
            return copy;
        }
    }

    public class SlideModel
    {
        public string Background = "#FFFFFF";
        public List<ElementModel> Elements = new List<ElementModel>();
        public List<AnimationModel> Animations = new List<AnimationModel>();
        public string TransitionEffect = "";
        public int TransitionDurationMs = 700;
        public string TransitionRawEffect = "";

        public SlideModel Clone(bool newElementIds)
        {
            SlideModel copy = new SlideModel();
            copy.Background = Background;
            copy.TransitionEffect = TransitionEffect;
            copy.TransitionDurationMs = TransitionDurationMs;
            copy.TransitionRawEffect = TransitionRawEffect;
            copy.Elements = new List<ElementModel>();
            Dictionary<string, string> idMap = null;
            if (newElementIds) idMap = new Dictionary<string, string>();
            for (int i = 0; i < Elements.Count; i++)
            {
                ElementModel e = Elements[i];
                ElementModel cloned = newElementIds ? e.CloneWithNewId() : e.Clone();
                if (idMap != null) idMap[e.Id] = cloned.Id;
                copy.Elements.Add(cloned);
            }

            copy.Animations = new List<AnimationModel>();
            for (int i = 0; i < Animations.Count; i++)
            {
                AnimationModel a = Animations[i];
                AnimationModel cloned = a.Clone(newElementIds);
                if (newElementIds && !string.IsNullOrEmpty(a.TargetElementId))
                {
                    string mapped;
                    if (idMap.TryGetValue(a.TargetElementId, out mapped)) cloned.TargetElementId = mapped;
                    else continue; // target does not exist on this slide
                }
                copy.Animations.Add(cloned);
            }
            return copy;
        }

        public ElementModel FindById(string id)
        {
            if (id == null) return null;
            for (int i = 0; i < Elements.Count; i++)
            {
                if (Elements[i].Id == id) return Elements[i];
            }
            return null;
        }

        public int FindIndexById(string id)
        {
            if (id == null) return -1;
            for (int i = 0; i < Elements.Count; i++)
            {
                if (Elements[i].Id == id) return i;
            }
            return -1;
        }
    }

    public class PresentationModel
    {
        public double Width = 960;
        public double Height = 540;
        public List<SlideModel> Slides = new List<SlideModel>();

        public PresentationModel Clone()
        {
            PresentationModel copy = new PresentationModel();
            copy.Width = Width;
            copy.Height = Height;
            copy.Slides = new List<SlideModel>();
            for (int i = 0; i < Slides.Count; i++)
            {
                copy.Slides.Add(Slides[i].Clone(false));
            }
            return copy;
        }

        public static PresentationModel CreateBlank()
        {
            PresentationModel p = new PresentationModel();
            p.Slides.Add(new SlideModel());
            return p;
        }
    }

    public class UndoSnapshot
    {
        public PresentationModel Presentation;
        public int SlideIndex;
        public string SelectedId;
    }

    public static class ColorUtil
    {
        public static string Normalize(string color)
        {
            if (string.IsNullOrEmpty(color)) return "";
            string s = color.Trim();
            if (s.StartsWith("#")) s = s.Substring(1);
            if (s.Length == 3)
            {
                s = s.Substring(0, 1) + s.Substring(0, 1) +
                    s.Substring(1, 1) + s.Substring(1, 1) +
                    s.Substring(2, 1) + s.Substring(2, 1);
            }
            if (s.Length != 6) return "";
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!hex) return "";
            }
            return "#" + s.ToUpperInvariant();
        }

        public static bool IsLight(string color)
        {
            string c = Normalize(color);
            if (c == "") return true;
            int r = Convert.ToInt32(c.Substring(1, 2), 16);
            int g = Convert.ToInt32(c.Substring(3, 2), 16);
            int b = Convert.ToInt32(c.Substring(5, 2), 16);
            return (0.299 * r + 0.587 * g + 0.114 * b) > 170;
        }
    }

    public static class SlideTransitionCatalog
    {
        public const string Other = "other";

        public static readonly string[] EffectNames = new string[]
        {
            "无切换", "淡出", "淡出到黑",
            "推入：向左", "推入：向右", "推入：向上", "推入：向下",
            "擦除：从左", "擦除：从右", "擦除：从上", "擦除：从下",
            "分割：横向向内", "分割：横向向外", "分割：纵向向内", "分割：纵向向外",
            "覆盖：从左", "覆盖：从右", "覆盖：从上", "覆盖：从下",
            "揭开：从左", "揭开：从右", "揭开：从上", "揭开：从下",
            "切出", "溶解", "缩放：放大", "缩放：缩小", "其他原生切换（保留）"
        };

        public static readonly string[] EffectValues = new string[]
        {
            "", "fade", "fade-black",
            "push-left", "push-right", "push-up", "push-down",
            "wipe-left", "wipe-right", "wipe-up", "wipe-down",
            "split-horizontal-in", "split-horizontal-out", "split-vertical-in", "split-vertical-out",
            "cover-left", "cover-right", "cover-up", "cover-down",
            "reveal-left", "reveal-right", "reveal-up", "reveal-down",
            "cut", "dissolve", "zoom-in", "zoom-out", Other
        };

        public static readonly string[] SpeedNames = new string[]
        {
            "快速（0.5 秒）", "中速（0.75 秒）", "慢速（1 秒）"
        };

        public static readonly int[] SpeedValues = new int[] { 500, 750, 1000 };

        public static string LabelFor(string value)
        {
            for (int i = 0; i < EffectValues.Length; i++)
            {
                if (string.Equals(EffectValues[i], value ?? "", StringComparison.OrdinalIgnoreCase))
                    return EffectNames[i];
            }
            return EffectNames[EffectNames.Length - 1];
        }

        public static int NearestSpeedIndex(int durationMs)
        {
            int bestIndex = 0;
            int bestDistance = int.MaxValue;
            for (int i = 0; i < SpeedValues.Length; i++)
            {
                int distance = Math.Abs(SpeedValues[i] - durationMs);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestIndex = i;
                }
            }
            return bestIndex;
        }

        public static int ValueIndex(string value)
        {
            for (int i = 0; i < EffectValues.Length; i++)
            {
                if (string.Equals(EffectValues[i], value ?? "", StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return EffectValues.Length - 1;
        }
    }

    public static class AnimationLabels
    {
        public static string EffectName(AnimationEffect effect)
        {
            switch (effect)
            {
                case AnimationEffect.Appear: return "出现";
                case AnimationEffect.FadeIn: return "淡入";
                case AnimationEffect.FlyInLeft: return "飞入：从左";
                case AnimationEffect.FlyInRight: return "飞入：从右";
                case AnimationEffect.FlyInTop: return "飞入：从上";
                case AnimationEffect.FlyInBottom: return "飞入：从下";
                case AnimationEffect.ZoomIn: return "放大进入";
                case AnimationEffect.Pulse: return "脉冲（强调）";
                case AnimationEffect.Spin: return "旋转（强调）";
                case AnimationEffect.FadeOut: return "淡出";
                case AnimationEffect.ZoomOut: return "缩小退出";
                case AnimationEffect.Fireworks: return "满屏烟花";
                case AnimationEffect.Confetti: return "彩纸雨";
                case AnimationEffect.MotionPath: return "动作路径";
                default: return effect.ToString();
            }
        }

        public static string TriggerName(AnimationTrigger trigger)
        {
            if (trigger == AnimationTrigger.WithPrevious) return "与上一动画同时";
            if (trigger == AnimationTrigger.Auto) return "上一动画之后";
            return "单击时";
        }

        public static string ChartName(ChartKind kind)
        {
            switch (kind)
            {
                case ChartKind.Bar: return "条形图";
                case ChartKind.Line: return "折线图";
                case ChartKind.Pie: return "饼图";
                default: return "柱状图";
            }
        }
    }
}
