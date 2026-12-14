// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Windows;
using System.Windows.Markup;

namespace JPSoftworks.EditorBar.Presentation;

/// <summary>Uses the shell theme when a Visual Studio resource dictionary is available.</summary>
[MarkupExtensionReturnType(typeof(Style))]
public sealed class DialogStyleExtension : MarkupExtension
{
    private readonly object _key;

    /// <summary>Initializes a new instance of the <see cref="DialogStyleExtension"/> class.</summary>
    public DialogStyleExtension(object key)
    {
        this._key = key;
    }

    /// <inheritdoc />
    public override object? ProvideValue(IServiceProvider serviceProvider) =>
        Application.Current?.TryFindResource(this._key) as Style;
}
