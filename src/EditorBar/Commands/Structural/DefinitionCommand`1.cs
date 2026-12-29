// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using Community.VisualStudio.Toolkit;
using JPSoftworks.EditorBar.Commands.Abstractions;
using JPSoftworks.EditorBar.Helpers;
using JPSoftworks.EditorBar.Services;
using JPSoftworks.EditorBar.Services.StructureProviders;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;

namespace JPSoftworks.EditorBar.Commands;

internal abstract class DefinitionCommand<TCommand>(bool copy)
    : BaseMenuContextCommand<StructureBreadcrumbMenuContext, TCommand>
    where TCommand : class, new()
{
    protected override void BeforeQueryStatus(EventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        base.BeforeQueryStatus(e);
        var context = this.ActiveContext;
        this.Command.Visible = context?.Outline != null || context?.XmlElement != null ||
            context?.CurrentBreadcrumb?.AnchorPoint is SymbolAnchorPoint { Symbol.Language: LanguageNames.CSharp };
        this.Command.Enabled = this.Command.Visible && context?.CurrentTextView is { IsClosed: false } &&
            context.Outline?.Root.IsTruncated != true && context.Validate() &&
            context.XmlElement?.Source.Definition.IsEmpty != true;
    }

    protected override async Task ExecuteCoreAsync(StructureBreadcrumbMenuContext context)
    {
        await ThreadHelper.JoinableTaskFactory!.SwitchToMainThreadAsync();
        if (context.CurrentTextView is not { IsClosed: false, TextSnapshot: { } snapshot } view || !context.Validate())
        {
            return;
        }

        if (context.XmlElement != null || context.Outline != null)
        {
            var definition = context.XmlElement?.Source.Definition ??
                OutlineSymbolText.Definition(context.Outline!.Root, index => snapshot[index]);
            if (definition is { IsEmpty: false } span)
            {
                await this.ApplyAsync(view, new SnapshotSpan(snapshot, span.Start, span.Length));
            }

            return;
        }

        if (context.CurrentBreadcrumb?.AnchorPoint is not SymbolAnchorPoint { Location.SourceTree: { } tree } anchor ||
            await CSharpDefinition.GetSpanAsync(anchor.Symbol, anchor.Location) is not { IsEmpty: false } declaration)
        {
            return;
        }

        var source = await tree.GetTextAsync();
        await ThreadHelper.JoinableTaskFactory!.SwitchToMainThreadAsync();
        if (view.IsClosed || view.TextSnapshot != snapshot)
        {
            return;
        }

        // A member of a partial type can be in another document.
        if (!PathUtils.Equals(view.TextBuffer!.GetFileName(), anchor.FilePath))
        {
            if (!Workspace.TryGetWorkspace(view.TextBuffer.AsTextContainer(), out var workspace) ||
                workspace.CurrentSolution.GetDocument(tree) == null)
            {
                return;
            }

            if (copy)
            {
                await CopyAsync(source.ToString(declaration));
                return;
            }

            var target = await Navigator.TryOpenDocumentViewAsync(anchor.FilePath);
            if (target?.TextView is not { } other)
            {
                return;
            }

            if (target.WindowFrame != null)
            {
                await target.WindowFrame.ShowAsync();
            }

            view = other;
        }

        if (view.IsClosed || view.TextSnapshot is not { } current ||
            !PathUtils.Equals(view.TextBuffer!.GetFileName(), anchor.FilePath))
        {
            return;
        }

        // Comparing distinct text versions can read the entire file.
        var text = view.TextBuffer.AsTextContainer().CurrentText;
        if (ReferenceEquals(source, text) || await Task.Run(() => source.ContentEquals(text)))
        {
            await this.ApplyAsync(view, new SnapshotSpan(current, declaration.Start, declaration.Length));
        }
    }

    private async Task ApplyAsync(IWpfTextView view, SnapshotSpan span)
    {
        await ThreadHelper.JoinableTaskFactory!.SwitchToMainThreadAsync();
        if (view.IsClosed || view.TextSnapshot != span.Snapshot)
        {
            return;
        }

        if (copy)
        {
            await CopyAsync(span.GetText()!);
            return;
        }

        view.Selection!.Mode = TextSelectionMode.Stream;
        view.Selection.Select(span, isReversed: true);
        view.Caret!.MoveTo(span.Start);
        view.ViewScroller!.EnsureSpanVisible(new SnapshotSpan(span.Start, 1));
        view.VisualElement!.Focus();
    }

    private static Task CopyAsync(string text) => ClipboardHelper.SetTextAsync(text, "Definition copied to clipboard");
}
