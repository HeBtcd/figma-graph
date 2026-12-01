using System;
using System.Collections.Generic;
using System.Reflection;
using LiveGraph;

namespace LiveGraphPackedEffectsTest
{
    internal static class Program
    {
        private static int assertions;
        private static int cases;

        private static int Main()
        {
            try
            {
                TestDropShadowVisibility();
                TestInnerShadowVisibility();
                TestBlurVisibilityAndIdentity();
                TestTextureNoiseGlassAndUnknown();
                TestNormalization();
                TestBackdropSelection();
                TestStageOrdering();
                TestMultiNodeSortingAndDropShadowOnlyApi();
                TestSerializedShape();
                Console.WriteLine("PASS: " + cases + " cases, " + assertions + " assertions");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("FAIL: " + ex.Message);
                Console.Error.WriteLine(ex.StackTrace);
                return 1;
            }
        }

        private static void TestDropShadowVisibility()
        {
            List<Effects.LayerEffect> effects = new List<Effects.LayerEffect>();
            effects.Add(new Effects.LayerEffect(Effects.Effect.DropShadow)
            {
                ColorAlpha = 0.5,
                BlurRadius = 4,
                BlurOffsetX = 2,
                BlurOffsetY = 3,
                Spread = 1,
                BlendMode = "SCREEN",
                ShowShadowBehindNode = true,
            });
            effects.Add(new Effects.LayerEffect(Effects.Effect.DropShadow)
            {
                ColorAlpha = 0,
                BlurRadius = 4,
                BlurOffsetX = 2,
            });
            effects.Add(new Effects.LayerEffect(Effects.Effect.DropShadow)
            {
                IsEnabled = false,
                ColorAlpha = 0.75,
                BlurRadius = 4,
            });
            effects.Add(new Effects.LayerEffect(Effects.Effect.DropShadow)
            {
                ColorAlpha = -0.25,
                BlurRadius = 4,
            });
            CompareCase("drop shadow alpha/enabled visibility and identity", effects);
        }

        private static void TestInnerShadowVisibility()
        {
            List<Effects.LayerEffect> effects = new List<Effects.LayerEffect>();
            effects.Add(new Effects.LayerEffect(Effects.Effect.InnerShadow) { ColorAlpha = 0.8 });
            effects.Add(new Effects.LayerEffect(Effects.Effect.InnerShadow) { ColorAlpha = 0.8, BlurRadius = 0.1 });
            effects.Add(new Effects.LayerEffect(Effects.Effect.InnerShadow) { ColorAlpha = 0.8, BlurOffsetX = -0.1 });
            effects.Add(new Effects.LayerEffect(Effects.Effect.InnerShadow) { ColorAlpha = 0.8, BlurOffsetY = 0.1 });
            effects.Add(new Effects.LayerEffect(Effects.Effect.InnerShadow) { ColorAlpha = 0.8, Spread = 0.1 });
            effects.Add(new Effects.LayerEffect(Effects.Effect.InnerShadow) { ColorAlpha = 0, BlurRadius = 4 });
            effects.Add(new Effects.LayerEffect(Effects.Effect.InnerShadow) { IsEnabled = false, ColorAlpha = 0.8, BlurRadius = 4 });
            effects.Add(new Effects.LayerEffect(Effects.Effect.InnerShadow)
            {
                ColorAlpha = 0.6,
                BlurRadius = 5,
                BlurOffsetX = 6,
                BlurOffsetY = 7,
                Spread = 8,
                BlendMode = "MULTIPLY",
                ShowShadowBehindNode = true, // Deliberately irrelevant to inner-shadow identity.
            });
            CompareCase("inner shadow alpha plus blur/offset/spread requirement", effects);
        }

        private static void TestBlurVisibilityAndIdentity()
        {
            List<Effects.LayerEffect> effects = new List<Effects.LayerEffect>();
            effects.Add(new Effects.LayerEffect(Effects.Effect.BackgroundBlur));
            effects.Add(new Effects.LayerEffect(Effects.Effect.BackgroundBlur) { BlurRadius = 1 });
            effects.Add(new Effects.LayerEffect(Effects.Effect.BackgroundBlur) { BlurStartRadius = 0.5 });
            effects.Add(new Effects.LayerEffect(Effects.Effect.BackgroundBlur) { IsEnabled = false, BlurRadius = 2 });
            effects.Add(new Effects.LayerEffect(Effects.Effect.LayerBlur));
            effects.Add(new Effects.LayerEffect(Effects.Effect.LayerBlur) { BlurRadius = 3 });
            effects.Add(new Effects.LayerEffect(Effects.Effect.BackgroundBlur)
            {
                BlurRadius = 4,
                BlurStartRadius = 1,
                BlurOffsetX = 7,
                BlurOffsetY = 8,
                BlurOpType = "PROGRESSIVE",
            });
            effects.Add(new Effects.LayerEffect(Effects.Effect.LayerBlur)
            {
                BlurRadius = 4,
                BlurStartRadius = 1,
                BlurOffsetX = 7,
                BlurOffsetY = 8,
                BlurOpType = "NORMAL",
            });
            CompareCase("background/layer blur radius and start-radius visibility", effects);
        }

