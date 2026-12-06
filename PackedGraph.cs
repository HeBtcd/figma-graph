using System;
using System.Collections.Generic;

namespace FigmaGraph
{
    public sealed class PackedGraph
    {
        public const string HotFormat = "figma-graph-hot/1";

        private readonly PackValue _hot;
        private readonly PackValue _nodes;
        private readonly PackValue _effects;
        private readonly Dictionary<string, int> _nodeById;
        private readonly string _profile;
        private PackedEffectSet _effectSet;
        private string[] _requires;

        private PackedGraph(PackValue hot)
        {
            _hot = hot ?? throw new ArgumentNullException("hot");
            if (hot.Get("format").AsString() != HotFormat)
                throw new PackFormatException("hot payload format is not " + HotFormat);
            _nodes = RequireObject(hot, "nodes");
            _effects = RequireObject(hot, "effects");
            PackValue profile = hot.Get("profile");
            _profile = profile != null && profile.Kind == PackValueKind.String ? profile.AsString() : "";
            ValidateNodeColumns();
            _nodeById = new Dictionary<string, int>(StringComparer.Ordinal);
            IReadOnlyList<string> ids = Strings(_nodes, "id");
            for (int i = 0; i < ids.Count; i++)
                if (!_nodeById.ContainsKey(ids[i])) _nodeById.Add(ids[i], i);
        }

        public static PackedGraph FromHotPayload(byte[] hotPayload)
        {
            return new PackedGraph(PackCodec.Decode(hotPayload));
        }

        public static PackedGraph FromContainer(byte[] containerBytes)
        {
            PackContainer container = PackContainer.Read(containerBytes);
            byte[] hot;
            if (!container.TryGetSection("HOTB", out hot))
                throw new PackContainerException("LGPK container has no HOTB section");
            return FromHotPayload(hot);
        }

        public int NodeCount { get { return Ints(_nodes, "parent").Count; } }
        public string Profile { get { return _profile; } }
        public int Target
        {
            get
            {
                PackValue value = _hot.Get("target");
                if (value == null || (value.Kind != PackValueKind.Integer && value.Kind != PackValueKind.Double))
                    throw new PackFormatException("hot payload has no numeric target index");
                int target = NumberAsInt(value);
                if (target < 0 || target >= NodeCount) throw new PackFormatException("hot target index is outside the node table");
                return target;
            }
        }
        public PackedEffectSet Effects
        {
            get
            {
                if (_effectSet == null) _effectSet = BuildEffectSet();
                return _effectSet;
            }
        }

