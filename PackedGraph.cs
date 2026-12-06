using System;
using System.Collections.Generic;

namespace FigmaGraph
{
    public static class PackedPaintSlot
    {
        public const int Fill = 0;
        public const int Stroke = 1;
    }

    public static class PackedPaintKind
    {
        public const int Solid = 0;
        public const int GradientLinear = 1;
        public const int GradientRadial = 2;
        public const int GradientAngular = 3;
        public const int GradientDiamond = 4;
        public const int Image = 5;
        public const int Unknown = 255;
    }

    public struct PackedPaintRef
    {
        public int RefIndex;
        public int Node;
        public int Slot;
        public int Kind;
        public int DataIndex;
        public int Order;

        public PackedPaintRef(int refIndex, int node, int slot, int kind, int dataIndex, int order)
        {
            RefIndex = refIndex;
            Node = node;
            Slot = slot;
            Kind = kind;
            DataIndex = dataIndex;
            Order = order;
        }
    }

    [Serializable]
    public struct SolidPaintData
    {
        public bool Visible;
        public double Opacity;
        public string BlendMode;
        public double ColorR;
        public double ColorG;
        public double ColorB;
        public double ColorA;
    }

    [Serializable]
    public struct ImagePaintData
    {
        public bool Visible;
        public double Opacity;
        public string BlendMode;
        public string Hash;
        public string ScaleMode;
        public double Rotation;
        public double ScalingFactor;
        public double Exposure;
        public double Contrast;
        public double Saturation;
        public double Temperature;
        public double Tint;
        public double Highlights;
        public double Shadows;
        public double TransformM00;
        public double TransformM01;
        public double TransformM02;
        public double TransformM10;
        public double TransformM11;
        public double TransformM12;
    }

    [Serializable]
    public struct GradientStopData
    {
        public double Position;
        public double ColorR;
        public double ColorG;
        public double ColorB;
        public double ColorA;
    }

    [Serializable]
    public struct GradientHandleData
    {
        public double X;
        public double Y;
    }

    [Serializable]
    public struct GradientPaintData
    {
        public int Type;
        public bool Visible;
        public double Opacity;
        public string BlendMode;
        public double TransformM00;
        public double TransformM01;
        public double TransformM02;
        public double TransformM10;
        public double TransformM11;
        public double TransformM12;
        public GradientStopData[] Stops;
        public GradientHandleData[] Handles;
    }

    [Serializable]
    public struct UnknownPaintData
    {
        public string Type;
        public bool Visible;
        public double Opacity;
        public string BlendMode;
    }

    public sealed class PackedPaintSet
    {
        public static readonly PackedPaintSet Empty = new PackedPaintSet();

        public PackedPaintRef[] Refs = new PackedPaintRef[0];
        public SolidPaintData[] Solids = new SolidPaintData[0];
        public ImagePaintData[] Images = new ImagePaintData[0];
        public GradientPaintData[] Gradients = new GradientPaintData[0];
        public UnknownPaintData[] UnknownPaints = new UnknownPaintData[0];

        public IReadOnlyList<PackedPaintRef> PaintsForNode(int node, int slot)
        {
            List<PackedPaintRef> result = new List<PackedPaintRef>();
            for (int i = 0; i < Refs.Length; i++)
            {
                if (Refs[i].Node == node && Refs[i].Slot == slot)
                    result.Add(Refs[i]);
            }
            return result;
        }

        public IReadOnlyList<PackedPaintRef> FillPaintsForNode(int node)
        {
            return PaintsForNode(node, PackedPaintSlot.Fill);
        }

        public IReadOnlyList<PackedPaintRef> StrokePaintsForNode(int node)
        {
            return PaintsForNode(node, PackedPaintSlot.Stroke);
        }

        public bool TryGetSolid(PackedPaintRef paint, out SolidPaintData data)
        {
            if (paint.Kind != PackedPaintKind.Solid || paint.DataIndex < 0 || paint.DataIndex >= Solids.Length)
            {
                data = default(SolidPaintData);
                return false;
            }
            data = Solids[paint.DataIndex];
            return true;
        }

