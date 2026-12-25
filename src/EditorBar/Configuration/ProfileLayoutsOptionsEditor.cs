// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using JPSoftworks.EditorBar.Options;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Edits the ordered Editor Bar rows of the selected profile.
/// </summary>
internal sealed class ProfileLayoutsOptionsEditor
{
    private const int MaximumIdentityAttempts = 32;

    private readonly ProfilesOptionsSectionEditor _profiles;
    private readonly Func<string> _createInstanceId;
    private readonly List<EditorBarLayouts> _history = new();
    private int _historyIndex;
    private string? _historyProfileId;
    private LayoutRowKey _selectedRow;
    private string? _selectedElementInstanceId;
    private string? _selectedAvailableElementId;

    internal ProfileLayoutsOptionsEditor(ProfilesOptionsSectionEditor profiles, Func<string>? createInstanceId = null)
    {
        this._profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
        this._createInstanceId = createInstanceId ?? (() => Guid.NewGuid().ToString("N"));
    }

    internal bool CanUndo => this.HasCurrentHistory && this._historyIndex > 0;

    internal bool CanRedo => this.HasCurrentHistory && this._historyIndex + 1 < this._history.Count;

    private bool HasCurrentHistory =>
        this._history.Count > 0 && this.Profile.Id == this._historyProfileId &&
        ReferenceEquals(this.Profile.Layouts, this._history[this._historyIndex]);

    internal void Undo()
    {
        if (this.CanUndo)
        {
            this.RestoreLayout(this._historyIndex - 1);
        }
    }

    internal void Redo()
    {
        if (this.CanRedo)
        {
            this.RestoreLayout(this._historyIndex + 1);
        }
    }

    private void RestoreLayout(int index)
    {
        var layouts = this._history[index];
        this._profiles.UpdateSelectedProfile(profile => profile with { Layouts = layouts });
        this._historyIndex = index;
        if (TryFindElement(this.Profile, this._selectedElementInstanceId, out var row, out _, out _))
        {
            this.SelectedRow = row;
        }
    }

    private void UpdateLayout(Func<EditorBarProfile, EditorBarProfile> update)
    {
        const int maximumUndoSteps = 50;
        var before = this.Profile;
        var append = this.HasCurrentHistory;
        this._profiles.UpdateSelectedProfile(update);
        var after = this.Profile.Layouts;
        if (before.Layouts == after)
        {
            return;
        }

        // Only retain immutable rows. Other profile edits must survive undo.
        if (!append)
        {
            this._historyProfileId = before.Id;
            this._history.Clear();
            this._history.Add(before.Layouts);
            this._historyIndex = 0;
        }

        this._history.RemoveRange(this._historyIndex + 1, this._history.Count - this._historyIndex - 1);
        this._history.Add(after);
        if (this._history.Count > maximumUndoSteps + 1)
        {
            this._history.RemoveAt(0);
        }

        this._historyIndex = this._history.Count - 1;
    }

    internal LayoutRowKey SelectedRow
    {
        get
        {
            var layouts = this.Profile.Layouts;
            if (layouts.IndexOf(this._selectedRow) < 0)
            {
                this._selectedRow = new LayoutRowKey(EditorBarSurface.Top, layouts.Top[0].Id);
                this._selectedElementInstanceId = null;
                this._selectedAvailableElementId = null;
            }

            return this._selectedRow;
        }

        private set => this._selectedRow = value;
    }

    // Match the editor margins while keeping the configured order within each location.
    internal IEnumerable<LayoutRowKey> Rows => this.Profile.Layouts.RowKeys.OrderBy(key => key.Surface switch
    {
        EditorBarSurface.Top => 0,
        EditorBarSurface.BottomControl => 1,
        EditorBarSurface.BottomControlRight => 2,
        EditorBarSurface.Bottom => 3,
        EditorBarSurface.StatusBar => 4,
        _ => throw new ArgumentOutOfRangeException(nameof(key)),
    });

    internal int IndexOf(LayoutRowKey key) => this.Profile.Layouts.IndexOf(key);

    internal int RowCount(EditorBarSurface location) => this.Profile.Layouts.GetRows(location).Length;

    internal LayoutRowKey AddRow(EditorBarSurface location) =>
        this.InsertRow(location, null);

    internal LayoutRowKey AddRowBelow(LayoutRowKey source) =>
        this.InsertRow(source.Surface, source, duplicate: false);

    internal LayoutRowKey DuplicateRow(LayoutRowKey source) =>
        this.InsertRow(source.Surface, source, duplicate: true);

    internal void ReorderRow(LayoutRowKey key, int destinationIndex)
    {
        this.UpdateLayout(profile =>
        {
            var layouts = profile.Layouts;
            var rows = layouts.GetRows(key.Surface);
            var row = layouts.GetRow(key);
            var index = layouts.IndexOf(key);
            if (index == destinationIndex)
            {
                return profile;
            }

            var reordered = rows.RemoveAt(index).Insert(destinationIndex, row);
            return profile with { Layouts = layouts.WithRows(key.Surface, reordered) };
        });
    }

    internal void RemoveRow(LayoutRowKey key)
    {
        if (this.RowCount(key.Surface) == 1)
        {
            this.ClearRow(key);
            return;
        }

        this.UpdateLayout(profile =>
        {
            var layouts = profile.Layouts;
            var removed = layouts.GetRow(key);
            var index = layouts.IndexOf(key);
            var rows = layouts.GetRows(key.Surface).RemoveAt(index);
            var updated = profile with { Layouts = layouts.WithRows(key.Surface, rows) };
            var neighbor = new LayoutRowKey(key.Surface, rows[Math.Min(index, rows.Length - 1)].Id);
            return EnsureOptionsAccess(updated, neighbor, FindElementByType(removed, BuiltInElementIds.Options));
        });
    }