        private static void TestTextureNoiseGlassAndUnknown()
        {
            List<Effects.LayerEffect> effects = new List<Effects.LayerEffect>();
            effects.Add(new Effects.LayerEffect(Effects.Effect.Texture));
            effects.Add(new Effects.LayerEffect(Effects.Effect.Texture)
            {
                BlurRadius = 2,
                ClipToShape = true,
                Seed = 42,
                NoiseSizeX = 3.5,
            });
            effects.Add(new Effects.LayerEffect(Effects.Effect.Texture) { IsEnabled = false, BlurRadius = 2 });
            effects.Add(new Effects.LayerEffect(Effects.Effect.Noise)
            {
                BlendMode = "OVERLAY",
                Density = 0.4,
                NoiseSizeX = 2.5,
                NoiseType = "DUOTONE",
                SecondaryColorAlpha = 0.7,
                Seed = 11,
            });
            effects.Add(new Effects.LayerEffect(Effects.Effect.Noise) { IsEnabled = false });
            effects.Add(new Effects.LayerEffect(Effects.Effect.Glass)
            {
                BlurRadius = 3,
                SecondaryColorAlpha = 0.2,
                Splay = 4,
                RefractionIntensity = 5,
                RefractionDistance = 6,
                SpecularIntensity = 7,
                SpecularAngle = 8,
                BevelSize = 9,
                ChromaticAberration = 10,
            });
            effects.Add(new Effects.LayerEffect(Effects.Effect.Glass) { IsEnabled = false });
            effects.Add(new Effects.LayerEffect("NOT_A_REAL_EFFECT"));
            effects.Add(new Effects.LayerEffect("custom"));
            effects.Add(new Effects.LayerEffect("CUSTOM"));
            effects.Add(new Effects.LayerEffect("CUSTOM") { IsEnabled = false });
            CompareCase("texture radius, noise/glass enablement, unknown versus CUSTOM", effects);
        }

        private static void TestNormalization()
        {
            Check(PackedEffects.NormalizeType("FOREGROUND_BLUR") == Effects.NormalizeType("FOREGROUND_BLUR"), "FOREGROUND_BLUR normalization");
            Check(PackedEffects.NormalizeType("GRAIN") == Effects.NormalizeType("GRAIN"), "GRAIN normalization");
            Check(PackedEffects.NormalizeType("DROP_SHADOW") == Effects.NormalizeType("DROP_SHADOW"), "canonical normalization");
            Check(PackedEffects.RenderTreeName(PackedEffects.EffectType.LayerBlur) == Effects.RenderTreeName(Effects.Effect.LayerBlur), "layer blur render-tree name");
            Check(PackedEffects.RenderTreeName(PackedEffects.EffectType.Texture) == Effects.RenderTreeName(Effects.Effect.Texture), "texture render-tree name");
            Check(PackedEffects.KindForType("FOREGROUND_BLUR") == PackedEffects.Discriminant.LayerBlur, "FOREGROUND_BLUR uses layer blur discriminant");
            Check(PackedEffects.KindForType("GRAIN") == PackedEffects.Discriminant.Texture, "GRAIN uses texture discriminant");
            Check(PackedEffects.KindForType("anything-else") == PackedEffects.Discriminant.Unknown, "unknown type uses discriminant 255");

            List<Effects.LayerEffect> effects = new List<Effects.LayerEffect>();
            effects.Add(new Effects.LayerEffect("FOREGROUND_BLUR") { BlurStartRadius = 0.5 });
            effects.Add(new Effects.LayerEffect("GRAIN") { BlurRadius = 1, ClipToShape = true, Seed = 9, NoiseSizeX = 2 });
            CompareCase("FOREGROUND_BLUR and GRAIN normalization", effects);
        }

