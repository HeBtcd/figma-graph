using System;
using System.Collections.Generic;
using System.Linq;
namespace LiveGraph
{
    public static class TransformClip
    {
        private static readonly Dictionary<string, int> SpaceConversions = new Dictionary<string, int>
        {
            { "nodeToTileSpace", 19 },
            { "tileToNodeSpace", 22 },
            { "tileUVToNodeSpace", 6 },
            { "objectSpaceToViewportSpace", 1 },
            { "uToClipSpaceTransform", 1 },
            { "scaleToUnadjust", 9 },
        };
        private static readonly Dictionary<string, int> ClipRelated = new Dictionary<string, int>
        {
            { "_centeredMaskRectCoords", 4 },
            { "maskBounds", 4 },
            { "maskCornerRadius", 5 },
            { "maskHalfSize", 3 },
            { "maskTextureSize", 15 },
            { "texture0UvSpaceScissor", 6 },
            { "texture1UvSpaceScissor", 6 },
            { "textureMaskDirectComposite", 10 },
            { "uToClipSpaceTransform", 1 },
            { "uUvHotspotClippingRect", 3 },
            { "useAAAMask", 10 },
            { "useBinaryKnockoutMask", 5 },
        };
        public const int Programs = 398;
        public const int DistinctUniforms = 614;
        private static readonly string[] Spaces =
        {
            "node", "tile", "tileUV", "object", "viewport", "clip", "scale", "unadjust", "u",
        };
        public static int ProgramCount(string name)
        {
            int n;
            if (SpaceConversions.TryGetValue(name, out n)) return n;
            if (ClipRelated.TryGetValue(name, out n)) return n;
            return 0;
        }
        private static string Canon(string word)
        {
            foreach (string s in Spaces)
            {
                if (string.Equals(s, word, StringComparison.OrdinalIgnoreCase)) return s;
            }
            return null;
        }
        public static bool TrySplitConversion(string name, out string from, out string to)
        {
            from = null;
            to = null;
            if (string.IsNullOrEmpty(name)) return false;
            string[] parts = name.Split(new[] { "To" }, StringSplitOptions.None);
            for (int i = 1; i < parts.Length; i++)
            {
                string left = string.Join("To", parts.Take(i));
                if (left.EndsWith("Space", StringComparison.Ordinal)) left = left.Substring(0, left.Length - 5);
                string f = Canon(left);
                if (f == null) continue;
                string right = string.Join("To", parts.Skip(i));
                string stem = StripQualifiers(right);
                string t = Canon(stem);
                if (t == null) return false;
                from = f;
                to = t;
                return true;
            }
            return false;
        }
        private static string StripQualifiers(string right)
        {
            string s = right;
            if (s.EndsWith("SpaceTransform", StringComparison.Ordinal))
            {
                s = s.Substring(0, s.Length - "SpaceTransform".Length);
            }
            else if (s.EndsWith("Transform", StringComparison.Ordinal))
            {
                s = s.Substring(0, s.Length - "Transform".Length);
            }
            else if (s.EndsWith("Space", StringComparison.Ordinal))
            {
                s = s.Substring(0, s.Length - "Space".Length);
            }
            return s;
        }
        public struct Conversion
        {
            public string Name;
            public string From;
            public string To;
            public int Programs;
        }
        public static List<Conversion> Conversions()
        {
            var outList = new List<Conversion>();
            var unresolved = new List<string>();
            foreach (string name in SpaceConversions.Keys.OrderBy(x => x, StringComparer.Ordinal))
            {
                string f, t;
                if (!TrySplitConversion(name, out f, out t)) { unresolved.Add(name); continue; }
                outList.Add(new Conversion
                {
                    Name = name, From = f, To = t, Programs = SpaceConversions[name],
                });
            }
            if (unresolved.Count > 0)
            {
                throw new InvalidOperationException(
                    "transform-clip: " + unresolved.Count + " conversion name(s) not resolved: " +
                    string.Join(", ", unresolved));
            }
            return outList;
        }
        public static List<Conversion> ConversionsFrom(string space)
        {
            return Conversions().Where(c => c.From == space).ToList();
        }
        public struct Mechanism
        {
            public string Id;
            public string What;
            public List<KeyValuePair<string, int>> Uniforms;
        }
        public static List<Mechanism> ClipMechanisms()
        {
            var groups = new List<Mechanism>
            {
                Group("scissor", "A rectangle in texture UV space. It bounds a sampling region rather than an output region, which is why it appears once per texture.", n => n.IndexOf("scissor", StringComparison.OrdinalIgnoreCase) >= 0),
                Group("mask-texture", "A mask supplied as a texture, with its own size and bounds. Coverage comes from the texture's value, so the shape can be arbitrary.", n => n.Contains("maskTextureSize") || n.Contains("maskBounds") || n.Contains("maskHalfSize") || n.Contains("centeredMaskRectCoords") || n.Contains("textureMaskDirectComposite")),
                Group("corner-radius", "A radius, so the clipped shape is a rounded rectangle. This is why no clip path property exists: the rounding is a radius on a mask rather than a path object.", n => n.Contains("maskCornerRadius")),
                Group("mask-mode", "Which predicate the mask applies. Three modes are named in the corpus: alpha, outline and luminance.", n => n.Contains("useAAAMask") || n.Contains("useBinaryKnockoutMask")),
                Group("prototype-hotspot", "A clipping rectangle for prototype hotspots, which is a UI affordance rather than document content.", n => n.Contains("uUvHotspotClippingRect")),
            };
            return groups.Where(g => g.Uniforms.Count > 0).ToList();
        }
        private static Mechanism Group(string id, string what, Func<string, bool> matches)
        {
            var uniforms = ClipRelated.Keys
                .Where(matches)
                .OrderBy(x => x, StringComparer.Ordinal)
                .Select(n => new KeyValuePair<string, int>(n.TrimStart('_'), ClipRelated[n]))
                .ToList();
            return new Mechanism { Id = id, What = what, Uniforms = uniforms };
        }
    }
}