        public bool TryGetImage(PackedPaintRef paint, out ImagePaintData data)
        {
            if (paint.Kind != PackedPaintKind.Image || paint.DataIndex < 0 || paint.DataIndex >= Images.Length)
            {
                data = default(ImagePaintData);
                return false;
            }
            data = Images[paint.DataIndex];
            return true;
        }

        public bool TryGetGradient(PackedPaintRef paint, out GradientPaintData data)
        {
            if ((paint.Kind < PackedPaintKind.GradientLinear || paint.Kind > PackedPaintKind.GradientDiamond)
                || paint.DataIndex < 0 || paint.DataIndex >= Gradients.Length)
            {
                data = default(GradientPaintData);
                return false;
            }
            data = Gradients[paint.DataIndex];
            return true;
        }

        public bool TryGetUnknown(PackedPaintRef paint, out UnknownPaintData data)
        {
            if (paint.Kind != PackedPaintKind.Unknown || paint.DataIndex < 0 || paint.DataIndex >= UnknownPaints.Length)
            {
                data = default(UnknownPaintData);
                return false;
            }
            data = UnknownPaints[paint.DataIndex];
            return true;
        }
    }

    [Serializable]
    public struct PackedGeometryData
    {
        public int Node;
        public int Slot;
        public int Order;
        public string Path;
        public string WindingRule;
    }

    [Serializable]
    public struct PackedTextData
    {
        public int Node;
        public string Characters;
        public string FontFamily;
        public string FontStyle;
        public string FontPostscript;
        public double FontSize;
        public string AlignHorizontal;
        public string AlignVertical;
        public string AutoResize;
    }

    public sealed class PackedGraph
    {
        public const string HotFormat = "figma-graph-hot/1";

        private readonly PackValue _hot;
        private readonly PackValue _nodes;
        private readonly PackValue _effects;
        private readonly Dictionary<string, int> _nodeById;
        private readonly string _profile;
        private PackedEffectSet _effectSet;
        private PackedPaintSet _paintSet;
        private PackedGeometryData[] _geometry;
        private PackedTextData[] _texts;
        private string[] _requires;

