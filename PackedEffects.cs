using System;
using System.Collections.Generic;

namespace FigmaGraph
{
    public static class PackedEffects
    {
        public static class EffectType
        {
            public const string InnerShadow = "INNER_SHADOW";
            public const string DropShadow = "DROP_SHADOW";
            public const string BackgroundBlur = "BACKGROUND_BLUR";
            public const string LayerBlur = "LAYER_BLUR";
            public const string Texture = "TEXTURE";
            public const string Noise = "NOISE";
            public const string Glass = "GLASS";
            public const string Custom = "CUSTOM";
        }

        public static class Discriminant
        {
            public const int InnerShadow = 0;
            public const int DropShadow = 1;
            public const int BackgroundBlur = 2;
            public const int LayerBlur = 3;
            public const int Texture = 6;
            public const int Noise = 7;
            public const int Glass = 8;
            public const int Unknown = 255;
        }

        public const int BackdropStage = 0;
        public const int DropShadowsStage = 1;
        public const int FillStage = 2;
        public const int StrokeStage = 3;
        public const int InnerShadowsStage = 4;
        public const int TopEffectsStage = 5;
        public const int StageCount = 6;

        public static readonly string[] Stage =
        {
            "backdrop",
            "dropShadows",
            "fill",
            "stroke",
            "innerShadows",
            "topEffects",
        };

        public static string NormalizeType(string name)
        {
            if (name == "FOREGROUND_BLUR") return EffectType.LayerBlur;
            if (name == "GRAIN") return EffectType.Texture;
            return name;
        }

        public static string RenderTreeName(string canonical)
        {
            if (canonical == EffectType.LayerBlur) return "FOREGROUND_BLUR";
            if (canonical == EffectType.Texture) return "GRAIN";
            return canonical;
        }

        public static int KindForType(string name)
        {
            string type = NormalizeType(name);
            if (type == EffectType.InnerShadow) return Discriminant.InnerShadow;
            if (type == EffectType.DropShadow) return Discriminant.DropShadow;
            if (type == EffectType.BackgroundBlur) return Discriminant.BackgroundBlur;
            if (type == EffectType.LayerBlur) return Discriminant.LayerBlur;
            if (type == EffectType.Texture) return Discriminant.Texture;
            if (type == EffectType.Noise) return Discriminant.Noise;
            if (type == EffectType.Glass) return Discriminant.Glass;
            return Discriminant.Unknown;
        }

        public static string CanonicalTypeForKind(int kind)
        {
            switch (kind)
            {
                case Discriminant.InnerShadow: return EffectType.InnerShadow;
                case Discriminant.DropShadow: return EffectType.DropShadow;
                case Discriminant.BackgroundBlur: return EffectType.BackgroundBlur;
                case Discriminant.LayerBlur: return EffectType.LayerBlur;
                case Discriminant.Texture: return EffectType.Texture;
                case Discriminant.Noise: return EffectType.Noise;
                case Discriminant.Glass: return EffectType.Glass;
                default: return null;
            }
        }

        public static string RenderTreeNameForKind(int kind)
        {
            string canonical = CanonicalTypeForKind(kind);
            return canonical == null ? null : RenderTreeName(canonical);
        }

        public static bool IsVisible(PackedEffectSet effects, PackedEffectRef effect)
        {
            if (effects == null) throw new ArgumentNullException("effects");
            return effects.IsVisible(effect);
        }

        public static SortedDictionary<string, object> EffectIdentity(PackedEffectSet effects, PackedEffectRef effect)
        {
            if (effects == null) throw new ArgumentNullException("effects");
            return effects.EffectIdentity(effect);
        }
    }

    [Serializable]
    public struct DropShadowData
    {
        public bool Enabled;
        public double ColorR;
        public double ColorG;
        public double ColorB;
        public double ColorAlpha;
        public double BlurRadius;
        public double BlurOffsetX;
        public double BlurOffsetY;
        public double Spread;
        public string BlendMode;
        public bool ShowShadowBehindNode;

        public bool IsEnabled
        {
            get { return Enabled; }
            set { Enabled = value; }
        }

        public bool Visible
        {
            get { return Enabled; }
            set { Enabled = value; }
        }

        public static DropShadowData CreateDefault()
        {
            DropShadowData data = new DropShadowData();
            data.Enabled = true;
            data.BlendMode = "NORMAL";
            return data;
        }
    }