    private LayoutRowKey InsertRow(EditorBarSurface location, LayoutRowKey? source, bool duplicate = false)
    {
        if (location == EditorBarSurface.StatusBar)
        {
            throw new InvalidOperationException("The status bar holds one row.");
        }

        var key = new LayoutRowKey(location, Guid.NewGuid().ToString("N"));
        this.UpdateLayout(profile =>
        {
            var layouts = profile.Layouts;
            var rows = layouts.GetRows(location);
            var index = source is { } anchor ? layouts.IndexOf(anchor) + 1 : rows.Length;
            var row = new SurfaceLayout(key.Id, DisplayStyle.Normal, ImmutableArray<LayoutElement>.Empty);
            if (duplicate && source is { } original)
            {
                var current = layouts.GetRow(original);
                var copies = ImmutableArray.CreateBuilder<LayoutElement>(current.Elements.Length);
                var ids = new HashSet<string>(StringComparer.Ordinal);
                foreach (var element in current.Elements)
                {
                    var id = this.CreateUniqueInstanceId(ids);
                    ids.Add(id);
                    copies.Add(element with { InstanceId = id });
                }

                row = current with { Id = key.Id, Elements = copies.MoveToImmutable() };
            }

            return profile with { Layouts = layouts.WithRows(location, rows.Insert(index, row)) };
        });
        this.TrySelectRow(key);
        return key;
    }

    internal ImmutableArray<LayoutElementSummary> Elements => this.GetElements(this.SelectedRow);

    internal ImmutableArray<LayoutElementDefinition> AvailableElements => this.GetAvailableElements(this.SelectedRow);

    internal string? SelectedElementInstanceId => this.ResolveSelectedElementInstanceId();

    internal string? SelectedAvailableElementId => this.ResolveSelectedAvailableElementId();

    internal bool HasSelectedElement => this.TryFindSelectedElement(out _, out _);

    internal bool SelectedElementIsStructural =>
        this.TryFindSelectedElement(out var element, out _) && LayoutElementCatalog.IsStructural(element.ElementId);

    internal string? SelectedElementId => this.TryFindSelectedElement(out var element, out _) ? element.ElementId : null;

    internal LayoutElementSettings? SelectedElementSettings =>
        this.TryFindSelectedElement(out var element, out _) && LayoutElementCatalog.Find(element.ElementId) != null
            ? element.Settings
            : null;

    internal bool HasSelectedAvailableElement =>
        FindDefinition(this.AvailableElements, this.ResolveSelectedAvailableElementId()) != null;

    internal bool CanMoveSelectedElementEarlier => this.CanMoveSelectedElement(-1);

    internal bool CanMoveSelectedElementLater => this.CanMoveSelectedElement(1);

    internal bool CanRemoveSelectedElement =>
        this.TryFindSelectedElement(out var element, out _) && this.CanRemoveElement(element.InstanceId);

    internal LayoutOverflowBehavior SelectedElementOverflowBehavior
    {
        get => this.TryFindSelectedElement(out var element, out _)
            ? element.OverflowBehavior
            : LayoutOverflowBehavior.Automatic;
        set
        {
            if (!this.TryFindSelectedElement(out var element, out _) ||
                LayoutElementCatalog.IsStructural(element.ElementId) ||
                element.OverflowBehavior == value)
            {
                return;
            }

            this.UpdateSelectedElement(current => current with { OverflowBehavior = value });
        }
    }

    internal string SelectedElementDisplayName
    {
        get
        {
            if (!this.TryFindSelectedElement(out var element, out _))
            {
                return "No element selected";
            }

            return LayoutElementCatalog.Find(element.ElementId)?.DisplayName ?? "Unavailable: " + element.ElementId;
        }
    }

    internal string SelectedElementDescription
    {
        get
        {
            if (!this.TryFindSelectedElement(out var element, out _))
            {
                return "Select an element on a row to configure it.";
            }

            return LayoutElementCatalog.Find(element.ElementId)?.Description ??
                "This element type is not available in this version. Its identity and position will be preserved.";
        }
    }

    internal string SelectedElementAlignment
    {
        get
        {
            if (!this.TryFindSelectedElement(out _, out var index))
            {
                return string.Empty;
            }

            return this.GetRowDisplayName(this.SelectedRow) + " · Position " + (index + 1);
        }
    }

    internal string SelectedOverflowHelpText => this.SelectedElementId switch
    {
        BuiltInElementIds.Separator => "Separators only appear between visible elements. They hide when space runs out.",
        BuiltInElementIds.FlexibleSpace => "Flexible space consumes the width left after the other elements are measured. It never moves into overflow.",
        _ => this.SelectedElementOverflowBehavior switch
        {
            LayoutOverflowBehavior.Automatic => "Moves when space runs out; elements nearer the flexible space move before elements near an outer edge.",
            LayoutOverflowBehavior.KeepVisible => "Stays on the bar until every Automatic and Overflow first element has moved.",
            LayoutOverflowBehavior.OverflowFirst => "Moves into overflow before elements using Automatic behavior.",
            _ => "Select a supported responsive behavior.",
        },
    };

    internal DisplayStyle GetRowDensity(LayoutRowKey row)
    {
        RequireRow(row);
        return this.GetRow(row).Density;
    }

    internal StatusBarPlacement? GetStatusBarPlacement(LayoutRowKey row) =>
        (this.GetRow(row) as StatusBarLayout)?.Placement;

    internal void SetStatusBarPlacement(LayoutRowKey row, StatusBarPlacement placement)
    {
        if (!Enum.IsDefined(typeof(StatusBarPlacement), placement))
        {
            throw new ArgumentOutOfRangeException(nameof(placement));
        }

        if (this.GetRow(row) is StatusBarLayout status && status.Placement != placement)
        {
            this.UpdateLayout(profile => SetRow(profile, row, status with { Placement = placement }));
        }
    }

    internal void SetRowDensity(LayoutRowKey row, DisplayStyle density)
    {
        RequireRow(row);
        if (!Enum.IsDefined(typeof(DisplayStyle), density))
        {
            throw new ArgumentOutOfRangeException(nameof(density));
        }

        if (row.Surface != EditorBarSurface.StatusBar && this.GetRow(row).Density != density)
        {
            this.UpdateLayout(
                profile => SetRow(profile, row, GetRow(profile, row) with { Density = density }));
        }
    }

