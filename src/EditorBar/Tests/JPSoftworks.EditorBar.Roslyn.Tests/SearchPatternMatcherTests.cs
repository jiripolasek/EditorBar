// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Helpers;
using Xunit;

namespace JPSoftworks.EditorBar.Roslyn.Tests;

public sealed class SearchPatternMatcherTests
{
    [Theory]
    [InlineData("*9999", "Chapter 9999 appendix", true)]
    [InlineData("*9999", "Chapter 999", false)]
    [InlineData("***", null, true)]
    [InlineData("*?*", "", false)]
    [InlineData("**a***b**", "xABy", true)]
    [InlineData("**a***b**", "b then a", false)]
    [InlineData("*a**?***b*", "xA\nBy", true)]
    [InlineData("*a**?***b*", "ab", false)]
    [InlineData("*ab*", "a\0b", false)]
    [InlineData(@"**a.b[42](c)+^{x}$|\**", @"a.b[42](c)+^{x}$\trailing", false)]
    [InlineData(@"**a.b[42](c)+^{x}$|\**", @"left a.b[42](c)+^{x}$|\ right", true)]
    [InlineData("*a.b*", "axb", false)]
    public void WildcardsMatchSubstringsAndTreatRegexPunctuationLiterally(string pattern, string? candidate, bool expected)
    {
        Assert.Equal(expected, new SearchPatternMatcher(pattern).IsMatch(candidate));
        Assert.Equal(expected, new SearchPatternMatcher(pattern, TimeSpan.FromMilliseconds(50)).IsMatch(candidate));
    }
}