        private PackedGraph(PackValue hot)
        {
            if (hot == null) throw new ArgumentNullException("hot");
            if (hot.Kind != PackValueKind.Object)
                throw new PackFormatException("hot payload must be an object");
            _hot = hot;
            PackValue format = hot.Get("format");
            if (format == null || format.Kind != PackValueKind.String || format.AsString() != HotFormat)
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

        public PackedPaintSet Paints
        {
            get
            {
                if (_paintSet == null) _paintSet = BuildPaintSet();
                return _paintSet;
            }
        }

        public IReadOnlyList<PackedGeometryData> Geometry
        {
            get
            {
                if (_geometry == null) _geometry = BuildGeometry();
                return _geometry;
            }
        }

        public IReadOnlyList<PackedTextData> Texts
        {
            get
            {
                if (_texts == null) _texts = BuildTexts();
                return _texts;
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
        public bool IsMask(int node) { return Bools(_nodes, "mask")[node]; }
        public bool ClipsContent(int node) { return Bools(_nodes, "clipsContent")[node]; }
        public string MaskType(int node) { return Strings(_nodes, "maskType")[node]; }
        public string BlendMode(int node) { return Strings(_nodes, "blendMode")[node]; }
        public double Opacity(int node) { return Numbers(_nodes, "opacity")[node]; }
        public double SizeX(int node) { return Numbers(RequireObject(_nodes, "size"), "x")[node]; }
        public double SizeY(int node) { return Numbers(RequireObject(_nodes, "size"), "y")[node]; }
        public double CornerRadius(int node) { return Numbers(_nodes, "cornerRadius")[node]; }
        public double[] CornerRadii(int node)
        {
            PackValue radii = _nodes.Get("cornerRadii");
            if (radii != null && radii.Kind == PackValueKind.Object)
            {
                return new[]
                {
                    Numbers(radii, "tl")[node],
                    Numbers(radii, "tr")[node],
                    Numbers(radii, "br")[node],
                    Numbers(radii, "bl")[node],
                };
            }
            double r = CornerRadius(node);
            return new[] { r, r, r, r };
        }
        public double CornerSmoothing(int node) { return Numbers(_nodes, "cornerSmoothing")[node]; }
        public double StrokeWeight(int node) { return Numbers(_nodes, "strokeWeight")[node]; }
        public string StrokeAlign(int node) { return Strings(_nodes, "strokeAlign")[node]; }
        public string StrokeCap(int node) { return Strings(_nodes, "strokeCap")[node]; }
        public string StrokeJoin(int node) { return Strings(_nodes, "strokeJoin")[node]; }
        public int FillPaintOffset(int node) { return Ints(_nodes, "fillPaintOffset")[node]; }
        public int FillPaintCount(int node) { return Ints(_nodes, "fillPaintCount")[node]; }
        public int StrokePaintOffset(int node) { return Ints(_nodes, "strokePaintOffset")[node]; }
        public int StrokePaintCount(int node) { return Ints(_nodes, "strokePaintCount")[node]; }
        public int EffectOffset(int node) { return Ints(_nodes, "effectOffset")[node]; }
        public int EffectCount(int node) { return Ints(_nodes, "effectCount")[node]; }
        public int FillGeometryOffset(int node) { return Ints(_nodes, "fillGeometryOffset")[node]; }
        public int FillGeometryCount(int node) { return Ints(_nodes, "fillGeometryCount")[node]; }
        public int StrokeGeometryOffset(int node) { return Ints(_nodes, "strokeGeometryOffset")[node]; }
        public int StrokeGeometryCount(int node) { return Ints(_nodes, "strokeGeometryCount")[node]; }
        public int TextIndex(int node) { return Ints(_nodes, "text")[node]; }

        public double[] Transform(int node)
        {
            PackValue t = RequireObject(_nodes, "transform");
            return new[]
            {
                Numbers(t, "m00")[node], Numbers(t, "m01")[node], Numbers(t, "m02")[node],
                Numbers(t, "m10")[node], Numbers(t, "m11")[node], Numbers(t, "m12")[node],
            };
        }

        public IReadOnlyList<PackedGeometryData> GeometryForNode(int node, int slot)
        {
            IReadOnlyList<PackedGeometryData> all = Geometry;
            List<PackedGeometryData> result = new List<PackedGeometryData>();
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].Node == node && all[i].Slot == slot)
                    result.Add(all[i]);
            }
            return result;
        }