    private RowItem? SelectedTrail =>
        this.TryFindSelectedElement(out var element, out var index) && element.Settings is BreadcrumbElementSettings
            ? RowItem.At(this.Row.Elements, index)
            : null;

    internal string? LinkedBreadcrumbName
    {
        get
        {
            if (this.SelectedTrail is not { Continuation: { } other } trail)
            {
                return null;
            }

            var partner = trail.Element.InstanceId == this.SelectedElementInstanceId ? other : trail.Element;
            return LayoutElementCatalog.Find(partner.ElementId)?.DisplayName;
        }
    }

    internal BreadcrumbStyle SelectedBreadcrumbStyle
    {
        get => this.SelectedTrail?.TrailStyle ?? BreadcrumbStyle.Inherit;
        set
        {
            if (!BreadcrumbStyleChoices.ForSegments.Contains(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }

            if (this.SelectedTrail is not { } trail || trail.TrailStyle == value)
            {
                return;
            }

            var key = this.SelectedRow;
            this.UpdateLayout(profile =>
            {
                var row = GetRow(profile, key);
                var elements = row.Elements.Select(element =>
                    trail.Contains(element.ElementId) && element.Settings is BreadcrumbElementSettings settings
                        ? element with { Settings = settings with { BreadcrumbStyle = value } }
                        : element).ToImmutableArray();
                return SetRow(profile, key, row with { Elements = elements });
            });
        }
    }

    internal bool IsRowDisplayed(LayoutRowKey row) => this.GetRow(row).IsDisplayed;

    internal bool RowHasElements(LayoutRowKey row)
    {
        RequireRow(row);
        return this.GetRow(row).HasElements;
    }

    internal string GetRowStatus(LayoutRowKey row)
    {
        var elements = GetElements(this.GetRow(row));
        var functionalCount = 0;
        foreach (var element in elements)
        {
            if (element == null || LayoutElementCatalog.IsStructural(element.ElementId))
            {
                continue;
            }

            functionalCount++;
        }

        if (functionalCount == 0)
        {
            if (elements.Any(element => element?.ElementId == BuiltInElementIds.Separator))
            {
                return "Layout only \u00b7 hidden in editor";
            }

            return elements.IsEmpty ? "Empty · hidden in editor" : "Only flexible space · hidden in editor";
        }

        return functionalCount + (functionalCount == 1 ? " element" : " elements");
    }

    internal void ClearRow(LayoutRowKey row)
    {
        RequireRow(row);
        if (!this.GetRow(row).HasElements)
        {
            return;
        }

        var previousRow = this.SelectedRow;
        var previousSelection = this._selectedElementInstanceId;
        if (TryFindElement(this.Profile, this.ResolveSelectedElementInstanceId(), out var selectedRow, out _, out _) &&
            selectedRow == row)
        {
            this.SelectedRow = row;
            this._selectedElementInstanceId = null;
        }

        try
        {
            this.UpdateLayout(profile =>
            {
                var current = GetRow(profile, row);
                if (!current.HasElements)
                {
                    return profile;
                }

                var safetyOptions = FindElementByType(current, BuiltInElementIds.Options);
                var cleared = SetRow(
                    profile,
                    row,
                    current with { Elements = ImmutableArray<LayoutElement>.Empty });
                return current.HasElements
                    ? EnsureOptionsAccess(cleared, row, safetyOptions)
                    : profile;
            });
        }
        catch (Exception)
        {
            this.SelectedRow = previousRow;
            this._selectedElementInstanceId = previousSelection;
            throw;
        }
    }

    internal void MoveRowContents(LayoutRowKey sourceRow, LayoutRowKey targetRow)
    {
        RequireDistinctRows(sourceRow, targetRow);
        if (!this.GetRow(sourceRow).HasElements)
        {
            throw new InvalidOperationException("The source row is empty.");
        }

        if (this.GetRow(targetRow).HasElements)
        {
            throw new InvalidOperationException("The target row is not empty. Swap the rows instead.");
        }

        var previousRow = this.SelectedRow;
        if (TryFindElement(this.Profile, this.ResolveSelectedElementInstanceId(), out var selectedRow, out _, out _) &&
            selectedRow == sourceRow)
        {
            this.SelectedRow = targetRow;
        }

        try
        {
            this.UpdateLayout(profile =>
                profile with { Layouts = profile.Layouts.MoveContents(sourceRow, targetRow) });
        }
        catch (Exception)
        {
            this.SelectedRow = previousRow;
            throw;
        }
    }

    internal void SwapRowContents(LayoutRowKey firstRow, LayoutRowKey secondRow)
    {
        RequireDistinctRows(firstRow, secondRow);
        var previousRow = this.SelectedRow;
        if (TryFindElement(this.Profile, this.ResolveSelectedElementInstanceId(), out var selectedRow, out _, out _))
        {
            if (selectedRow == firstRow)
            {
                this.SelectedRow = secondRow;
            }
            else if (selectedRow == secondRow)
            {
                this.SelectedRow = firstRow;
            }
        }

        try
        {
            this.UpdateLayout(profile => SwapRowContents(profile, firstRow, secondRow));
        }
        catch (Exception)
        {
            this.SelectedRow = previousRow;
            throw;
        }
    }

    internal ImmutableArray<LayoutElementSummary> GetElements(LayoutRowKey row)
    {
        RequireRow(row);
        return this.CreateSummaries(row, GetElements(this.GetRow(row)));
    }

    internal ImmutableArray<LayoutElementDefinition> GetAvailableElements(LayoutRowKey row)
    {
        RequireRow(row);
        var existingTypes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var element in GetElements(this.GetRow(row)))
        {
            if (element?.ElementId != null)
            {
                existingTypes.Add(element.ElementId);
            }
        }

        var builder = ImmutableArray.CreateBuilder<LayoutElementDefinition>();
        foreach (var definition in LayoutElementCatalog.All)
        {
            if (LayoutElementCatalog.CanRepeat(definition.ElementId) || !existingTypes.Contains(definition.ElementId))
            {
                builder.Add(definition);
            }
        }

        return builder.ToImmutable();
    }

