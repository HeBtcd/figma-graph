using System;
namespace LiveGraph
{
    public static class EffectBounds
    {
        public const double AnisotropyRatio = 4.0;
        public const double DegenerateLength = 1e-6;
        public const double IsotropyTolerance = 1e-4;
        public struct Vec2
        {
            public double X, Y;
            public Vec2(double x, double y) { X = x; Y = y; }
        }
        public struct Box
        {
            public double MinX, MinY, MaxX, MaxY;
        }
        private static double Len(Vec2 v) { return Math.Sqrt(v.X * v.X + v.Y * v.Y); }
        private static double Dot(Vec2 a, Vec2 b) { return a.X * b.X + a.Y * b.Y; }
        public static void ClampAnisotropy(ref Vec2 x, ref Vec2 y)
        {
            double lx = Len(x), ly = Len(y);
            if (lx <= DegenerateLength || ly <= DegenerateLength) return;
            if (!(lx > AnisotropyRatio * ly || ly > AnisotropyRatio * lx)) return;
            double r = Math.Sqrt(lx * ly);
            double longLen = r * Math.Sqrt(AnisotropyRatio);
            double shortLen = r / Math.Sqrt(AnisotropyRatio);
            if (lx > ly)
            {
                x = new Vec2(x.X * (longLen / lx), x.Y * (longLen / lx));
                y = new Vec2(y.X * (shortLen / ly), y.Y * (shortLen / ly));
            }
            else
            {
                x = new Vec2(x.X * (shortLen / lx), x.Y * (shortLen / lx));
                y = new Vec2(y.X * (longLen / ly), y.Y * (longLen / ly));
            }
        }
        public static Vec2 ExpansionFactors(double radius, double m00, double m01, double m10, double m11)
        {
            Vec2 bx = new Vec2(m00, m10);
            Vec2 by = new Vec2(m01, m11);
            ClampAnisotropy(ref bx, ref by);
            double lx = Len(bx), ly = Len(by);
            if (lx > DegenerateLength && ly > DegenerateLength)
            {
                double max = Math.Max(lx, ly);
                bool scalesMatch = Math.Abs(lx - ly) <= IsotropyTolerance * max;
                bool perpendicular = Math.Abs(Dot(bx, by)) <= lx * ly * IsotropyTolerance;
                if (scalesMatch && perpendicular) return new Vec2(max * radius, max * radius);
            }
            return new Vec2(
                (Math.Abs(bx.X) + Math.Abs(by.X)) * radius,
                (Math.Abs(bx.Y) + Math.Abs(by.Y)) * radius);
        }
        public static Box EffectBoundsFor(Box b, double radius, double m00, double m01, double m10, double m11)
        {
            Vec2 f = ExpansionFactors(radius, m00, m01, m10, m11);
            Box r;
            r.MinX = b.MinX - f.X;
            r.MinY = b.MinY - f.Y;
            r.MaxX = b.MaxX + f.X;
            r.MaxY = b.MaxY + f.Y;
            return r;
        }
        public static Vec2 ReachThroughBasis(double radius, Vec2 bx, Vec2 by)
        {
            ClampAnisotropy(ref bx, ref by);
            double lx = Len(bx), ly = Len(by);
            if (lx > DegenerateLength && ly > DegenerateLength)
            {
                double max = Math.Max(lx, ly);
                bool scalesMatch = Math.Abs(lx - ly) <= IsotropyTolerance * max;
                bool perpendicular = Math.Abs(Dot(bx, by)) <= lx * ly * IsotropyTolerance;
                if (scalesMatch && perpendicular) return new Vec2(max * radius, max * radius);
            }
            return new Vec2(
                (Math.Abs(bx.X) + Math.Abs(by.X)) * radius,
                (Math.Abs(bx.Y) + Math.Abs(by.Y)) * radius);
        }
        public static Vec2 ProgressiveReach(double radius, Vec2 startOffset, Vec2 endOffset,
                                            double m00, double m01, double m10, double m11)
        {
            double dx = endOffset.X - startOffset.X, dy = endOffset.Y - startOffset.Y;
            double a = Math.Sqrt(dx * dx + dy * dy);
            Vec2 n = a <= DegenerateLength ? new Vec2(1, 0) : new Vec2(dx / a, dy / a);
            Vec2 perp = new Vec2(-n.Y, n.X);
            Vec2 bx = new Vec2(m00 * n.X + m01 * n.Y, m10 * n.X + m11 * n.Y);
            Vec2 by = new Vec2(m00 * perp.X + m01 * perp.Y, m10 * perp.X + m11 * perp.Y);
            return ReachThroughBasis(radius, bx, by);
        }
        public static bool InverseTransformPoint(Vec2 point, double m00, double m01, double m10, double m11,
                                                 out Vec2 result)
        {
            double det = m00 * m11 - m01 * m10;
            if (det == 0 || double.IsNaN(det) || double.IsInfinity(det))
            {
                result = new Vec2(0, 0);
                return false;
            }
            double i = 1 / det;
            result = new Vec2((m11 * point.X - m10 * point.Y) * i, (-m01 * point.X + m00 * point.Y) * i);
            return true;
        }
    }
}