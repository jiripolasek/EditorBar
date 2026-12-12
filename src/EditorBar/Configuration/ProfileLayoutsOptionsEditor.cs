// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using JPSoftworks.EditorBar.Options;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Edits the three independent, ordered Editor Bar rows of the selected profile.
/// </summary>
internal sealed class ProfileLayoutsOptionsEditor
{
    private const int MaximumIdentityAttempts = 32;

    private readonly ProfilesOptionsSectionEditor _profiles;
    private readonly Func<string> _createInstanceId;
    private EditorBarSurface _selectedSurface = EditorBarSurface.Top;
    private string? _selectedElementInstanceId;
    private string? _selectedAvailableElementId;

    internal ProfileLayoutsOptionsEditor(ProfilesOptionsSectionEditor profiles, Func<string>? createInstanceId = null)
    {
        this._profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
        this._createInstanceId = createInstanceId ?? (() => Guid.NewGuid().ToString("N"));
    }

    internal EditorBarSurface SelectedSurface => this._selectedSurface;

    internal ImmutableArray<LayoutElementSummary> Elements => this.GetElements(this._selectedSurface);

    internal ImmutableArray<LayoutElementDefinition> AvailableElements => this.GetAvailableElements(this._selectedSurface);

    internal string? SelectedElementInstanceId => this.ResolveSelectedElementInstanceId();

    internal string? SelectedAvailableElementId => this.ResolveSelectedAvailableElementId();

    internal bool HasSelectedElement => this.TryFindSelectedElement(out _, out _);

    internal bool SelectedElementIsStructural =>
        this.TryFindSelectedElement(out var element, out _) && LayoutElementCatalog.IsStructural(element.ElementId);

    internal string? SelectedElementId => this.TryFindSelectedElement(out var element, out _) ? element.ElementId : null;

    internal LayoutElementSettings? SelectedElementSettings =>
        this.TryFindSelectedElement(out var element, out _) ? element.Settings : null;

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