    [Serializable]
    public struct InnerShadowData
    {
        public bool Enabled;
        public double ColorR;
        public double ColorG;
        public double ColorB;
        public double ColorAlpha;
        public double BlurRadius;
        public double BlurOffsetX;
        public double BlurOffsetY;
        public double Spread;
        public string BlendMode;

        public bool IsEnabled
        {
            get { return Enabled; }
            set { Enabled = value; }
        }

        public bool Visible
        {
            get { return Enabled; }
            set { Enabled = value; }
        }

        public static InnerShadowData CreateDefault()
        {
            InnerShadowData data = new InnerShadowData();
            data.Enabled = true;
            data.BlendMode = "NORMAL";
            return data;
        }
    }

    [Serializable]
    public struct BlurData
    {
        public bool Enabled;
        public string BlendMode;
        public double BlurRadius;
        public double BlurStartRadius;
        public double BlurOffsetX;
        public double BlurOffsetY;
        public string BlurOpType;

        public bool IsEnabled
        {
            get { return Enabled; }
            set { Enabled = value; }
        }

        public bool Visible
        {
            get { return Enabled; }
            set { Enabled = value; }
        }

        public static BlurData CreateDefault()
        {
            BlurData data = new BlurData();
            data.Enabled = true;
            data.BlendMode = "NORMAL";
            data.BlurOpType = "NORMAL";
            return data;
        }
    }

    [Serializable]
    public struct TextureData
    {
        public bool Enabled;
        public string BlendMode;
        public double BlurRadius;
        public bool ClipToShape;
        public long Seed;
        public double NoiseSizeX;

        public bool IsEnabled
        {
            get { return Enabled; }
            set { Enabled = value; }
        }

        public bool Visible
        {
            get { return Enabled; }
            set { Enabled = value; }
        }

        public static TextureData CreateDefault()
        {
            TextureData data = new TextureData();
            data.Enabled = true;
            data.BlendMode = "NORMAL";
            return data;
        }
    }

    [Serializable]
    public struct NoiseData
    {
        public bool Enabled;
        public string BlendMode;
        public double Density;
        public double NoiseSizeX;
        public string NoiseType;
        public double SecondaryColorAlpha;
        public long Seed;

        public bool IsEnabled
        {
            get { return Enabled; }
            set { Enabled = value; }
        }

        public bool Visible
        {
            get { return Enabled; }
            set { Enabled = value; }
        }

        public static NoiseData CreateDefault()
        {
            NoiseData data = new NoiseData();
            data.Enabled = true;
            data.BlendMode = "NORMAL";
            data.NoiseType = "MONOTONE";
            return data;
        }
    }

    [Serializable]
    public struct GlassData
    {
        public bool Enabled;
        public string BlendMode;
        public double BlurRadius;
        public double SecondaryColorAlpha;
        public double Splay;
        public double RefractionIntensity;
        public double RefractionDistance;
        public double SpecularIntensity;
        public double SpecularAngle;
        public double BevelSize;
        public double ChromaticAberration;

        public bool IsEnabled
        {
            get { return Enabled; }
            set { Enabled = value; }
        }

        public bool Visible
        {
            get { return Enabled; }
            set { Enabled = value; }
        }

        public static GlassData CreateDefault()
        {
            GlassData data = new GlassData();
            data.Enabled = true;
            data.BlendMode = "NORMAL";
            return data;
        }
    }

    [Serializable]
    public struct UnknownEffectData
    {
        public bool Enabled;
        public string BlendMode;
        public string TypeName;

        public bool IsEnabled
        {
            get { return Enabled; }
            set { Enabled = value; }
        }

        public bool Visible
        {
            get { return Enabled; }
            set { Enabled = value; }
        }

        public static UnknownEffectData CreateDefault(string typeName)
        {
            UnknownEffectData data = new UnknownEffectData();
            data.Enabled = true;
            data.BlendMode = "NORMAL";
            data.TypeName = typeName;
            return data;
        }
    }

    public struct PackedEffectRef
    {
        public int RefIndex;
        public int Node;
        public int Kind;
        public int DataIndex;
        public int Order;

        public PackedEffectRef(int refIndex, int node, int kind, int dataIndex, int order)
        {
            RefIndex = refIndex;
            Node = node;
            Kind = kind;
            DataIndex = dataIndex;
            Order = order;
        }
    }

