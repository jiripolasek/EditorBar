// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Generic;
using Community.VisualStudio.Toolkit;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Configuration.VisualStudio;
using JPSoftworks.EditorBar.Dialogs;
using JPSoftworks.EditorBar.Helpers;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Utilities;

namespace JPSoftworks.EditorBar.Services;

internal static class EditorBarOptionsService
{
    private static bool _isShowing;

    internal static async Task ShowAsync(bool preview = false, EditorBarRow? row = null, ITextView? view = null)
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        if (_isShowing)
        {
            return;
        }

        _isShowing = true;
        try
        {
            var file = preview ? null : await GetFileContextAsync(view);
            var catalog = await GetFileTypesAsync(file);
            var service = preview
                ? await OptionsPreviewConfigurationFactory.CreateAsync(static exception => exception.Log())
                : await ConfigurationHost.GetRefreshedServiceAsync();
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            new EditorBarOptionsDialog(service, ConfigurationHost.ReportFailure, preview, row, file, catalog).ShowModal();
        }
        catch (Exception exception)
        {
            await exception.LogAsync();
            await VS.MessageBox.ShowErrorAsync(
                "Editor Bar Settings",
                "Editor Bar Settings encountered an error. Check Extensions in the Output window for details.");
        }
        finally
        {
            _isShowing = false;
        }
    }

    private static async Task<FileTypeCatalog> GetFileTypesAsync(EditorFileContext? file)
    {
        try
        {
            var types = await VS.GetMefServiceAsync<IContentTypeRegistryService>();
            var registry = await VS.GetMefServiceAsync<IFileExtensionRegistryService>();
            var extensions = new List<string>();
            var names = new List<string>();
            if (file?.Extension is { } extension)
            {
                extensions.Add(extension);
            }

            foreach (var type in types.ContentTypes)
            {
                names.Add(type.TypeName);
                extensions.AddRange(registry.GetExtensionsForContentType(type));
            }

            return new FileTypeCatalog(extensions, names);
        }
        catch (Exception exception)
        {
            await exception.LogAsync();
            return FileTypeCatalog.Fallback;
        }
    }

    private static async Task<EditorFileContext?> GetFileContextAsync(ITextView? view)
    {
        try
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            view ??= (await VS.Documents.GetActiveDocumentViewAsync())?.TextView;
            if (view == null || view.IsClosed)
            {
                return null;
            }

            var type = view.TextBuffer.ContentType;
            var path = view.GetTextDocumentFromDocumentBuffer()?.FilePath;
            return new EditorFileContext(ProfileResolver.GetExtension(path), type.TypeName, type.IsOfType);
        }
        catch (Exception exception)
        {
            await exception.LogAsync();
            return null;
        }
    }
}