        private static void TestBackdropSelection()
        {
            List<Effects.LayerEffect> effects = new List<Effects.LayerEffect>();
            effects.Add(new Effects.LayerEffect(Effects.Effect.BackgroundBlur)); // invisible: no radius
            effects.Add(new Effects.LayerEffect(Effects.Effect.Glass) { BlurRadius = 1 });
            effects.Add(new Effects.LayerEffect(Effects.Effect.BackgroundBlur) { BlurRadius = 2 });
            effects.Add(new Effects.LayerEffect(Effects.Effect.Glass));
            effects.Add(new Effects.LayerEffect(Effects.Effect.Glass) { IsEnabled = false });
            CompareCase("first visible backdrop effect and ignored backdrop effects", effects);

            PackedEffectSet packed = PackEffects(effects, 0);
            PackedEffectRef first;
            Check(packed.TryGetFirstBackdrop(0, out first), "first backdrop exists");
            Check(first.Order == 1, "first visible backdrop is original effect 1");
            Check(packed.CountIgnoredBackdropEffects(0) == 2, "two ignored backdrop effects");
            PackedEffectRef[] ignored = new PackedEffectRef[4];
            int ignoredTotal = packed.CopyIgnoredBackdropEffects(0, ignored);
            Check(ignoredTotal == 2, "ignored copy total");
            Check(ignored[0].Order == 2 && ignored[1].Order == 3, "ignored backdrop original order");
        }

        private static void TestStageOrdering()
        {
            List<Effects.LayerEffect> effects = new List<Effects.LayerEffect>();
            effects.Add(new Effects.LayerEffect(Effects.Effect.Noise));
            effects.Add(new Effects.LayerEffect(Effects.Effect.InnerShadow) { ColorAlpha = 1, BlurRadius = 1 });
            effects.Add(new Effects.LayerEffect(Effects.Effect.DropShadow) { ColorAlpha = 0.4 });
            effects.Add(new Effects.LayerEffect(Effects.Effect.Texture) { BlurRadius = 1 });
            effects.Add(new Effects.LayerEffect(Effects.Effect.LayerBlur) { BlurRadius = 1 });
            effects.Add(new Effects.LayerEffect(Effects.Effect.Glass));
            effects.Add(new Effects.LayerEffect(Effects.Effect.DropShadow) { ColorAlpha = 0.7 });
            effects.Add(new Effects.LayerEffect(Effects.Effect.BackgroundBlur) { BlurRadius = 2 });
            CompareCase("fixed backdrop/drop/fill/stroke/inner/top ordering", effects);

            PackedEffectSet packed = PackEffects(effects, 0);
            List<int> actual = new List<int>();
            for (int stage = 0; stage < PackedEffects.StageCount; stage++)
            {
                foreach (PackedEffectRef effect in packed.EffectsForStage(0, stage))
                    actual.Add(effect.Order);
            }
            AssertSequence(new int[] { 5, 2, 6, 1, 0, 3, 4 }, actual, "packed fixed-stage concatenation");

            int[] stageCounts = new int[PackedEffects.StageCount];
            PackedEffectRef[] destination = new PackedEffectRef[effects.Count];
            int total = packed.CopyDrawOrder(0, destination, stageCounts);
            Check(total == 7, "CopyDrawOrder total excludes only the ignored backdrop");
            Check(stageCounts[0] == 1 && stageCounts[1] == 2 && stageCounts[2] == 0
                && stageCounts[3] == 0 && stageCounts[4] == 1 && stageCounts[5] == 3,
                "CopyDrawOrder per-stage counts");
        }