    [Serializable]
    public sealed class PackedEffectSet
    {
        public int[] Nodes = new int[0];
        public int[] Kinds = new int[0];
        public int[] DataIndices = new int[0];
        public int[] Orders = new int[0];

        public InnerShadowData[] InnerShadows = new InnerShadowData[0];
        public DropShadowData[] DropShadows = new DropShadowData[0];
        public BlurData[] Blurs = new BlurData[0];
        public TextureData[] Textures = new TextureData[0];
        public NoiseData[] Noises = new NoiseData[0];
        public GlassData[] Glasses = new GlassData[0];
        public UnknownEffectData[] UnknownEffects = new UnknownEffectData[0];

        public int Count
        {
            get { return Nodes == null ? 0 : Nodes.Length; }
        }

        public int FindNodeStart(int node)
        {
            int lo = 0;
            int hi = Count;
            while (lo < hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                if (Nodes[mid] < node) lo = mid + 1;
                else hi = mid;
            }
            return lo;
        }

        public int FindNodeEnd(int node)
        {
            int lo = 0;
            int hi = Count;
            while (lo < hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                if (Nodes[mid] <= node) lo = mid + 1;
                else hi = mid;
            }
            return lo;
        }

        public int FindNodeCount(int node)
        {
            return FindNodeEnd(node) - FindNodeStart(node);
        }

        public PackedEffectRef RefAt(int refIndex)
        {
            return new PackedEffectRef(
                refIndex,
                Nodes[refIndex],
                Kinds[refIndex],
                DataIndices[refIndex],
                Orders[refIndex]);
        }

        public NodeEffectEnumerable EffectsForNode(int node)
        {
            int start = FindNodeStart(node);
            int end = FindNodeEnd(node);
            return new NodeEffectEnumerable(this, start, end);
        }

        public StageEffectEnumerable EffectsForStage(int node, int stage)
        {
            if (stage < 0 || stage >= PackedEffects.StageCount)
                throw new ArgumentOutOfRangeException("stage");
            int start = FindNodeStart(node);
            int end = FindNodeEnd(node);
            return new StageEffectEnumerable(this, start, end, stage);
        }

        public int CountStageEffects(int node, int stage)
        {
            int count = 0;
            StageEffectEnumerator enumerator = EffectsForStage(node, stage).GetEnumerator();
            while (enumerator.MoveNext()) count++;
            return count;
        }

        public int CopyStageEffects(int node, int stage, PackedEffectRef[] destination)
        {
            if (destination == null) throw new ArgumentNullException("destination");
            int total = 0;
            StageEffectEnumerator enumerator = EffectsForStage(node, stage).GetEnumerator();
            while (enumerator.MoveNext())
            {
                if (total < destination.Length) destination[total] = enumerator.Current;
                total++;
            }
            return total;
        }

        public int CopyDrawOrder(int node, PackedEffectRef[] destination, int[] stageCounts)
        {
            if (destination == null) throw new ArgumentNullException("destination");
            if (stageCounts == null) throw new ArgumentNullException("stageCounts");
            if (stageCounts.Length < PackedEffects.StageCount)
                throw new ArgumentException("stageCounts must contain at least StageCount entries", "stageCounts");

            int total = 0;
            int written = 0;
            for (int stage = 0; stage < PackedEffects.StageCount; stage++)
            {
                int stageTotal = 0;
                StageEffectEnumerator enumerator = EffectsForStage(node, stage).GetEnumerator();
                while (enumerator.MoveNext())
                {
                    if (written < destination.Length)
                    {
                        destination[written] = enumerator.Current;
                        written++;
                    }
                    stageTotal++;
                    total++;
                }
                stageCounts[stage] = stageTotal;
            }
            return total;
        }

        public bool IsVisible(PackedEffectRef effect)
        {
            return IsVisible(effect.Kind, effect.DataIndex);
        }

        public bool IsVisibleAt(int refIndex)
        {
            return IsVisible(Kinds[refIndex], DataIndices[refIndex]);
        }

