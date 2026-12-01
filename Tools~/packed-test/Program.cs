using System;
using System.Collections.Generic;
using LiveGraph;

namespace LiveGraphPackedTest
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run("LGV1 scalar roundtrips", TestScalarRoundtrips);
            Run("LGV1 unicode and nested roundtrips", TestNestedRoundtrips);
            Run("LGV1 exact simple encodings", TestExactSimpleEncodings);
            Run("LGV1 canonical key-order determinism", TestCanonicalDeterminism);
            Run("LGV1 invalid construction rejection", TestInvalidConstruction);
            Run("LGV1 malformed input rejection", TestMalformedInputs);
            Run("LGV1 recursion depth rejection", TestRecursionDepth);
            Run("LGPK container roundtrip and canonical ordering", TestContainerRoundtrip);
            Run("LGPK malformed input rejection", TestMalformedContainers);
            Run("PackedGraph exposes compiler requirements", TestPackedGraphRequires);
            Run("PackedGraph reads effect-values profile", TestPackedGraphEffectValuesProfile);

            Console.WriteLine("packed-test: " + _passed + " passed, " + _failed + " failed");
            return _failed == 0 ? 0 : 1;
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine("PASS " + name);
            }
            catch (Exception exception)
            {
                _failed++;
                Console.WriteLine("FAIL " + name + ": " + exception.Message);
                Console.WriteLine(exception);
            }
        }

        private static void TestScalarRoundtrips()
        {
            RoundTrip(PackValue.Null);
            RoundTrip(PackValue.False);
            RoundTrip(PackValue.True);
            RoundTrip(PackValue.FromBool(false));
            RoundTrip(PackValue.FromBool(true));

            int[] integers = new int[] { 0, 1, -1, 63, 64, -64, -65, 127, 128, -128, 123456789, -123456789, int.MaxValue, int.MinValue };
            for (int i = 0; i < integers.Length; i++)
                RoundTrip(PackValue.FromInt(integers[i]));

            double[] doubles = new double[] { 0.0, -0.0, 0.5, -0.5, 1.5, -123.25, Math.PI, double.Epsilon, double.MaxValue, double.MinValue };
            for (int i = 0; i < doubles.Length; i++)
                RoundTrip(PackValue.FromDouble(doubles[i]));

            RoundTrip(PackValue.FromString(""));
            RoundTrip(PackValue.FromString("ascii"));
        }

        private static void TestNestedRoundtrips()
        {
            RoundTrip(PackValue.FromString("héllo 世界 😀 — unicode"));

            PackValue nested = PackValue.Object(
                PackValue.Pair("z-last", PackValue.Array(
                    PackValue.Null,
                    PackValue.FromInt(-2147483648),
                    PackValue.FromDouble(Math.PI),
                    PackValue.FromString("héllo 世界 😀"))),
                PackValue.Pair("a-first", PackValue.Object(
                    PackValue.Pair("inner-b", PackValue.False),
                    PackValue.Pair("inner-a", PackValue.True))),
                PackValue.Pair("empty-array", PackValue.Array()),
                PackValue.Pair("empty-object", PackValue.Object()),
                PackValue.Pair("unicode-key-世", PackValue.FromString("key lookup")));
            RoundTrip(nested);

            byte[] encoded = PackCodec.Encode(nested);
            PackValue decoded = PackCodec.Decode(encoded);
            AssertEqual("key lookup", decoded.Get("unicode-key-世").AsString(), "object Get unicode key");
            AssertEqual((int)0, decoded.Get("empty-array").AsArray().Count, "empty array count");
            AssertEqual((int)-2147483648, decoded.Get("z-last").AsArray()[1].AsInt(), "nested integer access");
        }

        private static void TestExactSimpleEncodings()
        {
            AssertEqual("4c475631000700", Hex(PackCodec.Encode(PackValue.FromInt(0))), "integer zero exact encoding");
            AssertEqual("4c475631000701", Hex(PackCodec.Encode(PackValue.FromInt(-1))), "integer minus-one zigzag exact encoding");
            AssertEqual("4c4756310007feffffff0f", Hex(PackCodec.Encode(PackValue.FromInt(int.MaxValue))), "int32-max zigzag exact encoding");
            AssertEqual("4c4756310007ffffffff0f", Hex(PackCodec.Encode(PackValue.FromInt(int.MinValue))), "int32-min zigzag exact encoding");
            AssertEqual("4c4756310003000000000000f83f", Hex(PackCodec.Encode(PackValue.FromDouble(1.5))), "float64 little-endian exact encoding");
            AssertEqual("4c4756310101610601000702", Hex(PackCodec.Encode(PackValue.Object(PackValue.Pair("a", PackValue.FromInt(1))))), "one-pair object exact encoding");
            AssertEqual("4c47563102016101620602000700010700", Hex(PackCodec.Encode(PackValue.Object(
                PackValue.Pair("b", PackValue.FromInt(0)),
                PackValue.Pair("a", PackValue.FromInt(0))))), "ordinal key order exact encoding");
            AssertEqual("4c47563102016101620602000401010400", Hex(PackCodec.Encode(PackValue.Object(
                PackValue.Pair("b", PackValue.FromString("a")),
                PackValue.Pair("a", PackValue.FromString("b"))))), "key-before-value string-table order exact encoding");
        }

        private static void TestCanonicalDeterminism()
        {
            PackValue first = PackValue.Object(
                PackValue.Pair("z", PackValue.Object(
                    PackValue.Pair("z2", PackValue.FromString("shared")),
                    PackValue.Pair("a2", PackValue.FromString("nested")))),
                PackValue.Pair("a", PackValue.FromString("shared")),
                PackValue.Pair("m", PackValue.Array(PackValue.FromString("x"), PackValue.FromString("x"))));

            PackValue second = PackValue.Object(
                PackValue.Pair("m", PackValue.Array(PackValue.FromString("x"), PackValue.FromString("x"))),
                PackValue.Pair("a", PackValue.FromString("shared")),
                PackValue.Pair("z", PackValue.Object(
                    PackValue.Pair("a2", PackValue.FromString("nested")),
                    PackValue.Pair("z2", PackValue.FromString("shared")))));

            byte[] firstBytes = PackCodec.Encode(first);
            byte[] secondBytes = PackCodec.Encode(second);
            AssertBytesEqual(firstBytes, secondBytes, "equivalent objects with different insertion order");

            PackValue decoded = PackCodec.Decode(firstBytes);
            AssertBytesEqual(firstBytes, PackCodec.Encode(decoded), "decode/encode byte stability");
        }

        private static void TestInvalidConstruction()
        {
            ExpectThrows<ArgumentException>(delegate { PackValue.FromDouble(double.NaN); }, "NaN construction");
            ExpectThrows<ArgumentException>(delegate { PackValue.FromDouble(double.PositiveInfinity); }, "infinity construction");
            ExpectThrows<ArgumentException>(delegate { PackValue.Array(PackValue.Null, null); }, "null array element");
            ExpectThrows<ArgumentException>(delegate
            {
                PackValue.Object(
                    PackValue.Pair("same", PackValue.Null),
                    PackValue.Pair("same", PackValue.True));
            }, "duplicate construction key");
            ExpectThrows<ArgumentException>(delegate { PackValue.FromString("bad\uD800surrogate"); }, "unpaired surrogate");

            PackValue cycle = PackValue.Array();
            List<PackValue> mutableBackingStore = (List<PackValue>)cycle.AsArray();
            mutableBackingStore.Add(cycle);
            ExpectThrows<PackFormatException>(delegate { PackCodec.Encode(cycle); }, "cyclic graph");
        }

        private static void TestMalformedInputs()
        {
            byte[] valid = PackCodec.Encode(PackValue.Object(
                PackValue.Pair("a", PackValue.Array(PackValue.FromString("text"), PackValue.FromDouble(2.5)))));

            byte[] badMagic = Copy(valid);
            badMagic[0] = (byte)'X';
            ExpectPackReject(badMagic, "bad magic");

            ExpectPackReject(SubArray(valid, 0, valid.Length - 1), "truncated payload");
            ExpectPackReject(Concat(valid, new byte[] { 0 }), "trailing byte");
            ExpectPackReject(Lgv(0, 4, 0), "bad string table index");
            ExpectPackReject(Lgv(1, 1, (byte)'a', 6, 2, 0, 0, 0, 0), "duplicate object keys");
            ExpectPackReject(Lgv(2, 1, (byte)'a', 1, (byte)'a', 6, 2, 0, 0, 1, 0), "duplicate object keys through distinct table entries");
            ExpectPackReject(Lgv(0x80, 0x00, 0), "non-minimal string-count varint");
            ExpectPackReject(Lgv(0x80), "truncated string-count varint");
            ExpectPackReject(Lgv(0, 99), "unknown value tag");
            ExpectPackReject(Lgv(1, 1, 0xff, 4, 0), "invalid UTF-8");
            ExpectPackReject(Lgv(0, 3, 0, 0, 0, 0, 0, 0, 0xf8, 0x7f), "NaN double on wire");
            ExpectPackReject(Lgv(0, 3, 0, 0, 0, 0, 0, 0, 0xf0, 0x7f), "infinite double on wire");

            byte[] largeInteger = Lgv(0, 7);
            largeInteger = Concat(largeInteger, Uvarint(4294967296UL));
            ExpectPackReject(largeInteger, "integer outside int32 range");

            byte[] tooLongVarint = Lgv(0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 0x01);
            ExpectPackReject(tooLongVarint, "overlong varint");
        }

        private static void TestRecursionDepth()
        {
            List<byte> deepWire = new List<byte>();
            deepWire.Add((byte)'L');
            deepWire.Add((byte)'G');
            deepWire.Add((byte)'V');
            deepWire.Add((byte)'1');
            deepWire.Add(0);
            for (int i = 0; i < PackCodec.MaxDepth + 2; i++)
            {
                deepWire.Add(5);
                deepWire.Add(1);
            }
            deepWire.Add(0);
            ExpectPackReject(deepWire.ToArray(), "deep wire value");

            PackValue deepValue = PackValue.Null;
            for (int i = 0; i < PackCodec.MaxDepth + 2; i++)
                deepValue = PackValue.Array(deepValue);
            PackValue captured = deepValue;
            ExpectThrows<PackFormatException>(delegate { PackCodec.Encode(captured); }, "deep graph encoding");
        }

        private static void TestContainerRoundtrip()
        {
            byte[] hotPayload = PackCodec.Encode(PackValue.Object(PackValue.Pair("kind", PackValue.FromString("hot"))));
            byte[] extraPayload = PackCodec.Encode(PackValue.Object(PackValue.Pair("kind", PackValue.FromString("extra"))));

            PackContainer container = new PackContainer(new PackContainerSection[]
            {
                new PackContainerSection("XTRA", extraPayload),
                new PackContainerSection("HOTB", hotPayload)
            });
            byte[] encoded = container.Encode();

            byte[] smallHot = new byte[] { 1, 2, 3 };
            byte[] smallExtra = new byte[] { 4, 5 };
            AssertEqual(
                "4c47504b010200484f54420300000001020358545241020000000405",
                Hex(PackContainer.Encode(new PackContainerSection[]
                {
                    new PackContainerSection("XTRA", smallExtra),
                    new PackContainerSection("HOTB", smallHot)
                })),
                "LGPK exact canonical encoding");

            AssertEqual((byte)'H', encoded[7], "canonical first section id byte 0");
            AssertEqual((byte)'O', encoded[8], "canonical first section id byte 1");
            AssertEqual((byte)'T', encoded[9], "canonical first section id byte 2");
            AssertEqual((byte)'B', encoded[10], "canonical first section id byte 3");

            PackContainer read = PackContainer.Read(encoded);
            AssertEqual(2, read.Count, "container section count");
            AssertEqual("HOTB", read.Sections[0].Id, "HOTB must be first");
            AssertEqual("XTRA", read.Sections[1].Id, "XTRA must be second");
            AssertBytesEqual(hotPayload, read.Sections[0].Payload, "HOTB payload roundtrip");
            AssertBytesEqual(extraPayload, read.Sections[1].Payload, "XTRA payload roundtrip");

            PackContainer tried;
            Assert(PackContainer.TryRead(encoded, out tried), "TryRead valid container");
            AssertBytesEqual(encoded, tried.Encode(), "container encode byte stability");

            PackContainer empty = PackContainer.Read(PackContainer.Encode(new PackContainerSection[0]));
            AssertEqual(0, empty.Count, "empty container roundtrip");
        }

        private static void TestMalformedContainers()
        {
            byte[] hot = new byte[] { 1, 2, 3 };
            byte[] extra = new byte[] { 4, 5 };
            byte[] valid = PackContainer.Encode(new PackContainerSection[]
            {
                new PackContainerSection("HOTB", hot),
                new PackContainerSection("XTRA", extra)
            });

            byte[] badMagic = Copy(valid);
            badMagic[1] = (byte)'X';
            ExpectContainerReject(badMagic, "bad container magic");

            byte[] badVersion = Copy(valid);
            badVersion[4] = 2;
            ExpectContainerReject(badVersion, "bad container version");

            ExpectContainerReject(RawContainer(1, 2, new string[] { "XTRA", "HOTB" }, new byte[][] { extra, hot }), "reverse section order");
            ExpectContainerReject(RawContainer(1, 2, new string[] { "HOTB", "HOTB" }, new byte[][] { hot, hot }), "duplicate sections");
            ExpectContainerReject(RawContainer(1, 2, new string[] { "HOTB" }, new byte[][] { hot }), "declared count too high");
            ExpectContainerReject(RawContainer(1, 1, new string[] { "HOTB", "XTRA" }, new byte[][] { hot, extra }), "declared count too low/trailing section");
            ExpectContainerReject(RawContainer(1, 1, new string[] { "H\u0080TB" }, new byte[][] { hot }), "non-ASCII section id");
            ExpectContainerReject(SubArray(valid, 0, valid.Length - 1), "truncated final payload");
            ExpectContainerReject(Concat(valid, new byte[] { 0 }), "container trailing byte");

            byte[] badLength = RawContainer(1, 1, new string[] { "HOTB" }, new byte[][] { new byte[] { 1 } });
            badLength[11] = 10;
            ExpectContainerReject(badLength, "section payload length beyond input");

            ExpectThrows<ArgumentException>(delegate
            {
                new PackContainer(new PackContainerSection[]
                {
                    new PackContainerSection("HOTB", hot),
                    new PackContainerSection("HOTB", hot)
                });
            }, "duplicate section construction");
        }

        private static void TestPackedGraphRequires()
        {
            PackValue emptyRefs = PackValue.Object(
                PackValue.Pair("node", PackValue.Array()),
                PackValue.Pair("kind", PackValue.Array()),
                PackValue.Pair("data", PackValue.Array()),
                PackValue.Pair("order", PackValue.Array()));
            PackValue effects = PackValue.Object(
                PackValue.Pair("refs", emptyRefs),
                PackValue.Pair("dropShadows", PackValue.Object()),
                PackValue.Pair("innerShadows", PackValue.Object()),
                PackValue.Pair("blurs", PackValue.Object()),
                PackValue.Pair("textures", PackValue.Object()),
                PackValue.Pair("noises", PackValue.Object()),
                PackValue.Pair("glasses", PackValue.Object()),
                PackValue.Pair("unknownEffects", PackValue.Object()));
            PackValue nodes = PackValue.Object(
                PackValue.Pair("id", PackValue.Array(PackValue.FromString("root"))),
                PackValue.Pair("type", PackValue.Array(PackValue.FromString("FRAME"))),
                PackValue.Pair("parent", PackValue.Array(PackValue.FromInt(-1))),
                PackValue.Pair("childOffset", PackValue.Array(PackValue.FromInt(0))),
                PackValue.Pair("childCount", PackValue.Array(PackValue.FromInt(0))),
                PackValue.Pair("visible", PackValue.Array(PackValue.True)),
                PackValue.Pair("opacity", PackValue.Array(PackValue.FromDouble(1))),
                PackValue.Pair("effectOffset", PackValue.Array(PackValue.FromInt(0))),
                PackValue.Pair("effectCount", PackValue.Array(PackValue.FromInt(0))));
            PackValue hot = PackValue.Object(
                PackValue.Pair("format", PackValue.FromString(PackedGraph.HotFormat)),
                PackValue.Pair("nodes", nodes),
                PackValue.Pair("effects", effects),
                PackValue.Pair("target", PackValue.FromInt(0)),
                PackValue.Pair("requires", PackValue.Array(PackValue.FromString("backdrop"), PackValue.FromString("font-glyphs"))));

            PackedGraph graph = PackedGraph.FromHotPayload(PackCodec.Encode(hot));
            AssertEqual(2, graph.Requires.Count, "requires count");
            AssertEqual("backdrop", graph.Requires[0], "first requirement");
            AssertEqual("font-glyphs", graph.Requires[1], "second requirement");
            AssertEqual(0, graph.Target, "target index");
            AssertEqual(0, graph.Effects.Count, "empty effect set count");
        }

        private static void TestPackedGraphEffectValuesProfile()
        {
            PackValue emptyRefs = PackValue.Object(
                PackValue.Pair("node", PackValue.Array()),
                PackValue.Pair("kind", PackValue.Array()),
                PackValue.Pair("data", PackValue.Array()),
                PackValue.Pair("order", PackValue.Array()));
            PackValue effects = PackValue.Object(
                PackValue.Pair("refs", emptyRefs),
                PackValue.Pair("dropShadows", PackValue.Object()),
                PackValue.Pair("innerShadows", PackValue.Object()),
                PackValue.Pair("blurs", PackValue.Object()),
                PackValue.Pair("textures", PackValue.Object()),
                PackValue.Pair("noises", PackValue.Object()),
                PackValue.Pair("glasses", PackValue.Object()),
                PackValue.Pair("unknownEffects", PackValue.Object()));
            PackValue nodes = PackValue.Object(
                PackValue.Pair("count", PackValue.FromInt(1)),
                PackValue.Pair("id", PackValue.Array(PackValue.FromString("target"))),
                PackValue.Pair("type", PackValue.Array(PackValue.FromString("RECTANGLE"))),
                PackValue.Pair("parent", PackValue.Array(PackValue.FromInt(-1))));
            PackValue hot = PackValue.Object(
                PackValue.Pair("format", PackValue.FromString(PackedGraph.HotFormat)),
                PackValue.Pair("profile", PackValue.FromString("effect-values")),
                PackValue.Pair("nodes", nodes),
                PackValue.Pair("effects", effects),
                PackValue.Pair("target", PackValue.FromInt(0)),
                PackValue.Pair("requires", PackValue.Array()));

            PackedGraph graph = PackedGraph.FromHotPayload(PackCodec.Encode(hot));
            AssertEqual("effect-values", graph.Profile, "profile");
            AssertEqual(0, graph.Target, "target");
            int index;
            Assert(graph.TryFindNode("target", out index) && index == 0, "target lookup");
            AssertEqual(0, graph.Effects.Count, "empty effects");
        }

        private static void RoundTrip(PackValue value)
        {
            byte[] encoded = PackCodec.Encode(value);
            PackValue decoded;
            Assert(PackCodec.TryDecode(encoded, out decoded), "TryDecode should accept encoded value");
            AssertValueEqual(value, decoded, "$");
            AssertBytesEqual(encoded, PackCodec.Encode(decoded), "canonical re-encode");
        }

        private static void AssertValueEqual(PackValue expected, PackValue actual, string path)
        {
            AssertEqual(expected.Kind, actual.Kind, path + " kind");
            switch (expected.Kind)
            {
                case PackValueKind.Null:
                case PackValueKind.False:
                case PackValueKind.True:
                    break;
                case PackValueKind.Integer:
                    AssertEqual(expected.AsInt(), actual.AsInt(), path + " integer");
                    break;
                case PackValueKind.Double:
                    AssertEqual(Hex(BitConverter.GetBytes(expected.AsDouble())), Hex(BitConverter.GetBytes(actual.AsDouble())), path + " double bits");
                    break;
                case PackValueKind.String:
                    AssertEqual(expected.AsString(), actual.AsString(), path + " string");
                    break;
                case PackValueKind.Array:
                    AssertEqual(expected.AsArray().Count, actual.AsArray().Count, path + " array count");
                    for (int i = 0; i < expected.AsArray().Count; i++)
                        AssertValueEqual(expected.AsArray()[i], actual.AsArray()[i], path + "[" + i + "]");
                    break;
                case PackValueKind.Object:
                    AssertEqual(expected.AsObject().Count, actual.AsObject().Count, path + " object count");
                    for (int i = 0; i < expected.AsObject().Count; i++)
                    {
                        string key = expected.AsObject()[i].Key;
                        PackValue actualChild = actual.Get(key);
                        Assert(actualChild != null, path + " missing object key " + key);
                        AssertValueEqual(expected.AsObject()[i].Value, actualChild, path + "." + key);
                    }
                    break;
                default:
                    throw new Exception("unexpected kind");
            }
        }

        private static void ExpectPackReject(byte[] bytes, string description)
        {
            PackValue value;
            Assert(!PackCodec.TryDecode(bytes, out value), description + " should be rejected by TryDecode");
            ExpectThrows<PackFormatException>(delegate { PackCodec.Decode(bytes); }, description);
        }

        private static void ExpectContainerReject(byte[] bytes, string description)
        {
            PackContainer container;
            Assert(!PackContainer.TryRead(bytes, out container), description + " should be rejected by TryRead");
            ExpectThrows<PackContainerException>(delegate { PackContainer.Read(bytes); }, description);
        }

        private static void ExpectThrows<T>(Action action, string description) where T : Exception
        {
            try
            {
                action();
            }
            catch (T)
            {
                return;
            }
            catch (Exception exception)
            {
                throw new Exception(description + ": expected " + typeof(T).Name + ", got " + exception.GetType().Name, exception);
            }
            throw new Exception(description + ": expected " + typeof(T).Name);
        }

        private static byte[] Lgv(params byte[] tail)
        {
            byte[] result = new byte[tail.Length + 4];
            result[0] = (byte)'L';
            result[1] = (byte)'G';
            result[2] = (byte)'V';
            result[3] = (byte)'1';
            Buffer.BlockCopy(tail, 0, result, 4, tail.Length);
            return result;
        }

        private static byte[] Uvarint(ulong value)
        {
            List<byte> bytes = new List<byte>();
            while (value >= 0x80UL)
            {
                bytes.Add((byte)((value & 0x7fUL) | 0x80UL));
                value >>= 7;
            }
            bytes.Add((byte)value);
            return bytes.ToArray();
        }

        private static byte[] RawContainer(int version, int declaredCount, string[] ids, byte[][] payloads)
        {
            if (ids.Length != payloads.Length)
                throw new ArgumentException("ids/payloads length mismatch");
            List<byte> bytes = new List<byte>();
            bytes.Add((byte)'L');
            bytes.Add((byte)'G');
            bytes.Add((byte)'P');
            bytes.Add((byte)'K');
            bytes.Add((byte)version);
            bytes.Add((byte)(declaredCount & 0xff));
            bytes.Add((byte)((declaredCount >> 8) & 0xff));
            for (int i = 0; i < ids.Length; i++)
            {
                for (int c = 0; c < 4; c++)
                    bytes.Add((byte)ids[i][c]);
                uint length = (uint)payloads[i].Length;
                bytes.Add((byte)(length & 0xff));
                bytes.Add((byte)((length >> 8) & 0xff));
                bytes.Add((byte)((length >> 16) & 0xff));
                bytes.Add((byte)((length >> 24) & 0xff));
                bytes.AddRange(payloads[i]);
            }
            return bytes.ToArray();
        }

        private static byte[] Copy(byte[] input)
        {
            byte[] result = new byte[input.Length];
            Buffer.BlockCopy(input, 0, result, 0, input.Length);
            return result;
        }

        private static byte[] SubArray(byte[] input, int offset, int count)
        {
            byte[] result = new byte[count];
            Buffer.BlockCopy(input, offset, result, 0, count);
            return result;
        }

        private static byte[] Concat(byte[] first, byte[] second)
        {
            byte[] result = new byte[first.Length + second.Length];
            Buffer.BlockCopy(first, 0, result, 0, first.Length);
            Buffer.BlockCopy(second, 0, result, first.Length, second.Length);
            return result;
        }

        private static string Hex(byte[] bytes)
        {
            char[] chars = new char[bytes.Length * 2];
            const string digits = "0123456789abcdef";
            for (int i = 0; i < bytes.Length; i++)
            {
                chars[i * 2] = digits[bytes[i] >> 4];
                chars[i * 2 + 1] = digits[bytes[i] & 0xf];
            }
            return new string(chars);
        }

        private static void AssertBytesEqual(byte[] expected, byte[] actual, string description)
        {
            AssertEqual(expected.Length, actual.Length, description + " byte length");
            for (int i = 0; i < expected.Length; i++)
            {
                if (expected[i] != actual[i])
                    throw new Exception(description + ": first byte mismatch at " + i + ": expected " + expected[i] + ", got " + actual[i]);
            }
        }

        private static void AssertEqual<T>(T expected, T actual, string description)
        {
            if (!object.Equals(expected, actual))
                throw new Exception(description + ": expected " + expected + ", got " + actual);
        }

        private static void Assert(bool condition, string description)
        {
            if (!condition)
                throw new Exception(description);
        }
    }
}