        public bool TryGetText(int node, out PackedTextData text)
        {
            if (node < 0 || node >= NodeCount)
                throw new ArgumentOutOfRangeException("node");
            IReadOnlyList<PackedTextData> all = Texts;
            if (_profile != "effect-values")
            {
                int idx = TextIndex(node);
                if (idx >= 0 && idx < all.Count && all[idx].Node == node)
                {
                    text = all[idx];
                    return true;
                }
            }
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].Node == node)
                {
                    text = all[i];
                    return true;
                }
            }
            text = default(PackedTextData);
            return false;
        }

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
            int count = CheckTableColumns(refs, "effects.refs", "node", "kind", "data", "order");
            IReadOnlyList<PackValue> nodes = ValueColumn(refs, "node");
            IReadOnlyList<PackValue> kinds = ValueColumn(refs, "kind");
            IReadOnlyList<PackValue> data = ValueColumn(refs, "data");
            IReadOnlyList<PackValue> orders = ValueColumn(refs, "order");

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

            int dropCount = CheckTableColumns(dropTable, "effects.dropShadows",
                "enabled", "blendMode", "radius", "offsetX", "offsetY", "spread",
                "colorR", "colorG", "colorB", "colorA", "showShadowBehindNode");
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

            int innerCount = CheckTableColumns(innerTable, "effects.innerShadows",
                "enabled", "blendMode", "radius", "offsetX", "offsetY", "spread",
                "colorR", "colorG", "colorB", "colorA");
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

            int blurCount = CheckTableColumns(blurTable, "effects.blurs",
                "enabled", "blendMode", "radius", "blurType", "startRadius", "offsetX", "offsetY");
            BlurData[] blurs = new BlurData[blurCount];
            for (int i = 0; i < blurCount; i++)
            {
                blurs[i] = new BlurData
                {
                    Enabled = BoolAt(blurTable, "enabled", i),
                    BlendMode = StringAt(blurTable, "blendMode", i),
                    BlurRadius = NumAt(blurTable, "radius", i),
                    BlurStartRadius = NumAt(blurTable, "startRadius", i),
                    BlurOffsetX = NumAt(blurTable, "offsetX", i),
                    BlurOffsetY = NumAt(blurTable, "offsetY", i),
                    BlurOpType = StringAt(blurTable, "blurType", i),
                };
            }

            int textureCount = CheckTableColumns(textureTable, "effects.textures",
                "enabled", "blendMode", "radius", "clipToShape", "seed", "noiseSizeX");
            TextureData[] textures = new TextureData[textureCount];
            for (int i = 0; i < textureCount; i++)
            {
                textures[i] = new TextureData
                {
                    Enabled = BoolAt(textureTable, "enabled", i),
                    BlendMode = StringAt(textureTable, "blendMode", i),
                    BlurRadius = NumAt(textureTable, "radius", i),
                    ClipToShape = BoolAt(textureTable, "clipToShape", i),
                    Seed = NumberAsSeed(ColumnAt(textureTable, "seed", i)),
                    NoiseSizeX = NumAt(textureTable, "noiseSizeX", i),
                };
            }

            int noiseCount = CheckTableColumns(noiseTable, "effects.noises",
                "enabled", "blendMode", "density", "noiseSizeX", "noiseType", "secondaryColorAlpha", "seed");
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
                    Seed = NumberAsSeed(ColumnAt(noiseTable, "seed", i)),
                };
            }

            int glassCount = CheckTableColumns(glassTable, "effects.glasses",
                "enabled", "blendMode", "radius", "refractionIntensity", "refractionDistance",
                "specularIntensity", "specularAngle", "bevelSize", "chromaticAberration",
                "secondaryColorAlpha", "splay");
            GlassData[] glasses = new GlassData[glassCount];
            for (int i = 0; i < glassCount; i++)
            {
                glasses[i] = new GlassData
                {
                    Enabled = BoolAt(glassTable, "enabled", i),
                    BlendMode = StringAt(glassTable, "blendMode", i),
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

            int unknownCount = CheckTableColumns(unknownTable, "effects.unknownEffects",
                "type", "enabled", "blendMode");
            UnknownEffectData[] unknown = new UnknownEffectData[unknownCount];
            for (int i = 0; i < unknownCount; i++)
            {
                unknown[i] = new UnknownEffectData
                {
                    Enabled = BoolAt(unknownTable, "enabled", i),
                    BlendMode = StringAt(unknownTable, "blendMode", i),
                    TypeName = StringAt(unknownTable, "type", i),
                };
            }

            int nodeCount = NodeCount;
            for (int i = 0; i < count; i++)
            {
                int nodeIdx = NumberAsInt(nodes[i]);
                if (nodeIdx < 0 || nodeIdx >= nodeCount)
                    throw new PackFormatException("effect ref node index out of range: " + nodeIdx);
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
                outNodes[i] = nodeIdx;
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

        private PackedPaintSet BuildPaintSet()
        {
            PackValue paintsVal = _hot.Get("paints");
            if (paintsVal == null && _profile == "effect-values") return PackedPaintSet.Empty;
            PackValue paints = RequireObject(_hot, "paints");

            PackValue refsTable = RequireObject(paints, "refs");
            int refCount = CheckTableColumns(refsTable, "paints.refs", "node", "slot", "kind", "data", "order");
            IReadOnlyList<int> refNodes = Ints(refsTable, "node");
            IReadOnlyList<int> refSlots = Ints(refsTable, "slot");
            IReadOnlyList<int> refKinds = Ints(refsTable, "kind");
            IReadOnlyList<int> refData = Ints(refsTable, "data");
            IReadOnlyList<int> refOrders = Ints(refsTable, "order");

            PackValue solidTable = RequireObject(paints, "solids");
            int solidCount = CheckTableColumns(solidTable, "paints.solids",
                "visible", "opacity", "blendMode", "colorR", "colorG", "colorB", "colorA");
            SolidPaintData[] solids = new SolidPaintData[solidCount];
            for (int i = 0; i < solidCount; i++)
            {
                solids[i] = new SolidPaintData
                {
                    Visible = BoolAt(solidTable, "visible", i),
                    Opacity = NumAt(solidTable, "opacity", i),
                    BlendMode = StringAt(solidTable, "blendMode", i),
                    ColorR = NumAt(solidTable, "colorR", i),
                    ColorG = NumAt(solidTable, "colorG", i),
                    ColorB = NumAt(solidTable, "colorB", i),
                    ColorA = NumAt(solidTable, "colorA", i),
                };
            }

            PackValue imageTable = RequireObject(paints, "images");
            int imageCount = CheckTableColumns(imageTable, "paints.images",
                "visible", "opacity", "blendMode", "hash", "scaleMode", "rotation", "scalingFactor",
                "exposure", "contrast", "saturation", "temperature", "tint", "highlights", "shadows",
                "transformM00", "transformM01", "transformM02", "transformM10", "transformM11", "transformM12");
            ImagePaintData[] images = new ImagePaintData[imageCount];
            for (int i = 0; i < imageCount; i++)
            {
                images[i] = new ImagePaintData
                {
                    Visible = BoolAt(imageTable, "visible", i),
                    Opacity = NumAt(imageTable, "opacity", i),
                    BlendMode = StringAt(imageTable, "blendMode", i),
                    Hash = StringAt(imageTable, "hash", i),
                    ScaleMode = StringAt(imageTable, "scaleMode", i),
                    Rotation = NumAt(imageTable, "rotation", i),
                    ScalingFactor = NumAt(imageTable, "scalingFactor", i),
                    Exposure = NumAt(imageTable, "exposure", i),
                    Contrast = NumAt(imageTable, "contrast", i),
                    Saturation = NumAt(imageTable, "saturation", i),
                    Temperature = NumAt(imageTable, "temperature", i),
                    Tint = NumAt(imageTable, "tint", i),
                    Highlights = NumAt(imageTable, "highlights", i),
                    Shadows = NumAt(imageTable, "shadows", i),
                    TransformM00 = NumAt(imageTable, "transformM00", i),
                    TransformM01 = NumAt(imageTable, "transformM01", i),
                    TransformM02 = NumAt(imageTable, "transformM02", i),
                    TransformM10 = NumAt(imageTable, "transformM10", i),
                    TransformM11 = NumAt(imageTable, "transformM11", i),
                    TransformM12 = NumAt(imageTable, "transformM12", i),
                };
            }

            PackValue gradTable = RequireObject(paints, "gradients");
            int gradCount = CheckTableColumns(gradTable, "paints.gradients",
                "type", "visible", "opacity", "blendMode",
                "transformM00", "transformM01", "transformM02", "transformM10", "transformM11", "transformM12",
                "stopOffset", "stopCount", "handleOffset", "handleCount");
            int stopTotal = CheckArrayGroupParity(gradTable, "paints.gradients",
                "stopPosition", "stopColorR", "stopColorG", "stopColorB", "stopColorA");
            int handleTotal = CheckArrayGroupParity(gradTable, "paints.gradients", "handleX", "handleY");
            GradientPaintData[] gradients = new GradientPaintData[gradCount];
            for (int i = 0; i < gradCount; i++)
            {
                int stopOffset = IntAt(gradTable, "stopOffset", i);
                int stopCount = IntAt(gradTable, "stopCount", i);
                if (stopOffset < 0 || stopCount < 0 || stopOffset + stopCount > stopTotal)
                    throw new PackFormatException("paints.gradients stop slice out of range at row " + i);
                GradientStopData[] stops = new GradientStopData[stopCount];
                for (int s = 0; s < stopCount; s++)
                {
                    int si = stopOffset + s;
                    stops[s] = new GradientStopData
                    {
                        Position = NumAt(gradTable, "stopPosition", si),
                        ColorR = NumAt(gradTable, "stopColorR", si),
                        ColorG = NumAt(gradTable, "stopColorG", si),
                        ColorB = NumAt(gradTable, "stopColorB", si),
                        ColorA = NumAt(gradTable, "stopColorA", si),
                    };
                }

                int handleOffset = IntAt(gradTable, "handleOffset", i);
                int handleCount = IntAt(gradTable, "handleCount", i);
                if (handleOffset < 0 || handleCount < 0 || handleOffset + handleCount > handleTotal)
                    throw new PackFormatException("paints.gradients handle slice out of range at row " + i);
                GradientHandleData[] handles = new GradientHandleData[handleCount];
                for (int h = 0; h < handleCount; h++)
                {
                    int hi = handleOffset + h;
                    handles[h] = new GradientHandleData
                    {
                        X = NumAt(gradTable, "handleX", hi),
                        Y = NumAt(gradTable, "handleY", hi),
                    };
                }

                gradients[i] = new GradientPaintData
                {
                    Type = IntAt(gradTable, "type", i),
                    Visible = BoolAt(gradTable, "visible", i),
                    Opacity = NumAt(gradTable, "opacity", i),
                    BlendMode = StringAt(gradTable, "blendMode", i),
                    TransformM00 = NumAt(gradTable, "transformM00", i),
                    TransformM01 = NumAt(gradTable, "transformM01", i),
                    TransformM02 = NumAt(gradTable, "transformM02", i),
                    TransformM10 = NumAt(gradTable, "transformM10", i),
                    TransformM11 = NumAt(gradTable, "transformM11", i),
                    TransformM12 = NumAt(gradTable, "transformM12", i),
                    Stops = stops,
                    Handles = handles,
                };
            }

            PackValue unknownTable = RequireObject(paints, "unknownPaints");
            int unknownCount = CheckTableColumns(unknownTable, "paints.unknownPaints",
                "type", "visible", "opacity", "blendMode");
            UnknownPaintData[] unknownPaints = new UnknownPaintData[unknownCount];
            for (int i = 0; i < unknownCount; i++)
            {
                unknownPaints[i] = new UnknownPaintData
                {
                    Type = StringAt(unknownTable, "type", i),
                    Visible = BoolAt(unknownTable, "visible", i),
                    Opacity = NumAt(unknownTable, "opacity", i),
                    BlendMode = StringAt(unknownTable, "blendMode", i),
                };
            }

            int nodeCount = NodeCount;
            PackedPaintRef[] outRefs = new PackedPaintRef[refCount];
            for (int i = 0; i < refCount; i++)
            {
                int nodeIdx = refNodes[i];
                if (nodeIdx < 0 || nodeIdx >= nodeCount)
                    throw new PackFormatException("paint ref node index out of range: " + nodeIdx);
                int slot = refSlots[i];
                if (slot != PackedPaintSlot.Fill && slot != PackedPaintSlot.Stroke)
                    throw new PackFormatException("unknown packed paint slot " + slot);
                int kind = refKinds[i];
                int dataIdx = refData[i];
                int tableLen;
                switch (kind)
                {
                    case PackedPaintKind.Solid: tableLen = solidCount; break;
                    case PackedPaintKind.Image: tableLen = imageCount; break;
                    case PackedPaintKind.GradientLinear:
                    case PackedPaintKind.GradientRadial:
                    case PackedPaintKind.GradientAngular:
                    case PackedPaintKind.GradientDiamond: tableLen = gradCount; break;
                    case PackedPaintKind.Unknown: tableLen = unknownCount; break;
                    default: throw new PackFormatException("unknown packed paint kind " + kind);
                }
                if (dataIdx < 0 || dataIdx >= tableLen)
                    throw new PackFormatException("paint ref data index out of range: " + dataIdx);
                outRefs[i] = new PackedPaintRef(i, nodeIdx, slot, kind, dataIdx, refOrders[i]);
            }

            return new PackedPaintSet
            {
                Refs = outRefs,
                Solids = solids,
                Images = images,
                Gradients = gradients,
                UnknownPaints = unknownPaints,
            };
        }

        private PackedGeometryData[] BuildGeometry()
        {
            PackValue geomVal = _hot.Get("geometry");
            if (geomVal == null && _profile == "effect-values") return new PackedGeometryData[0];
            PackValue geom = RequireObject(_hot, "geometry");
            int count = CheckTableColumns(geom, "geometry", "node", "slot", "order", "path", "windingRule");
            IReadOnlyList<int> nodes = Ints(geom, "node");
            IReadOnlyList<int> slots = Ints(geom, "slot");
            IReadOnlyList<int> orders = Ints(geom, "order");
            IReadOnlyList<string> paths = Strings(geom, "path");
            IReadOnlyList<string> rules = Strings(geom, "windingRule");
            int nodeCount = NodeCount;
            PackedGeometryData[] output = new PackedGeometryData[count];
            for (int i = 0; i < count; i++)
            {
                if (nodes[i] < 0 || nodes[i] >= nodeCount)
                    throw new PackFormatException("geometry node index out of range: " + nodes[i]);
                output[i] = new PackedGeometryData
                {
                    Node = nodes[i],
                    Slot = slots[i],
                    Order = orders[i],
                    Path = paths[i],
                    WindingRule = rules[i],
                };
            }
            return output;
        }

        private PackedTextData[] BuildTexts()
        {
            PackValue textsVal = _hot.Get("texts");
            if (textsVal == null && _profile == "effect-values") return new PackedTextData[0];
            PackValue texts = RequireObject(_hot, "texts");
            int count = CheckTableColumns(texts, "texts",
                "node", "characters", "fontFamily", "fontStyle", "fontPostscript",
                "fontSize", "alignHorizontal", "alignVertical", "autoResize");
            IReadOnlyList<int> nodes = Ints(texts, "node");
            IReadOnlyList<string> characters = Strings(texts, "characters");
            IReadOnlyList<string> fontFamilies = Strings(texts, "fontFamily");
            IReadOnlyList<string> fontStyles = Strings(texts, "fontStyle");
            IReadOnlyList<string> fontPostscripts = Strings(texts, "fontPostscript");
            IReadOnlyList<double> fontSizes = Numbers(texts, "fontSize");
            IReadOnlyList<string> alignH = Strings(texts, "alignHorizontal");
            IReadOnlyList<string> alignV = Strings(texts, "alignVertical");
            IReadOnlyList<string> autoResize = Strings(texts, "autoResize");
            int nodeCount = NodeCount;
            PackedTextData[] output = new PackedTextData[count];
            for (int i = 0; i < count; i++)
            {
                if (nodes[i] < 0 || nodes[i] >= nodeCount)
                    throw new PackFormatException("texts node index out of range: " + nodes[i]);
                output[i] = new PackedTextData
                {
                    Node = nodes[i],
                    Characters = characters[i],
                    FontFamily = fontFamilies[i],
                    FontStyle = fontStyles[i],
                    FontPostscript = fontPostscripts[i],
                    FontSize = fontSizes[i],
                    AlignHorizontal = alignH[i],
                    AlignVertical = alignV[i],
                    AutoResize = autoResize[i],
                };
            }
            return output;
        }

        private void ValidateNodeColumns()
        {
            int count = Ints(_nodes, "parent").Count;
            string[] names = _profile == "effect-values"
                ? new[] { "id", "type", "parent" }
                : new[]
                {
                    "id", "type", "parent", "childOffset", "childCount",
                    "visible", "mask", "maskType", "clipsContent", "opacity", "blendMode",
                    "cornerRadius", "cornerSmoothing",
                    "strokeWeight", "strokeAlign", "strokeCap", "strokeJoin",
                    "fillPaintOffset", "fillPaintCount", "strokePaintOffset", "strokePaintCount",
                    "effectOffset", "effectCount",
                    "fillGeometryOffset", "fillGeometryCount", "strokeGeometryOffset", "strokeGeometryCount",
                    "text",
                };
            for (int i = 0; i < names.Length; i++)
                if (ValueColumn(_nodes, names[i]).Count != count)
                    throw new PackFormatException("nodes." + names[i] + " length does not match node count");
            if (_profile != "effect-values")
            {
                PackValue t = RequireObject(_nodes, "transform");
                string[] tNames = { "m00", "m01", "m02", "m10", "m11", "m12" };
                for (int i = 0; i < tNames.Length; i++)
                    if (ValueColumn(t, tNames[i]).Count != count)
                        throw new PackFormatException("nodes.transform." + tNames[i] + " length does not match node count");

                PackValue sz = RequireObject(_nodes, "size");
                if (ValueColumn(sz, "x").Count != count || ValueColumn(sz, "y").Count != count)
                    throw new PackFormatException("nodes.size length does not match node count");

                PackValue radii = _nodes.Get("cornerRadii");
                if (radii != null)
                {
                    if (radii.Kind != PackValueKind.Object)
                        throw new PackFormatException("nodes.cornerRadii must be an object");
                    string[] rNames = { "tl", "tr", "br", "bl" };
                    for (int i = 0; i < rNames.Length; i++)
                        if (ValueColumn(radii, rNames[i]).Count != count)
                            throw new PackFormatException("nodes.cornerRadii." + rNames[i] + " length does not match node count");
                }

                IReadOnlyList<int> childOffsets = Ints(_nodes, "childOffset");
                IReadOnlyList<int> childCounts = Ints(_nodes, "childCount");
                IReadOnlyList<int> childIndices = Ints(_nodes, "childIndices");
                for (int i = 0; i < count; i++)
                {
                    if (childOffsets[i] < 0 || childCounts[i] < 0 || childOffsets[i] + childCounts[i] > childIndices.Count)
                        throw new PackFormatException("nodes child slice out of range at node " + i);
                }
            }
        }

        private static int CheckTableColumns(PackValue table, string tableName, params string[] columnNames)
        {
            int expected = ValueColumn(table, columnNames[0]).Count;
            PackValue countVal = table.Get("count");
            if (countVal != null)
            {
                int declared = NumberAsInt(countVal);
                if (declared != expected)
                    throw new PackFormatException(tableName + ".count (" + declared + ") does not match column length (" + expected + ")");
            }
            for (int i = 1; i < columnNames.Length; i++)
            {
                int actual = ValueColumn(table, columnNames[i]).Count;
                if (actual != expected)
                    throw new PackFormatException(tableName + "." + columnNames[i] + " length (" + actual + ") does not match " + expected);
            }
            return expected;
        }

        private static int CheckArrayGroupParity(PackValue table, string tableName, params string[] columnNames)
        {
            int expected = ValueColumn(table, columnNames[0]).Count;
            for (int i = 1; i < columnNames.Length; i++)
            {
                int actual = ValueColumn(table, columnNames[i]).Count;
                if (actual != expected)
                    throw new PackFormatException(tableName + "." + columnNames[i] + " length (" + actual + ") does not match " + expected);
            }
            return expected;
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

        private static long NumberAsSeed(PackValue value)
        {
            if (value.Kind == PackValueKind.Integer) return value.AsInt();
            if (value.Kind == PackValueKind.Double)
            {
                double x = value.AsDouble();
                if (x == Math.Floor(x) && x >= int.MinValue && x <= uint.MaxValue) return (long)x;
            }
            throw new PackFormatException("expected 32-bit seed integer value");
        }

        private static bool AsBoolChecked(PackValue value)
        {
            if (value.Kind == PackValueKind.False) return false;
            if (value.Kind == PackValueKind.True) return true;
            throw new PackFormatException("expected boolean value");
        }

        private static string AsStringChecked(PackValue value)
        {
            if (value.Kind == PackValueKind.String) return value.AsString();
            throw new PackFormatException("expected string value");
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
            for (int i = 0; i < values.Count; i++) output[i] = AsBoolChecked(values[i]);
            return output;
        }

        private static IReadOnlyList<string> StringColumn(PackValue owner, string key)
        {
            IReadOnlyList<PackValue> values = ValueColumn(owner, key);
            string[] output = new string[values.Count];
            for (int i = 0; i < values.Count; i++) output[i] = AsStringChecked(values[i]);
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

        private static int IntAt(PackValue table, string name, int row) { return NumberAsInt(ColumnAt(table, name, row)); }
        private static double NumAt(PackValue table, string name, int row) { return Number(ColumnAt(table, name, row)); }
        private static bool BoolAt(PackValue table, string name, int row) { return AsBoolChecked(ColumnAt(table, name, row)); }
        private static string StringAt(PackValue table, string name, int row) { return AsStringChecked(ColumnAt(table, name, row)); }
    }
}
