using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using FigmaGraph;

namespace FigmaGraphTests
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run("EffectBounds.InverseTransformPoint 90deg rotation and shear", TestInverseTransformPoint);
            Run("Path.FlattenCubic rolls back on MaxPieces overflow and runs exhausted pass", TestPathFlattenCubic);
            Run("Mask.MaskCoverage binary true/false and MaskComposite", TestMask);
            Run("VectorMesh 4-level hole nesting evenodd and nonzero", TestVectorMeshFourLevelNesting);
            Run("VectorMesh multi-hole sorting, reflex bridge visibility, duplicate corner, and locale", TestVectorMeshMultiHoleAndBridge);
            Run("PackValue LGV1 codec parity and strict canonical decode", TestPackValueParity);
            Run("PackedGraph tables, u32 seed > int.MaxValue, effect BlendMode, and PackFormatException totality", TestPackedGraph);

            Console.WriteLine("figma-graph-test: " + _passed + " passed, " + _failed + " failed");
            return _failed == 0 ? 0 : 1;
        }

        private static void Run(string name, Action test)
        {
            try { test(); _passed++; Console.WriteLine("PASS " + name); }
            catch (Exception e) { _failed++; Console.WriteLine("FAIL " + name + ": " + e); }
        }

        private static void Assert(bool cond, string msg)
        {
            if (!cond) throw new Exception(msg);
        }

        private static void Near(double expected, double actual, string what, double tol = 1e-9)
        {
            if (double.IsNaN(actual) || Math.Abs(expected - actual) > tol * Math.Max(1.0, Math.Abs(expected)))
                throw new Exception($"{what}: expected {expected}, got {actual}");
        }

        private static void TestInverseTransformPoint()
        {
            EffectBounds.Vec2 r;
            Assert(EffectBounds.InverseTransformPoint(new EffectBounds.Vec2(0, 1), 0, -1, 1, 0, out r), "90deg invertible");
            Near(1.0, r.X, "90deg (0,1)->X");
            Near(0.0, r.Y, "90deg (0,1)->Y");

            Assert(EffectBounds.InverseTransformPoint(new EffectBounds.Vec2(-1, 0), 0, -1, 1, 0, out r), "90deg (-1,0) invertible");
            Near(0.0, r.X, "90deg (-1,0)->X");
            Near(1.0, r.Y, "90deg (-1,0)->Y");

            Assert(EffectBounds.InverseTransformPoint(new EffectBounds.Vec2(5, 4), 2, 3, 0, 4, out r), "shear invertible");
            Near(1.0, r.X, "shear X");
            Near(1.0, r.Y, "shear Y");

            Assert(!EffectBounds.InverseTransformPoint(new EffectBounds.Vec2(1, 2), 1, 2, 2, 4, out r), "singular");
            Near(0.0, r.X, "singular X");
            Near(0.0, r.Y, "singular Y");
        }

        private static void TestPathFlattenCubic()
        {
            double[] bounds;
            var subs = Path.Flatten("M 0 0 C 0 1000 1000 1000 1000 0", 0.001, out bounds);
            Assert(subs.Count == 1, "single subpath");
            double[] pts = subs[0].Points;
            Assert(pts.Length >= 4 && pts.Length / 2 <= 49, "piece cap respected: " + (pts.Length / 2));
            Near(0.0, pts[0], "start X");
            Near(0.0, pts[1], "start Y");
            Near(1000.0, pts[pts.Length - 2], "end X");
            Near(0.0, pts[pts.Length - 1], "end Y");
            for (int i = 2; i < pts.Length; i += 2)
                Assert(pts[i] >= pts[i - 2] - 1e-9, "monotonic X without fold-back at vertex " + (i / 2));

            double[] hugeBounds;
            var hugeSubs = Path.Flatten("M 0 0 C 0 1000000000 1000000000 1000000000 1000000000 0", 1e-16, out hugeBounds);
            Assert(hugeSubs.Count == 1, "huge single subpath");
            double[] hp = hugeSubs[0].Points;
            Assert(hp.Length >= 4, "at least 2 points");
            Near(1000000000.0, hp[hp.Length - 2], "exhausted end X", 1e-6);
            Near(0.0, hp[hp.Length - 1], "exhausted end Y", 1e-6);
        }

        private static void TestMask()
        {
            Near(0.0, Mask.MaskCoverage(Mask.Alpha, new Mask.Texel(1, 1, 1, 0.0), true), "binary alpha=0 hides");
            Near(1.0, Mask.MaskCoverage(Mask.Alpha, new Mask.Texel(0, 0, 0, 0.5), true), "binary alpha>0 shows");
            Near(0.0, Mask.MaskCoverage(Mask.Outline, new Mask.Texel(1, 1, 1, 0.0), true), "binary outline alpha=0 hides");
            Near(1.0, Mask.MaskCoverage(Mask.Outline, new Mask.Texel(0, 0, 0, 1.0), true), "binary outline alpha=1 shows");
            Near(0.4, Mask.MaskCoverage(Mask.Alpha, new Mask.Texel(0, 0, 0, 0.4), false), "alpha coverage");
            Near(0.5, Mask.MaskCoverage(Mask.Luminance, new Mask.Texel(1, 1, 1, 0.5), false), "luminance white coverage");

            var target = new Mask.Texel(0.8, 0.4, 0.2, 1.0);
            var backdrop = new Mask.Texel(0.1, 0.2, 0.3, 1.0);
            var isolatedZero = Mask.MaskComposite(target, backdrop, 0.0, false);
            Near(0.0, isolatedZero.A, "isolated cov=0");
            var isolatedOne = Mask.MaskComposite(target, backdrop, 1.0, false);
            Near(0.8, isolatedOne.R, "isolated cov=1 R");
            var passMid = Mask.MaskComposite(target, backdrop, 0.5, true);
            Near(0.45, passMid.R, "passthrough cov=0.5 R");

            bool threw = false;
            try { Mask.MaskCoverage("INVALID", new Mask.Texel(0, 0, 0, 1), true); }
            catch (ArgumentException) { threw = true; }
            Assert(threw, "invalid mask type throws ArgumentException");
        }

        private static double[] RectRing(double x0, double y0, double x1, double y1, bool ccw)
        {
            return ccw
                ? new[] { x0, y0, x1, y0, x1, y1, x0, y1 }
                : new[] { x0, y0, x0, y1, x1, y1, x1, y0 };
        }

        private static double MeshAreaAndCheckPositive(VectorMesh.Mesh mesh)
        {
            Assert(mesh.Indices.Length > 0 && mesh.Indices.Length % 3 == 0, "valid triangle count");
            double total = 0;
            for (int i = 0; i < mesh.Indices.Length; i += 3)
            {
                int i0 = mesh.Indices[i], i1 = mesh.Indices[i + 1], i2 = mesh.Indices[i + 2];
                double ax = mesh.Vertices[2 * i0], ay = mesh.Vertices[2 * i0 + 1];
                double bx = mesh.Vertices[2 * i1], by = mesh.Vertices[2 * i1 + 1];
                double cx = mesh.Vertices[2 * i2], cy = mesh.Vertices[2 * i2 + 1];
                double signed = 0.5 * ((bx - ax) * (cy - ay) - (cx - ax) * (by - ay));
                Assert(signed > -1e-9, "triangle " + (i / 3) + " flipped: " + signed);
                total += Math.Abs(signed);
            }
            return total;
        }

        private static void TestVectorMeshFourLevelNesting()
        {
            var evenOddSubs = new List<VectorMesh.Subpath>
            {
                new VectorMesh.Subpath { Points = RectRing(0, 0, 100, 100, true), Closed = true },
                new VectorMesh.Subpath { Points = RectRing(10, 10, 90, 90, true), Closed = true },
                new VectorMesh.Subpath { Points = RectRing(20, 20, 80, 80, true), Closed = true },
                new VectorMesh.Subpath { Points = RectRing(30, 30, 70, 70, true), Closed = true },
            };
            double expectedArea = (100 * 100 - 80 * 80) + (60 * 60 - 40 * 40);
            Near(expectedArea, MeshAreaAndCheckPositive(VectorMesh.FillMesh(evenOddSubs, "evenodd")), "4-level evenodd area");

            var nonZeroSubs = new List<VectorMesh.Subpath>
            {
                new VectorMesh.Subpath { Points = RectRing(0, 0, 100, 100, true), Closed = true },
                new VectorMesh.Subpath { Points = RectRing(10, 10, 90, 90, false), Closed = true },
                new VectorMesh.Subpath { Points = RectRing(20, 20, 80, 80, true), Closed = true },
                new VectorMesh.Subpath { Points = RectRing(30, 30, 70, 70, false), Closed = true },
            };
            Near(expectedArea, MeshAreaAndCheckPositive(VectorMesh.FillMesh(nonZeroSubs, "nonzero")), "4-level nonzero area");
        }

        private static void TestVectorMeshMultiHoleAndBridge()
        {
            var threeHoles = new List<VectorMesh.Subpath>
            {
                new VectorMesh.Subpath { Points = RectRing(0, 0, 100, 100, true), Closed = true },
                new VectorMesh.Subpath { Points = RectRing(10, 20, 30, 80, false), Closed = true },
                new VectorMesh.Subpath { Points = RectRing(40, 20, 60, 80, false), Closed = true },
                new VectorMesh.Subpath { Points = RectRing(70, 20, 90, 80, false), Closed = true },
            };
            Near(10000.0 - 3.0 * 1200.0, MeshAreaAndCheckPositive(VectorMesh.FillMesh(threeHoles, "evenodd")), "3-hole area");

            var stackedSameCorner = new List<VectorMesh.Subpath>
            {
                new VectorMesh.Subpath { Points = RectRing(0, 0, 100, 100, true), Closed = true },
                new VectorMesh.Subpath { Points = RectRing(20, 10, 40, 30, false), Closed = true },
                new VectorMesh.Subpath { Points = RectRing(20, 60, 40, 80, false), Closed = true },
            };
            Near(10000.0 - 800.0, MeshAreaAndCheckPositive(VectorMesh.FillMesh(stackedSameCorner, "evenodd")), "stacked corner holes");

            var concaveOuter = new List<VectorMesh.Subpath>
            {
                new VectorMesh.Subpath { Points = new double[] { 0, 0, 100, 0, 100, 20, 50, 40, 100, 100, 0, 100 }, Closed = true },
                new VectorMesh.Subpath { Points = RectRing(10, 35, 30, 45, false), Closed = true },
            };
            double concaveArea = Math.Abs(VectorMesh.SignedArea(concaveOuter[0].Points)) - 200.0;
            Near(concaveArea, MeshAreaAndCheckPositive(VectorMesh.FillMesh(concaveOuter, "evenodd")), "reflex bridge visibility");

            CultureInfo prev = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                var dup = new List<VectorMesh.Subpath>
                {
                    new VectorMesh.Subpath { Points = RectRing(1.5, 2.25, 11.5, 12.25, true), Closed = true },
                    new VectorMesh.Subpath { Points = RectRing(1.5, 2.25, 11.5, 12.25, true), Closed = true },
                };
                var empty = VectorMesh.FillMesh(dup, "evenodd");
                Assert(empty.Indices.Length == 0, "evenodd duplicate rings cancel under de-DE culture");
            }
            finally
            {
                CultureInfo.CurrentCulture = prev;
            }
        }

        private static void TestPackValueParity()
        {
            byte[] i1 = PackValue.FromInt(1).Encode();
            byte[] d1 = PackValue.FromDouble(1.0).Encode();
            Assert(BytesEqual(i1, d1), "1.0 encodes identically to int 1");

            byte[] i0 = PackValue.FromInt(0).Encode();
            byte[] dNeg0 = PackValue.FromDouble(-0.0).Encode();
            Assert(BytesEqual(i0, dNeg0), "-0.0 encodes identically to int 0");

            ExpectFormatError(() => PackCodec.Decode(new byte[] { 0x4c, 0x47, 0x56, 0x31, 2, 1, 0x61, 1, 0x61, 4, 0 }), "duplicate string table");
            ExpectFormatError(() => PackCodec.Decode(new byte[] { 0x4c, 0x47, 0x56, 0x31, 2, 1, 0x61, 1, 0x62, 5, 2, 4, 1, 4, 0 }), "non-first-use string order");
            ExpectFormatError(() => PackCodec.Decode(new byte[] { 0x4c, 0x47, 0x56, 0x31, 1, 1, 0x61, 0 }), "unused string table entry");
            ExpectFormatError(() => PackCodec.Decode(new byte[] { 0x4c, 0x47, 0x56, 0x31, 2, 1, 0x62, 1, 0x61, 6, 2, 0, 0, 1, 0 }), "unsorted object keys");

            PackValue deep = PackValue.Null;
            for (int i = 0; i <= PackCodec.MaxDepth + 1; i++)
                deep = PackValue.Array(deep);
            ExpectFormatError(() => deep.Encode(), "depth > MaxDepth rejected");
        }

        private static void TestPackedGraph()
        {
            PackValue badKind = PackValue.Null;
            ExpectFormatError(() => PackedGraph.FromHotPayload(badKind.Encode()), "non-object hot");

            PackValue badFmt = PackValue.Object(PackValue.Pair("format", PackValue.FromInt(123)));
            ExpectFormatError(() => PackedGraph.FromHotPayload(badFmt.Encode()), "non-string format");

            PackValue hot = BuildSyntheticHot(3000000000.0, mismatchDropCol: false);
            byte[] container = new PackContainer(new[] { new PackContainerSection("HOTB", hot.Encode()) }).Encode();
            PackedGraph graph = PackedGraph.FromContainer(container);

            Assert(graph.NodeCount == 2, "node count");
            Assert(graph.IsMask(1), "node 1 is mask");
            Assert(!graph.IsMask(0), "node 0 is not mask");
            Near(4.0, graph.CornerRadius(1), "cornerRadius");
            double[] radii = graph.CornerRadii(1);
            Assert(radii.Length == 4, "4 corner radii");
            Near(4.0, radii[0], "tl");
            Near(8.0, radii[1], "tr");
            Near(12.0, radii[2], "br");
            Near(16.0, radii[3], "bl");
            Near(0.6, graph.CornerSmoothing(1), "cornerSmoothing");
            Near(2.5, graph.StrokeWeight(1), "strokeWeight");
            Assert(graph.StrokeAlign(1) == "INSIDE", "strokeAlign");
            Assert(graph.StrokeCap(1) == "ROUND", "strokeCap");
            Assert(graph.StrokeJoin(1) == "BEVEL", "strokeJoin");

            Assert(graph.Effects.Textures[0].Seed == 3000000000L, "texture u32 seed");
            Assert(graph.Effects.Textures[0].BlendMode == "MULTIPLY", "texture blendMode");
            Assert(graph.Effects.Noises[0].Seed == 3000000000L, "noise u32 seed");
            Assert(graph.Effects.Blurs[0].BlendMode == "SCREEN", "blur blendMode");
            Assert(graph.Effects.Glasses[0].BlendMode == "OVERLAY", "glass blendMode");
            Assert(graph.Effects.UnknownEffects[0].BlendMode == "DARKEN", "unknown blendMode");

            var fillPaints = graph.Paints.FillPaintsForNode(1);
            Assert(fillPaints.Count == 1, "1 fill paint");
            SolidPaintData solid;
            Assert(graph.Paints.TryGetSolid(fillPaints[0], out solid), "solid fill");
            Near(0.25, solid.ColorR, "solid R");

            var strokePaints = graph.Paints.StrokePaintsForNode(1);
            Assert(strokePaints.Count == 1, "1 stroke paint");
            GradientPaintData grad;
            Assert(graph.Paints.TryGetGradient(strokePaints[0], out grad), "gradient stroke");
            Assert(grad.Stops.Length == 2 && grad.Handles.Length == 2, "gradient stops & handles");

            var fillGeom = graph.GeometryForNode(1, PackedPaintSlot.Fill);
            Assert(fillGeom.Count == 1 && fillGeom[0].Path == "M 0 0 L 10 0 L 10 10 Z", "fill geometry");

            PackedTextData txt;
            Assert(graph.TryGetText(1, out txt) && txt.Characters == "Hello", "text row");

            PackValue badCol = BuildSyntheticHot(1.0, mismatchDropCol: true);
            byte[] badContainer = new PackContainer(new[] { new PackContainerSection("HOTB", badCol.Encode()) }).Encode();
            ExpectFormatError(() => { var _ = PackedGraph.FromContainer(badContainer).Effects; }, "mismatched effect column lengths");
        }

        private static PackValue BuildSyntheticHot(double seed, bool mismatchDropCol)
        {
            PackValue dropColorR = mismatchDropCol
                ? PackValue.Array()
                : PackValue.Array(PackValue.FromDouble(0.5));

            return PackValue.Object(
                PackValue.Pair("format", PackValue.FromString(PackedGraph.HotFormat)),
                PackValue.Pair("version", PackValue.FromInt(1)),
                PackValue.Pair("profile", PackValue.FromString("effect-local")),
                PackValue.Pair("target", PackValue.FromInt(1)),
                PackValue.Pair("requires", PackValue.Array()),
                PackValue.Pair("nodes", PackValue.Object(
                    PackValue.Pair("count", PackValue.FromInt(2)),
                    PackValue.Pair("id", PackValue.Array(PackValue.FromString("0:0"), PackValue.FromString("1:1"))),
                    PackValue.Pair("type", PackValue.Array(PackValue.FromString("FRAME"), PackValue.FromString("TEXT"))),
                    PackValue.Pair("parent", PackValue.Array(PackValue.FromInt(-1), PackValue.FromInt(0))),
                    PackValue.Pair("childOffset", PackValue.Array(PackValue.FromInt(0), PackValue.FromInt(1))),
                    PackValue.Pair("childCount", PackValue.Array(PackValue.FromInt(1), PackValue.FromInt(0))),
                    PackValue.Pair("childIndices", PackValue.Array(PackValue.FromInt(1))),
                    PackValue.Pair("visible", PackValue.Array(PackValue.True, PackValue.True)),
                    PackValue.Pair("mask", PackValue.Array(PackValue.False, PackValue.True)),
                    PackValue.Pair("maskType", PackValue.Array(PackValue.FromString("ALPHA"), PackValue.FromString("ALPHA"))),
                    PackValue.Pair("clipsContent", PackValue.Array(PackValue.True, PackValue.False)),
                    PackValue.Pair("opacity", PackValue.Array(PackValue.FromDouble(1), PackValue.FromDouble(1))),
                    PackValue.Pair("blendMode", PackValue.Array(PackValue.FromString("NORMAL"), PackValue.FromString("NORMAL"))),
                    PackValue.Pair("transform", PackValue.Object(
                        PackValue.Pair("m00", PackValue.Array(PackValue.FromInt(1), PackValue.FromInt(1))),
                        PackValue.Pair("m01", PackValue.Array(PackValue.FromInt(0), PackValue.FromInt(0))),
                        PackValue.Pair("m02", PackValue.Array(PackValue.FromInt(0), PackValue.FromInt(10))),
                        PackValue.Pair("m10", PackValue.Array(PackValue.FromInt(0), PackValue.FromInt(0))),
                        PackValue.Pair("m11", PackValue.Array(PackValue.FromInt(1), PackValue.FromInt(1))),
                        PackValue.Pair("m12", PackValue.Array(PackValue.FromInt(0), PackValue.FromInt(20))))),
                    PackValue.Pair("size", PackValue.Object(
                        PackValue.Pair("x", PackValue.Array(PackValue.FromInt(100), PackValue.FromInt(50))),
                        PackValue.Pair("y", PackValue.Array(PackValue.FromInt(100), PackValue.FromInt(20))))),
                    PackValue.Pair("cornerRadius", PackValue.Array(PackValue.FromInt(0), PackValue.FromInt(4))),
                    PackValue.Pair("cornerRadii", PackValue.Object(
                        PackValue.Pair("tl", PackValue.Array(PackValue.FromInt(0), PackValue.FromInt(4))),
                        PackValue.Pair("tr", PackValue.Array(PackValue.FromInt(0), PackValue.FromInt(8))),
                        PackValue.Pair("br", PackValue.Array(PackValue.FromInt(0), PackValue.FromInt(12))),
                        PackValue.Pair("bl", PackValue.Array(PackValue.FromInt(0), PackValue.FromInt(16))))),
                    PackValue.Pair("cornerSmoothing", PackValue.Array(PackValue.FromInt(0), PackValue.FromDouble(0.6))),
                    PackValue.Pair("strokeWeight", PackValue.Array(PackValue.FromInt(0), PackValue.FromDouble(2.5))),
                    PackValue.Pair("strokeAlign", PackValue.Array(PackValue.FromString(""), PackValue.FromString("INSIDE"))),
                    PackValue.Pair("strokeCap", PackValue.Array(PackValue.FromString(""), PackValue.FromString("ROUND"))),
                    PackValue.Pair("strokeJoin", PackValue.Array(PackValue.FromString(""), PackValue.FromString("BEVEL"))),
                    PackValue.Pair("fillPaintOffset", PackValue.Array(PackValue.FromInt(0), PackValue.FromInt(0))),
                    PackValue.Pair("fillPaintCount", PackValue.Array(PackValue.FromInt(0), PackValue.FromInt(1))),
                    PackValue.Pair("strokePaintOffset", PackValue.Array(PackValue.FromInt(0), PackValue.FromInt(1))),
                    PackValue.Pair("strokePaintCount", PackValue.Array(PackValue.FromInt(0), PackValue.FromInt(1))),
                    PackValue.Pair("effectOffset", PackValue.Array(PackValue.FromInt(0), PackValue.FromInt(0))),
                    PackValue.Pair("effectCount", PackValue.Array(PackValue.FromInt(0), PackValue.FromInt(6))),
                    PackValue.Pair("fillGeometryOffset", PackValue.Array(PackValue.FromInt(0), PackValue.FromInt(0))),
                    PackValue.Pair("fillGeometryCount", PackValue.Array(PackValue.FromInt(0), PackValue.FromInt(1))),
                    PackValue.Pair("strokeGeometryOffset", PackValue.Array(PackValue.FromInt(0), PackValue.FromInt(1))),
                    PackValue.Pair("strokeGeometryCount", PackValue.Array(PackValue.FromInt(0), PackValue.FromInt(0))),
                    PackValue.Pair("text", PackValue.Array(PackValue.FromInt(-1), PackValue.FromInt(0))))),
                PackValue.Pair("paints", PackValue.Object(
                    PackValue.Pair("refs", PackValue.Object(
                        PackValue.Pair("count", PackValue.FromInt(2)),
                        PackValue.Pair("node", PackValue.Array(PackValue.FromInt(1), PackValue.FromInt(1))),
                        PackValue.Pair("slot", PackValue.Array(PackValue.FromInt(0), PackValue.FromInt(1))),
                        PackValue.Pair("kind", PackValue.Array(PackValue.FromInt(PackedPaintKind.Solid), PackValue.FromInt(PackedPaintKind.GradientLinear))),
                        PackValue.Pair("data", PackValue.Array(PackValue.FromInt(0), PackValue.FromInt(0))),
                        PackValue.Pair("order", PackValue.Array(PackValue.FromInt(0), PackValue.FromInt(0))))),
                    PackValue.Pair("solids", PackValue.Object(
                        PackValue.Pair("count", PackValue.FromInt(1)),
                        PackValue.Pair("visible", PackValue.Array(PackValue.True)),
                        PackValue.Pair("opacity", PackValue.Array(PackValue.FromDouble(1))),
                        PackValue.Pair("blendMode", PackValue.Array(PackValue.FromString("NORMAL"))),
                        PackValue.Pair("colorR", PackValue.Array(PackValue.FromDouble(0.25))),
                        PackValue.Pair("colorG", PackValue.Array(PackValue.FromDouble(0.5))),
                        PackValue.Pair("colorB", PackValue.Array(PackValue.FromDouble(0.75))),
                        PackValue.Pair("colorA", PackValue.Array(PackValue.FromDouble(1))))),
                    PackValue.Pair("images", PackValue.Object(
                        PackValue.Pair("count", PackValue.FromInt(0)),
                        PackValue.Pair("visible", PackValue.Array()), PackValue.Pair("opacity", PackValue.Array()),
                        PackValue.Pair("blendMode", PackValue.Array()), PackValue.Pair("hash", PackValue.Array()),
                        PackValue.Pair("scaleMode", PackValue.Array()), PackValue.Pair("rotation", PackValue.Array()),
                        PackValue.Pair("scalingFactor", PackValue.Array()), PackValue.Pair("exposure", PackValue.Array()),
                        PackValue.Pair("contrast", PackValue.Array()), PackValue.Pair("saturation", PackValue.Array()),
                        PackValue.Pair("temperature", PackValue.Array()), PackValue.Pair("tint", PackValue.Array()),
                        PackValue.Pair("highlights", PackValue.Array()), PackValue.Pair("shadows", PackValue.Array()),
                        PackValue.Pair("transformM00", PackValue.Array()), PackValue.Pair("transformM01", PackValue.Array()),
                        PackValue.Pair("transformM02", PackValue.Array()), PackValue.Pair("transformM10", PackValue.Array()),
                        PackValue.Pair("transformM11", PackValue.Array()), PackValue.Pair("transformM12", PackValue.Array()))),
                    PackValue.Pair("gradients", PackValue.Object(
                        PackValue.Pair("count", PackValue.FromInt(1)),
                        PackValue.Pair("type", PackValue.Array(PackValue.FromInt(1))),
                        PackValue.Pair("visible", PackValue.Array(PackValue.True)),
                        PackValue.Pair("opacity", PackValue.Array(PackValue.FromDouble(1))),
                        PackValue.Pair("blendMode", PackValue.Array(PackValue.FromString("NORMAL"))),
                        PackValue.Pair("transformM00", PackValue.Array(PackValue.FromInt(1))),
                        PackValue.Pair("transformM01", PackValue.Array(PackValue.FromInt(0))),
                        PackValue.Pair("transformM02", PackValue.Array(PackValue.FromInt(0))),
                        PackValue.Pair("transformM10", PackValue.Array(PackValue.FromInt(0))),
                        PackValue.Pair("transformM11", PackValue.Array(PackValue.FromInt(1))),
                        PackValue.Pair("transformM12", PackValue.Array(PackValue.FromInt(0))),
                        PackValue.Pair("stopOffset", PackValue.Array(PackValue.FromInt(0))),
                        PackValue.Pair("stopCount", PackValue.Array(PackValue.FromInt(2))),
                        PackValue.Pair("stopPosition", PackValue.Array(PackValue.FromInt(0), PackValue.FromInt(1))),
                        PackValue.Pair("stopColorR", PackValue.Array(PackValue.FromInt(1), PackValue.FromInt(0))),
                        PackValue.Pair("stopColorG", PackValue.Array(PackValue.FromInt(0), PackValue.FromInt(1))),
                        PackValue.Pair("stopColorB", PackValue.Array(PackValue.FromInt(0), PackValue.FromInt(0))),
                        PackValue.Pair("stopColorA", PackValue.Array(PackValue.FromInt(1), PackValue.FromInt(1))),
                        PackValue.Pair("handleOffset", PackValue.Array(PackValue.FromInt(0))),
                        PackValue.Pair("handleCount", PackValue.Array(PackValue.FromInt(2))),
                        PackValue.Pair("handleX", PackValue.Array(PackValue.FromInt(0), PackValue.FromInt(1))),
                        PackValue.Pair("handleY", PackValue.Array(PackValue.FromDouble(0.5), PackValue.FromDouble(0.5))))),
                    PackValue.Pair("unknownPaints", PackValue.Object(
                        PackValue.Pair("count", PackValue.FromInt(0)),
                        PackValue.Pair("type", PackValue.Array()), PackValue.Pair("visible", PackValue.Array()),
                        PackValue.Pair("opacity", PackValue.Array()), PackValue.Pair("blendMode", PackValue.Array()))))),
                PackValue.Pair("effects", PackValue.Object(
                    PackValue.Pair("refs", PackValue.Object(
                        PackValue.Pair("count", PackValue.FromInt(6)),
                        PackValue.Pair("node", PackValue.Array(PackValue.FromInt(1), PackValue.FromInt(1), PackValue.FromInt(1), PackValue.FromInt(1), PackValue.FromInt(1), PackValue.FromInt(1))),
                        PackValue.Pair("kind", PackValue.Array(
                            PackValue.FromInt(PackedEffects.Discriminant.DropShadow),
                            PackValue.FromInt(PackedEffects.Discriminant.LayerBlur),
                            PackValue.FromInt(PackedEffects.Discriminant.Texture),
                            PackValue.FromInt(PackedEffects.Discriminant.Noise),
                            PackValue.FromInt(PackedEffects.Discriminant.Glass),
                            PackValue.FromInt(PackedEffects.Discriminant.Unknown))),
                        PackValue.Pair("data", PackValue.Array(PackValue.FromInt(0), PackValue.FromInt(0), PackValue.FromInt(0), PackValue.FromInt(0), PackValue.FromInt(0), PackValue.FromInt(0))),
                        PackValue.Pair("order", PackValue.Array(PackValue.FromInt(0), PackValue.FromInt(1), PackValue.FromInt(2), PackValue.FromInt(3), PackValue.FromInt(4), PackValue.FromInt(5))))),
                    PackValue.Pair("dropShadows", PackValue.Object(
                        PackValue.Pair("count", PackValue.FromInt(1)),
                        PackValue.Pair("enabled", PackValue.Array(PackValue.True)),
                        PackValue.Pair("blendMode", PackValue.Array(PackValue.FromString("NORMAL"))),
                        PackValue.Pair("radius", PackValue.Array(PackValue.FromInt(4))),
                        PackValue.Pair("offsetX", PackValue.Array(PackValue.FromInt(0))),
                        PackValue.Pair("offsetY", PackValue.Array(PackValue.FromInt(2))),
                        PackValue.Pair("spread", PackValue.Array(PackValue.FromInt(0))),
                        PackValue.Pair("colorR", dropColorR),
                        PackValue.Pair("colorG", PackValue.Array(PackValue.FromInt(0))),
                        PackValue.Pair("colorB", PackValue.Array(PackValue.FromInt(0))),
                        PackValue.Pair("colorA", PackValue.Array(PackValue.FromInt(1))),
                        PackValue.Pair("showShadowBehindNode", PackValue.Array(PackValue.True)))),
                    PackValue.Pair("innerShadows", PackValue.Object(
                        PackValue.Pair("count", PackValue.FromInt(0)),
                        PackValue.Pair("enabled", PackValue.Array()), PackValue.Pair("blendMode", PackValue.Array()),
                        PackValue.Pair("radius", PackValue.Array()), PackValue.Pair("offsetX", PackValue.Array()),
                        PackValue.Pair("offsetY", PackValue.Array()), PackValue.Pair("spread", PackValue.Array()),
                        PackValue.Pair("colorR", PackValue.Array()), PackValue.Pair("colorG", PackValue.Array()),
                        PackValue.Pair("colorB", PackValue.Array()), PackValue.Pair("colorA", PackValue.Array()))),
                    PackValue.Pair("blurs", PackValue.Object(
                        PackValue.Pair("count", PackValue.FromInt(1)),
                        PackValue.Pair("enabled", PackValue.Array(PackValue.True)),
                        PackValue.Pair("blendMode", PackValue.Array(PackValue.FromString("SCREEN"))),
                        PackValue.Pair("radius", PackValue.Array(PackValue.FromInt(6))),
                        PackValue.Pair("blurType", PackValue.Array(PackValue.FromString("NORMAL"))),
                        PackValue.Pair("startRadius", PackValue.Array(PackValue.FromInt(0))),
                        PackValue.Pair("offsetX", PackValue.Array(PackValue.FromInt(0))),
                        PackValue.Pair("offsetY", PackValue.Array(PackValue.FromInt(0))))),
                    PackValue.Pair("textures", PackValue.Object(
                        PackValue.Pair("count", PackValue.FromInt(1)),
                        PackValue.Pair("enabled", PackValue.Array(PackValue.True)),
                        PackValue.Pair("blendMode", PackValue.Array(PackValue.FromString("MULTIPLY"))),
                        PackValue.Pair("radius", PackValue.Array(PackValue.FromInt(2))),
                        PackValue.Pair("clipToShape", PackValue.Array(PackValue.True)),
                        PackValue.Pair("seed", PackValue.Array(PackValue.FromDouble(seed))),
                        PackValue.Pair("noiseSizeX", PackValue.Array(PackValue.FromInt(1))))),
                    PackValue.Pair("noises", PackValue.Object(
                        PackValue.Pair("count", PackValue.FromInt(1)),
                        PackValue.Pair("enabled", PackValue.Array(PackValue.True)),
                        PackValue.Pair("blendMode", PackValue.Array(PackValue.FromString("NORMAL"))),
                        PackValue.Pair("density", PackValue.Array(PackValue.FromDouble(0.5))),
                        PackValue.Pair("noiseSizeX", PackValue.Array(PackValue.FromInt(1))),
                        PackValue.Pair("noiseType", PackValue.Array(PackValue.FromString("MONOTONE"))),
                        PackValue.Pair("secondaryColorAlpha", PackValue.Array(PackValue.FromInt(0))),
                        PackValue.Pair("seed", PackValue.Array(PackValue.FromDouble(seed))))),
                    PackValue.Pair("glasses", PackValue.Object(
                        PackValue.Pair("count", PackValue.FromInt(1)),
                        PackValue.Pair("enabled", PackValue.Array(PackValue.True)),
                        PackValue.Pair("blendMode", PackValue.Array(PackValue.FromString("OVERLAY"))),
                        PackValue.Pair("radius", PackValue.Array(PackValue.FromInt(8))),
                        PackValue.Pair("refractionIntensity", PackValue.Array(PackValue.FromDouble(0.5))),
                        PackValue.Pair("refractionDistance", PackValue.Array(PackValue.FromDouble(1.0))),
                        PackValue.Pair("specularIntensity", PackValue.Array(PackValue.FromDouble(0.2))),
                        PackValue.Pair("specularAngle", PackValue.Array(PackValue.FromDouble(45))),
                        PackValue.Pair("bevelSize", PackValue.Array(PackValue.FromDouble(4))),
                        PackValue.Pair("chromaticAberration", PackValue.Array(PackValue.FromDouble(0.1))),
                        PackValue.Pair("secondaryColorAlpha", PackValue.Array(PackValue.FromDouble(0))),
                        PackValue.Pair("splay", PackValue.Array(PackValue.FromDouble(0))))),
                    PackValue.Pair("unknownEffects", PackValue.Object(
                        PackValue.Pair("count", PackValue.FromInt(1)),
                        PackValue.Pair("type", PackValue.Array(PackValue.FromString("CUSTOM"))),
                        PackValue.Pair("enabled", PackValue.Array(PackValue.True)),
                        PackValue.Pair("blendMode", PackValue.Array(PackValue.FromString("DARKEN"))))))),
                PackValue.Pair("geometry", PackValue.Object(
                    PackValue.Pair("count", PackValue.FromInt(1)),
                    PackValue.Pair("node", PackValue.Array(PackValue.FromInt(1))),
                    PackValue.Pair("slot", PackValue.Array(PackValue.FromInt(0))),
                    PackValue.Pair("order", PackValue.Array(PackValue.FromInt(0))),
                    PackValue.Pair("path", PackValue.Array(PackValue.FromString("M 0 0 L 10 0 L 10 10 Z"))),
                    PackValue.Pair("windingRule", PackValue.Array(PackValue.FromString("NONZERO"))))),
                PackValue.Pair("texts", PackValue.Object(
                    PackValue.Pair("count", PackValue.FromInt(1)),
                    PackValue.Pair("node", PackValue.Array(PackValue.FromInt(1))),
                    PackValue.Pair("characters", PackValue.Array(PackValue.FromString("Hello"))),
                    PackValue.Pair("fontFamily", PackValue.Array(PackValue.FromString("Inter"))),
                    PackValue.Pair("fontStyle", PackValue.Array(PackValue.FromString("Regular"))),
                    PackValue.Pair("fontPostscript", PackValue.Array(PackValue.FromString("Inter-Regular"))),
                    PackValue.Pair("fontSize", PackValue.Array(PackValue.FromInt(16))),
                    PackValue.Pair("alignHorizontal", PackValue.Array(PackValue.FromString("LEFT"))),
                    PackValue.Pair("alignVertical", PackValue.Array(PackValue.FromString("TOP"))),
                    PackValue.Pair("autoResize", PackValue.Array(PackValue.FromString("WIDTH_AND_HEIGHT"))))));
        }

        private static void ExpectFormatError(Action action, string label)
        {
            bool caught = false;
            try { action(); }
            catch (PackFormatException) { caught = true; }
            Assert(caught, "expected PackFormatException for " + label);
        }

        private static bool BytesEqual(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }
}
