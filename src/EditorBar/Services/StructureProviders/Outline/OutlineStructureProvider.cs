// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Threading;
using System.Windows.Threading;
using JPSoftworks.EditorBar.Helpers;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using JPSoftworks.EditorBar.Services.StructureProviders.Xml;
using Microsoft;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Microsoft.CodeAnalysis.VisualBasic;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.Imaging.Interop;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;

namespace JPSoftworks.EditorBar.Services.StructureProviders.Outline;

internal sealed class OutlineStructureProvider : BaseStructureProvider, IHierarchicalStructureProvider
{
    private static readonly Guid MarkdownHeadingImages = new("667d4e20-b0a4-42cc-8f82-230e41ffa078");

    private readonly CompositeDisposable _subscriptions = [];
    private readonly string _filePath;
    private readonly OutlineFormat _format;
    private readonly object? _documentKey;
    private ITextSnapshot? _snapshot;
    private OutlineNode? _root;
    private OutlineDialect _dialect;

    private int _owners = 1;

    public bool SupportsHierarchy { get; }

    internal int SizeLimit => this._format.UsesWorker() ? OutlineProtocol.MaxCharacters : OutlineParser.MaxLength;

    private OutlineStructureProvider(ITextView textView, OutlineFormat format)
        : base(textView)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this._format = format;
        this._documentKey = format.UsesWorker() ? new object() : null;
        this.SupportsHierarchy = format is not (OutlineFormat.Ini or OutlineFormat.EditorConfig or OutlineFormat.Toml);
        var textDocument = textView.GetTextDocumentFromDocumentBuffer()!;
        this._filePath = textDocument.FilePath!;
        var dialects = format.HasDialect(this._filePath)
            ? OutlineDialectPreference.For(textDocument, format).Changes
            : Observable.Return(OutlineDialect.Automatic);
        var dispatcher = Dispatcher.CurrentDispatcher;
        this.ContentChanged
            .Select(static point => point.Snapshot!)
            .StartWith(textView.TextSnapshot!)
            .DistinctUntilChanged()
            .CombineLatest(dialects, static (snapshot, dialect) => (snapshot, dialect))
            .Select((request, index) => Observable.FromAsync(ct =>
                    Task.Run(() => this.ParseAsync(request.snapshot, format, request.dialect, index == 0, ct), ct))
                .Select(result => (result.Snapshot, result.Root, request.dialect))
                .ObserveOn(dispatcher))
            .Switch()
            .Subscribe(result =>
            {
                if (!textView.IsClosed && result.Snapshot == textView.TextSnapshot)
                {
                    (this._snapshot, this._root, this._dialect) = result;
                    this.UpdateBreadcrumbs();
                }
            })
            .AddTo(this._subscriptions);

