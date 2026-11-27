using System;
using System.Collections.Generic;
namespace LiveGraph
{
    public static class EffectSemantics
    {
        public static int StencilRef(int depth) { return (1 << depth) - 1; }

        public static int ShiftStencil(int stencil, int ancestorDepth)
        { return ancestorDepth > 0 ? stencil >> ancestorDepth : stencil; }

        public static bool KnockoutRequired(bool inner, bool showShadowBehindNode,
            bool groupWithFreeChildren, bool opaqueFill, bool strokeGeometry,
            bool opaqueStrokePaint, bool strokeBeyondFill)
        {
            if (inner || showShadowBehindNode) return false;
            bool covers = !groupWithFreeChildren && opaqueFill
                && (!strokeGeometry || opaqueStrokePaint || !strokeBeyondFill);
            return !covers;
        }

        public static bool UsesSoftSourceGate(bool inner, bool hasAnalyticMask)
        { return inner && hasAnalyticMask; }

        public static bool IsIsolatedOwner(bool inner, int activeChildren)
        { return inner && activeChildren > 0; }

        public static bool RepaintPath(bool noise, bool layerBlur, bool chain)
        { return noise || layerBlur || chain; }

        public static bool NeedsFrameMask(bool inner, bool noise, bool layerBlur, bool chain, bool knockout)
        { return knockout && !inner && !noise && !layerBlur && !chain; }

        public static bool CaptureUsesCaster(bool inner, bool noise, bool layerBlur)
        { return !inner && !noise && !layerBlur; }

        public static bool SuppressesEffects(bool? visible, float? opacity)
        { return visible == false || (opacity ?? 1) <= 0; }

        public static float RasterScale(float reach, int baseTile, int samples)
        {
            if (reach <= 0) return 1;
            int textureSize = baseTile * samples;
            double normalizedReach = (double)reach / baseTile;
            double count = Math.Min(64, normalizedReach / (1 + 2 * normalizedReach) * textureSize);
            double scale = count / textureSize / normalizedReach;
            if (scale > 4.0 / textureSize)
                scale = Math.Floor(scale * (.5 * textureSize) + .5) / (.5 * textureSize);
            return (float)scale;
        }

        public static bool NeedsHalfBlur(float reachPixels, float tapsX, float tapsY)
        { return reachPixels > 4 || tapsX > 64 || tapsY > 64; }

        public static float BlurTaps(bool half, float rawTaps)
        { return Math.Min(half ? 128f : 64f, rawTaps); }

        public static float ChainBlurTaps(bool half, float rawTaps)
        { return half ? Math.Min(64f, .5f * rawTaps) : Math.Min(64f, rawTaps); }

        public const int InnerShadowSamples = 4;

        public const int DropShadowSamples = 1;

        public static float NoiseSize(float? component, float? noiseSize)
        { return component ?? noiseSize ?? 1f; }

        public static bool NoiseSizeFine(float? sizeX, float? noiseSize)
        { return NoiseSize(sizeX, noiseSize) <= 1; }

        public static int NoiseSampleCount(float devicePixelRatio)
        { return devicePixelRatio > 3 ? 2 : 4; }

        public static int ChainSampleCount<T>(IEnumerable<T> specs, Func<T, string> typeOf,
            Func<T, float?> noiseSizeX, Func<T, float?> noiseSize, float devicePixelRatio)
        {
            foreach (var spec in specs)
                if (TypeIs(typeOf(spec), Effects.Effect.Noise) && NoiseSizeFine(noiseSizeX(spec), noiseSize(spec)))
                    return NoiseSampleCount(devicePixelRatio);
            foreach (var spec in specs)
                if (TypeIs(typeOf(spec), Effects.Effect.InnerShadow)) return InnerShadowSamples;
            return 1;
        }

        public static int NoiseTypeId(string noiseType)
        {
            switch (noiseType)
            {
                case "MULTITONE": return 0;
                case "MONOTONE": return 1;
                case "DUOTONE": return 2;
                default: throw new NotSupportedException("Unknown Noise type: " + noiseType);
            }
        }

        public static bool NoiseAppliesOpacity(int noiseTypeId) { return noiseTypeId == 0; }

        public static bool NoiseHasSecondaryColor(int noiseTypeId) { return noiseTypeId == 2; }

        public static bool TypeIs(string rawType, string canonical)
        { return Effects.NormalizeType(rawType) == canonical; }

        public static void ChainStrata<T>(IEnumerable<T> specs, Func<T, string> typeOf,
            out List<T> innerShadows, out List<T> repaints)
        {
            innerShadows = new List<T>();
            repaints = new List<T>();
            foreach (var spec in specs)
            {
                string type = Effects.NormalizeType(typeOf(spec));
                if (type == Effects.Effect.InnerShadow) innerShadows.Add(spec);
                else if (type == Effects.Effect.LayerBlur || type == Effects.Effect.Texture
                    || type == Effects.Effect.Noise)
                    repaints.Add(spec);
            }
        }

        public static bool PostPaint(string rawType)
        {
            string type = Effects.NormalizeType(rawType);
            return type == Effects.Effect.InnerShadow || type == Effects.Effect.LayerBlur
                || type == Effects.Effect.Texture || type == Effects.Effect.Noise;
        }

        public static bool NeedsChain<T>(IEnumerable<T> specs, Func<T, string> typeOf)
        {
            int innerCount = 0; bool repaints = false;
            foreach (var spec in specs)
            {
                string type = Effects.NormalizeType(typeOf(spec));
                if (!PostPaint(type)) continue;
                ++innerCount;
                if (type == Effects.Effect.LayerBlur || type == Effects.Effect.Noise) repaints = true;
            }
            return innerCount > 1 && repaints;
        }

        public enum ClipDispatchKind
        {
            None,
            MaskMode,
            CornerRadius,
            Scissor,
            ScissorStencil,
        }

        public static TransformClip.Mechanism ClipMechanism(ClipDispatchKind kind)
        {
            string id;
            switch (kind)
            {
                case ClipDispatchKind.MaskMode: id = "mask-mode"; break;
                case ClipDispatchKind.CornerRadius: id = "corner-radius"; break;
                case ClipDispatchKind.Scissor: id = "scissor"; break;
                case ClipDispatchKind.ScissorStencil: id = "mask-texture"; break;
                default: return default(TransformClip.Mechanism);
            }
            foreach (var mechanism in TransformClip.ClipMechanisms())
                if (mechanism.Id == id) return mechanism;
            throw new InvalidOperationException(
                "transform-clip: recovered clip vocabulary no longer declares '" + id + "'");
        }

        public static string ClipMechanismId(ClipDispatchKind kind)
        {
            return ClipMechanism(kind).Id;
        }

        public static ClipDispatchKind DispatchClip(bool clip, bool alphaMask,
            bool hasDraw, bool hasClipShape, float rotation)
        {
            if (!clip) return ClipDispatchKind.None;
            if (alphaMask && hasDraw) return ClipDispatchKind.MaskMode;
            if (hasClipShape) return ClipDispatchKind.CornerRadius;
            if (Math.Abs(rotation) < 0.01f) return ClipDispatchKind.Scissor;
            return ClipDispatchKind.ScissorStencil;
        }
    }
}