        public bool IsVisible(int kind, int dataIndex)
        {
            switch (kind)
            {
                case PackedEffects.Discriminant.DropShadow:
                {
                    DropShadowData data = DropShadows[dataIndex];
                    return data.Enabled && data.ColorAlpha > 0.0;
                }
                case PackedEffects.Discriminant.InnerShadow:
                {
                    InnerShadowData data = InnerShadows[dataIndex];
                    return data.Enabled && data.ColorAlpha > 0.0
                        && (data.BlurRadius > 0.0 || data.BlurOffsetX != 0.0 || data.BlurOffsetY != 0.0 || data.Spread > 0.0);
                }
                case PackedEffects.Discriminant.BackgroundBlur:
                case PackedEffects.Discriminant.LayerBlur:
                {
                    BlurData data = Blurs[dataIndex];
                    return data.Enabled && (data.BlurRadius > 0.0 || data.BlurStartRadius > 0.0);
                }
                case PackedEffects.Discriminant.Texture:
                {
                    TextureData data = Textures[dataIndex];
                    return data.Enabled && data.BlurRadius > 0.0;
                }
                case PackedEffects.Discriminant.Noise:
                    return Noises[dataIndex].Enabled;
                case PackedEffects.Discriminant.Glass:
                    return Glasses[dataIndex].Enabled;
                case PackedEffects.Discriminant.Unknown:
                {
                    UnknownEffectData data = UnknownEffects[dataIndex];
                    return data.Enabled && data.TypeName == PackedEffects.EffectType.Custom;
                }
                default:
                    return false;
            }
        }

        public int FirstBackdropIndex(int node)
        {
            int end = FindNodeEnd(node);
            for (int i = FindNodeStart(node); i < end; i++)
            {
                int kind = Kinds[i];
                if (kind != PackedEffects.Discriminant.BackgroundBlur && kind != PackedEffects.Discriminant.Glass)
                    continue;
                if (IsVisible(kind, DataIndices[i])) return i;
            }
            return -1;
        }

        public bool TryGetFirstBackdrop(int node, out PackedEffectRef effect)
        {
            int index = FirstBackdropIndex(node);
            if (index < 0)
            {
                effect = default(PackedEffectRef);
                return false;
            }
            effect = RefAt(index);
            return true;
        }

        public int CountIgnoredBackdropEffects(int node)
        {
            int seen = 0;
            int end = FindNodeEnd(node);
            for (int i = FindNodeStart(node); i < end; i++)
            {
                int kind = Kinds[i];
                if (kind != PackedEffects.Discriminant.BackgroundBlur && kind != PackedEffects.Discriminant.Glass)
                    continue;
                if (IsVisible(kind, DataIndices[i])) seen++;
            }
            return seen > 0 ? seen - 1 : 0;
        }

        public int CopyIgnoredBackdropEffects(int node, PackedEffectRef[] destination)
        {
            if (destination == null) throw new ArgumentNullException("destination");
            int seen = 0;
            int totalIgnored = 0;
            int written = 0;
            int end = FindNodeEnd(node);
            for (int i = FindNodeStart(node); i < end; i++)
            {
                int kind = Kinds[i];
                if (kind != PackedEffects.Discriminant.BackgroundBlur && kind != PackedEffects.Discriminant.Glass)
                    continue;
                if (!IsVisible(kind, DataIndices[i])) continue;
                seen++;
                if (seen == 1) continue;
                if (written < destination.Length)
                {
                    destination[written] = RefAt(i);
                    written++;
                }
                totalIgnored++;
            }
            return totalIgnored;
        }

        public int CountDropShadows(int node)
        {
            int total = 0;
            int end = FindNodeEnd(node);
            for (int i = FindNodeStart(node); i < end; i++)
                if (Kinds[i] == PackedEffects.Discriminant.DropShadow) total++;
            return total;
        }

        public int CountVisibleDropShadows(int node)
        {
            int total = 0;
            int end = FindNodeEnd(node);
            for (int i = FindNodeStart(node); i < end; i++)
            {
                if (Kinds[i] != PackedEffects.Discriminant.DropShadow) continue;
                DropShadowData data = DropShadows[DataIndices[i]];
                if (data.Enabled && data.ColorAlpha > 0.0) total++;
            }
            return total;
        }

