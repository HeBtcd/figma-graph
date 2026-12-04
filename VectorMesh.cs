using System;
using System.Collections.Generic;

namespace FigmaGraph
{

    public static class VectorMesh
    {
        public const double EPS = 1e-9;

        public sealed class MeshError : Exception
        {
            public string Reason { get; }
            public MeshError(string reason, string detail) : base(reason + ": " + detail) { Reason = reason; }
        }

        public struct Mesh { public double[] Vertices; public int[] Indices; public int Dropped; }
        public struct Subpath { public double[] Points; public bool Closed; }

        private static double Cross(double ax, double ay, double bx, double by) => ax * by - ay * bx;
        private static double Dot(double ax, double ay, double bx, double by) => ax * bx + ay * by;
        private static double Len(double ax, double ay) => Math.Sqrt(ax * ax + ay * ay);

        public static double SignedArea(double[] points)
        {
            double a = 0;
            int n = points.Length / 2;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                a += Cross(points[2 * i], points[2 * i + 1], points[2 * j], points[2 * j + 1]);
            }
            return a / 2;
        }

        private static int PointInRing(double px, double py, double[] ring)
        {
            bool inside = false;
            int n = ring.Length / 2;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                double ax = ring[2 * i], ay = ring[2 * i + 1];
                double bx = ring[2 * j], by = ring[2 * j + 1];
                double ex = bx - ax, ey = by - ay;
                double L2 = Dot(ex, ey, ex, ey);
                if (L2 > 0)
                {
                    double t = Dot(px - ax, py - ay, ex, ey) / L2;
                    if (t >= 0 && t <= 1)
                    {
                        double dx = px - ax - ex * t, dy = py - ay - ey * t;
                        if (dx * dx + dy * dy < EPS * EPS * Math.Max(1, L2)) return int.MinValue;
                    }
                }
                if ((ay > py) != (by > py) && px < (bx - ax) * (py - ay) / (by - ay) + ax) inside = !inside;
            }
            return inside ? 1 : 0;
        }

        public static List<double[]> Simplify(double[] points, bool closed)
        {
            var pts = new List<double[]>();
            for (int i = 0; i + 1 < points.Length; i += 2)
            {
                var p = new[] { points[i], points[i + 1] };
                if (pts.Count == 0 || Len(p[0] - pts[pts.Count - 1][0], p[1] - pts[pts.Count - 1][1]) > EPS) pts.Add(p);
            }
            if (closed && pts.Count > 1 &&
                Len(pts[0][0] - pts[pts.Count - 1][0], pts[0][1] - pts[pts.Count - 1][1]) <= EPS)
                pts.RemoveAt(pts.Count - 1);
            if (closed && pts.Count >= 3)
            {
                var outp = new List<double[]>();
                for (int i = 0; i < pts.Count; i++)
                {
                    var a = pts[(i + pts.Count - 1) % pts.Count];
                    var b = pts[i];
                    var c = pts[(i + 1) % pts.Count];
                    double d1x = b[0] - a[0], d1y = b[1] - a[1], d2x = c[0] - b[0], d2y = c[1] - b[1];
                    double l1 = Len(d1x, d1y), l2 = Len(d2x, d2y);
                    if (l1 > EPS && l2 > EPS)
                    {
                        d1x /= l1; d1y /= l1; d2x /= l2; d2y /= l2;
                        if (Math.Abs(Cross(d1x, d1y, d2x, d2y)) <= EPS && Dot(d1x, d1y, d2x, d2y) > 0) continue;
                    }
                    outp.Add(b);
                }
                pts = outp;
            }
            return pts;
        }

        private static bool InsideTri(double px, double py, double[] t0, double[] t1, double[] t2)
        {
            double c0 = Cross(t1[0] - t0[0], t1[1] - t0[1], px - t0[0], py - t0[1]);
            double c1 = Cross(t2[0] - t1[0], t2[1] - t1[1], px - t1[0], py - t1[1]);
            double c2 = Cross(t0[0] - t2[0], t0[1] - t2[1], px - t2[0], py - t2[1]);
            return c0 > EPS && c1 > EPS && c2 > EPS;
        }

        private static int[] EarClip(List<double[]> ring, int[] stats)
        {
            var rest = new List<int>();
            for (int i = 0; i < ring.Count; i++) rest.Add(i);
            var tris = new List<int>();
            int guard = 0;
            while (rest.Count > 3)
            {
                if (++guard > 4 * ring.Count * ring.Count)
                    throw new MeshError("FillTriangulation", "ear clipping made no progress; input is likely self-intersecting");
                int m = rest.Count;
                bool clipped = false;
                for (int k = 0; k < m; k++)
                {
                    int iPrev = rest[(k + m - 1) % m], iCur = rest[k], iNext = rest[(k + 1) % m];
                    var a = ring[iPrev];
                    var b = ring[iCur];
                    var c = ring[iNext];
                    if (Cross(b[0] - a[0], b[1] - a[1], c[0] - b[0], c[1] - b[1]) <= EPS) continue;
                    bool ear = true;
                    foreach (int j in rest)
                    {
                        if (j == iPrev || j == iCur || j == iNext) continue;
                        if (InsideTri(ring[j][0], ring[j][1], a, b, c)) { ear = false; break; }
                    }
                    if (!ear) continue;
                    tris.Add(iPrev); tris.Add(iCur); tris.Add(iNext);
                    rest.RemoveAt(k);
                    clipped = true;
                    break;
                }
                if (clipped) continue;

                bool anyConvex = false;
                for (int k = 0; k < rest.Count; k++)
                {
                    var p = ring[rest[(k + rest.Count - 1) % rest.Count]];
                    var c2 = ring[rest[k]];
                    var nx = ring[rest[(k + 1) % rest.Count]];
                    if (Cross(c2[0] - p[0], c2[1] - p[1], nx[0] - c2[0], nx[1] - c2[1]) > EPS) { anyConvex = true; break; }
                }
                if (!anyConvex) { stats[0]++; break; }
                var saved = new List<int>(rest);
                bool recovered = false;
                for (int k = 0; k < saved.Count && !recovered; k++)
                {
                    int iPrev = saved[(k + saved.Count - 1) % saved.Count], iCur = saved[k], iNext = saved[(k + 1) % saved.Count];
                    var a = ring[iPrev]; var b = ring[iCur]; var c = ring[iNext];
                    if (Cross(b[0] - a[0], b[1] - a[1], c[0] - b[0], c[1] - b[1]) <= EPS) continue;
                    var next = new List<int>(saved); next.RemoveAt(k);
                    if (EarClipReachable(ring, next, 64))
                    {
                        tris.Add(iPrev); tris.Add(iCur); tris.Add(iNext);
                        rest = next;
                        recovered = true;
                    }
                }
                if (!recovered)
                    throw new MeshError("FillTriangulation", "no ear found; input is likely self-intersecting");
            }
            if (rest.Count == 3) { tris.Add(rest[0]); tris.Add(rest[1]); tris.Add(rest[2]); }
            return tris.ToArray();
        }

        private static bool EarClipReachable(List<double[]> ring, List<int> rest0, int budget)
        {
            var work = new Stack<List<int>>();
            work.Push(rest0);
            int spent = 0;
            while (work.Count > 0 && spent < budget)
            {
                spent++;
                var rest = work.Pop();
                if (rest.Count <= 3) return true;
                for (int k = 0; k < rest.Count; k++)
                {
                    int iP = rest[(k + rest.Count - 1) % rest.Count], iC = rest[k], iN = rest[(k + 1) % rest.Count];
                    var a = ring[iP]; var b = ring[iC]; var c = ring[iN];
                    if (Cross(b[0] - a[0], b[1] - a[1], c[0] - b[0], c[1] - b[1]) <= EPS) continue;
                    bool ear = true;
                    foreach (int j in rest)
                    {
                        if (j == iP || j == iC || j == iN) continue;
                        if (InsideTri(ring[j][0], ring[j][1], a, b, c)) { ear = false; break; }
                    }
                    if (!ear) continue;
                    var next = new List<int>(rest); next.RemoveAt(k);
                    work.Push(next);
                }
            }
            return false;
        }

        private static List<double[]> BridgeHole(List<double[]> outer, List<double[]> hole)
        {
            int hi = 0;
            for (int i = 1; i < hole.Count; i++) if (hole[i][0] > hole[hi][0]) hi = i;
            var H = hole[hi];
            double bestT = double.PositiveInfinity;
            int segIdx = -1;
            for (int i = 0; i < outer.Count; i++)
            {
                var a = outer[i]; var b = outer[(i + 1) % outer.Count];
                double ex = b[0] - a[0], ey = b[1] - a[1];
                if (Math.Abs(ey) < EPS) continue;
                double t = (H[1] - a[1]) / ey;
                if (t < -EPS || t > 1 + EPS) continue;
                double ix = a[0] + ex * t;
                if (ix > H[0] + EPS && ix - H[0] < bestT) { bestT = ix - H[0]; segIdx = i; }
            }
            if (segIdx < 0) throw new MeshError("FillTriangulation", "no bridge edge for hole");
            var pa = outer[segIdx]; var pb = outer[(segIdx + 1) % outer.Count];
            int bi = pa[1] >= pb[1] ? segIdx : (segIdx + 1) % outer.Count;
            var merged = new List<double[]>();
            for (int k = 0; k <= bi; k++) merged.Add(outer[k]);
            for (int k = 0; k <= hole.Count; k++) merged.Add(hole[(hi + k) % hole.Count]);
            for (int k = bi; k < outer.Count; k++) merged.Add(outer[k]);
            return merged;
        }

        private static double[] Flat(List<double[]> pts)
        {
            var f = new double[pts.Count * 2];
            for (int i = 0; i < pts.Count; i++) { f[2 * i] = pts[i][0]; f[2 * i + 1] = pts[i][1]; }
            return f;
        }

        private static string ClassifyRing(List<double[]> rPts, List<double[]> oPts)
        {
            var of = Flat(oPts);
            int inV = 0, outV = 0;
            foreach (var p in rPts)
            {
                int hit = PointInRing(p[0], p[1], of);
                if (hit == 1) inV++;
                else if (hit == 0) outV++;
                if (inV > 0 && outV > 0) return "overlap";
            }
            if (inV > 0) return "in";
            if (outV > 0) return "out";
            return "shared";
        }

        public static Mesh FillMesh(List<Subpath> subpaths, string fillRule = "evenodd")
        {
            if (fillRule != "evenodd" && fillRule != "nonzero")
                throw new MeshError("UnsupportedFillRule", $"fillRule '{fillRule}' is not implemented");
            var rings = new List<(List<double[]> pts, double area, int dir, List<int> containers, int parent, string kind)>();
            foreach (var s in subpaths)
            {
                if (!s.Closed) throw new MeshError("OpenFill", "fill input has an open subpath");
                var pts = Simplify(s.Points, true);
                if (pts.Count < 3) continue;
                double sa = SignedArea(Flat(pts));
                if (Math.Abs(sa) <= EPS) continue;
                rings.Add((pts, Math.Abs(sa), Math.Sign(sa), new List<int>(), -1, null));
            }

            var bySig = new Dictionary<string, (int idx, int dirSum, int count)>();
            for (int i = 0; i < rings.Count; i++)
            {
                var sorted = new List<double[]>(rings[i].pts);
                sorted.Sort((a, b) => a[0] != b[0] ? a[0].CompareTo(b[0]) : a[1].CompareTo(b[1]));
                var sb = new System.Text.StringBuilder();
                foreach (var p in sorted) { sb.Append(p[0]); sb.Append(','); sb.Append(p[1]); sb.Append(','); }
                string sig = sb.ToString();
                if (bySig.TryGetValue(sig, out var g)) bySig[sig] = (g.idx, g.dirSum + rings[i].dir, g.count + 1);
                else bySig[sig] = (i, rings[i].dir, 1);
            }
            var deduped = new List<(List<double[]> pts, double area, int dir, List<int> containers, int parent, string kind)>();
            foreach (var g in bySig.Values)
            {
                if (fillRule == "nonzero")
                {
                    if (g.dirSum == 0) continue;
                    var r = rings[g.idx]; r.dir = Math.Sign(g.dirSum);
                    deduped.Add(r);
                }
                else if (g.count % 2 == 1) deduped.Add(rings[g.idx]);
            }
            for (int i = 0; i < deduped.Count; i++)
            {
                var r = deduped[i];
                for (int j = 0; j < deduped.Count; j++)
                {
                    if (i == j) continue;
                    string c = ClassifyRing(r.pts, deduped[j].pts);
                    if (c == "overlap")
                        throw new MeshError("OverlappingRings", "rings overlap without containment; union needs a boolean, not a hole-model");
                    if (c == "shared")
                        throw new MeshError("AmbiguousNesting", "a ring shares its boundary with another ring");
                    if (c == "in") r.containers.Add(j);
                }
                if (r.containers.Count > 0)
                {
                    int best = r.containers[0];
                    foreach (int ci in r.containers) if (deduped[ci].area < deduped[best].area) best = ci;
                    r.parent = best;
                }
                deduped[i] = r;
            }
            for (int i = 0; i < deduped.Count; i++)
            {
                var r = deduped[i];
                if (fillRule == "evenodd")
                {
                    r.kind = r.containers.Count % 2 == 0 ? "outer" : "hole";
                }
                else
                {
                    int wIn = r.dir;
                    foreach (int ci in r.containers) wIn += deduped[ci].dir;
                    int wOut = wIn - r.dir;
                    bool inF = wIn != 0, outF = wOut != 0;
                    if (inF && !outF) r.kind = "outer";
                    else if (!inF && outF) r.kind = "hole";
                    else r.kind = "skip";
                }
                deduped[i] = r;
            }
            var vertices = new List<double>();
            var indices = new List<int>();
            var stats = new int[1];
            for (int oi = 0; oi < deduped.Count; oi++)
            {
                if (deduped[oi].kind != "outer") continue;
                var its = new List<int>();
                for (int hi = 0; hi < deduped.Count; hi++)
                {
                    if (deduped[hi].kind != "hole") continue;
                    for (int a = deduped[hi].parent; a >= 0; a = deduped[a].parent)
                        if (a == oi) { its.Add(hi); break; }
                }
                var ring = deduped[oi].pts;
                if (SignedArea(Flat(ring)) < 0) { ring = new List<double[]>(ring); ring.Reverse(); }
                foreach (var h in its)
                {
                    var hp = deduped[h].pts;
                    if (SignedArea(Flat(hp)) > 0) { hp = new List<double[]>(hp); hp.Reverse(); }
                    ring = BridgeHole(ring, hp);
                }
                int b = vertices.Count / 2;
                foreach (var p in ring) { vertices.Add(p[0]); vertices.Add(p[1]); }
                foreach (var t in EarClip(ring, stats)) indices.Add(b + t);
            }
            return new Mesh { Vertices = vertices.ToArray(), Indices = indices.ToArray(), Dropped = stats[0] };
        }

        private const double JN = 1e-12, JO = 1e-4, JP = 1e-6;

        public static string JoinKind(string kind, double[] tanIn, double[] tanOut, double halfWidth, double miterLimit, out int segments)
        {
            segments = 0;
            double w = Math.Abs(halfWidth);
            if (w <= 0 || Dot(tanIn[0], tanIn[1], tanIn[0], tanIn[1]) < JN
                      || Dot(tanOut[0], tanOut[1], tanOut[0], tanOut[1]) < JN) return "none";
            double la = Len(tanIn[0], tanIn[1]), lb = Len(tanOut[0], tanOut[1]);
            double ax = tanIn[0] / la, ay = tanIn[1] / la, bx = tanOut[0] / lb, by = tanOut[1] / lb;
            if (Math.Abs(Cross(ax, ay, bx, by)) < JP) return "none";
            double hnx = ax * w, hny = ay * w, hcx = bx * w, hcy = by * w;
            if (Dot(hnx, hny, hcx, hcy) + 1e-4 >= w * w) return "none";
            if (kind == "round")
            {
                double ldx = -hny, ldy = hnx, lex = -hcy, ley = hcx;
                double denom = Math.Sqrt(Dot(ldx, ldy, ldx, ldy) * Dot(lex, ley, lex, ley));
                double angle = Math.Acos(Math.Max(-1, Math.Min(1, denom == 0 ? 0 : Dot(ldx, ldy, lex, ley) / denom)));
                segments = angle <= 0.5 * Math.PI + JO ? 1 : 2;
                return "round";
            }
            if (kind == "miter")
            {
                double ldx = -hny, ldy = hnx, lex = -hcy, ley = hcx;
                double ib = Dot(hnx, hny, lex, ley);
                if (Math.Abs(ib) > JN)
                {
                    double lfx = ldx + hnx * (Dot(lex, ley, lex - ldx, ley - ldy) / ib);
                    double lfy = ldy + hny * (Dot(lex, ley, lex - ldx, ley - ldy) / ib);
                    double lim = miterLimit * w;
                    if (Dot(lfx, lfy, lfx, lfy) < lim * lim) return "miter";
                }
                return "bevel";
            }
            return "bevel";
        }

        public static Mesh StrokeMesh(double[] points, double weight, string cap, string join, double miterLimit, bool closed)
        {
            if (cap != "none" && cap != "round" && cap != "square")
                throw new MeshError("UnsupportedCap", $"cap '{cap}' is outside the three geometric forms");
            double w = Math.Abs(weight) / 2;
            var verts = new List<double>();
            var tris = new List<int>();
            int Push(double px, double py) { verts.Add(px); verts.Add(py); return verts.Count / 2 - 1; }
            void Tri(int a, int b, int c) { tris.Add(a); tris.Add(b); tris.Add(c); }

            var pts = Simplify(points, closed);
            int n = pts.Count;
            int nSeg = closed ? n : n - 1;
            if (nSeg < 1 || w <= 0) return new Mesh { Vertices = verts.ToArray(), Indices = tris.ToArray() };

            var dirs = new List<double[]>();
            for (int i = 0; i < nSeg; i++)
            {
                var p0 = pts[i]; var p1 = pts[(i + 1) % n];
                double dx = p1[0] - p0[0], dy = p1[1] - p0[1];
                double L = Len(dx, dy);
                if (L < EPS) throw new MeshError("DegenerateSegment", $"segment {i} has zero length after simplification");
                dirs.Add(new[] { dx / L, dy / L });
            }

            for (int i = 0; i < nSeg; i++)
            {
                var d = dirs[i]; double nx = -d[1], ny = d[0];
                var p0 = pts[i]; var p1 = pts[(i + 1) % n];
                int a = Push(p0[0] + nx * w, p0[1] + ny * w), b = Push(p0[0] - nx * w, p0[1] - ny * w);
                int c = Push(p1[0] - nx * w, p1[1] - ny * w), e = Push(p1[0] + nx * w, p1[1] + ny * w);
                Tri(a, b, c); Tri(a, c, e);
            }

            void JoinAt(int vi)
            {
                int iIn = closed ? (vi + n - 1) % n : vi - 1;
                int iOut = vi;
                if (iIn < 0 || iOut >= nSeg) return;
                var dIn = dirs[iIn]; var dOut = dirs[iOut];
                var v = pts[vi];
                double turn = Cross(dIn[0], dIn[1], dOut[0], dOut[1]);
                double side = turn > 0 ? -1 : 1;
                double nix = -dIn[1] * side * w, niy = dIn[0] * side * w;
                double nox = -dOut[1] * side * w, noy = dOut[0] * side * w;
                double ax = v[0] + nix, ay = v[1] + niy, bx = v[0] + nox, by = v[1] + noy;
                string k = JoinKind(join, dIn, dOut, w, miterLimit, out int _);
                if (k == "none") return;
                int ci = Push(v[0], v[1]), ia = Push(ax, ay);
                if (k == "miter")
                {
                    double den = Cross(dIn[0], dIn[1], dOut[0], dOut[1]);
                    double t = Cross(bx - ax, by - ay, dOut[0], dOut[1]) / (den != 0 ? den : 1);
                    int im = Push(ax + dIn[0] * t, ay + dIn[1] * t), ib = Push(bx, by);
                    Tri(ci, ia, im); Tri(ci, im, ib);
                    return;
                }
                if (k == "round")
                {
                    double a0 = Math.Atan2(niy, nix);
                    double a1 = Math.Atan2(noy, nox);
                    if (side > 0) { while (a1 > a0) a1 -= 2 * Math.PI; } else { while (a1 < a0) a1 += 2 * Math.PI; }
                    int segs = Math.Max(1, (int)Math.Ceiling(Math.Abs(a1 - a0) / (Math.PI / 8)));
                    int prev = ia;
                    for (int s = 1; s <= segs; s++)
                    {
                        double a = a0 + (a1 - a0) * (s / (double)segs);
                        int ip = s == segs ? Push(bx, by) : Push(v[0] + Math.Cos(a) * w, v[1] + Math.Sin(a) * w);
                        Tri(ci, prev, ip); prev = ip;
                    }
                    return;
                }
                int ib2 = Push(bx, by);
                Tri(ci, ia, ib2);
            }
            int first = closed ? 0 : 1, last = closed ? n : n - 1;
            for (int vi = first; vi < last; vi++) JoinAt(vi);

            if (!closed && cap != "none")
            {
                foreach (int end in new[] { 0, n - 1 })
                {
                    var dd = end == 0 ? new[] { -dirs[0][0], -dirs[0][1] } : dirs[nSeg - 1];
                    double nx = -dd[1], ny = dd[0];
                    var v = pts[end];
                    if (cap == "square")
                    {
                        int a = Push(v[0] + nx * w, v[1] + ny * w), b = Push(v[0] - nx * w, v[1] - ny * w);
                        int c = Push(v[0] - nx * w + dd[0] * w, v[1] - ny * w + dd[1] * w);
                        int e = Push(v[0] + nx * w + dd[0] * w, v[1] + ny * w + dd[1] * w);
                        Tri(a, b, c); Tri(a, c, e);
                    }
                    else
                    {
                        int ci = Push(v[0], v[1]);
                        double a0 = Math.Atan2(ny * w, nx * w);
                        double a1 = Math.Atan2(-ny * w, -nx * w);
                        while (a1 > a0) a1 -= 2 * Math.PI;
                        int segs = 8;
                        int prev = Push(v[0] + nx * w, v[1] + ny * w);
                        for (int s = 1; s <= segs; s++)
                        {
                            double a = a0 + (a1 - a0) * (s / (double)segs);
                            int ip = Push(v[0] + Math.Cos(a) * w, v[1] + Math.Sin(a) * w);
                            Tri(ci, prev, ip); prev = ip;
                        }
                    }
                }
            }
            return new Mesh { Vertices = verts.ToArray(), Indices = tris.ToArray() };
        }
    }
}