    internal bool CanPlaceElement(string elementId, LayoutRowKey targetRow, string? movingInstanceId = null)
    {
        RequireRow(targetRow);
        if (string.IsNullOrWhiteSpace(elementId))
        {
            return false;
        }

        return (movingInstanceId != null || LayoutElementCatalog.Find(elementId) != null) &&
            !HasTypeConflict(this.GetRow(targetRow), elementId, movingInstanceId);
    }

    internal bool TrySelectRow(LayoutRowKey row)
    {
        RequireRow(row);
        if (this.SelectedRow == row)
        {
            return false;
        }

        this.SelectedRow = row;
        this._selectedElementInstanceId = null;
        this._selectedAvailableElementId = null;
        return true;
    }

    internal bool TrySelectElement(string? instanceId) => this.TrySelectElement(this.SelectedRow, instanceId);

    internal bool TrySelectElement(LayoutRowKey row, string? instanceId)
    {
        RequireRow(row);
        if (!ContainsInstance(this.GetRow(row), instanceId))
        {
            return false;
        }

        var changed = this.SelectedRow != row ||
            !string.Equals(this._selectedElementInstanceId, instanceId, StringComparison.Ordinal);
        this.SelectedRow = row;
        this._selectedElementInstanceId = instanceId;
        this._selectedAvailableElementId = null;
        return changed;
    }

    internal bool TrySelectAvailableElement(string? elementId)
    {
        if (FindDefinition(this.AvailableElements, elementId) == null ||
            string.Equals(this._selectedAvailableElementId, elementId, StringComparison.Ordinal))
        {
            return false;
        }

        this._selectedAvailableElementId = elementId;
        return true;
    }

    internal string AddSelectedElement()
    {
        var definition = FindDefinition(this.AvailableElements, this.ResolveSelectedAvailableElementId()) ??
            throw new InvalidOperationException("Select an available element first.");
        return this.AddElement(definition, this.SelectedRow, GetElements(this.Row).Length);
    }

    internal string AddElement(string elementId, LayoutRowKey targetRow, int insertionIndex)
    {
        var definition = LayoutElementCatalog.Find(elementId) ??
            throw new ArgumentException("The layout element is not in the current catalog.", nameof(elementId));
        return this.AddElement(definition, targetRow, insertionIndex);
    }

    internal string AddElement(LayoutElementDefinition definition, LayoutRowKey targetRow, int insertionIndex)
    {
        RequireRow(targetRow);
        var elementId = definition.ElementId;
        var targetElements = GetElements(this.GetRow(targetRow));
        RequireInsertionIndex(insertionIndex, targetElements.Length);
        var instanceId = this.CreateUniqueInstanceId();
        var safetyOptionsInstanceId = definition.IsStructural || string.Equals(elementId, BuiltInElementIds.Options, StringComparison.Ordinal) ||
            ContainsElementType(this.Profile.Layouts, BuiltInElementIds.Options)
                ? null
            : this.CreateUniqueInstanceId([instanceId]);
        var previousRow = this.SelectedRow;
        var previousElementSelection = this._selectedElementInstanceId;
        var previousAvailableSelection = this._selectedAvailableElementId;
        this.SelectedRow = targetRow;
        this._selectedElementInstanceId = instanceId;
        this._selectedAvailableElementId = null;
        try
        {
            this.UpdateLayout(profile =>
            {
                var current = GetRow(profile, targetRow);
                if (HasTypeConflict(current, definition.ElementId))
                {
                    throw new InvalidOperationException("That element already exists on the target row.");
                }

                if (ContainsInstance(profile.Layouts, instanceId))
                {
                    throw new InvalidOperationException("The generated layout-element identity is already in use.");
                }

                var elements = GetElements(current);
                RequireInsertionIndex(insertionIndex, elements.Length);
                var settings = definition.InitialSettings ?? LayoutElementCatalog.CreateDefaultSettings(elementId);
                var element = new LayoutElement(instanceId, elementId, definition.DefaultOverflowBehavior, settings);
                var updated = SetRow(
                    profile,
                    targetRow,
                    current with { Elements = elements.Insert(insertionIndex, element) });
                var safetyOptions = safetyOptionsInstanceId == null
                    ? null
                    : new LayoutElement(
                        safetyOptionsInstanceId,
                        BuiltInElementIds.Options,
                        LayoutElementCatalog.GetDefaultOverflowBehavior(BuiltInElementIds.Options));
                return EnsureOptionsAccess(updated, targetRow, safetyOptions);
            });
        }
        catch (Exception)
        {
            this.SelectedRow = previousRow;
            this._selectedElementInstanceId = previousElementSelection;
            this._selectedAvailableElementId = previousAvailableSelection;
            throw;
        }

        return instanceId;
    }

    internal bool CanCopyElement(string instanceId, LayoutRowKey targetRow)
    {
        RequireRow(targetRow);
        return TryFindElement(this.Profile, instanceId, out _, out var element, out _) &&
            !HasTypeConflict(this.GetRow(targetRow), element.ElementId);
    }

    internal string DuplicateElement(string instanceId)
    {
        if (!TryFindElement(this.Profile, instanceId, out var row, out _, out var index))
        {
            throw new InvalidOperationException("The layout element no longer exists.");
        }

        return this.CopyElement(instanceId, row, index + 1);
    }

