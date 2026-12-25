// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.IO;
using System.Linq;
using System.Windows;
using Community.VisualStudio.Toolkit;
using EnvDTE;
using EnvDTE80;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Configuration.VisualStudio;
using JPSoftworks.EditorBar.Controls;
using JPSoftworks.EditorBar.Helpers;
using JPSoftworks.EditorBar.Services;
using JPSoftworks.EditorBar.Services.StructureProviders;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Differencing;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.TextManager.Interop;
using Microsoft.VisualStudio.Threading;

namespace JPSoftworks.EditorBar.MefComponents;

/// <summary>
/// Represents margin for <see cref="IWpfTextView" />. It is used to display <see cref="Controls.EditorBarControl" /> in
/// the editor.
/// </summary>
internal class EditorBarMargin : IWpfTextViewMargin
{
    private const double BottomControlFallbackMaxWidth = 600;
    private const double BottomControlMaxWidthRatio = 0.5;

    // collection of text view roles that are used in diff views
    private static readonly string[] DiffViews =
    [
        DifferenceViewerRoles.DiffTextViewRole,
        DifferenceViewerRoles.LeftViewTextViewRole,
        DifferenceViewerRoles.RightViewTextViewRole,
        DifferenceViewerRoles.InlineViewTextViewRole
    ];

    private readonly EditorBarControlContainer _editorBarControl;
    private readonly JoinableTaskFactory _joinableTaskFactory;
    private readonly string _marginName;
    private readonly EditorBarSurface _position;
    private readonly IServiceProvider _serviceProvider;
    private readonly IWpfTextView _textView;
    private readonly EditorBarViewSession _session;

    /// <summary>
    /// Gets the size of the margin.
    /// </summary>
    /// <remarks>
    /// For a horizontal margin this is the height of the margin,
    /// since the width will be determined by the <see cref="T:Microsoft.VisualStudio.Text.Editor.ITextView" />.
    /// For a vertical margin this is the width of the margin, since the height will be determined by the
    /// <see cref="T:Microsoft.VisualStudio.Text.Editor.ITextView" />.
    /// </remarks>
    public double MarginSize
    {
        get
        {
            if (!this.Enabled)
            {
                return 0;
            }

            return this._position switch
            {
                EditorBarSurface.Top or EditorBarSurface.Bottom => this._editorBarControl.ActualHeight,
                EditorBarSurface.BottomControl or EditorBarSurface.BottomControlRight => this._editorBarControl.ActualWidth,
                _ => throw new ArgumentOutOfRangeException(nameof(this._position), this._position, null)
            };
        }
    }

    /// <summary>
    /// Gets a value indicating whether the margin is enabled.
    /// </summary>
    public bool Enabled { get; private set; }

    /// <summary>
    /// Gets the <see cref="T:System.Windows.FrameworkElement" /> that renders the margin.
    /// </summary>
    public FrameworkElement VisualElement => this._editorBarControl;

    /// <summary>
    /// Initializes a new instance of the <see cref="EditorBarMargin" /> class.
    /// </summary>
    /// <param name="textView">The text view.</param>
    /// <param name="joinableTaskFactory">A factory for starting asynchronous tasks that can mitigate deadlocks.</param>
    /// <param name="serviceProvider">The service provider.</param>
    /// <param name="structureProviderService">The structure provider service.</param>
    /// <param name="position">The position.</param>
    /// <param name="marginName">The stable MEF name of this margin.</param>
    public EditorBarMargin(
        IWpfTextView textView,
        JoinableTaskFactory joinableTaskFactory,
        IServiceProvider serviceProvider,
        IStructureProviderService structureProviderService,
        EditorBarSurface position,
        string marginName)
    {
        this._textView = textView;
        this._position = position;
        this._marginName = marginName;
        this._joinableTaskFactory = joinableTaskFactory;
        this._serviceProvider = serviceProvider;
        this._session = textView.Properties.GetOrCreateSingletonProperty(
            typeof(EditorBarViewSession),
            () =>
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                ConfigurationHost.EnsureLoadedAsync(serviceProvider).FireAndForget();
                return new EditorBarViewSession(textView, joinableTaskFactory, structureProviderService);
            });
        this._editorBarControl = new EditorBarControlContainer(this._session, position);

        if (position is EditorBarSurface.BottomControl or EditorBarSurface.BottomControlRight)
        {
            // Leave room for the horizontal scroll bar.
            this._editorBarControl.ClipToBounds = true;
            this._textView.ViewportWidthChanged += this.TextViewOnViewportWidthChanged;
        }

