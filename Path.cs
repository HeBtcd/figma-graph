using System;
using System.Collections.Generic;
using System.Globalization;

namespace FigmaGraph
{

    public static class Path
    {
        public sealed class PathError : Exception
        {
            public string Reason { get; }
            public PathError(string reason, string detail) : base(reason + ": " + detail) { Reason = reason; }
        }

        public struct Command { public char Cmd; public double[] Args; }
        public struct Subpath { public double[] Points; public bool Closed; }

        private static int ParamCount(char c)
        {
            switch (c)
            {
                case 'M': case 'L': case 'T': return 2;
                case 'H': case 'V': return 1;
                case 'C': return 6;
                case 'S': case 'Q': return 4;
                case 'A': return 7;
                default: return 0;
            }
        }

        private static bool IsNumberStart(char c)
            => char.IsDigit(c) || c == '+' || c == '-' || c == '.';

        public static List<Command> Parse(string d)
        {
            if (string.IsNullOrWhiteSpace(d)) throw new PathError("Empty", "path data is empty");
            var outList = new List<Command>();
            int i = 0;
            double x = 0, y = 0, sx = 0, sy = 0;
            char letter = '\0';
            bool rel = false;
            double[] prevCtrl = null;
            bool prevIsC = false, prevIsQ = false;

            void Skip() { while (i < d.Length && (d[i] == ' ' || d[i] == ',' || d[i] == '\t' || d[i] == '\n' || d[i] == '\r')) i++; }
            bool PeekNum()
            {
                Skip();
                return i < d.Length && IsNumberStart(d[i]);
            }
            double Num()
            {
                Skip();
                int start = i;
                if (i < d.Length && (d[i] == '+' || d[i] == '-')) i++;
                bool any = false;
                while (i < d.Length && char.IsDigit(d[i])) { i++; any = true; }
                if (i < d.Length && d[i] == '.')
                {
                    i++;
                    while (i < d.Length && char.IsDigit(d[i])) { i++; any = true; }
                }
                if (!any) throw new PathError("Malformed", $"expected number at offset {start}");
                if (i < d.Length && (d[i] == 'e' || d[i] == 'E'))
                {
                    i++;
                    if (i < d.Length && (d[i] == '+' || d[i] == '-')) i++;
                    while (i < d.Length && char.IsDigit(d[i])) i++;
                }
                return double.Parse(d.Substring(start, i - start), CultureInfo.InvariantCulture);
            }

            void Abs(char cmd, double[] a)
            {
                if (cmd == 'H') { if (rel) a[0] += x; return; }
                if (cmd == 'V') { if (rel) a[0] += y; return; }
                if (rel) for (int k = 0; k + 1 < a.Length; k += 2) { a[k] += x; a[k + 1] += y; }
            }

            void Emit(char cmd, double[] a)
            {
                double[] ctrl = null;
                bool isC = false, isQ = false;
                switch (cmd)
                {
                    case 'M': x = a[0]; y = a[1]; sx = x; sy = y; outList.Add(new Command { Cmd = 'M', Args = new[] { x, y } }); break;
                    case 'L': x = a[0]; y = a[1]; outList.Add(new Command { Cmd = 'L', Args = new[] { x, y } }); break;
                    case 'H': x = a[0]; outList.Add(new Command { Cmd = 'L', Args = new[] { x, y } }); break;
                    case 'V': y = a[0]; outList.Add(new Command { Cmd = 'L', Args = new[] { x, y } }); break;
                    case 'C':
                        ctrl = new[] { a[2], a[3] }; isC = true;
                        outList.Add(new Command { Cmd = 'C', Args = new[] { x, y, a[0], a[1], a[2], a[3], a[4], a[5] } });
                        x = a[4]; y = a[5];
                        break;
                    case 'S':
                    {
                        double c1x = prevIsC ? 2 * x - prevCtrl[0] : x;
                        double c1y = prevIsC ? 2 * y - prevCtrl[1] : y;
                        ctrl = new[] { a[0], a[1] }; isC = true;
                        outList.Add(new Command { Cmd = 'C', Args = new[] { x, y, c1x, c1y, a[0], a[1], a[2], a[3] } });
                        x = a[2]; y = a[3];
                        break;
                    }
                    case 'Q':
                        ctrl = new[] { a[0], a[1] }; isQ = true;
                        outList.Add(new Command { Cmd = 'Q', Args = new[] { x, y, a[0], a[1], a[2], a[3] } });
                        x = a[2]; y = a[3];
                        break;
                    case 'T':
                    {
                        double qx = prevIsQ ? 2 * x - prevCtrl[0] : x;
                        double qy = prevIsQ ? 2 * y - prevCtrl[1] : y;
                        ctrl = new[] { qx, qy }; isQ = true;
                        outList.Add(new Command { Cmd = 'Q', Args = new[] { x, y, qx, qy, a[0], a[1] } });
                        x = a[0]; y = a[1];
                        break;
                    }
                    case 'Z': x = sx; y = sy; outList.Add(new Command { Cmd = 'Z', Args = Array.Empty<double>() }); break;
                }
                prevCtrl = ctrl; prevIsC = isC; prevIsQ = isQ;
            }

            while (true)
            {
                Skip();
                if (i >= d.Length) break;
                if (char.IsLetter(d[i]))
                {
                    char up = char.ToUpperInvariant(d[i]);
                    if (up == 'A') throw new PathError("UnsupportedCommand", "arc command A is outside the bounded input");
                    if (ParamCount(up) == 0 && up != 'Z')
                        throw new PathError("UnsupportedCommand", $"command '{d[i]}' at offset {i}");
                    letter = up;
                    rel = d[i] != up;
                    i++;
                    if (letter == 'Z') { Emit('Z', Array.Empty<double>()); letter = '\0'; continue; }
                }
                else if (letter == '\0')
                {
                    throw new PathError("Malformed", $"data at offset {i} precedes any command");
                }
                char cmd = letter;
                while (true)
                {
                    int need = ParamCount(cmd);
                    var a = new double[need];
                    for (int k = 0; k < need; k++) a[k] = Num();
                    Abs(cmd, a);
                    Emit(cmd, a);
                    Skip();
                    if (i >= d.Length || char.IsLetter(d[i]) || !PeekNum()) break;
                    if (cmd == 'M') cmd = 'L';
                }
                if (letter == 'M') letter = 'L';
            }

            if (outList.Count == 0) throw new PathError("Empty", "no commands");
            if (outList[0].Cmd != 'M') throw new PathError("Malformed", "first command is not M");
            return outList;
        }

