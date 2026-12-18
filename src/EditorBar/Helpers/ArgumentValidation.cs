// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Runtime.CompilerServices;

namespace JPSoftworks.EditorBar.Helpers;

// VS 17.4 requires explicit argument names in Microsoft.VisualStudio.Validation.
internal static class ArgumentValidation
{
    internal static T NotNull<T>(T value, [CallerArgumentExpression(nameof(value))] string? name = null)
        where T : class => Microsoft.Requires.NotNull(value, name);

    internal static T NotNullAllowStructs<T>(T value, [CallerArgumentExpression(nameof(value))] string? name = null) =>
        Microsoft.Requires.NotNullAllowStructs(value, name);

    internal static void NotNullOrEmpty(string value, [CallerArgumentExpression(nameof(value))] string? name = null) =>
        Microsoft.Requires.NotNullOrEmpty(value, name);

    internal static void NotNullOrWhiteSpace(string value, [CallerArgumentExpression(nameof(value))] string? name = null) =>
        Microsoft.Requires.NotNullOrWhiteSpace(value, name);

    internal static void Argument(bool condition, string name, string message) =>
        Microsoft.Requires.Argument(condition, name, message);
}