        this._session.Changed += this.OnSessionChanged;
        this.Refresh();
    }

    /// <summary>
    /// Performs application-defined tasks associated with freeing, releasing, or resetting unmanaged resources.
    /// </summary>
    public void Dispose()
    {
        this._session.Changed -= this.OnSessionChanged;
        this._textView.ViewportWidthChanged -= this.TextViewOnViewportWidthChanged;
        this._editorBarControl.Dispose();
    }

    /// <summary>
    /// Gets the <see cref="T:Microsoft.VisualStudio.Text.Editor.ITextViewMargin" /> with the given
    /// <paramref name="marginName" />.
    /// </summary>
    /// <param name="marginName">The name of the <see cref="T:Microsoft.VisualStudio.Text.Editor.ITextViewMargin" />.</param>
    /// <returns>
    /// The <see cref="T:Microsoft.VisualStudio.Text.Editor.ITextViewMargin" /> named <paramref name="marginName" />, or
    /// null if no match is found.
    /// </returns>
    /// <remarks>
    /// A margin returns itself if it is passed its own name. If the name does not match and it is a container margin, it
    /// forwards the call to its children. Margin name comparisons are case-insensitive.
    /// </remarks>
    public ITextViewMargin? GetTextViewMargin(string marginName)
    {
        return string.Equals(marginName, this._marginName, StringComparison.OrdinalIgnoreCase) ? this : null;
    }

    private void OnSessionChanged(object sender, EventArgs e) => this.Refresh();

    private void Refresh()
    {
        try
        {
            if (this._position is EditorBarSurface.BottomControl or EditorBarSurface.BottomControlRight)
            {
                this.UpdateBottomControlMaxWidth();
            }

            var general = ConfigurationHost.IsReady ? ConfigurationHost.Current.Portable.General : null;
            this._session.IsSupported = general is { Enabled: true } && this.IsSupported(general);
            this.Enabled = this._editorBarControl.Refresh(this._session.IsSupported);
        }
        catch (Exception exception)
        {
            this.Enabled = false;
            exception.Log();
        }
    }

    private void TextViewOnViewportWidthChanged(object sender, EventArgs e)
    {
        this.UpdateBottomControlMaxWidth();
    }

    private void UpdateBottomControlMaxWidth()
    {
        var viewportWidth = this._textView.ViewportWidth;
        var budget = viewportWidth > 0 ? viewportWidth * BottomControlMaxWidthRatio : BottomControlFallbackMaxWidth;
        var other = this._position == EditorBarSurface.BottomControl
            ? EditorBarSurface.BottomControlRight
            : EditorBarSurface.BottomControl;
        this._editorBarControl.MaxWidth = this._session.Profile?.Layouts.GetRows(other).Any(row => row.IsDisplayed) == true
            ? budget / 2
            : budget;
    }

    private bool IsSupported(GeneralConfiguration generalOptionsModel)
    {
        /*
         Document view roles
        --------------------
         Main document view:
            DEBUGGABLE,PRIMARYDOCUMENT,ANALYZABLE,DOCUMENT,EDITABLE,INTERACTIVE,STRUCTURED,ZOOMABLE,UBIDIFF,UBIRIGHTDIFF
         Diff view:
            DIFF,RIGHTDIFF,ANALYZABLE,DOCUMENT,EDITABLE,INTERACTIVE,ZOOMABLE,PRIMARYDOCUMENT
         GIT diff:
            DIFF,RIGHTDIFF,ANALYZABLE,DOCUMENT,EDITABLE,INTERACTIVE,ZOOMABLE,LINESTAGINGVIEWROLE,SHOWDIFFACTIONSTOOLBARROLE,PRIMARYDOCUMENT
            DIFF,LEFTDIFF,ANALYZABLE,DOCUMENT,EDITABLE,INTERACTIVE,ZOOMABLE,LINESTAGINGVIEWROLE,SHOWDIFFACTIONSTOOLBARROLE
            DIFF,INLINEDIFF,ANALYZABLE,DOCUMENT,EDITABLE,INTERACTIVE,ZOOMABLE,LINESTAGINGVIEWROLE,SHOWDIFFACTIONSTOOLBARROLE,PRIMARYDOCUMENT
         Preview:
            DEBUGGABLE,PRIMARYDOCUMENT,ANALYZABLE,DOCUMENT,EDITABLE,INTERACTIVE,STRUCTURED,ZOOMABLE,UBIDIFF,UBIRIGHTDIFF
         History:
            DIFF,RIGHTDIFF,ANALYZABLE,DOCUMENT,EDITABLE,INTERACTIVE,ZOOMABLE,DOCUMENT,INTERACTIVE,ZOOMABLE,PRIMARYDOCUMENT
        copilot:
            DEBUGGABLE,PRIMARYDOCUMENT,DIFFERENCEVIEWERWITHADAPTERSROLE,ANALYZABLE,DOCUMENT,EDITABLE,INTERACTIVE,ZOOMABLE,DIFF,INLINEDIFF
        Blame:
            DOCUMENT,EDITABLE,INTERACTIVE,ZOOMABLE,ANNOTATE
            # blame is a temp file
        CSHTML (== main document view):
           DEBUGGABLE,PRIMARYDOCUMENT,ANALYZABLE,DOCUMENT,EDITABLE,INTERACTIVE,STRUCTURED,ZOOMABLE,UBIDIFF,UBIRIGHTDIFF


        Non-document view roles
        -----------------------
        peek definition:
            EDITABLE,ANALYZABLE,STRUCTURED,INTERACTIVE,EMBEDDED_PEEK_TEXT_VIEW,TRANSPARENT_BACKGROUND

        Summary
        -------
        Lot of views have role "Primary document", so effectively we have to disallow elements we don't want.
         */

        try
        {
            var textViewRoleSet = this._textView.Roles;
            if (textViewRoleSet == null)
            {
                return false;
            }

            var isPrimaryDocument = textViewRoleSet.Contains(PredefinedTextViewRoles.PrimaryDocument);
            var isDocument = textViewRoleSet.Contains(PredefinedTextViewRoles.Document);
            var isStrictlyAuxiliaryDocument = isDocument && !isPrimaryDocument;
            var isEditable = textViewRoleSet.Contains(PredefinedTextViewRoles.Editable);
            var isInteractive = textViewRoleSet.Contains(PredefinedTextViewRoles.Interactive);
            var isDiffView = textViewRoleSet.ContainsAny(DiffViews);
            var isBlame = textViewRoleSet.Contains("ANNOTATE");

            if (!isInteractive)
            {
                return false;
            }

            // if its a diff view, force  show of the bar regardless of the other settings
            // there are multiple text views in diff view, each have different roles
            //
            // note: in left/right diff view, force bar on the both sides so the
            //   lines on both sides match with each other
            if (isDiffView)
            {
                return generalOptionsModel.DisplayInDiffViews;
            }

            if (!isPrimaryDocument && !isDocument)
            {
                return false;
            }

            var fileStatus = this.GetFileReadOnlyStatus(this._textView);

            // if there's no file, don't show the bar
            var isGhost = string.IsNullOrWhiteSpace(fileStatus.FileName!);
            if (isGhost)
            {
                return false;
            }

            if (IsReSharper(fileStatus.FileName!))
            {
                return false;
            }

            if (this._textView.TextBuffer != null &&
                !IsPullRequestEditor(this._textView.TextBuffer, isEditable, isDocument, isInteractive))
            {
                return false;
            }

            isEditable &= !fileStatus.IsReadOnly && !isGhost;

            var isTemp = !isGhost &&
                         fileStatus.FileName!.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase);

            var checkBlame = !isBlame || (isBlame && generalOptionsModel.DisplayInBlame);

            // should we display bar for temp files?
            // - the blame file is a temp file, so ignore this rule in that case
            var checkTemp = isBlame || !isTemp || (isTemp && generalOptionsModel.DisplayInTempFiles);

            // is strictly auxiliary document
            var checkAux = !isStrictlyAuxiliaryDocument ||
                           (isStrictlyAuxiliaryDocument && generalOptionsModel.DisplayInAuxiliaryDocuments);

            // is (non-)editable
            var checkNonEditable = isEditable || (!isEditable && generalOptionsModel.DisplayInNonEditableDocuments);

            return (isPrimaryDocument || checkAux) && !isDiffView && checkNonEditable && checkBlame && checkTemp;
        }
        catch (Exception ex)
        {
            ex.Log();
        }

        return false;
    }

    private static bool IsPullRequestEditor(ITextBuffer buffer, bool isEditable, bool isDocument, bool isInteractive)
    {
        // roles are exactly: ANALYZABLE, DOCUMENT, EDITABLE, INTERACTIVE
        // Path: % temp %\tmpE8AE.tmp
        // Type name: vs-markdown
        if (!isEditable && !isDocument && !isInteractive)
        {
            return false;
        }

        if (buffer?.ContentType != null && buffer.ContentType.IsOfType("vs-markdown"))
        {
            var fileName = buffer.GetFileName();
            if (fileName != null && Path.GetExtension(fileName) == ".tmp")
            {
                var tempPath = Path.GetTempPath();
                if (fileName.StartsWith(tempPath, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private DocumentStatus GetFileReadOnlyStatus(IWpfTextView textView)
    {
        return this._joinableTaskFactory.Run(async () => await this.GetFileReadOnlyStatusCoreAsync(textView));
    }

    private async Task<DocumentStatus> GetFileReadOnlyStatusCoreAsync(IWpfTextView textView)
    {
        await this._joinableTaskFactory.SwitchToMainThreadAsync();

        try
        {
            var documentView = await textView.ToDocumentViewAsync();
            if (documentView == null)
            {
                return new DocumentStatus(string.Empty, false);
            }

            var filePath = documentView.FilePath ?? textView.TextBuffer?.GetTextDocument()?.FilePath;

            // if we still don't have the file path, try to get it from the text view
            // this will get the path for .cshtml files, for example (.cshtml files use the Razor editor, which is
            // a projection buffer in the Visual Studio editor system)
            //
            // for now I can't enable this as it needs more work to get it working in the EditorBar control
            filePath ??= textView.GetTextDocumentFromDocumentBuffer()?.FilePath;

            if (filePath == null)
            {
                return new DocumentStatus(string.Empty, false);
            }

            if (IsBufferReadOnly(documentView.TextBuffer))
            {
                return new DocumentStatus(filePath, true);
            }

            if (this.IsDocumentReadOnly(filePath))
            {
                return new DocumentStatus(filePath, true);
            }

            return new DocumentStatus(filePath, false);
        }
        catch (Exception ex)
        {
#if DEBUG
            await ex.LogAsync("Failed to determine readonly status of the document.");
#else
            _ = ex;
#endif
            return new DocumentStatus(string.Empty, false);
        }
    }

    private static bool IsReSharper(string filePath)
    {
        // ReSharper creates an editor window with a temp file, with constant file names, and weird extensions
        //
        // StackTraceExplorerEditor.Xuwujim
        // Roles: ANALYZABLE, DEBUGGABLE, DOCUMENT, EDITABLE, INTERACTIVE, PRIMARYDOCUMENT, STRUCTURED, UBIDIFF, UBIRIGHTDIFF, ZOOMABLE

        // check separately if we have a) a known file name, b) weird extension
        var ext = Path.GetExtension(filePath);
        var name = Path.GetFileNameWithoutExtension(filePath);
        if (ext?.Length > 5)
        {
            if (name
                is "StackTraceExplorerEditor"
                or "CodeStylePreview"
                or "RegularExpressionEditor"
                or "TemplateTextEditor"
                or "CodePanel"
                or "StructuralSearchForm")
            {
                return true;
            }
        }

        // e.g. C:\Users\...\AppData\Local\JetBrains\Shared\vAny\DecompilerCache\ILViewer\82e7399e305a479b8f5b542013398b9f73400\78\8e72436b\02000028pdb136.il
        if (filePath.IndexOf(
                "JetBrains\\Shared\\vAny\\DecompilerCache\\ILViewer",
                StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return true;
        }

        return false;
    }

    private static bool IsBufferReadOnly(ITextBuffer? textBuffer)
    {
        if (textBuffer == null)
        {
            return false;
        }

        try
        {
            return IsFullyReadOnly(textBuffer);
        }
        catch (Exception ex)
        {
            ex.LogAsync("Failed to check readonly status of the buffer.").FireAndForget();
            return false;
        }
    }

    private bool IsDocumentReadOnly(string filePath)
    {
        ThreadHelper.ThrowIfNotOnUIThread();

        if (string.IsNullOrWhiteSpace(filePath))
        {
            return false;
        }

        try
        {
            if (this._serviceProvider.GetService(typeof(DTE)) is DTE2 dte)
            {
                foreach (Document doc in dte.Documents!)
                {
                    if (string.Equals(doc.FullName!, filePath, StringComparison.OrdinalIgnoreCase))
                    {
                        // TODO: get rid of this
                        // doc says Microsoft Internal Use Only
                        return doc.ReadOnly;
                    }
                }
            }
        }
        catch (Exception ex)
        {
#if DEBUG
            ex.LogAsync("Failed to check readonly status of the document in DTE.").FireAndForget();
#else
            _ = ex;
#endif
        }

        return false;
    }

    private static bool IsFullyReadOnly(ITextBuffer textBuffer)
    {
        // Get the current snapshot of the text buffer
        var snapshot = textBuffer.CurrentSnapshot;
        if (snapshot == null)
        {
            return false; // No snapshot, so not fully read-only
        }

        // Check if the buffer has any read-only regions
        var readOnlyRegions = textBuffer.GetReadOnlyExtents(new SnapshotSpan(snapshot, 0, snapshot.Length));
        if (readOnlyRegions == null || readOnlyRegions.Count == 0)
        {
            return false; // No read-only regions, so not fully read-only
        }

        // Combine the spans of all read-only regions
        var combinedSpan = new Span(int.MaxValue, 0);
        foreach (var region in readOnlyRegions)
        {
            combinedSpan = Span.FromBounds(
                Math.Min(combinedSpan.Start, region.Start),
                Math.Max(combinedSpan.End, region.End));
        }

        // Check if the combined read-only region covers the entire buffer
        return combinedSpan.Start == 0 && combinedSpan.End == snapshot.Length;
    }
}

internal readonly record struct DocumentStatus(string? FileName, bool IsReadOnly);
