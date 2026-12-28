// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Drawing;
using System.Reactive;
using System.Reactive.Linq;
using JPSoftworks.EditorBar.Commands.Abstractions;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Configuration.VisualStudio;
using JPSoftworks.EditorBar.Helpers;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;

namespace JPSoftworks.EditorBar.Commands;

[MenuId(PackageGuids.EditorBarCmdSetString, PackageIds.EditorBarDialectGroup)]
internal sealed record OutlineDialectMenu(
    ITextDocument Document,
    OutlineDialectPreference Preference,
    OutlineFormat Format,
    OutlineDialectStatus Status,
    Point? Location = null) : MenuContext
{
    public override MenuId MenuId => new(PackageGuids.EditorBarCmdSet, PackageIds.EditorBarOutlineDialectMenu);

    public override Point? ScreenLocation => this.Location;

    public override bool Validate() => string.Equals(this.Document.FilePath, this.Preference.Path, StringComparison.OrdinalIgnoreCase);

    internal static async Task<OutlineDialectMenu?> CreateAsync(ITextView? view)
    {
        await ThreadHelper.JoinableTaskFactory!.SwitchToMainThreadAsync();
        return view is { IsClosed: false } && view.GetTextDocumentFromDocumentBuffer() is { } document
            ? await CreateAsync(document)
            : null;
    }

    internal static async Task<OutlineDialectMenu?> CreateAsync(ITextDocument document)
    {
        await ThreadHelper.JoinableTaskFactory!.SwitchToMainThreadAsync();
        return await Observe(document).FirstAsync();
    }

    internal static IObservable<OutlineDialectMenu?> Observe(ITextDocument document)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var buffer = document.TextBuffer!;
        if (document.FilePath is not { Length: > 0 } path || buffer.ContentType!.IsOfType("xml") ||
            OutlineParser.GetFormat(path, buffer.ContentType.TypeName) is not { } format ||
            !format.HasDialect(path) || !ConfigurationHost.IsReady)
        {
            return Observable.Return<OutlineDialectMenu?>(null);
        }

        var settings = ConfigurationHost.Current.Portable;
        if (!settings.IsEnabled(StructureFeature.Outline, format) && !settings.IsEnabled(StructureFeature.Breadcrumbs, format))
        {
            return Observable.Return<OutlineDialectMenu?>(null);
        }

        var preference = OutlineDialectPreference.For(document, format);
        IObservable<OutlineDialectStatus> status;
        if (format.IsCFamily())
        {
            status = preference.Changes.Select(choice => OutlineDialectStatus.Header(format, choice));
        }
        else if (format.IsSql())
        {
            var hint = OutlineStructureProviderFactory.WithProjectHint(format, path);
            var headers = Observable.FromEventPattern<TextContentChangedEventArgs>(
                    handler => buffer.Changed += handler,
                    handler => buffer.Changed -= handler)
                .Where(e => e.EventArgs.Changes!.Any(change => change.OldPosition < SqlDialect.HeaderLength))
                .Throttle(TimeSpan.FromMilliseconds(200))
                .Select(e => e.EventArgs.After!)
                .StartWith(buffer.CurrentSnapshot!)
                .Select(snapshot => snapshot.GetText(0, Math.Min(snapshot.Length, SqlDialect.HeaderLength))!);
            status = headers.CombineLatest(preference.Changes, (header, choice) =>
                OutlineDialectStatus.Sql(format, hint, header, choice));
        }
        else
        {
            // A running worker knows whether the preferred runtime actually started.
            var worker = OutlineWorker.For(format);
            var available = Observable.FromEventPattern(
                    handler => worker.HostStarted += handler,
                    handler => worker.HostStarted -= handler)
                .Select(_ => Unit.Default)
                .StartWith(Unit.Default)
                .Select(_ => worker.UsingPreferredHost is { } modern
                    ? Observable.Return(modern)
                    : Observable.Start(() => PowerShellRuntime.FindPowerShell7().Count > 0))
                .Switch();
            status = available.CombineLatest(preference.Changes, OutlineDialectStatus.PowerShell);
        }

        return status.DistinctUntilChanged()
            .Select(value => new OutlineDialectMenu(document, preference, format, value));
    }
}