    internal string CopyElement(string instanceId, LayoutRowKey targetRow, int insertionIndex)
    {
        RequireRow(targetRow);
        if (!TryFindElement(this.Profile, instanceId, out var sourceRow, out var source, out _))
        {
            throw new InvalidOperationException("The layout element no longer exists.");
        }

        var targetElements = GetElements(this.GetRow(targetRow));
        RequireInsertionIndex(insertionIndex, targetElements.Length);
        if (HasTypeConflict(this.GetRow(targetRow), source.ElementId))
        {
            throw new InvalidOperationException("That element already exists on the target row.");
        }

        var copiedInstanceId = this.CreateUniqueInstanceId();
        var previousRow = this.SelectedRow;
        var previousElementSelection = this._selectedElementInstanceId;
        var previousAvailableSelection = this._selectedAvailableElementId;
        this.SelectedRow = targetRow;
        this._selectedElementInstanceId = copiedInstanceId;
        this._selectedAvailableElementId = null;
        try
        {
            this.UpdateLayout(profile =>
            {
                if (!TryFindElement(profile, instanceId, out var latestSourceRow, out var latestSource, out _) ||
                    latestSourceRow != sourceRow)
                {
                    throw new InvalidOperationException("The layout element moved before it could be copied.");
                }

                var target = GetRow(profile, targetRow);
                if (HasTypeConflict(target, latestSource.ElementId))
                {
                    throw new InvalidOperationException("That element already exists on the target row.");
                }

                var elements = GetElements(target);
                RequireInsertionIndex(insertionIndex, elements.Length);
                var copied = latestSource with { InstanceId = copiedInstanceId };
                var updated = SetRow(
                    profile,
                    targetRow,
                    target with { Elements = elements.Insert(insertionIndex, copied) });
                return EnsureOptionsAccess(updated, targetRow);
            });
        }
        catch (Exception)
        {
            this.SelectedRow = previousRow;
            this._selectedElementInstanceId = previousElementSelection;
            this._selectedAvailableElementId = previousAvailableSelection;
            throw;
        }

        return copiedInstanceId;
    }

    internal int GetDropInsertionIndex(LayoutRowKey targetRow, int index, string elementId, string? movingInstanceId)
    {
        var target = GetElements(this.GetRow(targetRow));
        var droppingOptions = elementId == BuiltInElementIds.Options;
        var afterOptions = index == target.Length && index > 0 && target[index - 1]?.ElementId == BuiltInElementIds.Options;
        if (!afterOptions && (!droppingOptions || index == target.Length))
        {
            return index;
        }

        // Match EnsureOptionsAccess without building a tentative layout on every drag-over.
        foreach (var row in this.Profile.Layouts.AllRows)
        {
            if (row.Id == targetRow.Id && !droppingOptions)
            {
                continue;
            }

            var elements = GetElements(row);
            var last = elements.Length - 1;
            if (last >= 0 && movingInstanceId != null && elements[last]?.InstanceId == movingInstanceId)
            {
                last--;
            }

            if (last >= 0 && elements[last]?.ElementId == BuiltInElementIds.Options)
            {
                return index;
            }
        }

        return droppingOptions ? target.Length : index - 1;
    }

    internal bool CanMoveElement(string instanceId, LayoutRowKey targetRow, int insertionIndex)
    {
        var profile = this.Profile;
        if (!TryFindElement(profile, instanceId, out var sourceRow, out var element, out var sourceIndex) ||
            insertionIndex < 0 || insertionIndex > GetElements(GetRow(profile, targetRow)).Length ||
            !this.CanPlaceElement(element.ElementId, targetRow, instanceId))
        {
            return false;
        }

        if (sourceRow != targetRow)
        {
            return true;
        }

        if (insertionIndex == sourceIndex || insertionIndex == sourceIndex + 1)
        {
            return false;
        }

        // Avoid allocating draft layouts on every drag-over.
        var target = GetRow(profile, targetRow);
        var last = target.Elements.Length - 1;
        return (sourceIndex != last && (sourceIndex != last - 1 || insertionIndex <= last)) ||
            target.Elements[last].ElementId != BuiltInElementIds.Options ||
            (sourceIndex == last ? target.Elements[last - 1] : element).ElementId == BuiltInElementIds.Options ||
            profile.Layouts.HasTrailingOptionsOutside(targetRow);
    }

    internal void MoveElement(string instanceId, LayoutRowKey targetRow, int insertionIndex)
    {
        RequireRow(targetRow);
        if (!TryFindElement(this.Profile, instanceId, out var sourceRow, out var selected, out _))
        {
            throw new InvalidOperationException("The layout element no longer exists.");
        }

        var targetElements = GetElements(this.GetRow(targetRow));
        RequireInsertionIndex(insertionIndex, targetElements.Length);
        if (!this.CanPlaceElement(selected.ElementId, targetRow, instanceId))
        {
            throw new InvalidOperationException("That element already exists on the target row.");
        }

        if (!this.CanMoveElement(instanceId, targetRow, insertionIndex))
        {
            this.SelectedRow = targetRow;
            this._selectedElementInstanceId = instanceId;
            this._selectedAvailableElementId = null;
            return;
        }

        var previousRow = this.SelectedRow;
        var previousSelection = this._selectedElementInstanceId;
        this.SelectedRow = targetRow;
        this._selectedElementInstanceId = instanceId;
        this._selectedAvailableElementId = null;
        try
        {
            this.UpdateLayout(
                profile => EnsureOptionsAccess(
                    MoveElement(profile, instanceId, sourceRow, targetRow, insertionIndex),
                    targetRow));
        }
        catch (Exception)
        {
            this.SelectedRow = previousRow;
            this._selectedElementInstanceId = previousSelection;
            throw;
        }
    }

    internal void RemoveSelectedElement() => this.RemoveElement(this.RequireSelectedElement().InstanceId);

    internal void RemoveElement(string instanceId)
    {
        if (!TryFindElement(this.Profile, instanceId, out var row, out _, out _))
        {
            throw new InvalidOperationException("The layout element no longer exists.");
        }

        if (!this.CanRemoveElement(instanceId))
        {
            throw new InvalidOperationException(
                "At least one populated Editor Bar row must end with Editor Bar options. Clear all rows or keep this entry point.");
        }

        var previousRow = this.SelectedRow;
        var previousSelection = this._selectedElementInstanceId;
        if (string.Equals(this._selectedElementInstanceId, instanceId, StringComparison.Ordinal))
        {
            this._selectedElementInstanceId = null;
        }

        this.SelectedRow = row;
        try
        {
            this.UpdateLayout(profile =>
            {
                var current = GetRow(profile, row);
                if (!TryFindElement(current, instanceId, out _, out var index))
                {
                    throw new InvalidOperationException("The layout element no longer exists.");
                }

                return SetRow(profile, row, current with { Elements = GetElements(current).RemoveAt(index) });
            });
        }
        catch (Exception)
        {
            this.SelectedRow = previousRow;
            this._selectedElementInstanceId = previousSelection;
            throw;
        }
    }

