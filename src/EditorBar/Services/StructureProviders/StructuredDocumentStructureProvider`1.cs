// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Threading;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;

namespace JPSoftworks.EditorBar.Services.StructureProviders;

/// <summary>
/// Provides base functionality for structure providers for structured documents.
/// </summary>
/// <typeparam name="TParsedDocument">Structured objected represeting the parsed document.</typeparam>
internal abstract class StructuredDocumentStructureProvider<TParsedDocument> : BaseStructureProvider
    where TParsedDocument : class
{
    private readonly CompositeDisposable _disposables = [];

    private sealed record ParseResult(ITextSnapshot Snapshot, TParsedDocument Document);

    private volatile ParseResult? _latest;

    protected StructuredDocumentStructureProvider(ITextView textView)
        : base(textView)
    {
        // Caret events arrive sooner than the edit debounce and must not trigger parsing.
        var parsedObservable = this.ContentChanged
            .Select(static point => point.Snapshot!)
            .StartWith(textView.TextSnapshot!)
            .DistinctUntilChanged(static snapshot => snapshot.Version)
            .Select(snapshot => Observable.FromAsync(async ct =>
                new ParseResult(snapshot, await this.ParseDocumentAsync(snapshot, ct))))
            .Switch()
            .Do(result => this._latest = result);

        var combined = this.UnifiedSource.Throttle(TimeSpan.FromMilliseconds(100)).CombineLatest(
            this.DocumentNameChanged,
            parsedObservable,
            static (snapshotPoint, documentName, parsedDocument) => new
            {
                CaretSnapshot = snapshotPoint,
                Path = documentName,
                ParsedDoc = parsedDocument
            });

        _ = combined
            .Where(static tuple => tuple.CaretSnapshot.Snapshot!.Version == tuple.ParsedDoc.Snapshot.Version)
            .Select(tuple => Observable.FromAsync(ct =>
                this.GetUpdatedBreadcrumbsAsync(tuple.CaretSnapshot, tuple.ParsedDoc.Document, tuple.Path, ct)))
            .Switch()
            .Subscribe(this.BreadcrumbsSource.OnNext)
            .AddTo(this._disposables);
    }

    /// <inheritdoc />
    public override void Dispose()
    {
        this._disposables.Dispose();
        base.Dispose();
    }

    private async Task<StructureNavModel> GetUpdatedBreadcrumbsAsync(
        SnapshotPoint snapshotPoint,
        TParsedDocument parsedDocument,
        string path,
        CancellationToken cancellationToken)
    {
        var snapshot = snapshotPoint.Snapshot!;
        var caretPosition = snapshotPoint.Position;
        var breadcrumbsData
            = await this.GetFileStructureCoreAsync(caretPosition, parsedDocument, snapshot, path, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        return new StructureNavModel(true, breadcrumbsData.Structure);
    }

    internal TParsedDocument? GetParsedDocument(ITextSnapshot snapshot) =>
        this._latest is { } result && result.Snapshot == snapshot ? result.Document : null;

    public override Task<ImmutableList<FileStructureElementModel>> GetChildItemsAsync(
        BaseStructureModel parentModel,
        CancellationToken cancellationToken)
    {
        if (this._latest is { Document: not null } result)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return this.GetChildItemsCoreAsync(parentModel, result.Document, result.Snapshot, cancellationToken);
        }

        return Task.FromResult(ImmutableList<FileStructureElementModel>.Empty);
    }

    /// <summary>
    /// Parses the document from the provided snapshot.
    /// </summary>
    /// <param name="snapshot">The snapshot to parse.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that represents the asynchronous parse operation. The task result contains the parsed document.</returns>
    protected abstract Task<TParsedDocument> ParseDocumentAsync(ITextSnapshot snapshot, CancellationToken cancellationToken);

    /// <summary>
    /// Gets the file structure for the specified caret position in the parsed document.
    /// </summary>
    /// <param name="caretPosition">The caret position.</param>
    /// <param name="document">The parsed document.</param>
    /// <param name="textSnapshot">The text snapshot.</param>
    /// <param name="filePath">The file path.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// A task that represents the asynchronous operation. The task result contains a tuple with the file structure
    /// and a boolean indicating if the root has children.
    /// </returns>
    protected abstract Task<(IEnumerable<BaseStructureModel> Structure, bool RootHasChildren)> GetFileStructureCoreAsync(
            int caretPosition,
            TParsedDocument document,
            ITextSnapshot textSnapshot,
            string filePath,
            CancellationToken cancellationToken);

    /// <summary>
    /// Gets the child items for the specified parent model.
    /// </summary>
    /// <param name="parentModel">The parent model.</param>
    /// <param name="document">The parsed document.</param>
    /// <param name="textSnapshot">The text snapshot.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that represents the asynchronous operation. The task result contains a list of child items.</returns>
    protected abstract Task<ImmutableList<FileStructureElementModel>> GetChildItemsCoreAsync(
        BaseStructureModel parentModel,
        TParsedDocument document,
        ITextSnapshot textSnapshot,
        CancellationToken cancellationToken);
}
