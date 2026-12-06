using System;
namespace FigmaGraph
{
    public static class Mask
    {
        public const string Alpha = "ALPHA";
        public const string Outline = "OUTLINE";
        public const string Luminance = "LUMINANCE";
        public static class TypeOrdinal
        {
            public const int Alpha = 0;
            public const int Outline = 1;
            public const int Luminance = 2;
        }
        public const double MaskWeightR = 0.299;
        public const double MaskWeightG = 0.587;
        public const double MaskWeightB = 0.114;
        public const double BlendWeightR = 0.30;
        public const double BlendWeightG = 0.59;
        public const double BlendWeightB = 0.11;
        public struct Texel
        {
            public double R, G, B, A;
            public Texel(double r, double g, double b, double a) { R = r; G = g; B = b; A = a; }
        }
        public static double LuminanceMaskLuminance(Texel texel)
        {
            double c = texel.R * texel.R * MaskWeightR
                     + texel.G * texel.G * MaskWeightG
                     + texel.B * texel.B * MaskWeightB;
            return Math.Sqrt(c);
        }
        public static double MaskCoverage(string maskType, Texel maskTexel, bool binary)
        {
            if (maskType != Alpha && maskType != Luminance && maskType != Outline)
                throw new ArgumentException("unrecognised mask type: " + maskType);
            double a = maskTexel.A;
            if (binary) return a == 0.0 ? 0.0 : 1.0;
            if (maskType == Alpha) return a;
            if (maskType == Luminance) return a * LuminanceMaskLuminance(maskTexel);
            return a;
        }
        public static Texel MaskComposite(Texel target, Texel backdrop, double coverage, bool passThrough)
        {
            if (passThrough)
            {
                Texel r;
                r.R = Mix(target.R, backdrop.R, coverage);
                r.G = Mix(target.G, backdrop.G, coverage);
                r.B = Mix(target.B, backdrop.B, coverage);
                r.A = Mix(target.A, backdrop.A, coverage);
                return r;
            }
            Texel iso;
            iso.R = target.R * coverage;
            iso.G = target.G * coverage;
            iso.B = target.B * coverage;
            iso.A = target.A * coverage;
            return iso;
        }
        private static double Mix(double target, double backdrop, double t)
        {
            return backdrop + (target - backdrop) * t;
        }
    }
}