        private static void TestMultiNodeSortingAndDropShadowOnlyApi()
        {
            PackedEffectSetBuilder builder = new PackedEffectSetBuilder();

            DropShadowData node9Shadow = DropShadowData.CreateDefault();
            node9Shadow.ColorAlpha = 0.91;
            builder.AddDropShadow(9, 1, node9Shadow);

            DropShadowData node2Shadow = DropShadowData.CreateDefault();
            node2Shadow.ColorAlpha = 0.21;
            builder.AddDropShadow(2, 1, node2Shadow);

            GlassData glass = GlassData.CreateDefault();
            builder.AddGlass(2, 0, glass);

            NoiseData noise = NoiseData.CreateDefault();
            builder.AddNoise(9, 0, noise);

            DropShadowData invisibleNode9Shadow = DropShadowData.CreateDefault();
            invisibleNode9Shadow.ColorAlpha = 0;
            builder.AddDropShadow(9, 2, invisibleNode9Shadow);

            PackedEffectSet packed = builder.Build();
            string error;
            Check(packed.Validate(out error), "builder output validates: " + error);
            Check(packed.Nodes.Length == 5, "multi-node ref count");
            Check(packed.Nodes[0] == 2 && packed.Orders[0] == 0
                && packed.Nodes[1] == 2 && packed.Orders[1] == 1
                && packed.Nodes[2] == 9 && packed.Orders[2] == 0
                && packed.Nodes[3] == 9 && packed.Orders[3] == 1
                && packed.Nodes[4] == 9 && packed.Orders[4] == 2,
                "refs sorted by node then original order");
            Check(packed.FindNodeCount(2) == 2 && packed.FindNodeCount(9) == 3 && packed.FindNodeCount(3) == 0,
                "binary node range lookup");

            DropShadowData[] shadows = new DropShadowData[2];
            int total = packed.CopyVisibleDropShadows(9, shadows);
            Check(total == 1, "visible drop-shadow copy total for node 9");
            Check(shadows[0].ColorAlpha == 0.91, "visible drop-shadow data for node 9");
            Check(packed.CountVisibleDropShadows(9) == 1 && packed.CountDropShadows(9) == 2,
                "drop-shadow count APIs for node 9");
            total = packed.CopyDropShadows(9, shadows);
            Check(total == 2 && shadows[0].ColorAlpha == 0.91 && shadows[1].ColorAlpha == 0,
                "all drop-shadow copies retain original order and include invisible rows");
            total = packed.CopyDropShadows(2, shadows);
            Check(total == 1 && shadows[0].ColorAlpha == 0.21, "drop-shadow copy for node 2");

            for (int warm = 0; warm < 3; warm++)
            {
                foreach (PackedEffectRef effect in packed.EffectsForStage(9, PackedEffects.DropShadowsStage))
                {
                    DropShadowData data;
                    packed.TryGetDropShadow(effect, out data);
                }
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            int seen = 0;
            double alphaSum = 0;
            foreach (PackedEffectRef effect in packed.EffectsForStage(9, PackedEffects.DropShadowsStage))
            {
                DropShadowData data;
                if (packed.TryGetDropShadow(effect, out data))
                {
                    alphaSum += data.ColorAlpha;
                    seen++;
                }
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Check(seen == 1 && alphaSum == 0.91, "struct enumerator sees node 9 drop shadow");
            Check(allocated == 0, "stage enumeration plus drop-shadow access allocates no managed memory");

            PackedEffectRef[] drawOrder = new PackedEffectRef[8];
            int[] stageCounts = new int[PackedEffects.StageCount];
            packed.CopyDrawOrder(9, drawOrder, stageCounts);
            before = GC.GetAllocatedBytesForCurrentThread();
            int copied = packed.CopyDrawOrder(9, drawOrder, stageCounts);
            allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Check(copied == 2, "CopyDrawOrder for node 9 copies the visible drop shadow and noise");
            Check(allocated == 0, "caller-buffered CopyDrawOrder allocates no managed memory");
        }

        private static void TestSerializedShape()
        {
            DropShadowData alias = DropShadowData.CreateDefault();
            alias.Visible = false;
            Check(!alias.Enabled && !alias.IsEnabled, "Visible/IsEnabled are aliases for the single enabled flag");

            FieldInfo[] fields = typeof(PackedEffectSet).GetFields(BindingFlags.Public | BindingFlags.Instance);
            Check(fields.Length == 11, "PackedEffectSet exposes exactly ref and type data arrays");
            for (int i = 0; i < fields.Length; i++)
                Check(fields[i].FieldType.IsArray, "serialized field is a flat array: " + fields[i].Name);
            cases++;
        }

        private static void CompareCase(string name, List<Effects.LayerEffect> source)
        {
            PackedEffectSet packed = PackEffects(source, 0);
            string error;
            Check(packed.Validate(out error), name + ": packed shape validates: " + error);

            foreach (PackedEffectRef effect in packed.EffectsForNode(0))
            {
                int sourceIndex = effect.Order;
                bool expectedVisible = Effects.IsVisible(source[sourceIndex]);
                Check(packed.IsVisible(effect) == expectedVisible,
                    name + ": visibility parity at source index " + sourceIndex);
                Check(IdentityEquals(Effects.EffectIdentity(source[sourceIndex]), packed.EffectIdentity(effect)),
                    name + ": identity parity at source index " + sourceIndex);
                Check(IdentityEquals(Effects.EffectIdentity(source[sourceIndex]), PackedEffects.EffectIdentity(packed, effect)),
                    name + ": static identity parity at source index " + sourceIndex);
            }

            List<Effects.StageGroup> expectedGroups = Effects.DrawOrder(source);
            List<int> expectedOrders = new List<int>();
            for (int i = 0; i < expectedGroups.Count; i++)
            {
                Check(expectedGroups[i].Stage == PackedEffects.Stage[i], name + ": stage name " + i);
                for (int j = 0; j < expectedGroups[i].Effects.Count; j++)
                    expectedOrders.Add(IndexOfReference(source, expectedGroups[i].Effects[j]));
            }

            List<int> actualOrders = new List<int>();
            for (int stage = 0; stage < PackedEffects.StageCount; stage++)
            {
                int enumerated = 0;
                foreach (PackedEffectRef effect in packed.EffectsForStage(0, stage))
                {
                    actualOrders.Add(effect.Order);
                    enumerated++;
                }
                Check(enumerated == packed.CountStageEffects(0, stage), name + ": stage count API at stage " + stage);

                PackedEffectRef[] copied = new PackedEffectRef[source.Count + 1];
                int copyTotal = packed.CopyStageEffects(0, stage, copied);
                Check(copyTotal == enumerated, name + ": stage copy total at stage " + stage);
                for (int i = 0; i < enumerated; i++)
                    Check(copied[i].Order == actualOrders[actualOrders.Count - enumerated + i],
                        name + ": stage copy order at stage " + stage);
            }
            AssertSequence(expectedOrders, actualOrders, name + ": draw-order parity");

            PackedEffectRef[] drawOrder = new PackedEffectRef[source.Count + 1];
            int[] stageCounts = new int[PackedEffects.StageCount];
            int drawTotal = packed.CopyDrawOrder(0, drawOrder, stageCounts);
            Check(drawTotal == expectedOrders.Count, name + ": CopyDrawOrder total");
            for (int i = 0; i < expectedOrders.Count; i++)
                Check(drawOrder[i].Order == expectedOrders[i], name + ": CopyDrawOrder sequence");

            List<Effects.LayerEffect> expectedIgnored = Effects.IgnoredBackdropEffects(source);
            PackedEffectRef[] ignored = new PackedEffectRef[source.Count + 1];
            int ignoredTotal = packed.CopyIgnoredBackdropEffects(0, ignored);
            Check(ignoredTotal == expectedIgnored.Count, name + ": ignored backdrop count");
            Check(packed.CountIgnoredBackdropEffects(0) == expectedIgnored.Count, name + ": ignored backdrop count API");
            for (int i = 0; i < expectedIgnored.Count; i++)
                Check(ignored[i].Order == IndexOfReference(source, expectedIgnored[i]),
                    name + ": ignored backdrop parity at " + i);

            bool expectBackdrop = false;
            int expectedFirstBackdropOrder = -1;
            for (int i = 0; i < source.Count; i++)
            {
                if (!Effects.IsVisible(source[i])) continue;
                string type = Effects.NormalizeType(source[i].Type);
                if (type == Effects.Effect.BackgroundBlur || type == Effects.Effect.Glass)
                {
                    expectBackdrop = true;
                    expectedFirstBackdropOrder = i;
                    break;
                }
            }
            PackedEffectRef firstBackdrop;
            Check(packed.TryGetFirstBackdrop(0, out firstBackdrop) == expectBackdrop, name + ": first-backdrop presence");
            if (expectBackdrop)
                Check(firstBackdrop.Order == expectedFirstBackdropOrder, name + ": first-backdrop parity");

            cases++;
        }

        private static PackedEffectSet PackEffects(IList<Effects.LayerEffect> source, int node)
        {
            PackedEffectSetBuilder builder = new PackedEffectSetBuilder();
            for (int i = 0; i < source.Count; i++)
            {
                Effects.LayerEffect effect = source[i];
                string type = Effects.NormalizeType(effect.Type);
                if (type == Effects.Effect.InnerShadow)
                {
                    InnerShadowData data = InnerShadowData.CreateDefault();
                    data.Enabled = effect.IsEnabled;
                    data.ColorAlpha = effect.ColorAlpha;
                    data.BlurRadius = effect.BlurRadius;
                    data.BlurOffsetX = effect.BlurOffsetX;
                    data.BlurOffsetY = effect.BlurOffsetY;
                    data.Spread = effect.Spread;
                    data.BlendMode = effect.BlendMode;
                    builder.AddInnerShadow(node, i, data);
                }
                else if (type == Effects.Effect.DropShadow)
                {
                    DropShadowData data = DropShadowData.CreateDefault();
                    data.Enabled = effect.IsEnabled;
                    data.ColorAlpha = effect.ColorAlpha;
                    data.BlurRadius = effect.BlurRadius;
                    data.BlurOffsetX = effect.BlurOffsetX;
                    data.BlurOffsetY = effect.BlurOffsetY;
                    data.Spread = effect.Spread;
                    data.BlendMode = effect.BlendMode;
                    data.ShowShadowBehindNode = effect.ShowShadowBehindNode;
                    builder.AddDropShadow(node, i, data);
                }
                else if (type == Effects.Effect.BackgroundBlur || type == Effects.Effect.LayerBlur)
                {
                    BlurData data = BlurData.CreateDefault();
                    data.Enabled = effect.IsEnabled;
                    data.BlurRadius = effect.BlurRadius;
                    data.BlurStartRadius = effect.BlurStartRadius;
                    data.BlurOffsetX = effect.BlurOffsetX;
                    data.BlurOffsetY = effect.BlurOffsetY;
                    data.BlurOpType = effect.BlurOpType;
                    if (type == Effects.Effect.BackgroundBlur) builder.AddBackgroundBlur(node, i, data);
                    else builder.AddLayerBlur(node, i, data);
                }
                else if (type == Effects.Effect.Texture)
                {
                    TextureData data = TextureData.CreateDefault();
                    data.Enabled = effect.IsEnabled;
                    data.BlurRadius = effect.BlurRadius;
                    data.ClipToShape = effect.ClipToShape;
                    data.Seed = effect.Seed;
                    data.NoiseSizeX = effect.NoiseSizeX;
                    builder.AddTexture(node, i, data);
                }
                else if (type == Effects.Effect.Noise)
                {
                    NoiseData data = NoiseData.CreateDefault();
                    data.Enabled = effect.IsEnabled;
                    data.BlendMode = effect.BlendMode;
                    data.Density = effect.Density;
                    data.NoiseSizeX = effect.NoiseSizeX;
                    data.NoiseType = effect.NoiseType;
                    data.SecondaryColorAlpha = effect.SecondaryColorAlpha;
                    data.Seed = effect.Seed;
                    builder.AddNoise(node, i, data);
                }
                else if (type == Effects.Effect.Glass)
                {
                    GlassData data = GlassData.CreateDefault();
                    data.Enabled = effect.IsEnabled;
                    data.BlurRadius = effect.BlurRadius;
                    data.SecondaryColorAlpha = effect.SecondaryColorAlpha;
                    data.Splay = effect.Splay;
                    data.RefractionIntensity = effect.RefractionIntensity;
                    data.RefractionDistance = effect.RefractionDistance;
                    data.SpecularIntensity = effect.SpecularIntensity;
                    data.SpecularAngle = effect.SpecularAngle;
                    data.BevelSize = effect.BevelSize;
                    data.ChromaticAberration = effect.ChromaticAberration;
                    builder.AddGlass(node, i, data);
                }
                else
                {
                    UnknownEffectData data = UnknownEffectData.CreateDefault(effect.Type);
                    data.Enabled = effect.IsEnabled;
                    builder.AddUnknown(node, i, data);
                }
            }
            return builder.Build();
        }

        private static bool IdentityEquals(SortedDictionary<string, object> expected, SortedDictionary<string, object> actual)
        {
            if (expected.Count != actual.Count) return false;
            foreach (KeyValuePair<string, object> pair in expected)
            {
                object value;
                if (!actual.TryGetValue(pair.Key, out value)) return false;
                if (!object.Equals(pair.Value, value)) return false;
            }
            return true;
        }

        private static int IndexOfReference(IList<Effects.LayerEffect> source, Effects.LayerEffect needle)
        {
            for (int i = 0; i < source.Count; i++)
                if (object.ReferenceEquals(source[i], needle)) return i;
            throw new InvalidOperationException("effect reference is not in the source list");
        }

        private static void AssertSequence(IList<int> expected, IList<int> actual, string message)
        {
            Check(actual.Count == expected.Count, message + ": count expected " + expected.Count + " actual " + actual.Count);
            for (int i = 0; i < expected.Count; i++)
                Check(actual[i] == expected[i], message + ": index " + i + " expected " + expected[i] + " actual " + actual[i]);
        }

        private static void Check(bool condition, string message)
        {
            assertions++;
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
