// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using Community.VisualStudio.Toolkit;
using JPSoftworks.EditorBar.Commands.Abstractions;
using JPSoftworks.EditorBar.Controls;
using JPSoftworks.EditorBar.Helpers;
using JPSoftworks.EditorBar.Services.StructureProviders;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Text;

namespace JPSoftworks.EditorBar.Commands;

[Command(PackageGuids.EditorBarCmdSetString, PackageIds.LocateInOutlineCommand)]
[UsedImplicitly]
internal sealed class LocateInOutlineCommand : BaseCommand<LocateInOutlineCommand>
{
    private IMenuContextService? _menus;

    private FileActionMenuContext? FileContext => this._menus?.GetActiveContext<FileActionMenuContext>(
        new MenuId(PackageGuids.EditorBarCmdSet, PackageIds.EditorBarFileActionMenu));

    private StructureBreadcrumbMenuContext? StructureContext => this._menus?.GetActiveContext<StructureBreadcrumbMenuContext>(
        new MenuId(PackageGuids.EditorBarCmdSet, PackageIds.EditorBarTypeBreadcrumbMenu));

    protected override async Task InitializeCompletedAsync()
    {
        await base.InitializeCompletedAsync();
        this._menus = await this.Package.GetServiceAsync<IMenuContextService, IMenuContextService>();
    }

    protected override void BeforeQueryStatus(EventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        base.BeforeQueryStatus(e);

        // Outline rows share the symbol menu but are already in the outline.
        this.Command.Visible = this.StructureContext is { } context
            ? CanLocate(context)
            : this.FileContext is not { } file ||
                (file.View is { IsClosed: false } view && OutlineStructureProviderFactory.IsStructureEnabled(view));
    }

    private static bool CanLocate(StructureBreadcrumbMenuContext context)
    {
        if (context.CurrentTextView is not { IsClosed: false } view || !OutlineStructureProviderFactory.IsStructureEnabled(view) ||
            context.CurrentBreadcrumb?.AnchorPoint is not { } anchor || !context.Validate())
        {
            return false;
        }

        if (context.Outline != null)
        {
            return true;
        }

        return view.TextSnapshot.Length <= OutlineParser.MaxLength &&
            (context.XmlElement != null ||
             (anchor is SymbolAnchorPoint { Location.IsInSource: true, Symbol.Language: LanguageNames.CSharp or LanguageNames.VisualBasic } &&
              PathUtils.Equals(view.TextBuffer!.GetFileName(), anchor.FilePath)));
    }

    protected override void Execute(object sender, EventArgs e)
    {
        // VS releases the menu context as soon as the command returns.
        this.LocateAsync(this.StructureContext, this.FileContext).FireAndForget();
    }

    private async Task LocateAsync(StructureBreadcrumbMenuContext? context, FileActionMenuContext? file)
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        var view = context?.CurrentTextView ?? file?.View;
        SnapshotSpan? target = null;
        if (context != null)
        {
            if (!CanLocate(context))
            {
                return;
            }

            var snapshot = view!.TextSnapshot;
            var span = await GetTargetAsync(context, snapshot);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (span == null || view.IsClosed || view.TextSnapshot != snapshot || !context.Validate())
            {
                return;
            }

            target = new SnapshotSpan(snapshot, span.Value.Start, span.Value.Length);
        }
        else if (file != null && (view is not { IsClosed: false } || !OutlineStructureProviderFactory.IsStructureEnabled(view)))
        {
            return;
        }

        view?.VisualElement?.Focus();

        var pane = await this.Package.ShowToolWindowAsync(typeof(DocumentOutlineWindow), 0, true, this.Package.DisposalToken);
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        if (pane is DocumentOutlineWindow outline)
        {
            await outline.LocateAsync(target);
        }
    }

    private static async Task<AnchorPointTextSpan?> GetTargetAsync(StructureBreadcrumbMenuContext context, ITextSnapshot snapshot)
    {
        if (context.Outline is { } outline)
        {
            return outline.Root.NameSpan;
        }

        var anchor = context.CurrentBreadcrumb!.AnchorPoint;
        if (anchor is SymbolAnchorPoint symbol)
        {
            var text = snapshot.TextBuffer!.AsTextContainer().CurrentText;
            var source = await symbol.Location.SourceTree!.GetTextAsync();
            if (!ReferenceEquals(text, source) && !await Task.Run(() => text.ContentEquals(source)))
            {
                return null;
            }

            // The synthesized entry point can span the whole compilation unit.
            if (symbol.Symbol is IMethodSymbol { Name: CSharpDefinition.TopLevelStatementMainMethodName })
            {
                var statements = await CSharpDefinition.GetSpanAsync(symbol.Symbol, symbol.Location);
                return statements is { } span ? new AnchorPointTextSpan(span.Start, span.Length) : null;
            }
        }

        return anchor.TextSpan;
    }
}
