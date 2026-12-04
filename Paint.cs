using System;
namespace FigmaGraph
{
    public static class Paint
    {
        public const int GradientLinear = 1;
        public const int GradientRadial = 2;
        public const int GradientAngular = 3;
        public const int GradientDiamond = 4;
        public const double ShaderPi = 3.141592;
        public struct Vec2
        {
            public double X, Y;
            public Vec2(double x, double y) { X = x; Y = y; }
        }
        public static double RampCoordinate() { return 0.25 + (0.75 - 0.25) / 256.0; }
        public static double GradientParameter(int type, Vec2 uv)
        {
            double hx = uv.X - 0.5;
            double hy = uv.Y - 0.5;
            switch (type)
            {
                case GradientLinear:
                    return hx + 0.5;
                case GradientRadial:
                    return 2.0 * Math.Sqrt(hx * hx + hy * hy);
                case GradientAngular:
                    {
                        double raw = Math.Atan2(hy, hx) / (2.0 * ShaderPi);
                        return raw - Math.Floor(raw);
                    }
                case GradientDiamond:
                    return 2.0 * Math.Max(Math.Abs(hx + hy), Math.Abs(hy - hx));
                default:
                    throw new ArgumentException("unrecognised gradient type: " + type);
            }
        }
        public static Vec2 SampleUV(int type, Vec2 uv)
        {
            return new Vec2(GradientParameter(type, uv), RampCoordinate());
        }
        public static double[] ComposePaintTransform(double[] transform, Vec2 paintSize)
        {
            if (transform == null || transform.Length < 9)
                throw new ArgumentException("transform must contain at least 9 elements", "transform");
            if (double.IsNaN(paintSize.X) || double.IsInfinity(paintSize.X) || paintSize.X == 0.0 ||
                double.IsNaN(paintSize.Y) || double.IsInfinity(paintSize.Y) || paintSize.Y == 0.0)
                throw new ArgumentException("paintSize components must be finite and non-zero", "paintSize");
            double sx = 1 / paintSize.X;
            double sy = 1 / paintSize.Y;
            double[] m = new double[9];
            for (int row = 0; row < 3; row++)
            {
                m[row * 3 + 0] = transform[row * 3 + 0] * sx;
                m[row * 3 + 1] = transform[row * 3 + 1] * sy;
                m[row * 3 + 2] = transform[row * 3 + 2];
            }
            return m;
        }
    }
}