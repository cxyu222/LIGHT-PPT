using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace LightPPT
{
    /// <summary>
    /// Native PowerPoint/WPS approximation for LightPPT slide-wide special effects.
    /// PowerPoint has no built-in Fireworks or Confetti animation, so the effect
    /// is expanded into small native shapes with entrance motion and an exit fade.
    /// The shapes are named with NativeEffectShapePrefix and are skipped when
    /// LightPPT reopens the file; LightPPT continues to use its own effect data.
    /// </summary>
    public static partial class PptxIO
    {
        private const string NativeEffectShapePrefix = "LPPFX ";

        private static readonly string[] NativeFireworkColors = new string[]
        {
            "FDE047", "FB7185", "38BDF8", "4ADE80", "C084FC", "FB923C", "F472B6", "FFFFFF"
        };

        private static readonly string[] NativeConfettiColors = new string[]
        {
            "F87171", "FBBF24", "34D399", "60A5FA", "A78BFA", "F472B6", "FDE047", "22D3EE", "FB923C"
        };

        private sealed class NativePageParticle
        {
            public int ShapeId;
            public double DeltaX;
            public double DeltaY;
            public int SpinBy;
            public int PresetSubtype;
        }

        private sealed class NativePageWave
        {
            public int MotionMs;
            public int FadeMs;
            public List<NativePageParticle> Particles = new List<NativePageParticle>();
        }

        private sealed class NativePageEffectPlan
        {
            public AnimationModel Animation;
            public bool Fireworks;
            public List<NativePageWave> Waves = new List<NativePageWave>();
        }

        private sealed class NativeSlideEffects
        {
            public Dictionary<AnimationModel, NativePageEffectPlan> ByAnimation =
                new Dictionary<AnimationModel, NativePageEffectPlan>();
            public StringBuilder ShapesXml = new StringBuilder();
        }

        private sealed class NativeParticleMotionSpec : NativeEffectSpec
        {
            private readonly int _motionMs;
            private readonly string _xFormula;
            private readonly string _yFormula;
            private readonly int _spinBy;
            private readonly int _presetSubtype;

            public NativeParticleMotionSpec(NativePageParticle particle, int motionMs)
            {
                ShapeId = particle.ShapeId;
                IsShape = true;
                _motionMs = Math.Max(1, motionMs);
                _xFormula = "#ppt_x" + FormatNativeDelta(particle.DeltaX);
                _yFormula = "#ppt_y" + FormatNativeDelta(particle.DeltaY);
                _spinBy = particle.SpinBy;
                _presetSubtype = particle.PresetSubtype;
                AutoReverse = false;
            }

            public override int PresetId
            {
                get { return 2; }
            }

            public override string PresetClass
            {
                get { return "entr"; }
            }

            public override int PresetSubtype
            {
                get { return _presetSubtype; }
            }

            public override int NativeDurationMs
            {
                get { return _motionMs; }
            }

            public override void AppendBehaviors(StringBuilder sb, ref int nextId)
            {
                AppendNativeVisibilitySet(sb, ref nextId, ShapeId, "visible", 1, 0);
                AppendNativeAnim(sb, ref nextId, ShapeId, "ppt_x", "#ppt_x", _xFormula, _motionMs, true);
                AppendNativeAnim(sb, ref nextId, ShapeId, "ppt_y", "#ppt_y", _yFormula, _motionMs, true);
                if (_spinBy != 0)
                {
                    AppendNativeAnimRot(sb, ref nextId, ShapeId, _spinBy, _motionMs);
                }
            }
        }

        private static NativeSlideEffects BuildNativeSlideEffects(SlidePlan plan)
        {
            NativeSlideEffects effects = new NativeSlideEffects();
            if (plan == null || plan.Slide == null) return effects;
            SlideModel slide = plan.Slide;
            int nextShapeId = 2 + slide.Elements.Count;
            for (int i = 0; i < slide.Animations.Count; i++)
            {
                AnimationModel animation = slide.Animations[i];
                if (animation == null || !AnimationModel.IsSpecialEffect(animation.Effect)) continue;
                NativePageEffectPlan effect = BuildNativePageEffect(plan, animation, i, ref nextShapeId, effects.ShapesXml);
                effects.ByAnimation[animation] = effect;
            }
            return effects;
        }

        private static NativePageEffectPlan BuildNativePageEffect(SlidePlan plan, AnimationModel animation,
            int animationIndex, ref int nextShapeId, StringBuilder shapesXml)
        {
            bool fireworks = animation.Effect == AnimationEffect.Fireworks;
            int duration = Math.Max(100, Math.Min(60000, animation.DurationMs));
            int waves = Math.Max(1, Math.Min(6, (int)Math.Ceiling(duration / 800.0)));
            int waveMs = Math.Max(300, duration / waves);
            int fadeMs = Math.Max(100, waveMs / 3);
            int motionMs = Math.Max(100, waveMs - fadeMs);
            Random rng = new Random(StableAnimationSeed(animationIndex, animation.Effect, animation.DurationMs));

            NativePageEffectPlan effect = new NativePageEffectPlan();
            effect.Animation = animation;
            effect.Fireworks = fireworks;

            for (int w = 0; w < waves; w++)
            {
                NativePageWave wave = new NativePageWave();
                wave.MotionMs = motionMs;
                wave.FadeMs = fadeMs;
                if (fireworks)
                {
                    double centerX = plan.PageWidth * (0.16 + rng.NextDouble() * 0.68);
                    double centerY = plan.PageHeight * (0.14 + rng.NextDouble() * 0.46);
                    string mainColor = NativeFireworkColors[rng.Next(NativeFireworkColors.Length)];
                    int count = 12 + rng.Next(3);
                    for (int p = 0; p < count; p++)
                    {
                        double angle = rng.NextDouble() * Math.PI * 2.0;
                        double radius = plan.PageHeight * (0.10 + rng.NextDouble() * 0.30);
                        double dx = Math.Cos(angle) * radius / Math.Max(1.0, plan.PageWidth);
                        double dy = Math.Sin(angle) * radius / Math.Max(1.0, plan.PageHeight);
                        double size = 7.0 + rng.NextDouble() * 9.0;
                        string color = rng.NextDouble() < 0.24 ? "FFFFFF" : mainColor;
                        string prst = rng.NextDouble() < 0.5 ? "star4" : "star5";
                        int shapeId = nextShapeId++;
                        AppendNativeEffectShapeXml(shapesXml, shapeId,
                            NativeEffectShapePrefix + "Fireworks " + shapeId.ToString(CultureInfo.InvariantCulture),
                            prst, centerX - size / 2.0, centerY - size / 2.0, size, size, color);
                        NativePageParticle particle = new NativePageParticle();
                        particle.ShapeId = shapeId;
                        particle.DeltaX = dx;
                        particle.DeltaY = dy;
                        particle.SpinBy = 0;
                        particle.PresetSubtype = 0;
                        wave.Particles.Add(particle);
                    }
                }
                else
                {
                    int count = 14 + rng.Next(3);
                    for (int p = 0; p < count; p++)
                    {
                        double width = 5.0 + rng.NextDouble() * 6.0;
                        double height = 10.0 + rng.NextDouble() * 9.0;
                        double x = rng.NextDouble() * plan.PageWidth;
                        double y = -height - rng.NextDouble() * plan.PageHeight * 0.20;
                        double dx = (rng.NextDouble() - 0.5) * 0.10;
                        double dy = 0.80 + rng.NextDouble() * 0.35;
                        int spinBy = (rng.NextDouble() < 0.5 ? -1 : 1) *
                            (21600000 + rng.Next(0, 43200000));
                        string color = NativeConfettiColors[rng.Next(NativeConfettiColors.Length)];
                        int shapeId = nextShapeId++;
                        AppendNativeEffectShapeXml(shapesXml, shapeId,
                            NativeEffectShapePrefix + "Confetti " + shapeId.ToString(CultureInfo.InvariantCulture),
                            "rect", x, y, width, height, color);
                        NativePageParticle particle = new NativePageParticle();
                        particle.ShapeId = shapeId;
                        particle.DeltaX = dx;
                        particle.DeltaY = dy;
                        particle.SpinBy = spinBy;
                        particle.PresetSubtype = 4;
                        wave.Particles.Add(particle);
                    }
                }
                effect.Waves.Add(wave);
            }
            return effect;
        }

        private static int StableAnimationSeed(int animationIndex, AnimationEffect effect, int durationMs)
        {
            unchecked
            {
                int hash = (int)2166136261;
                hash = (hash ^ animationIndex) * 16777619;
                hash = (hash ^ (int)effect) * 16777619;
                hash = (hash ^ durationMs) * 16777619;
                return hash;
            }
        }

        private static string FormatNativeDelta(double value)
        {
            bool negative = value < 0;
            string abs = Math.Abs(value).ToString("0.#####", CultureInfo.InvariantCulture);
            return (negative ? "-" : "+") + abs;
        }

        private static void AppendNativeEffectShapeXml(StringBuilder shapesXml, int shapeId, string name,
            string prst, double x, double y, double width, double height, string fillHex)
        {
            shapesXml.Append("<p:sp><p:nvSpPr><p:cNvPr id=\"").Append(shapeId.ToString(CultureInfo.InvariantCulture))
                .Append("\" name=\"").Append(XmlEscape(name)).Append("\"/>")
                .Append("<p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"")
                .Append(Emu(x).ToString(CultureInfo.InvariantCulture)).Append("\" y=\"")
                .Append(Emu(y).ToString(CultureInfo.InvariantCulture)).Append("\"/><a:ext cx=\"")
                .Append(Emu(width).ToString(CultureInfo.InvariantCulture)).Append("\" cy=\"")
                .Append(Emu(height).ToString(CultureInfo.InvariantCulture)).Append("\"/></a:xfrm>")
                .Append("<a:prstGeom prst=\"").Append(prst).Append("\"><a:avLst/></a:prstGeom>")
                .Append("<a:solidFill><a:srgbClr val=\"").Append(fillHex).Append("\"/></a:solidFill>")
                .Append("<a:ln><a:noFill/></a:ln></p:spPr>")
                .Append("<p:txBody><a:bodyPr/><a:lstStyle/><a:p/></p:txBody></p:sp>");
        }

        private static void AppendNativePageEffectRows(NativeTimingBuilder builder, NativePageEffectPlan effectPlan,
            NativeTriggerKind startTrigger)
        {
            if (builder == null || effectPlan == null) return;
            for (int w = 0; w < effectPlan.Waves.Count; w++)
            {
                NativePageWave wave = effectPlan.Waves[w];
                if (wave == null || wave.Particles.Count == 0) continue;
                for (int p = 0; p < wave.Particles.Count; p++)
                {
                    NativePageParticle particle = wave.Particles[p];
                    NativeParticleMotionSpec motion = new NativeParticleMotionSpec(particle, wave.MotionMs);
                    NativeTriggerKind trigger;
                    if (w == 0 && p == 0) trigger = startTrigger;
                    else if (p == 0) trigger = NativeTriggerKind.AfterPrevious;
                    else trigger = NativeTriggerKind.WithPrevious;
                    builder.Add(motion, trigger);
                }
                for (int p = 0; p < wave.Particles.Count; p++)
                {
                    NativePageParticle particle = wave.Particles[p];
                    NativeObjectEffectSpec exit = new NativeObjectEffectSpec(particle.ShapeId, true, AnimationEffect.FadeOut, wave.FadeMs);
                    builder.Add(exit, p == 0 ? NativeTriggerKind.AfterPrevious : NativeTriggerKind.WithPrevious);
                }
            }
        }
    }
}