        private const double MinStep = 1.0 / 65536.0;
        private const int MaxPieces = 48;
        private const int MaxRetries = 128;
        private const double ToleranceGrowth = 1.25;
        private const double DegenerateGuard = 1e-6;

        private static void CubicAt(double[] p0, double[] c1, double[] c2, double[] p1, double t,
            out double px, out double py, out double dx, out double dy)
        {
            double mt = 1.0 - t;
            double a = mt * mt * mt, b = 3.0 * mt * mt * t, c = 3.0 * mt * t * t, d = t * t * t;
            px = a * p0[0] + b * c1[0] + c * c2[0] + d * p1[0];
            py = a * p0[1] + b * c1[1] + c * c2[1] + d * p1[1];
            double e = 3.0 * mt * mt, f = 6.0 * mt * t, g = 3.0 * t * t;
            dx = e * (c1[0] - p0[0]) + f * (c2[0] - c1[0]) + g * (p1[0] - c2[0]);
            dy = e * (c1[1] - p0[1]) + f * (c2[1] - c1[1]) + g * (p1[1] - c2[1]);
        }

        private static double ArcError(double[] a0, double[] a1, double[] d0, double[] d1, double t)
        {
            double dx = a1[0] - a0[0], dy = a1[1] - a0[1];
            double l2 = dx * dx + dy * dy;
            if (l2 < DegenerateGuard * DegenerateGuard)
                return Math.Sqrt(9.0 / 32.0 * (d0[0] * d0[0] + d0[1] * d0[1] + d1[0] * d1[0] + d1[1] * d1[1])) * t;
            double df = t / l2;
            double e0x = d0[0] * dx + d0[1] * dy, e0y = d0[1] * dx - d0[0] * dy;
            double a0v = Math.Atan2(e0y, e0x);
            double m0 = Math.Sqrt(e0x * e0x + e0y * e0y) * df;
            double e1x = d1[0] * dx + d1[1] * dy, e1y = d1[0] * dy - d1[1] * dx;
            double a1v = Math.Atan2(e1y, e1x);
            double m1 = Math.Sqrt(e1x * e1x + e1y * e1y) * df;
            double c0 = Math.Cos(a0v), c1v = Math.Cos(a1v);
            double err = 2.0;
            if (c0 * c1v >= 0.0)
            {
                double u = 2.0 / 3.0 / Math.Max(1.0 + c0, 1e-9);
                double v = 2.0 / 3.0 / Math.Max(1.0 + c1v, 1e-9);
                double s0 = Math.Sin(a0v), s1 = Math.Sin(a1v);
                double sum = c0 * s1 + c1v * s0;
                double ez = 0.15 * (2.0 * u * s0 + 2.0 * v * s1 - u * v * sum);
                double ac = 0.15 * (2.0 * m0 * s0 + 2.0 * m1 * s1 - m0 * m1 * sum);
                double fa = Math.Abs(ac - ez);
                double fb = Math.Abs(a0v + a1v);
                double fc = Math.Abs(a0v - a1v);
                double fd = Math.Sqrt((m0 - u) * (m0 - u) + (m1 - v) * (m1 - v));
                double fe = fb * fb;
                double ff = (4.625e-6 * fb * fe + 7.5e-3 * fc) * fe;
                double fg = (5e-3 * fb + 7e-2 * fc) * fd;
                err = ff + 1.55 * fa + fg;
            }
            return err * Math.Sqrt(l2);
        }