        public int CopyDropShadows(int node, DropShadowData[] destination)
        {
            if (destination == null) throw new ArgumentNullException("destination");
            int total = 0;
            int written = 0;
            int end = FindNodeEnd(node);
            for (int i = FindNodeStart(node); i < end; i++)
            {
                if (Kinds[i] != PackedEffects.Discriminant.DropShadow) continue;
                DropShadowData data = DropShadows[DataIndices[i]];
                if (written < destination.Length)
                {
                    destination[written] = data;
                    written++;
                }
                total++;
            }
            return total;
        }

        public int CopyVisibleDropShadows(int node, DropShadowData[] destination)
        {
            if (destination == null) throw new ArgumentNullException("destination");
            int total = 0;
            int written = 0;
            int end = FindNodeEnd(node);
            for (int i = FindNodeStart(node); i < end; i++)
            {
                if (Kinds[i] != PackedEffects.Discriminant.DropShadow) continue;
                DropShadowData data = DropShadows[DataIndices[i]];
                if (!data.Enabled || data.ColorAlpha <= 0.0) continue;
                if (written < destination.Length)
                {
                    destination[written] = data;
                    written++;
                }
                total++;
            }
            return total;
        }

        public bool TryGetDropShadow(PackedEffectRef effect, out DropShadowData data)
        {
            if (effect.Kind != PackedEffects.Discriminant.DropShadow)
            {
                data = default(DropShadowData);
                return false;
            }
            data = DropShadows[effect.DataIndex];
            return true;
        }

        public bool TryGetInnerShadow(PackedEffectRef effect, out InnerShadowData data)
        {
            if (effect.Kind != PackedEffects.Discriminant.InnerShadow)
            {
                data = default(InnerShadowData);
                return false;
            }
            data = InnerShadows[effect.DataIndex];
            return true;
        }

        public bool TryGetBackgroundBlur(PackedEffectRef effect, out BlurData data)
        {
            if (effect.Kind != PackedEffects.Discriminant.BackgroundBlur)
            {
                data = default(BlurData);
                return false;
            }
            data = Blurs[effect.DataIndex];
            return true;
        }

        public bool TryGetLayerBlur(PackedEffectRef effect, out BlurData data)
        {
            if (effect.Kind != PackedEffects.Discriminant.LayerBlur)
            {
                data = default(BlurData);
                return false;
            }
            data = Blurs[effect.DataIndex];
            return true;
        }

        public bool TryGetTexture(PackedEffectRef effect, out TextureData data)
        {
            if (effect.Kind != PackedEffects.Discriminant.Texture)
            {
                data = default(TextureData);
                return false;
            }
            data = Textures[effect.DataIndex];
            return true;
        }

        public bool TryGetNoise(PackedEffectRef effect, out NoiseData data)
        {
            if (effect.Kind != PackedEffects.Discriminant.Noise)
            {
                data = default(NoiseData);
                return false;
            }
            data = Noises[effect.DataIndex];
            return true;
        }

        public bool TryGetGlass(PackedEffectRef effect, out GlassData data)
        {
            if (effect.Kind != PackedEffects.Discriminant.Glass)
            {
                data = default(GlassData);
                return false;
            }
            data = Glasses[effect.DataIndex];
            return true;
        }

        public bool TryGetUnknown(PackedEffectRef effect, out UnknownEffectData data)
        {
            if (effect.Kind != PackedEffects.Discriminant.Unknown)
            {
                data = default(UnknownEffectData);
                return false;
            }
            data = UnknownEffects[effect.DataIndex];
            return true;
        }

