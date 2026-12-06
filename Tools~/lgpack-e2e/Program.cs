using System;
using System.Collections.Generic;
using System.IO;
using FigmaGraph;

namespace FigmaGraphLgpackE2E
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            if (args.Length < 1)
            {
                Console.Error.WriteLine("usage: lgpack-e2e <file.lgpk> [<file.lgpk> ...]");
                return 2;
            }

            try
            {
                foreach (string path in args)
                {
                    VerifyContainer(path);
                }
                VerifyGeometryPipeline();
                Console.WriteLine("lgpack-e2e: PASS (" + args.Length + " containers + geometry pipeline)");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("lgpack-e2e FAIL: " + ex.Message);
                return 1;
            }
        }

        private static void VerifyContainer(string path)
        {
            byte[] raw = File.ReadAllBytes(path);
            PackContainer container = PackContainer.Read(raw);
            byte[] hotBytes;
            if (!container.TryGetSection("HOTB", out hotBytes))
                throw new InvalidDataException("Missing HOTB section in " + path);

            PackValue decodedHot = PackCodec.Decode(hotBytes);
            byte[] reencodedHot = PackCodec.Encode(decodedHot);
            if (!BytesEqual(hotBytes, reencodedHot))
                throw new InvalidDataException("LGV1 roundtrip mismatch in " + path);

            byte[] reencodedContainer = new PackContainer(new[] { new PackContainerSection("HOTB", reencodedHot) }).Encode();
            if (!BytesEqual(raw, reencodedContainer))
                throw new InvalidDataException("LGPK roundtrip mismatch in " + path);

            PackedGraph graph = PackedGraph.FromContainer(raw);
            string err;
            if (!graph.Effects.Validate(out err))
                throw new InvalidDataException("PackedEffectSet invalid in " + path + ": " + err);

            int target = graph.Target;
            if (target < 0 || target >= graph.NodeCount)
                throw new InvalidDataException("Invalid target index in " + path);

            int total = 0;
            for (int n = 0; n < graph.NodeCount; n++)
            {
                int count = graph.Profile == "effect-values"
                    ? graph.Effects.EffectsForNode(n).Count
                    : graph.EffectCount(n);
                PackedEffectRef[] dest = new PackedEffectRef[count];
                int[] stageCounts = new int[PackedEffects.StageCount];
                int drawn = graph.Effects.CopyDrawOrder(n, dest, stageCounts);
                total += drawn;

                for (int i = 0; i < drawn; i++)
                {
                    SortedDictionary<string, object> id = PackedEffects.EffectIdentity(graph.Effects, dest[i]);
                    if (id == null)
                        throw new InvalidDataException("Null EffectIdentity");
                    if (dest[i].Kind == PackedEffects.Discriminant.DropShadow || dest[i].Kind == PackedEffects.Discriminant.InnerShadow)
                    {
                        if (!id.ContainsKey("colorR") || !id.ContainsKey("colorG") || !id.ContainsKey("colorB"))
                            throw new InvalidDataException("Shadow EffectIdentity missing RGB channels");
                    }
                }
            }

            if (graph.Effects.DropShadows.Length > graph.Effects.Kinds.Length && graph.Effects.Kinds.Length > 0)
                throw new InvalidDataException("DropShadows exceeded ref count");

            int dropRefCount = 0;
            for (int r = 0; r < graph.Effects.Kinds.Length; r++)
                if (graph.Effects.Kinds[r] == PackedEffects.Discriminant.DropShadow) dropRefCount++;

            string clips = "";
            int paintRefsCount = 0;
            int geomCount = 0;
            int textCount = 0;
            string radiiTag = "";
            if (graph.Profile != "effect-values")
            {
                paintRefsCount = graph.Paints.Refs.Length;
                geomCount = graph.Geometry.Count;
                textCount = graph.Texts.Count;
                for (int n = 0; n < graph.NodeCount; n++)
                {
                    clips += (n > 0 ? "," : "") + graph.NodeId(n) + "=" + (graph.ClipsContent(n) ? "1" : "0");
                    double[] cr = graph.CornerRadii(n);
                    if (cr.Length != 4) throw new InvalidDataException("CornerRadii length != 4");
                    if (n == target)
                        radiiTag = string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.###},{1:0.###},{2:0.###},{3:0.###}", cr[0], cr[1], cr[2], cr[3]);
                }
            }

            DropShadowData[] drops = new DropShadowData[graph.Effects.DropShadows.Length];
            int dropCount = graph.CopyVisibleDropShadows(target, drops);
            if (dropCount < 0)
                throw new InvalidDataException("Negative drop shadow count");

            if (graph.Requires == null)
                throw new InvalidDataException("Null Requires list");

            string dropRgb = graph.Effects.DropShadows.Length > 0
                ? string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.###},{1:0.###},{2:0.###}", graph.Effects.DropShadows[0].ColorR, graph.Effects.DropShadows[0].ColorG, graph.Effects.DropShadows[0].ColorB)
                : "none";

            string texSeed = graph.Effects.Textures.Length > 0 ? graph.Effects.Textures[0].Seed.ToString(System.Globalization.CultureInfo.InvariantCulture) : "none";

            Console.WriteLine("OK " + System.IO.Path.GetFileName(path) + " profile=" + graph.Profile + " nodes=" + graph.NodeCount + " drawnEffects=" + total + " dropTable=" + graph.Effects.DropShadows.Length + " dropRefs=" + dropRefCount + " dropRgb=" + dropRgb + " texSeed=" + texSeed + " paintRefs=" + paintRefsCount + " geom=" + geomCount + " texts=" + textCount + " radii=[" + radiiTag + "] clips=[" + clips + "] requires=" + graph.Requires.Count);
        }

        private static void VerifyGeometryPipeline()
        {
            double[] bounds;
            List<FigmaGraph.Path.Subpath> subpaths = FigmaGraph.Path.Flatten("M 0 0 L 20 0 L 20 20 L 0 20 Z", 0.25, out bounds);
            var meshInputs = new List<VectorMesh.Subpath>(subpaths.Count);
            for (int i = 0; i < subpaths.Count; i++)
                meshInputs.Add(new VectorMesh.Subpath { Points = subpaths[i].Points, Closed = subpaths[i].Closed });
            VectorMesh.Mesh mesh = VectorMesh.FillMesh(meshInputs, "nonzero");
            if (mesh.Indices.Length != 6)
                throw new InvalidDataException("Expected 2 triangles for unit square");

            double[] xf = Paint.ComposePaintTransform(new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 }, new Paint.Vec2(20, 20));
            if (Math.Abs(xf[0] - 0.05) > 1e-9)
                throw new InvalidDataException("Unexpected ComposePaintTransform");

            EffectBounds.Vec2 reach = EffectBounds.ExpansionFactors(4.0, 1, 0, 0, 1);
            if (Math.Abs(reach.X - 4.0) > 1e-9 || Math.Abs(reach.Y - 4.0) > 1e-9)
                throw new InvalidDataException("Unexpected EffectBounds.ExpansionFactors");

            string clipId = EffectSemantics.ClipMechanismId(EffectSemantics.ClipDispatchKind.Scissor);
            if (clipId != "scissor")
                throw new InvalidDataException("Unexpected ClipMechanismId: " + clipId);
        }

        private static bool BytesEqual(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i]) return false;
            return true;
        }
    }
}