        public IReadOnlyList<string> Requires
        {
            get
            {
                if (_requires != null) return _requires;
                PackValue value = _hot.Get("requires");
                if (value == null)
                {
                    _requires = new string[0];
                    return _requires;
                }
                if (value.Kind != PackValueKind.Array)
                    throw new PackFormatException("hot requires must be an array");
                IReadOnlyList<PackValue> items = value.AsArray();
                string[] result = new string[items.Count];
                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i].Kind != PackValueKind.String)
                        throw new PackFormatException("hot requires entries must be strings");
                    result[i] = items[i].AsString();
                }
                _requires = result;
                return _requires;
            }
        }

        public bool TryFindNode(string id, out int index)
        {
            if (id == null) throw new ArgumentNullException("id");
            return _nodeById.TryGetValue(id, out index);
        }

        public string NodeId(int node) { return Strings(_nodes, "id")[node]; }
        public string NodeType(int node) { return Strings(_nodes, "type")[node]; }
        public int Parent(int node) { return Ints(_nodes, "parent")[node]; }
        public int ChildOffset(int node) { return Ints(_nodes, "childOffset")[node]; }
        public int ChildCount(int node) { return Ints(_nodes, "childCount")[node]; }
        public int ChildAt(int node, int childOrder)
        {
            if (childOrder < 0 || childOrder >= ChildCount(node)) throw new ArgumentOutOfRangeException("childOrder");
            return Ints(_nodes, "childIndices")[ChildOffset(node) + childOrder];
        }
        public bool Visible(int node) { return Bools(_nodes, "visible")[node]; }
        public bool ClipsContent(int node) { return Bools(_nodes, "clipsContent")[node]; }
        public string MaskType(int node) { return Strings(_nodes, "maskType")[node]; }
        public string BlendMode(int node) { return Strings(_nodes, "blendMode")[node]; }
        public double Opacity(int node) { return Numbers(_nodes, "opacity")[node]; }
        public double SizeX(int node) { return Numbers(RequireObject(_nodes, "size"), "x")[node]; }
        public double SizeY(int node) { return Numbers(RequireObject(_nodes, "size"), "y")[node]; }

        public double[] Transform(int node)
        {
            PackValue t = RequireObject(_nodes, "transform");
            return new[]
            {
                Numbers(t, "m00")[node], Numbers(t, "m01")[node], Numbers(t, "m02")[node],
                Numbers(t, "m10")[node], Numbers(t, "m11")[node], Numbers(t, "m12")[node],
            };
        }

        public int EffectCount(int node) { return Ints(_nodes, "effectCount")[node]; }

        private readonly Dictionary<PackValue, Dictionary<string, Array>> _columns = new Dictionary<PackValue, Dictionary<string, Array>>();

        private T[] Column<T>(PackValue owner, string key, Func<PackValue, string, IReadOnlyList<T>> decode)
        {
            lock (_columns)
            {
                Dictionary<string, Array> byKey;
                if (!_columns.TryGetValue(owner, out byKey)) _columns.Add(owner, byKey = new Dictionary<string, Array>(StringComparer.Ordinal));
                Array cached;
                if (byKey.TryGetValue(key, out cached)) return (T[])cached;
                T[] column = (T[])decode(owner, key);
                byKey.Add(key, column);
                return column;
            }
        }

        private IReadOnlyList<int> Ints(PackValue owner, string key) { return Column<int>(owner, key, IntColumn); }
        private IReadOnlyList<double> Numbers(PackValue owner, string key) { return Column<double>(owner, key, NumberColumn); }
        private IReadOnlyList<bool> Bools(PackValue owner, string key) { return Column<bool>(owner, key, BoolColumn); }
        private IReadOnlyList<string> Strings(PackValue owner, string key) { return Column<string>(owner, key, StringColumn); }

        public int CopyDropShadows(int node, DropShadowData[] destination)
        {
            return Effects.CopyDropShadows(node, destination);
        }

        public int CopyVisibleDropShadows(int node, DropShadowData[] destination)
        {
            return Effects.CopyVisibleDropShadows(node, destination);
        }

        private PackedEffectSet BuildEffectSet()
        {
            PackValue refs = RequireObject(_effects, "refs");
            IReadOnlyList<PackValue> nodes = ValueColumn(refs, "node");
            IReadOnlyList<PackValue> kinds = ValueColumn(refs, "kind");
            IReadOnlyList<PackValue> data = ValueColumn(refs, "data");
            IReadOnlyList<PackValue> orders = ValueColumn(refs, "order");
            int count = nodes.Count;
            if (kinds.Count != count || data.Count != count || orders.Count != count)
                throw new PackFormatException("effects.refs columns have different lengths");

            PackedEffectSet set = new PackedEffectSet();
            int[] outNodes = new int[count];
            int[] outKinds = new int[count];
            int[] outData = new int[count];
            int[] outOrders = new int[count];

            PackValue dropTable = RequireObject(_effects, "dropShadows");
            PackValue innerTable = RequireObject(_effects, "innerShadows");
            PackValue blurTable = RequireObject(_effects, "blurs");
            PackValue textureTable = RequireObject(_effects, "textures");
            PackValue noiseTable = RequireObject(_effects, "noises");
            PackValue glassTable = RequireObject(_effects, "glasses");
            PackValue unknownTable = RequireObject(_effects, "unknownEffects");

            int dropCount = ValueColumn(dropTable, "enabled").Count;
            DropShadowData[] drop = new DropShadowData[dropCount];
            for (int i = 0; i < dropCount; i++)
            {
                drop[i] = new DropShadowData
                {
                    Enabled = BoolAt(dropTable, "enabled", i),
                    ColorR = NumAt(dropTable, "colorR", i),
                    ColorG = NumAt(dropTable, "colorG", i),
                    ColorB = NumAt(dropTable, "colorB", i),
                    ColorAlpha = NumAt(dropTable, "colorA", i),
                    BlurRadius = NumAt(dropTable, "radius", i),
                    BlurOffsetX = NumAt(dropTable, "offsetX", i),
                    BlurOffsetY = NumAt(dropTable, "offsetY", i),
                    Spread = NumAt(dropTable, "spread", i),
                    BlendMode = StringAt(dropTable, "blendMode", i),
                    ShowShadowBehindNode = BoolAt(dropTable, "showShadowBehindNode", i),
                };
            }

            int innerCount = ValueColumn(innerTable, "enabled").Count;
            InnerShadowData[] inner = new InnerShadowData[innerCount];
            for (int i = 0; i < innerCount; i++)
            {
                inner[i] = new InnerShadowData
                {
                    Enabled = BoolAt(innerTable, "enabled", i),
                    ColorR = NumAt(innerTable, "colorR", i),
                    ColorG = NumAt(innerTable, "colorG", i),
                    ColorB = NumAt(innerTable, "colorB", i),
                    ColorAlpha = NumAt(innerTable, "colorA", i),
                    BlurRadius = NumAt(innerTable, "radius", i),
                    BlurOffsetX = NumAt(innerTable, "offsetX", i),
                    BlurOffsetY = NumAt(innerTable, "offsetY", i),
                    Spread = NumAt(innerTable, "spread", i),
                    BlendMode = StringAt(innerTable, "blendMode", i),
                };
            }

            int blurCount = ValueColumn(blurTable, "enabled").Count;
            BlurData[] blurs = new BlurData[blurCount];
            for (int i = 0; i < blurCount; i++)
            {
                blurs[i] = new BlurData
                {
                    Enabled = BoolAt(blurTable, "enabled", i),
                    BlurRadius = NumAt(blurTable, "radius", i),
                    BlurStartRadius = NumAt(blurTable, "startRadius", i),
                    BlurOffsetX = NumAt(blurTable, "offsetX", i),
                    BlurOffsetY = NumAt(blurTable, "offsetY", i),
                    BlurOpType = StringAt(blurTable, "blurType", i),
                };
            }

            int textureCount = ValueColumn(textureTable, "enabled").Count;
            TextureData[] textures = new TextureData[textureCount];
            for (int i = 0; i < textureCount; i++)
            {
                textures[i] = new TextureData
                {
                    Enabled = BoolAt(textureTable, "enabled", i),
                    BlurRadius = NumAt(textureTable, "radius", i),
                    ClipToShape = BoolAt(textureTable, "clipToShape", i),
                    Seed = NumberAsInt(ColumnAt(textureTable, "seed", i)),
                    NoiseSizeX = NumAt(textureTable, "noiseSizeX", i),
                };
            }

            int noiseCount = ValueColumn(noiseTable, "enabled").Count;
            NoiseData[] noises = new NoiseData[noiseCount];
            for (int i = 0; i < noiseCount; i++)
            {
                noises[i] = new NoiseData
                {
                    Enabled = BoolAt(noiseTable, "enabled", i),
                    BlendMode = StringAt(noiseTable, "blendMode", i),
                    Density = NumAt(noiseTable, "density", i),
                    NoiseSizeX = NumAt(noiseTable, "noiseSizeX", i),
                    NoiseType = StringAt(noiseTable, "noiseType", i),
                    SecondaryColorAlpha = NumAt(noiseTable, "secondaryColorAlpha", i),
                    Seed = NumberAsInt(ColumnAt(noiseTable, "seed", i)),
                };
            }

            int glassCount = ValueColumn(glassTable, "enabled").Count;
            GlassData[] glasses = new GlassData[glassCount];
            for (int i = 0; i < glassCount; i++)
            {
                glasses[i] = new GlassData
                {
                    Enabled = BoolAt(glassTable, "enabled", i),
                    BlurRadius = NumAt(glassTable, "radius", i),
                    SecondaryColorAlpha = NumAt(glassTable, "secondaryColorAlpha", i),
                    Splay = NumAt(glassTable, "splay", i),
                    RefractionIntensity = NumAt(glassTable, "refractionIntensity", i),
                    RefractionDistance = NumAt(glassTable, "refractionDistance", i),
                    SpecularIntensity = NumAt(glassTable, "specularIntensity", i),
                    SpecularAngle = NumAt(glassTable, "specularAngle", i),
                    BevelSize = NumAt(glassTable, "bevelSize", i),
                    ChromaticAberration = NumAt(glassTable, "chromaticAberration", i),
                };
            }

            int unknownCount = ValueColumn(unknownTable, "enabled").Count;
            UnknownEffectData[] unknown = new UnknownEffectData[unknownCount];
            for (int i = 0; i < unknownCount; i++)
            {
                unknown[i] = new UnknownEffectData
                {
                    Enabled = BoolAt(unknownTable, "enabled", i),
                    TypeName = StringAt(unknownTable, "type", i),
                };
            }

            for (int i = 0; i < count; i++)
            {
                int kind = NumberAsInt(kinds[i]);
                int sourceIndex = NumberAsInt(data[i]);
                int tableLength;
                switch (kind)
                {
                    case PackedEffects.Discriminant.DropShadow: tableLength = dropCount; break;
                    case PackedEffects.Discriminant.InnerShadow: tableLength = innerCount; break;
                    case PackedEffects.Discriminant.BackgroundBlur:
                    case PackedEffects.Discriminant.LayerBlur: tableLength = blurCount; break;
                    case PackedEffects.Discriminant.Texture: tableLength = textureCount; break;
                    case PackedEffects.Discriminant.Noise: tableLength = noiseCount; break;
                    case PackedEffects.Discriminant.Glass: tableLength = glassCount; break;
                    case PackedEffects.Discriminant.Unknown: tableLength = unknownCount; break;
                    default: throw new PackFormatException("unknown packed effect kind " + kind);
                }
                if (sourceIndex < 0 || sourceIndex >= tableLength)
                    throw new PackFormatException("effect ref data index out of range: " + sourceIndex);
                outNodes[i] = NumberAsInt(nodes[i]);
                outKinds[i] = kind;
                outData[i] = sourceIndex;
                outOrders[i] = NumberAsInt(orders[i]);
            }

            set.Nodes = outNodes;
            set.Kinds = outKinds;
            set.DataIndices = outData;
            set.Orders = outOrders;
            set.InnerShadows = inner;
            set.DropShadows = drop;
            set.Blurs = blurs;
            set.Textures = textures;
            set.Noises = noises;
            set.Glasses = glasses;
            set.UnknownEffects = unknown;
            string error;
            if (!set.Validate(out error)) throw new PackFormatException("invalid packed effect set: " + error);
            return set;
        }

        private void ValidateNodeColumns()
        {
            int count = Ints(_nodes, "parent").Count;
            string[] names = _profile == "effect-values"
                ? new[] { "id", "type", "parent" }
                : new[] { "id", "type", "childOffset", "childCount", "visible", "opacity", "effectOffset", "effectCount" };
            for (int i = 0; i < names.Length; i++)
                if (ValueColumn(_nodes, names[i]).Count != count)
                    throw new PackFormatException("nodes." + names[i] + " length does not match node count");
        }

        private static PackValue RequireObject(PackValue owner, string key)
        {
            PackValue value = owner.Get(key);
            if (value == null || value.Kind != PackValueKind.Object)
                throw new PackFormatException("missing object column table " + key);
            return value;
        }

        private static IReadOnlyList<PackValue> ValueColumn(PackValue owner, string key)
        {
            PackValue value = owner.Get(key);
            if (value == null || value.Kind != PackValueKind.Array)
                throw new PackFormatException("missing array column " + key);
            return value.AsArray();
        }

        private static int NumberAsInt(PackValue value)
        {
            if (value.Kind == PackValueKind.Integer) return value.AsInt();
            if (value.Kind == PackValueKind.Double)
            {
                double x = value.AsDouble();
                if (x == Math.Floor(x) && x >= int.MinValue && x <= int.MaxValue) return (int)x;
            }
            throw new PackFormatException("expected integer value");
        }

        private static IReadOnlyList<int> IntColumn(PackValue owner, string key)
        {
            IReadOnlyList<PackValue> values = ValueColumn(owner, key);
            int[] output = new int[values.Count];
            for (int i = 0; i < values.Count; i++) output[i] = NumberAsInt(values[i]);
            return output;
        }

        private static IReadOnlyList<double> NumberColumn(PackValue owner, string key)
        {
            IReadOnlyList<PackValue> values = ValueColumn(owner, key);
            double[] output = new double[values.Count];
            for (int i = 0; i < values.Count; i++) output[i] = Number(values[i]);
            return output;
        }

        private static IReadOnlyList<bool> BoolColumn(PackValue owner, string key)
        {
            IReadOnlyList<PackValue> values = ValueColumn(owner, key);
            bool[] output = new bool[values.Count];
            for (int i = 0; i < values.Count; i++) output[i] = values[i].AsBool();
            return output;
        }

        private static IReadOnlyList<string> StringColumn(PackValue owner, string key)
        {
            IReadOnlyList<PackValue> values = ValueColumn(owner, key);
            string[] output = new string[values.Count];
            for (int i = 0; i < values.Count; i++) output[i] = values[i].AsString();
            return output;
        }

        private static double Number(PackValue value)
        {
            if (value.Kind == PackValueKind.Integer) return value.AsInt();
            if (value.Kind == PackValueKind.Double) return value.AsDouble();
            throw new PackFormatException("expected numeric value");
        }

        private static PackValue ColumnAt(PackValue table, string name, int row)
        {
            IReadOnlyList<PackValue> column = ValueColumn(table, name);
            if (row < 0 || row >= column.Count) throw new PackFormatException("row out of range in column " + name);
            return column[row];
        }

        private static double NumAt(PackValue table, string name, int row) { return Number(ColumnAt(table, name, row)); }
        private static bool BoolAt(PackValue table, string name, int row) { return ColumnAt(table, name, row).AsBool(); }
        private static string StringAt(PackValue table, string name, int row) { return ColumnAt(table, name, row).AsString(); }
    }
}