        public SortedDictionary<string, object> EffectIdentity(PackedEffectRef effect)
        {
            SortedDictionary<string, object> id = new SortedDictionary<string, object>();
            switch (effect.Kind)
            {
                case PackedEffects.Discriminant.InnerShadow:
                {
                    InnerShadowData data = InnerShadows[effect.DataIndex];
                    id["blendMode"] = data.BlendMode;
                    id["blurOffsetX"] = data.BlurOffsetX;
                    id["blurOffsetY"] = data.BlurOffsetY;
                    id["blurRadius"] = data.BlurRadius;
                    id["colorR"] = data.ColorR;
                    id["colorG"] = data.ColorG;
                    id["colorB"] = data.ColorB;
                    id["colorAlpha"] = data.ColorAlpha;
                    id["spread"] = data.Spread;
                    break;
                }
                case PackedEffects.Discriminant.DropShadow:
                {
                    DropShadowData data = DropShadows[effect.DataIndex];
                    id["blendMode"] = data.BlendMode;
                    id["blurOffsetX"] = data.BlurOffsetX;
                    id["blurOffsetY"] = data.BlurOffsetY;
                    id["blurRadius"] = data.BlurRadius;
                    id["colorR"] = data.ColorR;
                    id["colorG"] = data.ColorG;
                    id["colorB"] = data.ColorB;
                    id["colorAlpha"] = data.ColorAlpha;
                    id["spread"] = data.Spread;
                    id["showShadowBehindNode"] = data.ShowShadowBehindNode;
                    break;
                }
                case PackedEffects.Discriminant.LayerBlur:
                case PackedEffects.Discriminant.BackgroundBlur:
                {
                    BlurData data = Blurs[effect.DataIndex];
                    if (data.BlendMode != null) id["blendMode"] = data.BlendMode;
                    id["blurOpType"] = data.BlurOpType;
                    id["blurRadius"] = data.BlurRadius;
                    if (data.BlurOpType == "PROGRESSIVE")
                    {
                        id["blurStartRadius"] = data.BlurStartRadius;
                        id["blurStartOffset"] = data.BlurOffsetX;
                        id["blurEndOffset"] = data.BlurOffsetY;
                    }
                    break;
                }
                case PackedEffects.Discriminant.Texture:
                {
                    TextureData data = Textures[effect.DataIndex];
                    if (data.BlendMode != null) id["blendMode"] = data.BlendMode;
                    id["blurRadius"] = data.BlurRadius;
                    id["clipToShape"] = data.ClipToShape;
                    id["seed"] = data.Seed;
                    id["noiseSize"] = data.NoiseSizeX;
                    break;
                }
                case PackedEffects.Discriminant.Noise:
                {
                    NoiseData data = Noises[effect.DataIndex];
                    id["blendMode"] = data.BlendMode;
                    id["density"] = data.Density;
                    id["noiseSize"] = data.NoiseSizeX;
                    id["noiseType"] = data.NoiseType;
                    id["secondaryColorAlpha"] = data.SecondaryColorAlpha;
                    id["seed"] = data.Seed;
                    break;
                }
                case PackedEffects.Discriminant.Glass:
                {
                    GlassData data = Glasses[effect.DataIndex];
                    if (data.BlendMode != null) id["blendMode"] = data.BlendMode;
                    id["bevelSize"] = data.BevelSize;
                    id["blurRadius"] = data.BlurRadius;
                    id["chromaticAberration"] = data.ChromaticAberration;
                    id["refractionDistance"] = data.RefractionDistance;
                    id["refractionIntensity"] = data.RefractionIntensity;
                    id["secondaryColorAlpha"] = data.SecondaryColorAlpha;
                    id["specularAngle"] = data.SpecularAngle;
                    id["specularIntensity"] = data.SpecularIntensity;
                    id["splay"] = data.Splay;
                    break;
                }
                case PackedEffects.Discriminant.Unknown:
                {
                    UnknownEffectData data = UnknownEffects[effect.DataIndex];
                    if (data.BlendMode != null) id["blendMode"] = data.BlendMode;
                    if (data.TypeName != null) id["type"] = data.TypeName;
                    break;
                }
            }
            return id;
        }

        public SortedDictionary<string, object> EffectIdentityAt(int refIndex)
        {
            return EffectIdentity(RefAt(refIndex));
        }

        public bool Validate(out string error)
        {
            if (Nodes == null || Kinds == null || DataIndices == null || Orders == null)
            {
                error = "ref arrays must not be null";
                return false;
            }
            if (Kinds.Length != Nodes.Length || DataIndices.Length != Nodes.Length || Orders.Length != Nodes.Length)
            {
                error = "ref arrays must have equal lengths";
                return false;
            }
            if (InnerShadows == null || DropShadows == null || Blurs == null || Textures == null
                || Noises == null || Glasses == null || UnknownEffects == null)
            {
                error = "data arrays must not be null";
                return false;
            }

            for (int i = 0; i < Nodes.Length; i++)
            {
                if (i > 0)
                {
                    if (Nodes[i] < Nodes[i - 1] || (Nodes[i] == Nodes[i - 1] && Orders[i] < Orders[i - 1]))
                    {
                        error = "refs must be sorted by node then order";
                        return false;
                    }
                }

                int dataIndex = DataIndices[i];
                int length;
                switch (Kinds[i])
                {
                    case PackedEffects.Discriminant.InnerShadow: length = InnerShadows.Length; break;
                    case PackedEffects.Discriminant.DropShadow: length = DropShadows.Length; break;
                    case PackedEffects.Discriminant.BackgroundBlur: length = Blurs.Length; break;
                    case PackedEffects.Discriminant.LayerBlur: length = Blurs.Length; break;
                    case PackedEffects.Discriminant.Texture: length = Textures.Length; break;
                    case PackedEffects.Discriminant.Noise: length = Noises.Length; break;
                    case PackedEffects.Discriminant.Glass: length = Glasses.Length; break;
                    case PackedEffects.Discriminant.Unknown: length = UnknownEffects.Length; break;
                    default:
                        error = "unknown effect kind " + Kinds[i];
                        return false;
                }
                if (dataIndex < 0 || dataIndex >= length)
                {
                    error = "data index out of range at ref " + i;
                    return false;
                }
            }

            error = null;
            return true;
        }

