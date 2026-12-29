// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Text.RegularExpressions;
using System.Threading;
using JPSoftworks.EditorBar.Helpers;

namespace JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

internal sealed class OutlineSearch
{
    internal const int MaxMatches = 100;
    internal const int MaxTreeDepth = 12;
    internal const int MaxTreeRows = 32;

    public List<OutlineNode[]> Matches { get; } = [];

    public HashSet<OutlineNode> Visible { get; } = [];

    public bool PreferList { get; private set; }

    public string? Notice { get; private set; }

    public static OutlineSearch Run(OutlineNode parent, string filter, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (filter.Length > 256)
        {
            return new OutlineSearch { Notice = "Use a shorter filter." };
        }

        var result = new OutlineSearch();
        var matcher = new SearchPatternMatcher(filter, TimeSpan.FromMilliseconds(50));
        var path = new List<OutlineNode>();
        try
        {
            Visit(parent);
        }
        catch (RegexMatchTimeoutException)
        {
            return new OutlineSearch { Notice = "Try a simpler wildcard pattern." };
        }

        return result;

        bool Visit(OutlineNode node)
        {
            foreach (var child in node.Children)
            {
                cancellationToken.ThrowIfCancellationRequested();
                path.Add(child);
                if (matcher.IsMatch(child.Name) || (child.Signature is { Length: > 0 } signature && matcher.IsMatch(signature)))
                {
                    if (result.Matches.Count == MaxMatches)
                    {
                        result.Notice = $"First {MaxMatches} matches. Refine the filter for more.";
                        return false;
                    }

                    result.Matches.Add(path.ToArray());
                    result.Visible.UnionWith(path);
                    if (path.Count > MaxTreeDepth || result.Visible.Count > MaxTreeRows)
                    {
                        result.PreferList = true;
                    }
                }

                if (child.Children.Count > 0 && !Visit(child))
                {
                    return false;
                }

                path.RemoveAt(path.Count - 1);
            }

            return true;
        }
    }
}
