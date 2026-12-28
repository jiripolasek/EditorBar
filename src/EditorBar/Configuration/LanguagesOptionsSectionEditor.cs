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

    internal sealed class LanguageRow(OptionsDialogCoordinator coordinator, OutlineFormat? language) : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        public string Name { get; } = language.HasValue ? StructurePreferences.DisplayName(language.Value) : "All languages (default)";

        public string Label => language == null ? "Default document structure" : $"Document structure for {this.Name}";

        public bool Enabled
        {
            get => coordinator.Draft.Portable.IsStructureEnabled(language);
            set => this.SetChoice(value);
        }

        public bool IsOverride => language is { } format && coordinator.Draft.Portable.StructureOverride(format) != null;

        public string HelpText => language == null ? "Applies to languages without an override."
            : this.IsOverride ? "Overrides the default for this language." : "Follows the default.";

        public string ResetLabel => $"Use the document structure default for {this.Name}";

        internal bool Matches(string filter, bool overridesOnly) =>
            (!overridesOnly || this.IsOverride) && this.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;

        internal void Reset() => this.SetChoice(null);

        internal void Refresh() => this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));

        private void SetChoice(bool? enabled) => coordinator.UpdateDraft(draft => draft with
        {
            Portable = draft.Portable.WithStructureEnabled(language, enabled)
        });
    }
}
