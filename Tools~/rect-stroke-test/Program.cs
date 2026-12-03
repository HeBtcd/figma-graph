using System;
using LiveGraph;

namespace LiveGraphRectStrokeTest
{
    // RectStroke against areas computed independently from its equations: a contour's area is its
    // offset box minus, per corner, the square an arc or bevel cuts away plus what it puts back.
    internal static class Program
    {
        private static int _passed;
        private static int _failed;
        private const int N = RectStroke.ArcSegments;

        private static int Main()
        {
            Run("sharp rectangle, centre / inside / outside miter", SharpAligns);
            Run("sharp rectangle, outside bevel and round joins", OutsideJoins);
            Run("rounded rectangle, centre", RoundedCentre);
            Run("inside stroke deeper than the radius turns the inner corner sharp", InnerSharp);
            Run("inside stroke wider than half the shape fills it", Collapsed);
            Run("mixed radii, outside round", MixedRadii);
            Run("radii clamp to half the shorter side", Clamp);
            Run("triangles keep one orientation (no fold-over)", Orientation);
            Run("deterministic: equal inputs give identical arrays", Deterministic);
            Run("zero weight is an empty mesh", ZeroWeight);
            Run("bad input is an explicit error", BadInput);

            Console.WriteLine("rect-stroke-test: " + _passed + " passed, " + _failed + " failed");
            return _failed == 0 ? 0 : 1;
        }

        private static void Run(string name, Action test)
        {
            try { test(); _passed++; Console.WriteLine("PASS " + name); }
            catch (Exception e) { _failed++; Console.WriteLine("FAIL " + name + ": " + e.Message); }
        }

        private static double Quarter(double rho) => N * 0.5 * rho * rho * Math.Sin(Math.PI / (2 * N));

        // Area enclosed by the outline offset by t: corners are 'arc', 'bevel' or 'point'.
        private static double Contour(double w, double h, double[] rho, string[] kind, double t)
        {
            double a = (w + 2 * t) * (h + 2 * t);
            for (int i = 0; i < 4; i++)
            {
                if (kind[i] == "arc") a += Quarter(rho[i]) - rho[i] * rho[i];
                else if (kind[i] == "bevel") a -= rho[i] * rho[i] / 2;
            }
            return a;
        }

        private static double Area(VectorMesh.Mesh m)
        {
            double s = 0;
            for (int i = 0; i < m.Indices.Length; i += 3) s += Math.Abs(Signed(m, i));
            return s;
        }

        private static double Signed(VectorMesh.Mesh m, int i)
        {
            double ax = m.Vertices[m.Indices[i] * 2], ay = m.Vertices[m.Indices[i] * 2 + 1];
            double bx = m.Vertices[m.Indices[i + 1] * 2], by = m.Vertices[m.Indices[i + 1] * 2 + 1];
            double cx = m.Vertices[m.Indices[i + 2] * 2], cy = m.Vertices[m.Indices[i + 2] * 2 + 1];
            return 0.5 * ((bx - ax) * (cy - ay) - (cx - ax) * (by - ay));
        }

        private static void Near(double expected, double actual, string what)
        {
            if (Math.Abs(expected - actual) > 1e-6 * Math.Max(1, Math.Abs(expected)))
                throw new Exception($"{what}: expected {expected}, got {actual}");
        }

        private static readonly string[] P4 = { "point", "point", "point", "point" };
        private static readonly string[] A4 = { "arc", "arc", "arc", "arc" };
        private static double[] R(double r) => new[] { r, r, r, r };

        private static void SharpAligns()
        {
            Near(104 * 54 - 96 * 46, Area(RectStroke.Build(100, 50, R(0), 4, RectStroke.Align.Center, RectStroke.Join.Miter)), "centre");
            Near(100 * 50 - 92 * 42, Area(RectStroke.Build(100, 50, R(0), 4, RectStroke.Align.Inside, RectStroke.Join.Miter)), "inside");
            Near(108 * 58 - 100 * 50, Area(RectStroke.Build(100, 50, R(0), 4, RectStroke.Align.Outside, RectStroke.Join.Miter)), "outside");
        }

        private static void OutsideJoins()
        {
            var bevel = Contour(100, 50, R(4), new[] { "bevel", "bevel", "bevel", "bevel" }, 4) - 100 * 50;
            Near(bevel, Area(RectStroke.Build(100, 50, R(0), 4, RectStroke.Align.Outside, RectStroke.Join.Bevel)), "bevel");
            var round = Contour(100, 50, R(4), A4, 4) - 100 * 50;
            Near(round, Area(RectStroke.Build(100, 50, R(0), 4, RectStroke.Align.Outside, RectStroke.Join.Round)), "round");
            // inside and centre joins on a sharp rectangle do not depend on the join
            Near(100 * 50 - 92 * 42, Area(RectStroke.Build(100, 50, R(0), 4, RectStroke.Align.Inside, RectStroke.Join.Round)), "inside round");
        }