    internal void MoveSelectedElementEarlier() => this.MoveSelectedElement(-1);

    internal void MoveSelectedElementLater() => this.MoveSelectedElement(1);

    internal bool CanRemoveElement(string instanceId)
    {
        if (!TryFindElement(this.Profile, instanceId, out var row, out _, out var index))
        {
            return false;
        }

        var current = GetRow(this.Profile, row);
        var updated = SetRow(
            this.Profile,
            row,
            current with { Elements = GetElements(current).RemoveAt(index) });
        return updated.Layouts.HasRequiredOptionsAccess;
    }

    internal bool CanResetRow(LayoutRowKey row)
    {
        var current = this.GetRow(row);
        var defaults = GetRowDefaults(this.Profile, row);
        return current with { Elements = defaults.Elements } != defaults || !current.Elements.SequenceEqual(defaults.Elements);
    }

    internal void ResetRow(LayoutRowKey row)
    {
        if (!this.CanResetRow(row))
        {
            return;
        }

        this.UpdateLayout(profile =>
        {
            var current = GetRow(profile, row);
            var defaults = GetRowDefaults(profile, row);
            var ids = new HashSet<string>(defaults.Elements.Select(element => element.InstanceId), StringComparer.Ordinal);

            LayoutElement ResolveIdentity(LayoutElement element)
            {
                // A default element may have been moved to a different row.
                if (ContainsElementType(current, element.ElementId) || !ContainsInstance(profile.Layouts, element.InstanceId))
                {
                    return element;
                }

                var id = this.CreateUniqueInstanceId(ids);
                ids.Add(id);
                return element with { InstanceId = id };
            }

            var elements = defaults.Elements.Select(ResolveIdentity).ToImmutableArray();
            return SetRow(profile, row, defaults with { Elements = elements });
        });
    }

    private static SurfaceLayout GetRowDefaults(EditorBarProfile profile, LayoutRowKey row)
    {
        var current = GetRow(profile, row);
        var template = ConfigurationDefaults.CreatePortable().Profiles[0].Layouts.GetRows(row.Surface)[0];
        var defaults = template with
        {
            Id = row.Id,
            Elements = template.Elements.Select(element => FindElementByType(current, element.ElementId) is { } existing
                ? element with { InstanceId = existing.InstanceId }
                : element).ToImmutableArray(),
        };

        // Keep the last settings button on this row instead of changing a sibling.
        if (!profile.Layouts.WithRow(row, defaults).HasRequiredOptionsAccess &&
            FindElementByType(current, BuiltInElementIds.Options) is { } options)
        {
            defaults = defaults with { Elements = ImmutableArray.Create(options) };
        }

        return defaults;
    }

    internal void ResetToDefaults()
    {
        var previousRow = this.SelectedRow;
        var previousElementSelection = this._selectedElementInstanceId;
        var previousAvailableSelection = this._selectedAvailableElementId;
        this._selectedRow = default;
        this._selectedElementInstanceId = null;
        this._selectedAvailableElementId = null;
        try
        {
            var defaults = ConfigurationDefaults.CreatePortable().Profiles[0].Layouts;
            this.UpdateLayout(profile => profile with { Layouts = defaults });
        }
        catch (Exception)
        {
            this.SelectedRow = previousRow;
            this._selectedElementInstanceId = previousElementSelection;
            this._selectedAvailableElementId = previousAvailableSelection;
            throw;
        }
    }

    internal void UpdateSelectedElementSettings<TSettings>(Func<TSettings, TSettings> update)
        where TSettings : LayoutElementSettings
    {
        if (update == null)
        {
            throw new ArgumentNullException(nameof(update));
        }

        if (this.SelectedElementSettings is not TSettings current)
        {
            throw new InvalidOperationException("The selected element does not own those settings.");
        }

        var updated = update(current) ?? throw new InvalidOperationException("Element settings are required.");
        if (!Equals(current, updated))
        {
            this.UpdateSelectedElement(element => element with { Settings = updated });
        }
    }

    private EditorBarProfile Profile =>
        this._profiles.SelectedProfile ?? throw new InvalidOperationException("Select an existing profile first.");

    private SurfaceLayout Row => this.GetRow(this.SelectedRow);

    private SurfaceLayout GetRow(LayoutRowKey row) => GetRow(this.Profile, row);

    private static ImmutableArray<LayoutElement> GetElements(SurfaceLayout row) =>
        row.Elements.IsDefault ? ImmutableArray<LayoutElement>.Empty : row.Elements;

    private static void RequireRow(LayoutRowKey row)
    {
        if (!Enum.IsDefined(typeof(EditorBarSurface), row.Surface) || string.IsNullOrWhiteSpace(row.Id))
        {
            throw new ArgumentOutOfRangeException(nameof(row));
        }
    }

    private static void RequireDistinctRows(LayoutRowKey first, LayoutRowKey second)
    {
        RequireRow(first);
        RequireRow(second);
        if (first == second)
        {
            throw new ArgumentException("Choose two different rows.");
        }
    }

    private static void RequireInsertionIndex(int insertionIndex, int elementCount)
    {
        if (insertionIndex < 0 || insertionIndex > elementCount)
        {
            throw new ArgumentOutOfRangeException(nameof(insertionIndex));
        }
    }

