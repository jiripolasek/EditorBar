// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Reactive.Subjects;
using JPSoftworks.EditorBar.Configuration.Persistence;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Microsoft.VisualStudio.Settings;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Settings;
using Microsoft.VisualStudio.Text;

namespace JPSoftworks.EditorBar.Services.StructureProviders.Outline;

internal sealed class OutlineDialectPreference
{
    private const string Collection = "JPSoftworks.EditorBar.OutlineDialects";

    private readonly string _key;
    private readonly BehaviorSubject<OutlineDialect> _changes;

    private OutlineDialectPreference(string path, OutlineFormat format)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.Path = path;
        this._key = ConfigurationContentHash.Compute(path.ToUpperInvariant());
        this._changes = new BehaviorSubject<OutlineDialect>(this.Load(format));
    }

    internal string Path { get; }

    internal OutlineDialect Selected => this._changes.Value;

    internal IObservable<OutlineDialect> Changes => this._changes;

    internal static OutlineDialectPreference For(ITextDocument document, OutlineFormat format)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var properties = document.TextBuffer!.Properties!;
        if (!properties.TryGetProperty(typeof(OutlineDialectPreference), out OutlineDialectPreference? preference) ||
            preference == null || !string.Equals(preference.Path, document.FilePath, StringComparison.OrdinalIgnoreCase))
        {
            // Split views of the same buffer must reparse together.
            preference = new OutlineDialectPreference(document.FilePath!, format);
            properties[typeof(OutlineDialectPreference)] = preference;
        }

        return preference;
    }

    internal void Select(OutlineDialect choice)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this.Selected == choice)
        {
            return;
        }

        var store = new ShellSettingsManager(ServiceProvider.GlobalProvider).GetWritableSettingsStore(SettingsScope.UserSettings);
        if (choice == OutlineDialect.Automatic)
        {
            if (store.CollectionExists(Collection) && store.PropertyExists(Collection, this._key))
            {
                store.DeleteProperty(Collection, this._key);
            }
        }
        else
        {
            if (!store.CollectionExists(Collection))
            {
                store.CreateCollection(Collection);
            }

            store.SetString(Collection, this._key, choice.ToString());
        }

        this._changes.OnNext(choice);
    }

    private OutlineDialect Load(OutlineFormat format)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        try
        {
            var store = new ShellSettingsManager(ServiceProvider.GlobalProvider).GetReadOnlySettingsStore(SettingsScope.UserSettings);
            if (store.CollectionExists(Collection) && store.PropertyExists(Collection, this._key) &&
                Enum.TryParse<OutlineDialect>(store.GetString(Collection, this._key), out var choice) && format.Supports(choice))
            {
                return choice;
            }
        }
        catch (Exception ex)
        {
            ex.Log("Read file dialect");
        }

        return OutlineDialect.Automatic;
    }
}
