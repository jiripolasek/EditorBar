// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Threading;
using Microsoft.CodeAnalysis.Text;

namespace JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

internal static class ConfigurationOutlineParser
{
    public static void Parse(SourceText text, OutlineNode root, OutlineFormat format, CancellationToken cancellationToken, int? locatePosition = null)
    {
        bool toml = format == OutlineFormat.Toml;
        var section = root;
        OutlineNode? continued = null;
        int depth = 0;
        char multiline = '\0';
        int count = 0;
        foreach (var line in text.Lines)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string raw = line.ToString();
            if (continued != null)
            {
                ScanValue(raw, 0, ref depth, ref multiline);
                continued.EndAt(line.EndIncludingLineBreak);
                if (depth == 0 && multiline == '\0')
                {
                    continued = null;
                }

                continue;
            }

            string content = raw.TrimStart();
            if (content.Length == 0 || content[0] is ';' or '#')
            {
                continue;
            }

            int indent = raw.Length - content.Length;
            bool header = content[0] == '[';
            int first = 0;
            int end;
            if (header)
            {
                first = toml && content.StartsWith("[[", StringComparison.Ordinal) ? 2 : 1;
                end = toml ? FindUnquoted(content, ']') : content.LastIndexOf(']');
                if (first == 2 && (end < 0 || end + 1 >= content.Length || content[end + 1] != ']'))
                {
                    continue;
                }
            }
            else
            {
                end = toml ? FindUnquoted(content, '=') : content.IndexOfAny(['=', ':']);
            }

            if (end <= first)
            {
                continue;
            }

            string name = content.Substring(first, end - first).Trim();
            if (name.Length == 0)
            {
                continue;
            }

            if (count == OutlineParser.MaxNodes && !locatePosition.HasValue)
            {
                root.IsTruncated = true;
                if (section != root)
                {
                    section.EndAt(line.Start);
                    section.IsTruncated = !header;
                }

                break;
            }

            count++;
            int nameStart = line.Start + indent + content.IndexOf(name, first, StringComparison.Ordinal);
            var span = new AnchorPointTextSpan(nameStart, name.Length);
            if (header)
            {
                if (section != root)
                {
                    section.EndAt(line.Start);
                }

                section = new OutlineNode(name, OutlineKind.Section, span, line.Start, text.Length);
                root.Add(section, locatePosition);
            }
            else
            {
                var property = new OutlineNode(name, OutlineKind.Property, span, line.Start, line.EndIncludingLineBreak);
                section.Add(property, locatePosition);
                if (toml)
                {
                    ScanValue(content, end + 1, ref depth, ref multiline);
                    if (depth > 0 || multiline != '\0')
                    {
                        continued = property;
                    }
                }
            }
        }
    }

    private static int FindUnquoted(string text, char delimiter)
    {
        char quote = '\0';
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quote != '\0')
            {
                if (quote == '"' && c == '\\')
                {
                    i++;
                }
                else if (c == quote)
                {
                    quote = '\0';
                }
            }
            else if (c is '"' or '\'')
            {
                quote = c;
            }
            else if (c == delimiter)
            {
                return i;
            }
            else if (c == '#')
            {
                break;
            }
        }

        return -1;
    }

    private static void ScanValue(string text, int start, ref int depth, ref char multiline)
    {
        char quote = multiline;
        for (int i = start; i < text.Length; i++)
        {
            char c = text[i];
            if (quote == '"' && c == '\\')
            {
                i++;
            }
            else if (c is '"' or '\'' && (quote == '\0' || quote == c))
            {
                bool triple = i + 2 < text.Length && text[i + 1] == c && text[i + 2] == c;
                if (triple && (quote == '\0' || multiline != '\0'))
                {
                    quote = multiline = multiline == '\0' ? c : '\0';
                    i += 2;
                }
                else if (multiline == '\0')
                {
                    quote = quote == '\0' ? c : '\0';
                }
            }
            else if (quote == '\0')
            {
                if (c == '#')
                {
                    break;
                }

                if (c == '[')
                {
                    depth++;
                }
                else if (c == ']' && depth > 0)
                {
                    depth--;
                }
            }
        }
    }
}