    private ImmutableArray<LayoutElementSummary> CreateSummaries(
        LayoutRowKey row,
        ImmutableArray<LayoutElement> elements)
    {
        if (elements.IsDefaultOrEmpty)
        {
            return ImmutableArray<LayoutElementSummary>.Empty;
        }

        var builder = ImmutableArray.CreateBuilder<LayoutElementSummary>(elements.Length);
        var selectedInstanceId = row == this.SelectedRow ? this.ResolveSelectedElementInstanceId() : null;
        for (var index = 0; index < elements.Length; index++)
        {
            var element = elements[index];
            if (element == null)
            {
                continue;
            }

            var definition = LayoutElementCatalog.Find(element.ElementId);
            var displayName = definition?.DisplayName ?? "Unavailable: " + element.ElementId;
            var previewName = GetPreviewName(element, definition);
            builder.Add(new LayoutElementSummary(
                element.InstanceId,
                element.ElementId,
                element.Settings is CustomLabelElementSettings ? displayName + " - " + previewName : displayName,
                previewName,
                element.OverflowBehavior,
                definition != null,
                row == this.SelectedRow && string.Equals(element.InstanceId, selectedInstanceId, StringComparison.Ordinal),
                definition?.IsStructural == true,
                definition != null && (definition.IsIconButton || element.Settings is AgentStatusElementSettings { ShowText: false }),
                RowItem.IsLinkedToPrevious(elements, index)));
        }

        return builder.ToImmutable();
    }

    private static string GetPreviewName(LayoutElement element, LayoutElementDefinition? definition)
    {
        if (element.Settings is CustomLabelElementSettings label && !string.IsNullOrWhiteSpace(label.Text))
        {
            var preview = label.Preview();
            return string.IsNullOrWhiteSpace(preview) ? definition?.PreviewName ?? "Label" : preview;
        }

        if (element.Settings is FileLabelElementSettings fileLabel)
        {
            return fileLabel.Display switch
            {
                FileLabelDisplay.FileName => "SampleDocument.cs",
                FileLabelDisplay.RelativePathInProject => @"Views\SampleDocument.cs",
                FileLabelDisplay.RelativePathInSolution => @"SampleProject\Views\SampleDocument.cs",
                FileLabelDisplay.AbsolutePath => @"C:\src\SampleProject\Views\SampleDocument.cs",
                _ => definition?.PreviewName ?? "File",
            };
        }

        return definition?.PreviewName ?? "Unavailable";
    }

    private static LayoutElementDefinition? FindDefinition(
        ImmutableArray<LayoutElementDefinition> definitions,
        string? elementId)
    {
        if (elementId == null)
        {
            return null;
        }

        foreach (var definition in definitions)
        {
            if (string.Equals(definition.ElementId, elementId, StringComparison.Ordinal))
            {
                return definition;
            }
        }

        return null;
    }

    internal string GetRowDisplayName(LayoutRowKey key)
    {
        var title = key.Surface switch
        {
            EditorBarSurface.Top => "Top editor bar",
            EditorBarSurface.Bottom => "Bottom editor bar",
            EditorBarSurface.StatusBar => "Status bar",
            EditorBarSurface.BottomControl => "Bottom controls bar (left)",
            EditorBarSurface.BottomControlRight => "Bottom controls bar (right)",
            _ => throw new ArgumentOutOfRangeException(nameof(key)),
        };

        return this.RowCount(key.Surface) == 1 ? title : title + " " + (this.IndexOf(key) + 1);
    }

    private static SurfaceLayout GetRow(EditorBarProfile profile, LayoutRowKey row) =>
        profile.Layouts.GetRow(row);

    private static EditorBarProfile SetRow(EditorBarProfile profile, LayoutRowKey row, SurfaceLayout layout) =>
        profile with { Layouts = profile.Layouts.WithRow(row, layout) };

