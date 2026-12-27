// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.ComponentModel.Composition;
using JPSoftworks.EditorBar.Helpers;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using JPSoftworks.EditorBar.Services.StructureProviders.Xml;
using Microsoft.CodeAnalysis;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Utilities;

namespace JPSoftworks.EditorBar.Services.StructureProviders.Outline;

[Export(typeof(IStructureProviderFactory))]
[Name(nameof(OutlineStructureProviderFactory))]
[Order(Before = nameof(XmlStructureProviderFactory))]
internal sealed class OutlineStructureProviderFactory : IStructureProviderFactory
{
    public bool CanHandle(ITextView textView, Workspace? workspace) =>
        OutlineParser.GetFormat(textView.GetTextDocumentFromDocumentBuffer()?.FilePath, GetContentType(textView)).HasValue;

    public IStructureProvider Create(ITextView textView)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        return Acquire(textView, forWindow: false) ?? throw new InvalidOperationException();
    }

    internal static OutlineStructureProvider? Acquire(ITextView textView, bool forWindow)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var path = textView.GetTextDocumentFromDocumentBuffer()?.FilePath;
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        var contentType = GetContentType(textView);
        var format = forWindow
            ? OutlineParser.GetWindowFormat(path!, contentType)
            : OutlineParser.GetFormat(path, contentType);
        return format.HasValue ? OutlineStructureProvider.Acquire(textView, WithProjectHint(format.Value, path!)) : null;
    }

    internal static OutlineFormat WithProjectHint(OutlineFormat format, string path)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        return format == OutlineFormat.Sql ? SqlDialect.WithProject(format, GetProjectPath(path)) : format;
    }

    private static string? GetProjectPath(string path)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        try
        {
            if (VsShellUtilities.IsDocumentOpen(ServiceProvider.GlobalProvider, path, Guid.Empty, out var hierarchy, out _, out _) &&
                hierarchy != null && ErrorHandler.Succeeded(hierarchy.GetCanonicalName(VSConstants.VSITEMID_ROOT, out var project)))
            {
                return project;
            }
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            // The project can unload while the document remains open.
        }

        return null;
    }

    private static string? GetContentType(ITextView textView)
    {
        var type = textView.TextBuffer?.ContentType;
        return type?.IsOfType("xml") == true ? "xml" : type?.TypeName;
    }
}