        private static void FlattenCubic(double[] p0, double[] c1, double[] c2, double[] p1,
            double tol, List<double> outp)
        {
            int savedCount = outp.Count;
            double fl = Math.Min(Math.Abs(tol), 0.25);
            bool exhausted = false;
            for (int retry = 0; retry <= MaxRetries + 1; retry++)
            {
                if (outp.Count > savedCount)
                    outp.RemoveRange(savedCount, outp.Count - savedCount);
                int pieces = 0;
                bool overflow = false;
                uint os = 0;
                double ek = 1.0;
                double tPrev = 0.0;
                double curX = p0[0], curY = p0[1];
                double cdx, cdy;
                CubicAt(p0, c1, c2, p1, 0.0, out _, out _, out cdx, out cdy);
                if (cdx * cdx + cdy * cdy < DegenerateGuard * DegenerateGuard)
                    CubicAt(p0, c1, c2, p1, DegenerateGuard, out _, out _, out cdx, out cdy);
                while (true)
                {
                    double hn = os * ek;
                    if (hn >= 1.0) break;
                    if (pieces >= MaxPieces) { overflow = true; break; }
                    double hc = hn + ek;
                    if (hc > 1.0) hc = 1.0;
                    double px, py, dx, dy;
                    CubicAt(p0, c1, c2, p1, hc, out px, out py, out dx, out dy);
                    if (dx * dx + dy * dy < DegenerateGuard * DegenerateGuard)
                    {
                        double qx, qy, qdx, qdy;
                        CubicAt(p0, c1, c2, p1, hc - DegenerateGuard, out qx, out qy, out qdx, out qdy);
                        dx = qdx; dy = qdy;
                    }
                    double span = hc - tPrev;
                    double err = ArcError(new[] { curX, curY }, new[] { px, py }, new[] { cdx, cdy }, new[] { dx, dy }, span);
                    if (err <= fl || ek <= MinStep || exhausted)
                    {
                        outp.Add(px); outp.Add(py);
                        curX = px; curY = py; cdx = dx; cdy = dy; tPrev = hc;
                        os++;
                        int shift = 0;
                        while (shift < 32 && ((os >> shift) & 1u) == 0u) shift++;
                        os >>= shift;
                        ek *= 1 << shift;
                        pieces++;
                    }
                    else
                    {
                        os *= 2;
                        ek *= 0.5;
                    }
                }
                if (!overflow) return;
                if (retry == MaxRetries) exhausted = true;
                else fl *= ToleranceGrowth;
            }
        }

