// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.ComponentModel;
using System.Linq;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

namespace JPSoftworks.EditorBar.Configuration;

internal sealed class LanguagesOptionsSectionEditor(OptionsDialogCoordinator coordinator)
{
    internal LanguageRow Defaults { get; } = new(coordinator, null);

    internal LanguageRow[] Languages { get; } = StructurePreferences.Languages
        .Select(language => new LanguageRow(coordinator, language)).ToArray();

    internal sealed class LanguageRow
    {
        internal LanguageRow(OptionsDialogCoordinator coordinator, OutlineFormat? language)
        {
            this.Name = language.HasValue ? StructurePreferences.DisplayName(language.Value) : "All languages (default)";
            this.Outline = new Choice(coordinator, StructureFeature.Outline, language, "Editor Bar Outline for " + this.Name);
            this.Breadcrumbs = new Choice(coordinator, StructureFeature.Breadcrumbs, language, "Code structure breadcrumbs for " + this.Name);
        }

        public string Name { get; }

        public Choice Outline { get; }

        public Choice Breadcrumbs { get; }

        internal bool HasOverrides => this.Outline.IsOverride || this.Breadcrumbs.IsOverride;

        internal bool Matches(string filter, bool overridesOnly) =>
            (!overridesOnly || this.HasOverrides) && this.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;

        internal void Refresh()
        {
            this.Outline.Refresh();
            this.Breadcrumbs.Refresh();
        }
    }

    internal sealed class Choice(
        OptionsDialogCoordinator coordinator,
        StructureFeature feature,
        OutlineFormat? language,
        string name) : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        public string Name { get; } = name;

        public bool Enabled
        {
            get => coordinator.Draft.Portable.IsEnabled(feature, language);
            set => this.SetChoice(value);
        }

        public bool IsOverride => language != null && coordinator.Draft.Portable.Choice(feature, language) != null;

        public string HelpText => language == null ? "Applies to languages without an override."
            : this.IsOverride ? "Overrides the default for this language." : "Follows the default.";

        public string ResetLabel => $"Use the default for {this.Name}";

        internal void Reset() => this.SetChoice(null);

        internal void Refresh() => this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));

        private void SetChoice(bool? enabled) => coordinator.UpdateDraft(draft => draft with
        {
            Portable = draft.Portable.WithChoice(feature, language, enabled)
        });
    }
}