        public struct NodeEffectEnumerable
        {
            private readonly PackedEffectSet effects;
            private readonly int start;
            private readonly int end;

            internal NodeEffectEnumerable(PackedEffectSet effects, int start, int end)
            {
                this.effects = effects;
                this.start = start;
                this.end = end;
            }

            public int Count
            {
                get { return end - start; }
            }

            public NodeEffectEnumerator GetEnumerator()
            {
                return new NodeEffectEnumerator(effects, start, end);
            }
        }

        public struct NodeEffectEnumerator
        {
            private readonly PackedEffectSet effects;
            private readonly int start;
            private readonly int end;
            private int index;

            internal NodeEffectEnumerator(PackedEffectSet effects, int start, int end)
            {
                this.effects = effects;
                this.start = start;
                this.end = end;
                index = start - 1;
            }

            public PackedEffectRef Current
            {
                get { return effects.RefAt(index); }
            }

            public bool MoveNext()
            {
                index++;
                return index < end;
            }

            public void Reset()
            {
                index = start - 1;
            }
        }

        public struct StageEffectEnumerable
        {
            private readonly PackedEffectSet effects;
            private readonly int start;
            private readonly int end;
            private readonly int stage;

            internal StageEffectEnumerable(PackedEffectSet effects, int start, int end, int stage)
            {
                this.effects = effects;
                this.start = start;
                this.end = end;
                this.stage = stage;
            }

            public StageEffectEnumerator GetEnumerator()
            {
                return new StageEffectEnumerator(effects, start, end, stage);
            }
        }

        public struct StageEffectEnumerator
        {
            private readonly PackedEffectSet effects;
            private readonly int start;
            private readonly int end;
            private readonly int stage;
            private int index;
            private bool backdropEmitted;

            internal StageEffectEnumerator(PackedEffectSet effects, int start, int end, int stage)
            {
                this.effects = effects;
                this.start = start;
                this.end = end;
                this.stage = stage;
                index = start - 1;
                backdropEmitted = false;
            }

            public PackedEffectRef Current
            {
                get { return effects.RefAt(index); }
            }

            public bool MoveNext()
            {
                if (stage == PackedEffects.FillStage || stage == PackedEffects.StrokeStage) return false;
                if (stage == PackedEffects.BackdropStage && backdropEmitted) return false;

                while (true)
                {
                    index++;
                    if (index >= end) return false;
                    int kind = effects.Kinds[index];
                    if (!KindInStage(kind, stage)) continue;
                    if (!effects.IsVisible(kind, effects.DataIndices[index])) continue;
                    if (stage == PackedEffects.BackdropStage) backdropEmitted = true;
                    return true;
                }
            }

            public void Reset()
            {
                index = start - 1;
                backdropEmitted = false;
            }

            private static bool KindInStage(int kind, int stage)
            {
                switch (stage)
                {
                    case PackedEffects.BackdropStage:
                        return kind == PackedEffects.Discriminant.BackgroundBlur || kind == PackedEffects.Discriminant.Glass;
                    case PackedEffects.DropShadowsStage:
                        return kind == PackedEffects.Discriminant.DropShadow;
                    case PackedEffects.InnerShadowsStage:
                        return kind == PackedEffects.Discriminant.InnerShadow;
                    case PackedEffects.TopEffectsStage:
                        return kind == PackedEffects.Discriminant.LayerBlur
                            || kind == PackedEffects.Discriminant.Texture
                            || kind == PackedEffects.Discriminant.Noise;
                    default:
                        return false;
                }
            }
        }
    }