        this.CaretPositionChanged
            .ObserveOn(dispatcher)
            .Subscribe(_ => this.UpdateBreadcrumbs())
            .AddTo(this._subscriptions);
    }

    internal bool Matches(ITextView view, OutlineFormat format, string? path) =>
        this.TextView == view && this._format == format && this._filePath == path;

    // The bar and docked outline can independently attach to the same editor.
    internal static OutlineStructureProvider Acquire(ITextView view, OutlineFormat format)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var properties = view.Properties!;
        if (properties.TryGetProperty(typeof(OutlineStructureProvider), out OutlineStructureProvider existing) &&
            existing.Matches(view, format, view.GetTextDocumentFromDocumentBuffer()?.FilePath))
        {
            existing._owners++;
            return existing;
        }

        var provider = new OutlineStructureProvider(view, format);
        properties[typeof(OutlineStructureProvider)] = provider;
        return provider;
    }

    public override void Dispose()
    {
        if (--this._owners != 0)
        {
            return;
        }

        var properties = this.TextView.Properties!;
        if (properties.TryGetProperty(typeof(OutlineStructureProvider), out OutlineStructureProvider current) && current == this)
        {
            properties.RemoveProperty(typeof(OutlineStructureProvider));
        }

        this._subscriptions.Dispose();
        if (this._documentKey is { } document)
        {
            Task.Run(() => OutlineWorker.ReleaseAsync(document)).FireAndForget();
        }

        this._snapshot = null;
        this._root = null;
        base.Dispose();
    }

    public StructureHierarchy? GetHierarchy(BaseStructureModel parent) =>
        this.SupportsHierarchy ? this.GetSubtree(parent) : null;

    internal StructureHierarchy? GetSubtree(BaseStructureModel? parentModel = null)
    {
        var snapshot = this._snapshot;
        var root = this._root;
        if (snapshot == null || root == null || this.TextView.IsClosed || this.TextView.TextSnapshot != snapshot ||
            (parentModel != null && parentModel.AnchorPoint.FilePath != this._filePath))
        {
            return null;
        }

        // Breadcrumb instances may be reused after a value or its children change.
        var parent = parentModel is null or FileModel ? root : root.Find(parentModel.AnchorPoint.TextSpan);
        if (parent == null || (parent != root && GetLabel(parent) != parentModel!.DisplayName))
        {
            return null;
        }

        return new StructureHierarchy(parent, root, this._format, this.TextView.Caret!.Position.BufferPosition.Position, IsCurrent, Navigate);

        bool IsCurrent() => this._root == root && this._snapshot == snapshot && !this.TextView.IsClosed && this.TextView.TextSnapshot == snapshot;

        void Navigate(int position)
        {
            if (IsCurrent() && position >= 0 && position < snapshot.Length)
            {
                this.TextView.GetTextNavigationService().NavigateToPositionAsync(position).FireAndForget();
            }
        }
    }

    public override Task<ImmutableList<FileStructureElementModel>> GetChildItemsAsync(
        BaseStructureModel parentModel,
        CancellationToken cancellationToken)
    {
        var hierarchy = this.GetSubtree(parentModel);
        if (hierarchy == null)
        {
            return Task.FromResult(ImmutableList<FileStructureElementModel>.Empty);
        }

        var items = ImmutableList.CreateBuilder<FileStructureElementModel>();
        foreach (var child in hierarchy.Root.Children)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int position = child.NameSpan.Start;
            items.Add(new FileStructureElementModel
            {
                PrimaryName = GetLabel(child),
                SearchText = child.Name,
                ImageMoniker = GetIcon(child),
                NavigationAction = _ => hierarchy.Navigate(position)
            });
        }

        return Task.FromResult(items.ToImmutable());
    }

    internal Task<(OutlineNode Root, OutlineNode Target)?> LocateAsync(
        int caret,
        AnchorPointTextSpan? declaration,
        CancellationToken cancellationToken)
    {
        var snapshot = this._snapshot!;
        var dialect = this._dialect;
        var index = this._format == OutlineFormat.Xml
            ? (this.TextView.GetCurrentFileStructureProvider() as XmlFileStructureProvider)?.GetParsedDocument(snapshot)
            : null;
        return Task.Run(FindAsync, cancellationToken);

        async Task<(OutlineNode Root, OutlineNode Target)?> FindAsync()
        {
            if (this._format == OutlineFormat.Xml)
            {
                return XmlOutlineParser.Locate(
                    index ?? new XmlBreadcrumbIndex(snapshot.GetText()!, cancellationToken),
                    caret,
                    declaration,
                    snapshot.GetText,
                    cancellationToken);
            }

            var (_, root) = await this.ParseAsync(snapshot, this._format, dialect, true, cancellationToken, declaration?.Start ?? caret)
                .ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            var target = declaration is { } span ? root.FindDeclaration(span) : root.PathAt(caret).LastOrDefault();
            return target == null ? null : (root, target);
        }
    }

    private async Task<(ITextSnapshot Snapshot, OutlineNode Root)> ParseAsync(
        ITextSnapshot snapshot,
        OutlineFormat format,
        OutlineDialect dialect,
        bool isInitial,
        CancellationToken cancellationToken,
        int? locatePosition = null)
    {
        try
        {
            if (format.UsesRoslyn())
            {
                if (snapshot.Length > this.SizeLimit)
                {
                    return (snapshot, new OutlineNode(string.Empty, OutlineKind.Section, default, 0, 0));
                }

                var container = snapshot.TextBuffer!.AsTextContainer();
                var roslynDocument = Workspace.TryGetWorkspace(container, out var workspace)
                    ? workspace.CurrentSolution.GetDocument(workspace.GetDocumentIdInCurrentContext(container))
                    : null;
                var source = container.CurrentText;
                if (snapshot.TextBuffer.CurrentSnapshot != snapshot)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    return (snapshot, new OutlineNode(string.Empty, OutlineKind.Section, default, 0, 0));
                }

                bool visualBasic = format == OutlineFormat.VisualBasic;
                var language = visualBasic ? LanguageNames.VisualBasic : LanguageNames.CSharp;
                var syntax = roslynDocument?.Project.Language == language &&
                    (format != OutlineFormat.CSharpScript || roslynDocument.SourceCodeKind == SourceCodeKind.Script)
                    ? await roslynDocument.WithText(source).GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false)
                    : null;
                if (syntax == null)
                {
                    var tree = visualBasic
                        ? VisualBasicSyntaxTree.ParseText(source, cancellationToken: cancellationToken)
                        : CSharpOutline.Parse(source, format, cancellationToken);
                    syntax = await tree.GetRootAsync(cancellationToken).ConfigureAwait(false);
                }

                if (locatePosition is { } position)
                {
                    return (snapshot, visualBasic
                        ? VisualBasicOutline.Locate(syntax, position, cancellationToken)
                        : CSharpOutline.Locate(syntax, position, cancellationToken, Resources.Strings.TopLevelStatements!));
                }

                return (snapshot, visualBasic
                    ? VisualBasicOutline.Create(syntax, cancellationToken)
                    : CSharpOutline.Create(syntax, cancellationToken, Resources.Strings.TopLevelStatements!));
            }

            string text = snapshot.Length <= this.SizeLimit ? snapshot.GetText()! : string.Empty;
            var root = this._documentKey is { } document
                ? await OutlineWorker.ParseAsync(document, format, text, cancellationToken, isInitial, dialect, locatePosition).ConfigureAwait(false)
                : OutlineParser.Parse(format, text, cancellationToken, locatePosition);
            return (snapshot, root);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ex.Log("Parse document outline");
            return (snapshot, new OutlineNode(string.Empty, OutlineKind.Section, default, 0, 0));
        }
    }

    private void UpdateBreadcrumbs()
    {
        if (this.TextView.IsClosed || this._root == null || this.TextView.Caret?.Position.BufferPosition is not { } caret ||
            caret.Snapshot != this._snapshot)
        {
            return;
        }

        var path = this._root.PathAt(caret.Position).Select(node => new OutlineModel(this._filePath, node)
        {
            CanHaveChildren = node.Children.Count > 0
        });
        this.BreadcrumbsSource.OnNext(new StructureNavModel(this._root.Children.Count > 0, path));
    }

    internal static string GetLabel(OutlineNode node)
    {
        var label = node.Name.CropSafe(160);
        return node.Kind is OutlineKind.CssRule or OutlineKind.Element ? label.Replace('\r', ' ').Replace('\n', ' ') : label;
    }

    internal static StackedImageMoniker GetIcon(OutlineNode node) => node.Kind switch
    {
        OutlineKind.Heading => new ImageMoniker { Guid = MarkdownHeadingImages, Id = node.HeadingLevel },
        OutlineKind.Class or OutlineKind.TypeAlias => KnownMonikers.Class,
        OutlineKind.Function or OutlineKind.Method => KnownMonikers.Method,
        OutlineKind.Interface => KnownMonikers.Interface,
        OutlineKind.Enum => KnownMonikers.Enumeration,
        OutlineKind.Constant => KnownMonikers.Constant,
        OutlineKind.Field => KnownMonikers.Field,
        OutlineKind.Event => KnownMonikers.Event,
        OutlineKind.Delegate => KnownMonikers.Delegate,
        OutlineKind.Struct => KnownMonikers.Structure,
        OutlineKind.Element => KnownMonikers.MarkupXML,
        OutlineKind.CssRule => KnownMonikers.CSSElement,
        OutlineKind.Namespace => KnownMonikers.Namespace,
        OutlineKind.Section or OutlineKind.Table => KnownMonikers.Table,
        OutlineKind.Column => KnownMonikers.DatabaseColumn,
        OutlineKind.View => KnownMonikers.View,
        OutlineKind.Procedure => KnownMonikers.StoredProcedure,
        OutlineKind.Parameter => KnownMonikers.Parameter,
        OutlineKind.Index => KnownMonikers.ColumnKeyChecked,
        OutlineKind.Trigger => KnownMonikers.Trigger,
        OutlineKind.ArrayItem => KnownMonikers.StructureCollection,
        _ => KnownMonikers.Property
    };

    // A Setext underline can change level without moving the title.
    private sealed record HeadingAnchorPoint(string FilePath, AnchorPointTextSpan TextSpan, int Level) : AnchorPoint(FilePath, TextSpan);

    private sealed class OutlineModel(string filePath, OutlineNode node)
        : BaseStructureModel(
            GetLabel(node),
            GetIcon(node),
            node.Kind == OutlineKind.Heading
                ? new HeadingAnchorPoint(filePath, node.NameSpan, node.HeadingLevel)
                : new AnchorPoint(filePath, node.NameSpan));
}