            return GetSurfaceDisplayName(this._selectedSurface) + " · Position " + (index + 1);
        }
    }

    internal string SelectedOverflowHelpText => this.SelectedElementIsStructural
        ? "Flexible space consumes the width left after the other elements are measured. It never moves into overflow."
        : this.SelectedElementOverflowBehavior switch
        {
            LayoutOverflowBehavior.Automatic => "Moves when space runs out; elements nearer the flexible space move before elements near an outer edge.",
            LayoutOverflowBehavior.KeepVisible => "Stays on the bar until every Automatic and Overflow first element has moved.",
            LayoutOverflowBehavior.OverflowFirst => "Moves into overflow before elements using Automatic behavior.",
            _ => "Select a supported responsive behavior.",
        };

    internal DisplayStyle GetSurfaceDensity(EditorBarSurface surface)
    {
        RequireSurface(surface);
        return this.GetSurface(surface).Density;
    }

    internal void SetSurfaceDensity(EditorBarSurface surface, DisplayStyle density)
    {
        RequireSurface(surface);
        if (!Enum.IsDefined(typeof(DisplayStyle), density))
        {
            throw new ArgumentOutOfRangeException(nameof(density));
        }

        if (this.GetSurface(surface).Density != density)
        {
            this._profiles.UpdateSelectedProfile(
                profile => SetSurface(profile, surface, GetSurface(profile, surface) with { Density = density }));
        }
    }

    internal bool IsSurfaceDisplayed(EditorBarSurface surface) => this.GetSurface(surface).IsDisplayed;

    internal bool SurfaceHasElements(EditorBarSurface surface)
    {
        RequireSurface(surface);
        return this.GetSurface(surface).HasElements;
    }

    internal string GetSurfaceStatus(EditorBarSurface surface)
    {
        var elements = GetElements(this.GetSurface(surface));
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
            return elements.IsEmpty ? "Empty · hidden in editor" : "Only flexible space · hidden in editor";
        }

        return functionalCount + (functionalCount == 1 ? " element" : " elements");
    }

    internal void ClearSurface(EditorBarSurface surface)
    {
        RequireSurface(surface);
        if (!this.GetSurface(surface).HasElements)
        {
            return;
        }

        var previousSurface = this._selectedSurface;
        var previousSelection = this._selectedElementInstanceId;
        if (TryFindElement(this.Profile, this.ResolveSelectedElementInstanceId(), out var selectedSurface, out _, out _) &&
            selectedSurface == surface)
        {
            this._selectedSurface = surface;
            this._selectedElementInstanceId = null;
        }

        try
        {
            this._profiles.UpdateSelectedProfile(profile =>
            {
                var current = GetSurface(profile, surface);
                if (!current.HasElements)
                {
                    return profile;
                }

                var safetyOptions = FindElementByType(current, BuiltInElementIds.Options);
                var cleared = SetSurface(
                    profile,
                    surface,
                    current with { Elements = ImmutableArray<LayoutElement>.Empty });
                return current.HasElements
                    ? EnsureOptionsAccess(cleared, surface, safetyOptions)
                    : profile;
            });
        }
        catch (Exception)
        {
            this._selectedSurface = previousSurface;
            this._selectedElementInstanceId = previousSelection;
            throw;
        }
    }

    internal void MoveSurfaceContents(EditorBarSurface sourceSurface, EditorBarSurface targetSurface)
    {
        RequireDistinctSurfaces(sourceSurface, targetSurface);
        if (!this.GetSurface(sourceSurface).HasElements)
        {
            throw new InvalidOperationException("The source row is empty.");
        }

        if (this.GetSurface(targetSurface).HasElements)
        {
            throw new InvalidOperationException("The target row is not empty. Swap the rows instead.");
        }

        var previousSurface = this._selectedSurface;
        if (TryFindElement(this.Profile, this.ResolveSelectedElementInstanceId(), out var selectedSurface, out _, out _) &&
            selectedSurface == sourceSurface)
        {
            this._selectedSurface = targetSurface;
        }

        try
        {
            this._profiles.UpdateSelectedProfile(profile => MoveSurfaceContents(profile, sourceSurface, targetSurface));
        }
        catch (Exception)
        {
            this._selectedSurface = previousSurface;
            throw;
        }
    }

    internal void SwapSurfaceContents(EditorBarSurface firstSurface, EditorBarSurface secondSurface)
    {
        RequireDistinctSurfaces(firstSurface, secondSurface);
        var previousSurface = this._selectedSurface;
        if (TryFindElement(this.Profile, this.ResolveSelectedElementInstanceId(), out var selectedSurface, out _, out _))
        {
            if (selectedSurface == firstSurface)
            {
                this._selectedSurface = secondSurface;
            }
            else if (selectedSurface == secondSurface)
            {
                this._selectedSurface = firstSurface;
            }
        }

        try
        {
            this._profiles.UpdateSelectedProfile(profile => SwapSurfaceContents(profile, firstSurface, secondSurface));
        }
        catch (Exception)
        {
            this._selectedSurface = previousSurface;
            throw;
        }
    }

    internal ImmutableArray<LayoutElementSummary> GetElements(EditorBarSurface surface)
    {
        RequireSurface(surface);
        return this.CreateSummaries(surface, GetElements(this.GetSurface(surface)));
    }

    internal ImmutableArray<LayoutElementDefinition> GetAvailableElements(EditorBarSurface surface)
    {
        RequireSurface(surface);
        var existingTypes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var element in GetElements(this.GetSurface(surface)))
        {
            if (element?.ElementId != null)
            {
                existingTypes.Add(element.ElementId);
            }
        }

        var builder = ImmutableArray.CreateBuilder<LayoutElementDefinition>();
        foreach (var definition in LayoutElementCatalog.All)
        {
            if (!existingTypes.Contains(definition.ElementId))
            {
                builder.Add(definition);
            }
        }

        return builder.ToImmutable();
    }

    internal bool CanPlaceElement(string elementId, EditorBarSurface targetSurface, string? movingInstanceId = null)
    {
        RequireSurface(targetSurface);
        if (string.IsNullOrWhiteSpace(elementId))
        {
            return false;
        }

        foreach (var element in GetElements(this.GetSurface(targetSurface)))
        {
            if (element != null &&
                string.Equals(element.ElementId, elementId, StringComparison.Ordinal) &&
                !string.Equals(element.InstanceId, movingInstanceId, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return movingInstanceId != null || LayoutElementCatalog.Find(elementId) != null;
    }

    internal bool TrySelectSurface(EditorBarSurface surface)
    {
        RequireSurface(surface);
        if (this._selectedSurface == surface)
        {
            return false;
        }

        this._selectedSurface = surface;
        this._selectedElementInstanceId = null;
        this._selectedAvailableElementId = null;
        return true;
    }

    internal bool TrySelectElement(string? instanceId) => this.TrySelectElement(this._selectedSurface, instanceId);

    internal bool TrySelectElement(EditorBarSurface surface, string? instanceId)
    {
        RequireSurface(surface);
        if (!ContainsInstance(this.GetSurface(surface), instanceId))
        {
            return false;
        }

        var changed = this._selectedSurface != surface ||
            !string.Equals(this._selectedElementInstanceId, instanceId, StringComparison.Ordinal);
        this._selectedSurface = surface;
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
        return this.AddElement(definition.ElementId, this._selectedSurface, GetElements(this.Surface).Length);
    }

    internal string AddElement(string elementId, EditorBarSurface targetSurface, int insertionIndex)
    {
        RequireSurface(targetSurface);
        var definition = LayoutElementCatalog.Find(elementId) ??
            throw new ArgumentException("The layout element is not in the current catalog.", nameof(elementId));
        var targetElements = GetElements(this.GetSurface(targetSurface));
        RequireInsertionIndex(insertionIndex, targetElements.Length);
        var instanceId = this.CreateUniqueInstanceId();
        var safetyOptionsInstanceId = string.Equals(elementId, BuiltInElementIds.Options, StringComparison.Ordinal) ||
            ContainsElementType(this.Profile.Layouts, BuiltInElementIds.Options)
                ? null
                : this.CreateUniqueInstanceId(instanceId);
        var previousSurface = this._selectedSurface;
        var previousElementSelection = this._selectedElementInstanceId;
        var previousAvailableSelection = this._selectedAvailableElementId;
        this._selectedSurface = targetSurface;
        this._selectedElementInstanceId = instanceId;
        this._selectedAvailableElementId = null;
        try
        {
            this._profiles.UpdateSelectedProfile(profile =>
            {
                var current = GetSurface(profile, targetSurface);
                if (ContainsElementType(current, definition.ElementId))
                {
                    throw new InvalidOperationException("That element already exists on the target row.");
                }

                if (ContainsInstance(profile.Layouts, instanceId))
                {
                    throw new InvalidOperationException("The generated layout-element identity is already in use.");
                }

                var elements = GetElements(current);
                RequireInsertionIndex(insertionIndex, elements.Length);
                var element = new LayoutElement(instanceId, definition.ElementId, definition.DefaultOverflowBehavior);
                var updated = SetSurface(
                    profile,
                    targetSurface,
                    current with { Elements = elements.Insert(insertionIndex, element) });
                var safetyOptions = safetyOptionsInstanceId == null
                    ? null
                    : new LayoutElement(
                        safetyOptionsInstanceId,
                        BuiltInElementIds.Options,
                        LayoutElementCatalog.GetDefaultOverflowBehavior(BuiltInElementIds.Options));
                return EnsureOptionsAccess(updated, targetSurface, safetyOptions);
            });
        }
        catch (Exception)
        {
            this._selectedSurface = previousSurface;
            this._selectedElementInstanceId = previousElementSelection;
            this._selectedAvailableElementId = previousAvailableSelection;
            throw;
        }

        return instanceId;
    }

    internal bool CanCopyElement(string instanceId, EditorBarSurface targetSurface)
    {
        RequireSurface(targetSurface);
        return TryFindElement(this.Profile, instanceId, out var sourceSurface, out var element, out _) &&
            sourceSurface != targetSurface &&
            !ContainsElementType(this.GetSurface(targetSurface), element.ElementId);
    }

    internal string CopyElement(string instanceId, EditorBarSurface targetSurface, int insertionIndex)
    {
        RequireSurface(targetSurface);
        if (!TryFindElement(this.Profile, instanceId, out var sourceSurface, out var source, out _))
        {
            throw new InvalidOperationException("The layout element no longer exists.");
        }

        if (sourceSurface == targetSurface)
        {
            throw new InvalidOperationException("Each element can appear only once on a row.");
        }

        var targetElements = GetElements(this.GetSurface(targetSurface));
        RequireInsertionIndex(insertionIndex, targetElements.Length);
        if (ContainsElementType(this.GetSurface(targetSurface), source.ElementId))
        {
            throw new InvalidOperationException("That element already exists on the target row.");
        }

        var copiedInstanceId = this.CreateUniqueInstanceId();
        var previousSurface = this._selectedSurface;
        var previousElementSelection = this._selectedElementInstanceId;
        var previousAvailableSelection = this._selectedAvailableElementId;
        this._selectedSurface = targetSurface;
        this._selectedElementInstanceId = copiedInstanceId;
        this._selectedAvailableElementId = null;
        try
        {
            this._profiles.UpdateSelectedProfile(profile =>
            {
                if (!TryFindElement(profile, instanceId, out var latestSourceSurface, out var latestSource, out _) ||
                    latestSourceSurface != sourceSurface)
                {
                    throw new InvalidOperationException("The layout element moved before it could be copied.");
                }

                var target = GetSurface(profile, targetSurface);
                if (ContainsElementType(target, latestSource.ElementId))
                {
                    throw new InvalidOperationException("That element already exists on the target row.");
                }

                var elements = GetElements(target);
                RequireInsertionIndex(insertionIndex, elements.Length);
                var copied = latestSource with { InstanceId = copiedInstanceId };
                var updated = SetSurface(
                    profile,
                    targetSurface,
                    target with { Elements = elements.Insert(insertionIndex, copied) });
                return EnsureOptionsAccess(updated, targetSurface);
            });
        }
        catch (Exception)
        {
            this._selectedSurface = previousSurface;
            this._selectedElementInstanceId = previousElementSelection;
            this._selectedAvailableElementId = previousAvailableSelection;
            throw;
        }

        return copiedInstanceId;
    }

    internal bool CanMoveElement(string instanceId, EditorBarSurface targetSurface, int insertionIndex)
    {
        var profile = this.Profile;
        if (!TryFindElement(profile, instanceId, out var sourceSurface, out var element, out var sourceIndex) ||
            insertionIndex < 0 || insertionIndex > GetElements(GetSurface(profile, targetSurface)).Length ||
            !this.CanPlaceElement(element.ElementId, targetSurface, instanceId))
        {
            return false;
        }

        if (sourceSurface != targetSurface)
        {
            return true;
        }

        if (insertionIndex == sourceIndex || insertionIndex == sourceIndex + 1)
        {
            return false;
        }

        // Avoid allocating draft layouts on every drag-over.
        var target = GetSurface(profile, targetSurface);
        var last = target.Elements.Length - 1;
        return (sourceIndex != last && (sourceIndex != last - 1 || insertionIndex <= last)) ||
            target.Elements[last].ElementId != BuiltInElementIds.Options ||
            profile.Layouts.HasTrailingOptionsOutside(targetSurface);
    }

    internal void MoveElement(string instanceId, EditorBarSurface targetSurface, int insertionIndex)
    {
        RequireSurface(targetSurface);
        if (!TryFindElement(this.Profile, instanceId, out var sourceSurface, out var selected, out _))
        {
            throw new InvalidOperationException("The layout element no longer exists.");
        }

        var targetElements = GetElements(this.GetSurface(targetSurface));
        RequireInsertionIndex(insertionIndex, targetElements.Length);
        if (!this.CanPlaceElement(selected.ElementId, targetSurface, instanceId))
        {
            throw new InvalidOperationException("That element already exists on the target row.");
        }

        if (!this.CanMoveElement(instanceId, targetSurface, insertionIndex))
        {
            this._selectedSurface = targetSurface;
            this._selectedElementInstanceId = instanceId;
            this._selectedAvailableElementId = null;
            return;
        }

        var previousSurface = this._selectedSurface;
        var previousSelection = this._selectedElementInstanceId;
        this._selectedSurface = targetSurface;
        this._selectedElementInstanceId = instanceId;
        this._selectedAvailableElementId = null;
        try
        {
            this._profiles.UpdateSelectedProfile(
                profile => EnsureOptionsAccess(
                    MoveElement(profile, instanceId, sourceSurface, targetSurface, insertionIndex),
                    targetSurface));
        }
        catch (Exception)
        {
            this._selectedSurface = previousSurface;
            this._selectedElementInstanceId = previousSelection;
            throw;
        }
    }

    internal void RemoveSelectedElement() => this.RemoveElement(this.RequireSelectedElement().InstanceId);

    internal void RemoveElement(string instanceId)
    {
        if (!TryFindElement(this.Profile, instanceId, out var surface, out _, out _))
        {
            throw new InvalidOperationException("The layout element no longer exists.");
        }

        if (!this.CanRemoveElement(instanceId))
        {
            throw new InvalidOperationException(
                "At least one populated Editor Bar row must end with Editor Bar options. Clear all rows or keep this entry point.");
        }

        var previousSurface = this._selectedSurface;
        var previousSelection = this._selectedElementInstanceId;
        if (string.Equals(this._selectedElementInstanceId, instanceId, StringComparison.Ordinal))
        {
            this._selectedElementInstanceId = null;
        }

        this._selectedSurface = surface;
        try
        {
            this._profiles.UpdateSelectedProfile(profile =>
            {
                var current = GetSurface(profile, surface);
                if (!TryFindElement(current, instanceId, out _, out var index))
                {
                    throw new InvalidOperationException("The layout element no longer exists.");
                }

                return SetSurface(profile, surface, current with { Elements = GetElements(current).RemoveAt(index) });
            });
        }
        catch (Exception)
        {
            this._selectedSurface = previousSurface;
            this._selectedElementInstanceId = previousSelection;
            throw;
        }
    }

    internal void MoveSelectedElementEarlier() => this.MoveSelectedElement(-1);

    internal void MoveSelectedElementLater() => this.MoveSelectedElement(1);

    internal bool CanRemoveElement(string instanceId)
    {
        if (!TryFindElement(this.Profile, instanceId, out var surface, out _, out var index))
        {
            return false;
        }

        var current = GetSurface(this.Profile, surface);
        var updated = SetSurface(
            this.Profile,
            surface,
            current with { Elements = GetElements(current).RemoveAt(index) });
        return updated.Layouts.HasRequiredOptionsAccess;
    }

    internal void ResetToDefaults()
    {
        var previousSurface = this._selectedSurface;
        var previousElementSelection = this._selectedElementInstanceId;
        var previousAvailableSelection = this._selectedAvailableElementId;
        this._selectedSurface = EditorBarSurface.Top;
        this._selectedElementInstanceId = null;
        this._selectedAvailableElementId = null;
        try
        {
            var defaults = ConfigurationDefaults.CreatePortable().Profiles[0].Layouts;
            this._profiles.UpdateSelectedProfile(profile => profile with { Layouts = defaults });
        }
        catch (Exception)
        {
            this._selectedSurface = previousSurface;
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

    private SurfaceLayout Surface => this.GetSurface(this._selectedSurface);

    private SurfaceLayout GetSurface(EditorBarSurface surface) => GetSurface(this.Profile, surface);

    private static ImmutableArray<LayoutElement> GetElements(SurfaceLayout surface) =>
        surface.Elements.IsDefault ? ImmutableArray<LayoutElement>.Empty : surface.Elements;

    private static void RequireSurface(EditorBarSurface surface)
    {
        if (!Enum.IsDefined(typeof(EditorBarSurface), surface))
        {
            throw new ArgumentOutOfRangeException(nameof(surface));
        }
    }

    private static void RequireDistinctSurfaces(EditorBarSurface first, EditorBarSurface second)
    {
        RequireSurface(first);
        RequireSurface(second);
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
        EditorBarSurface surface,
        ImmutableArray<LayoutElement> elements)
    {
        if (elements.IsDefaultOrEmpty)
        {
            return ImmutableArray<LayoutElementSummary>.Empty;
        }

        var builder = ImmutableArray.CreateBuilder<LayoutElementSummary>(elements.Length);
        var selectedInstanceId = surface == this._selectedSurface ? this.ResolveSelectedElementInstanceId() : null;
        foreach (var element in elements)
        {
            if (element == null)
            {
                continue;
            }

            var definition = LayoutElementCatalog.Find(element.ElementId);
            builder.Add(new LayoutElementSummary(
                element.InstanceId,
                element.ElementId,
                definition?.DisplayName ?? "Unavailable: " + element.ElementId,
                GetPreviewName(element, definition),
                element.OverflowBehavior,
                definition != null,
                surface == this._selectedSurface && string.Equals(element.InstanceId, selectedInstanceId, StringComparison.Ordinal),
                definition?.IsStructural == true));
        }

        return builder.ToImmutable();
    }

    private static string GetPreviewName(LayoutElement element, LayoutElementDefinition? definition)
    {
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

    private static string GetSurfaceDisplayName(EditorBarSurface surface) => surface switch
    {
        EditorBarSurface.Top => "Top editor bar",
        EditorBarSurface.Bottom => "Bottom editor bar",
        EditorBarSurface.BottomControl => "Bottom controls bar",
        _ => throw new ArgumentOutOfRangeException(nameof(surface)),
    };

    private static SurfaceLayout GetSurface(EditorBarProfile profile, EditorBarSurface surface) => surface switch
    {
        EditorBarSurface.Top => profile.Layouts.Top,
        EditorBarSurface.Bottom => profile.Layouts.Bottom,
        EditorBarSurface.BottomControl => profile.Layouts.BottomControl,
        _ => throw new ArgumentOutOfRangeException(nameof(surface)),
    };

    private static EditorBarProfile SetSurface(EditorBarProfile profile, EditorBarSurface surface, SurfaceLayout layout) =>
        surface switch
        {
            EditorBarSurface.Top => profile with { Layouts = profile.Layouts with { Top = layout } },
            EditorBarSurface.Bottom => profile with { Layouts = profile.Layouts with { Bottom = layout } },
            EditorBarSurface.BottomControl => profile with { Layouts = profile.Layouts with { BottomControl = layout } },
            _ => throw new ArgumentOutOfRangeException(nameof(surface)),
        };

    private static bool ContainsElementType(SurfaceLayout surface, string elementId)
    {
        foreach (var element in GetElements(surface))
        {
            if (element != null && string.Equals(element.ElementId, elementId, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool ContainsElementType(EditorBarLayouts layouts, string elementId) =>
        ContainsElementType(layouts.Top, elementId) ||
        ContainsElementType(layouts.Bottom, elementId) ||
        ContainsElementType(layouts.BottomControl, elementId);

    private static LayoutElement? FindElementByType(SurfaceLayout surface, string elementId)
    {
        foreach (var element in GetElements(surface))
        {
            if (element != null && string.Equals(element.ElementId, elementId, StringComparison.Ordinal))
            {
                return element;
            }
        }

        return null;
    }

    private static bool ContainsInstance(EditorBarLayouts layouts, string? instanceId) =>
        ContainsInstance(layouts.Top, instanceId) ||
        ContainsInstance(layouts.Bottom, instanceId) ||
        ContainsInstance(layouts.BottomControl, instanceId);

    private static bool ContainsInstance(SurfaceLayout surface, string? instanceId) =>
        TryFindElement(surface, instanceId, out _, out _);

    private static bool TryFindElement(
        SurfaceLayout surface,
        string? instanceId,
        out LayoutElement element,
        out int index)
    {
        var elements = GetElements(surface);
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
        out EditorBarSurface surface,
        out LayoutElement element,
        out int index)
    {
        foreach (var candidateSurface in new[]
        {
            EditorBarSurface.Top,
            EditorBarSurface.Bottom,
            EditorBarSurface.BottomControl,
        })
        {
            if (TryFindElement(GetSurface(profile, candidateSurface), instanceId, out element, out index))
            {
                surface = candidateSurface;
                return true;
            }
        }

        surface = default;
        element = null!;
        index = -1;
        return false;
    }

    private static EditorBarProfile MoveElement(
        EditorBarProfile profile,
        string instanceId,
        EditorBarSurface expectedSourceSurface,
        EditorBarSurface targetSurface,
        int insertionIndex)
    {
        if (!TryFindElement(profile, instanceId, out var sourceSurface, out var element, out var sourceIndex) ||
            sourceSurface != expectedSourceSurface)
        {
            throw new InvalidOperationException("The layout element moved before this edit could be applied.");
        }

        var targetBeforeMove = GetSurface(profile, targetSurface);
        var targetBeforeMoveElements = GetElements(targetBeforeMove);
        RequireInsertionIndex(insertionIndex, targetBeforeMoveElements.Length);
        if (ContainsElementTypeOtherThan(targetBeforeMove, element.ElementId, instanceId))
        {
            throw new InvalidOperationException("That element already exists on the target row.");
        }

        var source = GetSurface(profile, sourceSurface);
        profile = SetSurface(profile, sourceSurface, source with { Elements = GetElements(source).RemoveAt(sourceIndex) });
        if (sourceSurface == targetSurface && sourceIndex < insertionIndex)
        {
            insertionIndex--;
        }

        var target = GetSurface(profile, targetSurface);
        var targetElements = GetElements(target);
        RequireInsertionIndex(insertionIndex, targetElements.Length);
        return SetSurface(profile, targetSurface, target with { Elements = targetElements.Insert(insertionIndex, element) });
    }

    private static EditorBarProfile MoveSurfaceContents(
        EditorBarProfile profile,
        EditorBarSurface sourceSurface,
        EditorBarSurface targetSurface)
    {
        var source = GetSurface(profile, sourceSurface);
        var target = GetSurface(profile, targetSurface);
        if (!source.HasElements)
        {
            throw new InvalidOperationException("The source row is empty.");
        }

        if (target.HasElements)
        {
            throw new InvalidOperationException("The target row is not empty. Swap the rows instead.");
        }

        profile = SetSurface(profile, sourceSurface, source with { Elements = ImmutableArray<LayoutElement>.Empty });
        return SetSurface(profile, targetSurface, target with { Elements = source.Elements });
    }

    private static EditorBarProfile SwapSurfaceContents(
        EditorBarProfile profile,
        EditorBarSurface firstSurface,
        EditorBarSurface secondSurface)
    {
        var first = GetSurface(profile, firstSurface);
        var second = GetSurface(profile, secondSurface);
        profile = SetSurface(profile, firstSurface, first with { Elements = second.Elements });
        return SetSurface(profile, secondSurface, second with { Elements = first.Elements });
    }

    private static bool ContainsElementTypeOtherThan(
        SurfaceLayout surface,
        string elementId,
        string exceptInstanceId)
    {
        foreach (var element in GetElements(surface))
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

    private string CreateUniqueInstanceId(params string[] reservedInstanceIds)
    {
        for (var attempt = 0; attempt < MaximumIdentityAttempts; attempt++)
        {
            var candidate = this._createInstanceId();
            if (!string.IsNullOrWhiteSpace(candidate) &&
                !ContainsInstance(this.Profile.Layouts, candidate) &&
                Array.IndexOf(reservedInstanceIds, candidate) < 0)
            {
                return candidate;
            }
        }

        throw new InvalidOperationException("A unique layout-element identity could not be created.");
    }

    private static EditorBarProfile EnsureOptionsAccess(
        EditorBarProfile profile,
        EditorBarSurface preferredSurface,
        LayoutElement? fallbackOptions = null)
    {
        if (profile.Layouts.HasRequiredOptionsAccess)
        {
            return profile;
        }

        foreach (var surface in GetSurfacesInPreferredOrder(preferredSurface))
        {
            var current = GetSurface(profile, surface);
            var elements = GetElements(current);
            for (var index = 0; index < elements.Length; index++)
            {
                var element = elements[index];
                if (element == null || !string.Equals(element.ElementId, BuiltInElementIds.Options, StringComparison.Ordinal))
                {
                    continue;
                }

                var repaired = elements.RemoveAt(index).Add(element);
                return SetSurface(profile, surface, current with { Elements = repaired });
            }
        }

        if (fallbackOptions == null ||
            !string.Equals(fallbackOptions.ElementId, BuiltInElementIds.Options, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "At least one populated Editor Bar row must end with Editor Bar options.");
        }

        foreach (var surface in GetSurfacesInPreferredOrder(preferredSurface))
        {
            var current = GetSurface(profile, surface);
            if (!current.HasFunctionalElements)
            {
                continue;
            }

            return SetSurface(
                profile,
                surface,
                current with { Elements = GetElements(current).Add(fallbackOptions) });
        }

        return profile;
    }

    private static EditorBarSurface[] GetSurfacesInPreferredOrder(EditorBarSurface preferredSurface) => preferredSurface switch
    {
        EditorBarSurface.Top => [EditorBarSurface.Top, EditorBarSurface.Bottom, EditorBarSurface.BottomControl],
        EditorBarSurface.Bottom => [EditorBarSurface.Bottom, EditorBarSurface.Top, EditorBarSurface.BottomControl],
        EditorBarSurface.BottomControl => [EditorBarSurface.BottomControl, EditorBarSurface.Top, EditorBarSurface.Bottom],
        _ => throw new ArgumentOutOfRangeException(nameof(preferredSurface)),
    };

    private string? ResolveSelectedElementInstanceId()
    {
        var surface = this.Surface;
        if (ContainsInstance(surface, this._selectedElementInstanceId))
        {
            return this._selectedElementInstanceId;
        }

        var elements = GetElements(surface);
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
        TryFindElement(this.Surface, this.ResolveSelectedElementInstanceId(), out element, out index);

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
        this.CanMoveElement(selected.InstanceId, this._selectedSurface, index + (offset < 0 ? -1 : 2));

    private void MoveSelectedElement(int offset)
    {
        if (!this.TryFindSelectedElement(out var selected, out var index))
        {
            throw new InvalidOperationException("Select an existing layout element first.");
        }

        var targetIndex = index + offset;
        if (targetIndex < 0 || targetIndex >= GetElements(this.Surface).Length)
        {
            return;
        }

        this.MoveElement(selected.InstanceId, this._selectedSurface, offset < 0 ? targetIndex : targetIndex + 1);
    }

    private void UpdateSelectedElement(Func<LayoutElement, LayoutElement> update)
    {
        var selected = this.RequireSelectedElement();
        var surface = this._selectedSurface;
        this._profiles.UpdateSelectedProfile(profile =>
        {
            var current = GetSurface(profile, surface);
            if (!TryFindElement(current, selected.InstanceId, out var latest, out var index))
            {
                throw new InvalidOperationException("The selected layout element no longer exists.");
            }

            return SetSurface(profile, surface, current with { Elements = GetElements(current).SetItem(index, update(latest)) });
        });
    }
}