    public sealed class PackedEffectSetBuilder
    {
        private struct Row
        {
            public int Node;
            public int Kind;
            public int DataIndex;
            public int Order;
            public int Sequence;
        }

        private readonly List<Row> rows = new List<Row>();
        private readonly List<InnerShadowData> innerShadows = new List<InnerShadowData>();
        private readonly List<DropShadowData> dropShadows = new List<DropShadowData>();
        private readonly List<BlurData> blurs = new List<BlurData>();
        private readonly List<TextureData> textures = new List<TextureData>();
        private readonly List<NoiseData> noises = new List<NoiseData>();
        private readonly List<GlassData> glasses = new List<GlassData>();
        private readonly List<UnknownEffectData> unknownEffects = new List<UnknownEffectData>();
        private int sequence;

        public int AddInnerShadow(int node, int order, InnerShadowData data)
        {
            innerShadows.Add(data);
            return AddRow(node, PackedEffects.Discriminant.InnerShadow, innerShadows.Count - 1, order);
        }

        public int AddDropShadow(int node, int order, DropShadowData data)
        {
            dropShadows.Add(data);
            return AddRow(node, PackedEffects.Discriminant.DropShadow, dropShadows.Count - 1, order);
        }

        public int AddBackgroundBlur(int node, int order, BlurData data)
        {
            blurs.Add(data);
            return AddRow(node, PackedEffects.Discriminant.BackgroundBlur, blurs.Count - 1, order);
        }

        public int AddLayerBlur(int node, int order, BlurData data)
        {
            blurs.Add(data);
            return AddRow(node, PackedEffects.Discriminant.LayerBlur, blurs.Count - 1, order);
        }

        public int AddTexture(int node, int order, TextureData data)
        {
            textures.Add(data);
            return AddRow(node, PackedEffects.Discriminant.Texture, textures.Count - 1, order);
        }

        public int AddNoise(int node, int order, NoiseData data)
        {
            noises.Add(data);
            return AddRow(node, PackedEffects.Discriminant.Noise, noises.Count - 1, order);
        }

        public int AddGlass(int node, int order, GlassData data)
        {
            glasses.Add(data);
            return AddRow(node, PackedEffects.Discriminant.Glass, glasses.Count - 1, order);
        }

        public int AddUnknown(int node, int order, UnknownEffectData data)
        {
            unknownEffects.Add(data);
            return AddRow(node, PackedEffects.Discriminant.Unknown, unknownEffects.Count - 1, order);
        }

        private int AddRow(int node, int kind, int dataIndex, int order)
        {
            Row row;
            row.Node = node;
            row.Kind = kind;
            row.DataIndex = dataIndex;
            row.Order = order;
            row.Sequence = sequence;
            sequence++;
            rows.Add(row);
            return dataIndex;
        }

        public PackedEffectSet Build()
        {
            List<Row> sorted = new List<Row>(rows);
            sorted.Sort(CompareRows);

            PackedEffectSet result = new PackedEffectSet();
            result.Nodes = new int[sorted.Count];
            result.Kinds = new int[sorted.Count];
            result.DataIndices = new int[sorted.Count];
            result.Orders = new int[sorted.Count];
            for (int i = 0; i < sorted.Count; i++)
            {
                result.Nodes[i] = sorted[i].Node;
                result.Kinds[i] = sorted[i].Kind;
                result.DataIndices[i] = sorted[i].DataIndex;
                result.Orders[i] = sorted[i].Order;
            }

            result.InnerShadows = innerShadows.ToArray();
            result.DropShadows = dropShadows.ToArray();
            result.Blurs = blurs.ToArray();
            result.Textures = textures.ToArray();
            result.Noises = noises.ToArray();
            result.Glasses = glasses.ToArray();
            result.UnknownEffects = unknownEffects.ToArray();
            return result;
        }

        private static int CompareRows(Row a, Row b)
        {
            int node = a.Node.CompareTo(b.Node);
            if (node != 0) return node;
            int order = a.Order.CompareTo(b.Order);
            if (order != 0) return order;
            return a.Sequence.CompareTo(b.Sequence);
        }
    }
}