        public static List<Subpath> Flatten(string d, double tolerance, out double[] boundsOut)
        {
            double tol = Math.Abs(tolerance);
            if (!(tol > 0)) throw new PathError("Malformed", $"tolerance {tolerance} is not positive");
            var cmds = Parse(d);
            var subpaths = new List<Subpath>();
            List<double> pts = null;
            double[] cur = null;
            foreach (var c in cmds)
            {
                if (c.Cmd == 'M')
                {
                    if (pts != null) subpaths.Add(new Subpath { Points = pts.ToArray(), Closed = false });
                    pts = new List<double> { c.Args[0], c.Args[1] };
                    cur = new[] { c.Args[0], c.Args[1] };
                    continue;
                }
                if (pts == null) throw new PathError("Malformed", c.Cmd + " precedes any M");
                if (c.Cmd == 'Z') { subpaths.Add(new Subpath { Points = pts.ToArray(), Closed = true }); pts = null; continue; }
                var p0 = cur;
                if (c.Cmd == 'L')
                {
                    pts.Add(c.Args[0]); pts.Add(c.Args[1]);
                    cur = new[] { c.Args[0], c.Args[1] };
                }
                else if (c.Cmd == 'C')
                {
                    FlattenCubic(p0, new[] { c.Args[2], c.Args[3] }, new[] { c.Args[4], c.Args[5] },
                        new[] { c.Args[6], c.Args[7] }, tol, pts);
                    cur = new[] { c.Args[6], c.Args[7] };
                }
                else if (c.Cmd == 'Q')
                {
                    var q = new[] { c.Args[2], c.Args[3] };
                    var p1 = new[] { c.Args[4], c.Args[5] };
                    var c1 = new[] { p0[0] + (q[0] - p0[0]) * 2 / 3, p0[1] + (q[1] - p0[1]) * 2 / 3 };
                    var c2 = new[] { p1[0] + (q[0] - p1[0]) * 2 / 3, p1[1] + (q[1] - p1[1]) * 2 / 3 };
                    FlattenCubic(p0, c1, c2, p1, tol, pts);
                    cur = p1;
                }
            }
            if (pts != null) subpaths.Add(new Subpath { Points = pts.ToArray(), Closed = false });
            boundsOut = Bounds(subpaths);
            return subpaths;
        }

        public static double[] Bounds(List<Subpath> subpaths)
        {
            double x0 = double.PositiveInfinity, y0 = double.PositiveInfinity;
            double x1 = double.NegativeInfinity, y1 = double.NegativeInfinity;
            foreach (var s in subpaths)
            {
                var p = s.Points;
                for (int k = 0; k + 1 < p.Length; k += 2)
                {
                    if (p[k] < x0) x0 = p[k];
                    if (p[k] > x1) x1 = p[k];
                    if (p[k + 1] < y0) y0 = p[k + 1];
                    if (p[k + 1] > y1) y1 = p[k + 1];
                }
            }
            return double.IsPositiveInfinity(x0) ? null : new[] { x0, y0, x1 - x0, y1 - y0 };
        }
    }
}