        private static void RoundedCentre()
        {
            var expected = Contour(100, 50, R(12), A4, 2) - Contour(100, 50, R(8), A4, -2);
            foreach (var j in new[] { RectStroke.Join.Miter, RectStroke.Join.Bevel, RectStroke.Join.Round })
                Near(expected, Area(RectStroke.Build(100, 50, R(10), 4, RectStroke.Align.Center, j)), "rounded " + j);
        }

        private static void InnerSharp()
        {
            var expected = Contour(100, 50, R(1), A4, 0) - Contour(100, 50, R(0), P4, -4);
            Near(expected, Area(RectStroke.Build(100, 50, R(1), 4, RectStroke.Align.Inside, RectStroke.Join.Miter)), "inside r=1");
        }

        private static void Collapsed()
        {
            Near(10 * 100, Area(RectStroke.Build(10, 100, R(0), 20, RectStroke.Align.Inside, RectStroke.Join.Miter)), "filled");
        }

        private static void MixedRadii()
        {
            var r = new double[] { 0, 10, 20, 5 };
            var outer = Contour(100, 60, new double[] { 2, 12, 22, 7 }, A4, 2);
            var inner = Contour(100, 60, r, new[] { "point", "arc", "arc", "arc" }, 0);
            Near(outer - inner, Area(RectStroke.Build(100, 60, r, 2, RectStroke.Align.Outside, RectStroke.Join.Round)), "mixed");
        }

        private static void Clamp()
        {
            var expected = Contour(40, 20, R(11), A4, 1) - Contour(40, 20, R(9), A4, -1);
            Near(expected, Area(RectStroke.Build(40, 20, R(50), 2, RectStroke.Align.Center, RectStroke.Join.Miter)), "clamped");
        }

        private static void Orientation()
        {
            foreach (var al in new[] { RectStroke.Align.Center, RectStroke.Align.Inside, RectStroke.Align.Outside })
                foreach (var j in new[] { RectStroke.Join.Miter, RectStroke.Join.Bevel, RectStroke.Join.Round })
                    foreach (var r in new[] { R(0), R(6), new double[] { 0, 3, 30, 1 } })
                    {
                        var m = RectStroke.Build(80, 40, r, 5, al, j);
                        for (int i = 0; i < m.Indices.Length; i += 3)
                            if (Signed(m, i) < -1e-9) throw new Exception($"{al} {j} [{string.Join(",", r)}]: triangle {i / 3} is flipped");
                        if (m.Indices.Length != 6 * 4 * (N + 1)) throw new Exception("index count");
                        foreach (var ix in m.Indices) if (ix < 0 || ix >= m.Vertices.Length / 2) throw new Exception("index range");
                    }
        }

        private static void Deterministic()
        {
            var a = RectStroke.Build(73.5, 41.25, new double[] { 3, 7.5, 0, 12 }, 3.5, RectStroke.Align.Outside, RectStroke.Join.Round);
            var b = RectStroke.Build(73.5, 41.25, new double[] { 3, 7.5, 0, 12 }, 3.5, RectStroke.Align.Outside, RectStroke.Join.Round);
            if (a.Vertices.Length != b.Vertices.Length) throw new Exception("lengths");
            for (int i = 0; i < a.Vertices.Length; i++)
                if (BitConverter.DoubleToInt64Bits(a.Vertices[i]) != BitConverter.DoubleToInt64Bits(b.Vertices[i])) throw new Exception("vertex " + i);
        }

        private static void ZeroWeight()
        {
            var m = RectStroke.Build(10, 10, R(2), 0, RectStroke.Align.Center, RectStroke.Join.Miter);
            if (m.Vertices.Length != 0 || m.Indices.Length != 0) throw new Exception("not empty");
        }

        private static void BadInput()
        {
            Throws("BadSize", () => RectStroke.Build(double.NaN, 1, R(0), 1, RectStroke.Align.Center, RectStroke.Join.Miter));
            Throws("BadWeight", () => RectStroke.Build(1, 1, R(0), -1, RectStroke.Align.Center, RectStroke.Join.Miter));
            Throws("BadRadii", () => RectStroke.Build(1, 1, new double[] { 0, 0, 0 }, 1, RectStroke.Align.Center, RectStroke.Join.Miter));
            Throws("BadAlign", () => RectStroke.Build(1, 1, R(0), 1, (RectStroke.Align)7, RectStroke.Join.Miter));
            Throws("BadJoin", () => RectStroke.Build(1, 1, R(0), 1, RectStroke.Align.Center, (RectStroke.Join)7));
        }

        private static void Throws(string reason, Action f)
        {
            try { f(); }
            catch (RectStroke.StrokeError e) { if (e.Reason == reason) return; throw new Exception($"expected {reason}, got {e.Reason}"); }
            throw new Exception($"expected {reason}, nothing thrown");
        }
    }
}
