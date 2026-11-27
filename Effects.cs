using System;
using System.Collections.Generic;
namespace LiveGraph
{
    public static class Effects
    {
        public static class Effect
        {
            public const string InnerShadow = "INNER_SHADOW";
            public const string DropShadow = "DROP_SHADOW";
            public const string BackgroundBlur = "BACKGROUND_BLUR";
            public const string LayerBlur = "LAYER_BLUR";
            public const string Texture = "TEXTURE";
            public const string Noise = "NOISE";
            public const string Glass = "GLASS";
        }
        public static string RenderTreeName(string canonical)
        {
            if (canonical == Effect.LayerBlur) return "FOREGROUND_BLUR";
            if (canonical == Effect.Texture) return "GRAIN";
            return canonical;
        }
        public static class Discriminant
        {
            public const int InnerShadow = 0;
            public const int DropShadow = 1;
            public const int BackgroundBlur = 2;
            public const int LayerBlur = 3;
            public const int Texture = 6;
            public const int Noise = 7;
            public const int Glass = 8;
        }
        public static string NormalizeType(string name)
        {
            if (name == "FOREGROUND_BLUR") return Effect.LayerBlur;
            if (name == "GRAIN") return Effect.Texture;
            return name;
        }
        public static readonly string[] Stage =
        {
            "backdrop",
            "dropShadows",
            "fill",
            "stroke",
            "innerShadows",
            "topEffects",
        };
        public class LayerEffect
        {
            public string Type;
            public bool IsEnabled = true;
            public double ColorAlpha;
            public double BlurRadius;
            public double BlurStartRadius;
            public double BlurOffsetX;
            public double BlurOffsetY;
            public double Spread;
            public string BlurOpType = "NORMAL";
            public bool ShowShadowBehindNode;
            public string BlendMode = "NORMAL";
            public bool ClipToShape;
            public int Seed;
            public double NoiseSizeX;
            public string NoiseType = "MONOTONE";
            public double Density;
            public double SecondaryColorAlpha;
            public double Splay;
            public double RefractionIntensity;
            public double RefractionDistance;
            public double SpecularIntensity;
            public double SpecularAngle;
            public double BevelSize;
            public double ChromaticAberration;
            public LayerEffect() { }
            public LayerEffect(string type) { Type = type; }
        }
        public static bool IsVisible(LayerEffect effect)
        {
            string type = NormalizeType(effect.Type);
            bool enabled = effect.IsEnabled;
            if (type == Effect.DropShadow)
                return enabled && effect.ColorAlpha > 0.0;
            if (type == Effect.InnerShadow)
                return enabled && effect.ColorAlpha > 0.0
                    && (effect.BlurRadius > 0.0 || effect.BlurOffsetX != 0.0 || effect.BlurOffsetY != 0.0 || effect.Spread > 0.0);
            if (type == Effect.BackgroundBlur || type == Effect.LayerBlur)
                return enabled && (effect.BlurRadius > 0.0 || effect.BlurStartRadius > 0.0);
            if (type == Effect.Texture)
                return enabled && effect.BlurRadius > 0.0;
            if (type == Effect.Noise || type == Effect.Glass)
                return enabled;
            if (type == "CUSTOM") return enabled;
            return false;
        }
        public class StageGroup
        {
            public string Stage;
            public List<LayerEffect> Effects = new List<LayerEffect>();
        }
        public static List<StageGroup> DrawOrder(IList<LayerEffect> effects)
        {
            List<LayerEffect> visible = new List<LayerEffect>();
            foreach (LayerEffect e in effects)
                if (IsVisible(e)) visible.Add(e);
            List<StageGroup> result = new List<StageGroup>();
            StageGroup backdrop = new StageGroup(); backdrop.Stage = "backdrop";
            foreach (LayerEffect e in visible)
            {
                string t = NormalizeType(e.Type);
                if (t == Effect.BackgroundBlur || t == Effect.Glass) { backdrop.Effects.Add(e); break; }
            }
            result.Add(backdrop);
            StageGroup drops = new StageGroup(); drops.Stage = "dropShadows";
            foreach (LayerEffect e in visible)
                if (NormalizeType(e.Type) == Effect.DropShadow) drops.Effects.Add(e);
            result.Add(drops);
            StageGroup fill = new StageGroup(); fill.Stage = "fill"; result.Add(fill);
            StageGroup stroke = new StageGroup(); stroke.Stage = "stroke"; result.Add(stroke);
            StageGroup inners = new StageGroup(); inners.Stage = "innerShadows";
            foreach (LayerEffect e in visible)
                if (NormalizeType(e.Type) == Effect.InnerShadow) inners.Effects.Add(e);
            result.Add(inners);
            StageGroup tops = new StageGroup(); tops.Stage = "topEffects";
            foreach (LayerEffect e in visible)
            {
                string t = NormalizeType(e.Type);
                if (t == Effect.LayerBlur || t == Effect.Texture || t == Effect.Noise) tops.Effects.Add(e);
            }
            result.Add(tops);
            return result;
        }
        public static List<LayerEffect> IgnoredBackdropEffects(IList<LayerEffect> effects)
        {
            List<LayerEffect> backdropDependent = new List<LayerEffect>();
            foreach (LayerEffect e in effects)
            {
                if (!IsVisible(e)) continue;
                string t = NormalizeType(e.Type);
                if (t == Effect.BackgroundBlur || t == Effect.Glass) backdropDependent.Add(e);
            }
            List<LayerEffect> ignored = new List<LayerEffect>();
            for (int i = 1; i < backdropDependent.Count; i++) ignored.Add(backdropDependent[i]);
            return ignored;
        }
        public static SortedDictionary<string, object> EffectIdentity(LayerEffect effect)
        {
            string type = NormalizeType(effect.Type);
            SortedDictionary<string, object> id = new SortedDictionary<string, object>();
            if (type == Effect.InnerShadow)
            {
                id["blendMode"] = effect.BlendMode;
                id["blurOffsetX"] = effect.BlurOffsetX;
                id["blurOffsetY"] = effect.BlurOffsetY;
                id["blurRadius"] = effect.BlurRadius;
                id["colorAlpha"] = effect.ColorAlpha;
                id["spread"] = effect.Spread;
            }
            else if (type == Effect.DropShadow)
            {
                id["blendMode"] = effect.BlendMode;
                id["blurOffsetX"] = effect.BlurOffsetX;
                id["blurOffsetY"] = effect.BlurOffsetY;
                id["blurRadius"] = effect.BlurRadius;
                id["colorAlpha"] = effect.ColorAlpha;
                id["spread"] = effect.Spread;
                id["showShadowBehindNode"] = effect.ShowShadowBehindNode;
            }
            else if (type == Effect.LayerBlur || type == Effect.BackgroundBlur)
            {
                id["blurOpType"] = effect.BlurOpType;
                id["blurRadius"] = effect.BlurRadius;
                if (effect.BlurOpType == "PROGRESSIVE")
                {
                    id["blurStartRadius"] = effect.BlurStartRadius;
                    id["blurStartOffset"] = effect.BlurOffsetX;
                    id["blurEndOffset"] = effect.BlurOffsetY;
                }
            }
            else if (type == Effect.Texture)
            {
                id["blurRadius"] = effect.BlurRadius;
                id["clipToShape"] = effect.ClipToShape;
                id["seed"] = effect.Seed;
                id["noiseSize"] = effect.NoiseSizeX;
            }
            else if (type == Effect.Noise)
            {
                id["blendMode"] = effect.BlendMode;
                id["density"] = effect.Density;
                id["noiseSize"] = effect.NoiseSizeX;
                id["noiseType"] = effect.NoiseType;
                id["secondaryColorAlpha"] = effect.SecondaryColorAlpha;
                id["seed"] = effect.Seed;
            }
            else if (type == Effect.Glass)
            {
                id["bevelSize"] = effect.BevelSize;
                id["blurRadius"] = effect.BlurRadius;
                id["chromaticAberration"] = effect.ChromaticAberration;
                id["refractionDistance"] = effect.RefractionDistance;
                id["refractionIntensity"] = effect.RefractionIntensity;
                id["secondaryColorAlpha"] = effect.SecondaryColorAlpha;
                id["specularAngle"] = effect.SpecularAngle;
                id["specularIntensity"] = effect.SpecularIntensity;
                id["splay"] = effect.Splay;
            }
            return id;
        }
    }
}