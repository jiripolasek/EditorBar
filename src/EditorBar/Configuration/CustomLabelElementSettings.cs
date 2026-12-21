// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Text.RegularExpressions;

namespace JPSoftworks.EditorBar.Configuration;

internal sealed record CustomLabelElementSettings(string Text, bool ExpandVariables = false) : LayoutElementSettings
{
    internal const string FileName = "$(FileName)";
    internal const string SolutionName = "$(SolutionName)";
    internal const string GitRepository = "$(GitRepository)";
    internal const string GitBranch = "$(GitBranch)";

    private static readonly Regex Variable = new(@"%[\w.()-]+%|\$\([a-zA-Z]+\)");
    private static readonly Regex LineBreaks = new(@"[\p{Cc}\u2028\u2029]+");

    internal bool UsesSolution => this.ExpandVariables && this.Contains(SolutionName);

    internal bool UsesGit => this.ExpandVariables && (this.Contains(GitRepository) || this.Contains(GitBranch));

    internal string Preview() => this.Render("SampleDocument.cs", "SampleSolution", "Repository", "feature/search");

    internal string Render(string? fileName, string? solutionName, string? repository, string? branch)
    {
        if (!this.ExpandVariables)
        {
            return this.Text;
        }

        // Substitute once so values containing other variables stay literal.
        var text = Variable.Replace(this.Text, match =>
        {
            var token = match.Value;
            if (token[0] == '%')
            {
                return Environment.GetEnvironmentVariable(token.Substring(1, token.Length - 2)) ?? token;
            }

            return token switch
            {
                _ when token.Equals(FileName, StringComparison.OrdinalIgnoreCase) => fileName ?? string.Empty,
                _ when token.Equals(SolutionName, StringComparison.OrdinalIgnoreCase) => solutionName ?? string.Empty,
                _ when token.Equals(GitRepository, StringComparison.OrdinalIgnoreCase) => repository ?? string.Empty,
                _ when token.Equals(GitBranch, StringComparison.OrdinalIgnoreCase) => branch ?? string.Empty,
                _ => token,
            };
        });
        return LineBreaks.Replace(text, " ");
    }

    private bool Contains(string token) => this.Text.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0;
}
