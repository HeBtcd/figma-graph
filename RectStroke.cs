using System;

namespace FigmaGraph
{
    public static class RectStroke
    {
        public const int ArcSegments = 8;

        public enum Align { Center = 0, Inside = 1, Outside = 2 }
        public enum Join { Miter = 0, Bevel = 1, Round = 2 }

        public sealed class StrokeError : Exception
        {
            public string Reason { get; }
            public StrokeError(string reason, string detail) : base(reason + ": " + detail) { Reason = reason; }
        }

        public static VectorMesh.Mesh Build(double width, double height, double[] radii, double weight, Align align, Join join)
        {
            if (!Finite(width) || !Finite(height) || width < 0 || height < 0)
                throw new StrokeError("BadSize", $"{width} x {height}");
            if (radii == null || radii.Length != 4)
                throw new StrokeError("BadRadii", "four corner radii are required");
            if (!Finite(weight) || weight < 0)
                throw new StrokeError("BadWeight", $"{weight}");
            if (align != Align.Center && align != Align.Inside && align != Align.Outside)
                throw new StrokeError("BadAlign", $"{(int)align}");
            if (join != Join.Miter && join != Join.Bevel && join != Join.Round)
                throw new StrokeError("BadJoin", $"{(int)join}");
            foreach (var r in radii)
                if (!Finite(r)) throw new StrokeError("BadRadii", $"{r}");

            if (weight == 0) return new VectorMesh.Mesh { Vertices = new double[0], Indices = new int[0] };

            double half = Math.Min(width, height) / 2;
            var rs = new double[4];
            for (int i = 0; i < 4; i++) rs[i] = Math.Max(0, Math.Min(radii[i], half));

            double tIn = align == Align.Center ? -weight / 2 : align == Align.Inside ? -weight : 0;
            double tOut = align == Align.Center ? weight / 2 : align == Align.Inside ? 0 : weight;
            tIn = Math.Max(tIn, -half);

            var inner = Contour(width, height, rs, tIn, join);
            var outer = Contour(width, height, rs, tOut, join);
            int m = inner.Length / 2;

            var verts = new double[inner.Length + outer.Length];
            Array.Copy(inner, 0, verts, 0, inner.Length);
            Array.Copy(outer, 0, verts, inner.Length, outer.Length);
            var tris = new int[m * 6];
            for (int i = 0; i < m; i++)
            {
                int j = (i + 1) % m;
                int a = i, b = m + i, c = m + j, d = j;
                tris[i * 6 + 0] = a; tris[i * 6 + 1] = b; tris[i * 6 + 2] = c;
                tris[i * 6 + 3] = a; tris[i * 6 + 4] = c; tris[i * 6 + 5] = d;
            }
            return new VectorMesh.Mesh { Vertices = verts, Indices = tris };
        }

        static double[] Contour(double w, double h, double[] r, double t, Join join)
        {
            const int k = ArcSegments + 1;
            var pts = new double[4 * k * 2];
            for (int c = 0; c < 4; c++)
            {
                double cx = c == 0 || c == 3 ? r[c] : w - r[c];
                double cy = c == 0 || c == 1 ? r[c] : h - r[c];
                double a0 = c == 0 ? Math.PI : c == 1 ? 1.5 * Math.PI : c == 2 ? 0 : 0.5 * Math.PI;
                double n0x = Math.Cos(a0), n0y = Math.Sin(a0);
                double n1x = Math.Cos(a0 + 0.5 * Math.PI), n1y = Math.Sin(a0 + 0.5 * Math.PI);
                n0x = Snap(n0x); n0y = Snap(n0y); n1x = Snap(n1x); n1y = Snap(n1y);
                double rho = r[c] + t;
                for (int s = 0; s < k; s++)
                {
                    double x, y;
                    if (rho > 0 && (r[c] > 0 || join == Join.Round))
                    {
                        double a = a0 + 0.5 * Math.PI * s / ArcSegments;
                        x = cx + rho * Snap(Math.Cos(a)); y = cy + rho * Snap(Math.Sin(a));
                    }
                    else if (rho > 0 && join == Join.Bevel)
                    {
                        double u = s / (double)ArcSegments;
                        x = cx + rho * (n0x + (n1x - n0x) * u); y = cy + rho * (n0y + (n1y - n0y) * u);
                    }
                    else
                    {
                        x = cx + rho * (n0x + n1x); y = cy + rho * (n0y + n1y);
                    }
                    pts[(c * k + s) * 2] = x; pts[(c * k + s) * 2 + 1] = y;
                }
            }
            return pts;
        }

        static double Snap(double v) => Math.Abs(v) < 1e-12 ? 0 : Math.Abs(v - 1) < 1e-12 ? 1 : Math.Abs(v + 1) < 1e-12 ? -1 : v;

        static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);
    }
}
