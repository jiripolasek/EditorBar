// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using Newtonsoft.Json.Linq;

namespace JPSoftworks.EditorBar.Configuration.Persistence;

internal sealed class SolutionWorktreeView
{
    private const int Version = 2;

    private readonly SolutionSettingsFile _file;

    private SolutionWorktreeView(string path)
    {
        this._file = new SolutionSettingsFile(path);
        this.Settings = this._file.Original == null
            ? WorktreeViewSettings.Default
            : ConfigurationJsonSerializer.Deserialize<Document>(this._file.Original, Version, Validate, Upgrade).View;
    }

    internal WorktreeViewSettings Settings { get; }

    internal static SolutionWorktreeView? Load(string? solutionPath) =>
        SolutionSettingsFile.GetPath(solutionPath, "worktrees") is { } path ? new SolutionWorktreeView(path) : null;

    internal void Save(WorktreeViewSettings settings)
    {
        if (settings == this.Settings)
        {
            return;
        }

        var document = new Document(Version, settings);
        Validate(document);
        this._file.Save(ConfigurationJsonSerializer.Serialize(document));
    }

    private static void Upgrade(JObject document)
    {
        if (StrictJson.Int32(document["schemaVersion"]) == 1 && document["view"] is JObject view)
        {
            view.Add("collapsedGroups", new JArray());
            document["schemaVersion"] = Version;
        }
    }

    private static void Validate(Document document) =>
        ConfigurationValidator.Require(
            document.View != null && Enum.IsDefined(typeof(WorktreeViewSettings.SortField), document.View.Sort) &&
            Enum.IsDefined(typeof(WorktreeViewSettings.GroupField), document.View.Group) &&
            (document.View.Sort != WorktreeViewSettings.SortField.Default || !document.View.Descending) &&
            !document.View.CollapsedGroups.IsDefault &&
            document.View.CollapsedGroups.All(key => !string.IsNullOrWhiteSpace(key)) &&
            document.View.CollapsedGroups.Distinct(StringComparer.Ordinal).Count() == document.View.CollapsedGroups.Length,
            "worktree view");

    private sealed record Document(int SchemaVersion, WorktreeViewSettings View);
}
