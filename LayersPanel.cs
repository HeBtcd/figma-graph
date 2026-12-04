using System;
using System.Collections.Generic;
namespace FigmaGraph
{
    public static class LayersPanel
    {
        public const string ChromeMask = " Mask";
        public const string ChromeLocked = " Toggle layer locking";
        public const string ChromeHidden = " Toggle layer visibility";
        public const int RowHeightPx = 32;
        public struct Node
        {
            public string Id;
            public string Name;
            public string Type;
            public bool Visible;
            public bool Locked;
            public bool IsMask;
            public List<Node> Children;
        }
        public struct Row
        {
            public string Id;
            public string Name;
            public string Type;
            public int Depth;
            public bool Expanded;
            public bool HasChildren;
            public string Text;
        }
        public static string RowText(string name, bool isMask, bool locked, bool visible)
        {
            string t = name ?? "";
            if (isMask) t += ChromeMask;
            if (locked) t += ChromeLocked;
            if (!visible) t += ChromeHidden;
            return t;
        }
        public static List<Row> Rows(Node page, Func<string, bool> collapsed)
        {
            if (collapsed == null) collapsed = _ => false;
            List<Row> rows = new List<Row>();
            if (page.Children == null) return rows;
            for (int i = page.Children.Count - 1; i >= 0; i--)
                Walk(page.Children[i], 1, collapsed, rows);
            return rows;
        }
        static void Walk(Node node, int depth, Func<string, bool> collapsed, List<Row> rows)
        {
            bool hasChildren = node.Children != null && node.Children.Count > 0;
            bool expanded = hasChildren && !collapsed(node.Id);
            rows.Add(new Row
            {
                Id = node.Id,
                Name = node.Name,
                Type = node.Type,
                Depth = depth,
                Expanded = expanded,
                HasChildren = hasChildren,
                Text = RowText(node.Name, node.IsMask, node.Locked, node.Visible),
            });
            if (!expanded) return;
            for (int i = node.Children.Count - 1; i >= 0; i--)
                Walk(node.Children[i], depth + 1, collapsed, rows);
        }
        public static bool Appears(string type)
        {
            return type != "DOCUMENT" && type != "CANVAS";
        }
    }
}