    private static bool ContainsElementType(SurfaceLayout row, string elementId)
    {
        foreach (var element in GetElements(row))
        {
            if (element != null && string.Equals(element.ElementId, elementId, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool ContainsElementType(EditorBarLayouts layouts, string elementId) =>
        layouts.AllRows.Any(row => ContainsElementType(row, elementId));

    private static LayoutElement? FindElementByType(SurfaceLayout row, string elementId)
    {
        foreach (var element in GetElements(row))
        {
            if (element != null && string.Equals(element.ElementId, elementId, StringComparison.Ordinal))
            {
                return element;
            }
        }

        return null;
    }

    private static bool ContainsInstance(EditorBarLayouts layouts, string? instanceId) =>
        layouts.AllRows.Any(row => ContainsInstance(row, instanceId));

    private static bool ContainsInstance(SurfaceLayout row, string? instanceId) =>
        TryFindElement(row, instanceId, out _, out _);

    private static bool TryFindElement(
        SurfaceLayout row,
        string? instanceId,
        out LayoutElement element,
        out int index)
    {
        var elements = GetElements(row);
        for (var candidateIndex = 0; candidateIndex < elements.Length; candidateIndex++)
        {
            var candidate = elements[candidateIndex];
            if (candidate != null && string.Equals(candidate.InstanceId, instanceId, StringComparison.Ordinal))
            {
                element = candidate;
                index = candidateIndex;
                return true;
            }
        }

        element = null!;
        index = -1;
        return false;
    }

    private static bool TryFindElement(
        EditorBarProfile profile,
        string? instanceId,
        out LayoutRowKey row,
        out LayoutElement element,
        out int index)
    {
        foreach (var candidateRow in profile.Layouts.RowKeys)
        {
            if (TryFindElement(GetRow(profile, candidateRow), instanceId, out element, out index))
            {
                row = candidateRow;
                return true;
            }
        }

        row = default;
        element = null!;
        index = -1;
        return false;
    }

    private static EditorBarProfile MoveElement(
        EditorBarProfile profile,
        string instanceId,
        LayoutRowKey expectedSourceRow,
        LayoutRowKey targetRow,
        int insertionIndex)
    {
        if (!TryFindElement(profile, instanceId, out var sourceRow, out var element, out var sourceIndex) ||
            sourceRow != expectedSourceRow)
        {
            throw new InvalidOperationException("The layout element moved before this edit could be applied.");
        }

        var targetBeforeMove = GetRow(profile, targetRow);
        var targetBeforeMoveElements = GetElements(targetBeforeMove);
        RequireInsertionIndex(insertionIndex, targetBeforeMoveElements.Length);
        if (HasTypeConflict(targetBeforeMove, element.ElementId, instanceId))
        {
            throw new InvalidOperationException("That element already exists on the target row.");
        }

        var source = GetRow(profile, sourceRow);
        profile = SetRow(profile, sourceRow, source with { Elements = GetElements(source).RemoveAt(sourceIndex) });
        if (sourceRow == targetRow && sourceIndex < insertionIndex)
        {
            insertionIndex--;
        }

        var target = GetRow(profile, targetRow);
        var targetElements = GetElements(target);
        RequireInsertionIndex(insertionIndex, targetElements.Length);
        return SetRow(profile, targetRow, target with { Elements = targetElements.Insert(insertionIndex, element) });
    }

    private static EditorBarProfile SwapRowContents(
        EditorBarProfile profile,
        LayoutRowKey firstRow,
        LayoutRowKey secondRow)
    {
        var first = GetRow(profile, firstRow);
        var second = GetRow(profile, secondRow);
        profile = SetRow(profile, firstRow, first with { Elements = second.Elements });
        return SetRow(profile, secondRow, second with { Elements = first.Elements });
    }

    private static bool HasTypeConflict(
        SurfaceLayout row,
        string elementId,
        string? exceptInstanceId = null)
    {
        if (LayoutElementCatalog.CanRepeat(elementId))
        {
            return false;
        }

        foreach (var element in GetElements(row))
        {
            if (element != null &&
                string.Equals(element.ElementId, elementId, StringComparison.Ordinal) &&
                !string.Equals(element.InstanceId, exceptInstanceId, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private string CreateUniqueInstanceId(ICollection<string>? reservedInstanceIds = null)
    {
        for (var attempt = 0; attempt < MaximumIdentityAttempts; attempt++)
        {
            var candidate = this._createInstanceId();
            if (!string.IsNullOrWhiteSpace(candidate) &&
                !ContainsInstance(this.Profile.Layouts, candidate) &&
                reservedInstanceIds?.Contains(candidate) != true)
            {
                return candidate;
            }
        }

        throw new InvalidOperationException("A unique layout-element identity could not be created.");
    }

    private static EditorBarProfile EnsureOptionsAccess(
        EditorBarProfile profile,
        LayoutRowKey preferredRow,
        LayoutElement? fallbackOptions = null)
    {
        if (profile.Layouts.HasRequiredOptionsAccess)
        {
            return profile;
        }

        foreach (var row in GetRowsInPreferredOrder(profile.Layouts, preferredRow))
        {
            var current = GetRow(profile, row);
            var elements = GetElements(current);
            for (var index = elements.Length - 1; index >= 0; index--)
            {
                var element = elements[index];
                if (element == null || !string.Equals(element.ElementId, BuiltInElementIds.Options, StringComparison.Ordinal))
                {
                    continue;
                }

                var repaired = elements.RemoveAt(index).Add(element);
                return SetRow(profile, row, current with { Elements = repaired });
            }
        }

        if (fallbackOptions == null ||
            !string.Equals(fallbackOptions.ElementId, BuiltInElementIds.Options, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "At least one populated Editor Bar row must end with Editor Bar options.");
        }

        foreach (var row in GetRowsInPreferredOrder(profile.Layouts, preferredRow))
        {
            var current = GetRow(profile, row);
            if (!current.HasFunctionalElements)
            {
                continue;
            }

            return SetRow(
                profile,
                row,
                current with { Elements = GetElements(current).Add(fallbackOptions) });
        }

        return profile;
    }

    private static IEnumerable<LayoutRowKey> GetRowsInPreferredOrder(EditorBarLayouts layouts, LayoutRowKey preferredRow)
    {
        yield return preferredRow;
        foreach (var key in layouts.RowKeys)
        {
            if (key != preferredRow)
            {
                yield return key;
            }
        }
    }

    private string? ResolveSelectedElementInstanceId()
    {
        var row = this.Row;
        if (ContainsInstance(row, this._selectedElementInstanceId))
        {
            return this._selectedElementInstanceId;
        }

        var elements = GetElements(row);
        this._selectedElementInstanceId = elements.IsEmpty ? null : elements[0]?.InstanceId;
        return this._selectedElementInstanceId;
    }

    private string? ResolveSelectedAvailableElementId()
    {
        var definitions = this.AvailableElements;
        if (FindDefinition(definitions, this._selectedAvailableElementId) != null)
        {
            return this._selectedAvailableElementId;
        }

        this._selectedAvailableElementId = definitions.IsEmpty ? null : definitions[0].ElementId;
        return this._selectedAvailableElementId;
    }

    private bool TryFindSelectedElement(out LayoutElement element, out int index) =>
        TryFindElement(this.Row, this.ResolveSelectedElementInstanceId(), out element, out index);

    private LayoutElement RequireSelectedElement()
    {
        if (this.TryFindSelectedElement(out var element, out _))
        {
            return element;
        }

        throw new InvalidOperationException("Select an existing layout element first.");
    }

    private bool CanMoveSelectedElement(int offset) =>
        this.TryFindSelectedElement(out var selected, out var index) &&
        this.CanMoveElement(selected.InstanceId, this.SelectedRow, index + (offset < 0 ? -1 : 2));

    private void MoveSelectedElement(int offset)
    {
        if (!this.TryFindSelectedElement(out var selected, out var index))
        {
            throw new InvalidOperationException("Select an existing layout element first.");
        }

        var targetIndex = index + offset;
        if (targetIndex < 0 || targetIndex >= GetElements(this.Row).Length)
        {
            return;
        }

        this.MoveElement(selected.InstanceId, this.SelectedRow, offset < 0 ? targetIndex : targetIndex + 1);
    }

    private void UpdateSelectedElement(Func<LayoutElement, LayoutElement> update)
    {
        var selected = this.RequireSelectedElement();
        var row = this.SelectedRow;
        this.UpdateLayout(profile =>
        {
            var current = GetRow(profile, row);
            if (!TryFindElement(current, selected.InstanceId, out var latest, out var index))
            {
                throw new InvalidOperationException("The selected layout element no longer exists.");
            }

            return SetRow(profile, row, current with { Elements = GetElements(current).SetItem(index, update(latest)) });
        });
    }
}
