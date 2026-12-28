// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Xunit;

namespace JPSoftworks.EditorBar.Roslyn.Tests;

public sealed class OutlinePopupPageTests
{
    [Theory]
    [InlineData(20, 2)]
    [InlineData(21, 6)]
    public void PagesToTheCaretAndBackWithoutChangingTheOutline(int width, int levelsPerPage)
    {
        var (root, caret) = Nested(Enumerable.Repeat(width, 12).ToArray());
        var path = root.PathAt(caret).ToArray();
        var page = Assert.IsType<OutlinePopupPage>(OutlinePopupPage.Create(root, caret));

        // At 21 siblings the last range and its single row use two visual levels.
        int end = path.Length;
        while (true)
        {
            Assert.Same(path[end - 1], page.Target);
            int start = page.Root == root ? 0 : Array.IndexOf(path, page.Root) + 1;
            Assert.InRange(end - start, 1, levelsPerPage);
            if (start == 0)
            {
                Assert.Same(root, page.Root);
                Assert.Null(page.Previous);
                break;
            }

            end = start;
            page = Assert.IsType<OutlinePopupPage>(page.Previous);
        }

        Assert.Equal(path, root.PathAt(caret));
        Assert.All(path.Take(path.Length - 1), node => Assert.Equal(width, node.Children.Count));
        Assert.Null(OutlinePopupPage.Create(root, 0));
    }

    [Fact]
    public void StartsAnotherPageOnlyWhenTheNextLevelExceedsTheBudget()
    {
        var (exact, caret) = Nested(16, 16, 16);
        Assert.Null(OutlinePopupPage.Create(exact, caret));
        var (over, next) = Nested(16, 16, 17);
        var page = Assert.IsType<OutlinePopupPage>(OutlinePopupPage.Create(over, next));
        Assert.NotNull(page.Previous);
        Assert.Same(over.PathAt(next).Last(), page.Target);
    }

    [Fact]
    public void KeepsTheActiveContainerOnTheFirstPageWhenOnlyItsChildrenWouldOverflow()
    {
        var (root, caret) = Nested(20, 20, 20);
        var container = root.PathAt(caret).ElementAt(1);
        var page = Assert.IsType<OutlinePopupPage>(OutlinePopupPage.Create(root, container.NameSpan.Start));
        Assert.Same(root, page.Root);
        Assert.Same(container, page.Target);
        Assert.Null(page.Previous);
        Assert.Equal(20, container.Children.Count);
    }

    [Fact]
    public void CountsOnlyTheExpandedRangesInALargeArray()
    {
        string text = "[" + string.Concat(Enumerable.Repeat("0,", 9999)) + "1]";
        var root = OutlineParser.Parse(OutlineFormat.Json, text);
        int caret = text.IndexOf('1');
        Assert.Equal("[9999]", Assert.Single(root.PathAt(caret)).Name);
        Assert.Null(OutlinePopupPage.Create(root, caret));
    }

    private static (OutlineNode Root, int Caret) Nested(params int[] widths)
    {
        string prefix = string.Concat(widths.Select(width =>
            "{" + string.Concat(Enumerable.Range(1, width - 1).Select(i => $"\"k{i}\":0,")) + "\"nested\":"));
        string text = prefix + "1" + new string('}', widths.Length);
        return (OutlineParser.Parse(OutlineFormat.Json, text), prefix.Length);
    }
}
