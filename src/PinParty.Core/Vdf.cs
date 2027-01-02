using System;
using System.Collections.Generic;
using System.Text;

namespace PinParty.Core
{
    /// <summary>A node in one of Steam's text configuration files.</summary>
    public sealed class VdfNode
    {
        public string Value;
        public readonly List<KeyValuePair<string, VdfNode>> Children = new List<KeyValuePair<string, VdfNode>>();

        public VdfNode this[string key]
        {
            get
            {
                foreach (var child in Children)
                    if (string.Equals(child.Key, key, StringComparison.OrdinalIgnoreCase)) return child.Value;
                return null;
            }
        }
    }

    /// <summary>Reads the subset of Valve's KeyValues format that Steam writes.</summary>
    public static class Vdf
    {
        public static VdfNode Parse(string text)
        {
            int pos = 0;
            return ReadChildren(text, ref pos, 0);
        }

        static VdfNode ReadChildren(string text, ref int pos, int depth)
        {
            if (depth > 32) throw new FormatException("Steam file is nested too deeply.");
            var node = new VdfNode();
            while (true)
            {
                string key = Next(text, ref pos, out bool quoted);
                if (key == null)
                {
                    if (depth > 0) throw new FormatException("Steam file ended early.");
                    return node;
                }
                if (!quoted && key == "}")
                {
                    if (depth == 0) throw new FormatException("Unexpected } in Steam file.");
                    return node;
                }
                string value = Next(text, ref pos, out quoted);
                if (value == null) throw new FormatException("Steam file ended early.");
                node.Children.Add(new KeyValuePair<string, VdfNode>(key,
                    !quoted && value == "{" ? ReadChildren(text, ref pos, depth + 1) : new VdfNode { Value = value }));
            }
        }

        static string Next(string text, ref int pos, out bool quoted)
        {
            quoted = false;
            while (pos < text.Length)
            {
                if (char.IsWhiteSpace(text[pos]) || text[pos] == '\uFEFF') pos++;
                else if (text[pos] == '/' && pos + 1 < text.Length && text[pos + 1] == '/')
                    while (pos < text.Length && text[pos] != '\n') pos++;
                else break;
            }
            if (pos >= text.Length) return null;
            if (text[pos] == '{' || text[pos] == '}') return text[pos++].ToString();
            var token = new StringBuilder();
            if (text[pos] == '"')
            {
                quoted = true;
                for (pos++; pos < text.Length && text[pos] != '"'; pos++)
                {
                    if (text[pos] == '\\' && pos + 1 < text.Length && (text[pos + 1] == '\\' || text[pos + 1] == '"')) pos++;
                    token.Append(text[pos]);
                }
                if (pos++ >= text.Length) throw new FormatException("Steam file ended early.");
                return token.ToString();
            }
            while (pos < text.Length && !char.IsWhiteSpace(text[pos]) && "{}\"".IndexOf(text[pos]) < 0) token.Append(text[pos++]);
            return token.ToString();
        }
    }
}
