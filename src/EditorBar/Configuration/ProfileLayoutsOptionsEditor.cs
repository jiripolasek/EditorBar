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
/// Edits the three independent ordered surface layouts of the selected complete profile.
/// </summary>
internal sealed class ProfileLayoutsOptionsEditor
{
    private const int MaximumIdentityAttempts = 32;

    private readonly ProfilesOptionsSectionEditor _profiles;
    private readonly Func<string> _createInstanceId;
    private EditorBarSurface _selectedSurface = EditorBarSurface.Top;
    private string? _selectedElementInstanceId;
    private string? _selectedAvailableElementId;

    internal ProfileLayoutsOptionsEditor(
        ProfilesOptionsSectionEditor profiles,
        Func<string>? createInstanceId = null)
    {
        this._profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
        this._createInstanceId = createInstanceId ?? (() => Guid.NewGuid().ToString("N"));
    }

    internal EditorBarSurface SelectedSurface => this._selectedSurface;

    internal ImmutableArray<LayoutElementSummary> LeadingElements =>
        this.GetElements(this._selectedSurface, LayoutAlignment.Leading);

    internal ImmutableArray<LayoutElementSummary> TrailingElements =>
        this.GetElements(this._selectedSurface, LayoutAlignment.Trailing);

    internal ImmutableArray<LayoutElementDefinition> AvailableElements =>
        this.GetAvailableElements(this._selectedSurface);

    internal string? SelectedElementInstanceId => this.ResolveSelectedElementInstanceId();

    internal string? SelectedAvailableElementId => this.ResolveSelectedAvailableElementId();

    internal bool HasSelectedElement => this.TryFindSelectedElement(out _, out _, out _);

    internal string? SelectedElementId => this.TryFindSelectedElement(out var element, out _, out _)
        ? element.ElementId
        : null;

    internal LayoutElementSettings? SelectedElementSettings =>
        this.TryFindSelectedElement(out var element, out _, out _) ? element.Settings : null;

    internal bool HasSelectedAvailableElement =>
        FindDefinition(this.AvailableElements, this.ResolveSelectedAvailableElementId()) != null;

    internal bool CanMoveSelectedElementEarlier =>
        this.TryFindSelectedElement(out _, out _, out var index) && index > 0;

    internal bool CanMoveSelectedElementLater
    {
        get
        {
            if (!this.TryFindSelectedElement(out _, out var alignment, out var index))
            {
                return false;
            }

            return index < GetLayoutElements(this.Surface, alignment).Length - 1;
        }
    }

    internal bool CanMoveSelectedElementToLeading =>
        this.TryFindSelectedElement(out _, out var alignment, out _) && alignment == LayoutAlignment.Trailing;

    internal bool CanMoveSelectedElementToTrailing =>
        this.TryFindSelectedElement(out _, out var alignment, out _) && alignment == LayoutAlignment.Leading;

    internal bool SelectedElementEnabled
    {
        get => this.TryFindSelectedElement(out var element, out _, out _) && element.Enabled;
        set
        {
            if (!this.TryFindSelectedElement(out var element, out _, out _) || element.Enabled == value)
            {
                return;
            }

            this.UpdateSelectedElement(current => current with { Enabled = value });
        }
    }

    internal LayoutOverflowBehavior SelectedElementOverflowBehavior
    {
        get => this.TryFindSelectedElement(out var element, out _, out _)
            ? element.OverflowBehavior
            : LayoutOverflowBehavior.Automatic;
        set
        {
            if (!this.TryFindSelectedElement(out var element, out _, out _) || element.OverflowBehavior == value)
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
            if (!this.TryFindSelectedElement(out var element, out _, out _))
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
            if (!this.TryFindSelectedElement(out var element, out _, out _))
            {
                return "Select an element on a bar to configure it.";
            }

            var definition = LayoutElementCatalog.Find(element.ElementId);
            return definition?.Description ??
                "This element type is not available in this version. Its identity and position will be preserved.";
        }
    }

    internal string SelectedElementAlignment
    {
        get
        {
            if (!this.TryFindSelectedElement(out _, out var alignment, out _))
            {
                return string.Empty;
            }

            return GetSurfaceDisplayName(this._selectedSurface) + " · " +
                (alignment == LayoutAlignment.Leading ? "Leading side" : "Trailing side");
        }
    }

    internal string SelectedOverflowHelpText => this.SelectedElementOverflowBehavior switch
    {
        LayoutOverflowBehavior.Automatic => "Moves when space runs out; elements nearest the center overflow before elements nearest their anchored edge.",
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

        if (this.GetSurface(surface).Density == density)
        {
            return;
        }

        this._profiles.UpdateSelectedProfile(
            profile => SetSurface(profile, surface, GetSurface(profile, surface) with { Density = density }));
    }

    internal bool IsSurfaceDisplayed(EditorBarSurface surface) => this.GetSurface(surface).IsDisplayed;

    internal bool SurfaceHasElements(EditorBarSurface surface)
    {
        RequireSurface(surface);
        return this.GetSurface(surface).HasElements;
    }

    internal string GetSurfaceStatus(EditorBarSurface surface)
    {
        var layout = this.GetSurface(surface);
        var elementCount = CountElements(layout);
        var enabledElementCount = CountEnabledElements(layout);
        if (elementCount == 0)
        {
            return "Empty · hidden in editor";
        }

        if (enabledElementCount == 0)
        {
            return "Hidden · all elements turned off";
        }

        var visibleText = enabledElementCount + (enabledElementCount == 1 ? " visible element" : " visible elements");
        return enabledElementCount == elementCount
            ? visibleText
            : visibleText + " · " + (elementCount - enabledElementCount) + " hidden";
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
        if (TryFindElement(this.Profile, this.ResolveSelectedElementInstanceId(), out var selectedSurface, out _, out _, out _) &&
            selectedSurface == surface)
        {
            this._selectedSurface = surface;
            this._selectedElementInstanceId = null;
        }

        try
        {
            this._profiles.UpdateSelectedProfile(
                profile =>
                {
                    var current = GetSurface(profile, surface);
                    if (!current.HasElements)
                    {
                        return profile;
                    }

                    return SetSurface(
                        profile,
                        surface,
                        current with
                        {
                            Leading = ImmutableArray<LayoutElement>.Empty,
                            Trailing = ImmutableArray<LayoutElement>.Empty,
                        });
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
        if (TryFindElement(this.Profile, this.ResolveSelectedElementInstanceId(), out var selectedSurface, out _, out _, out _) &&
            selectedSurface == sourceSurface)
        {
            this._selectedSurface = targetSurface;
        }

        try
        {
            this._profiles.UpdateSelectedProfile(
                profile => MoveSurfaceContents(profile, sourceSurface, targetSurface));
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
        if (TryFindElement(this.Profile, this.ResolveSelectedElementInstanceId(), out var selectedSurface, out _, out _, out _))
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
            this._profiles.UpdateSelectedProfile(
                profile => SwapSurfaceContents(profile, firstSurface, secondSurface));
        }
        catch (Exception)
        {
            this._selectedSurface = previousSurface;
            throw;
        }
    }

    internal ImmutableArray<LayoutElementSummary> GetElements(
        EditorBarSurface surface,
        LayoutAlignment alignment)
    {
        RequireSurface(surface);
        RequireAlignment(alignment);
        return this.CreateSummaries(surface, GetLayoutElements(this.GetSurface(surface), alignment));
    }

    internal ImmutableArray<LayoutElementDefinition> GetAvailableElements(EditorBarSurface surface)
    {
        RequireSurface(surface);
        var layout = this.GetSurface(surface);
        var existingTypes = new HashSet<string>(StringComparer.Ordinal);
        AddElementTypes(layout.Leading, existingTypes);
        AddElementTypes(layout.Trailing, existingTypes);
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

        var target = this.GetSurface(targetSurface);
        foreach (var alignment in new[] { LayoutAlignment.Leading, LayoutAlignment.Trailing })
        {
            foreach (var element in GetLayoutElements(target, alignment))
            {
                if (element != null &&
                    string.Equals(element.ElementId, elementId, StringComparison.Ordinal) &&
                    !string.Equals(element.InstanceId, movingInstanceId, StringComparison.Ordinal))
                {
                    return false;
                }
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

    internal bool TrySelectElement(string? instanceId) =>
        this.TrySelectElement(this._selectedSurface, instanceId);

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

    internal string AddSelectedElement(LayoutAlignment alignment)
    {
        RequireAlignment(alignment);
        var definition = FindDefinition(this.AvailableElements, this.ResolveSelectedAvailableElementId()) ??
            throw new InvalidOperationException("Select an available element first.");
        return this.AddElement(
            definition.ElementId,
            this._selectedSurface,
            alignment,
            GetLayoutElements(this.Surface, alignment).Length);
    }

    internal string AddElement(
        string elementId,
        EditorBarSurface targetSurface,
        LayoutAlignment targetAlignment,
        int insertionIndex)
    {
        RequireSurface(targetSurface);
        RequireAlignment(targetAlignment);
        var definition = LayoutElementCatalog.Find(elementId) ??
            throw new ArgumentException("The layout element is not in the current catalog.", nameof(elementId));
        var targetElements = GetLayoutElements(this.GetSurface(targetSurface), targetAlignment);
        RequireInsertionIndex(insertionIndex, targetElements.Length);
        var instanceId = this.CreateUniqueInstanceId();
        var previousSurface = this._selectedSurface;
        var previousElementSelection = this._selectedElementInstanceId;
        var previousAvailableSelection = this._selectedAvailableElementId;
        this._selectedSurface = targetSurface;
        this._selectedElementInstanceId = instanceId;
        this._selectedAvailableElementId = null;
        try
        {
            this._profiles.UpdateSelectedProfile(
                profile =>
                {
                    var current = GetSurface(profile, targetSurface);
                    if (ContainsElementType(current, definition.ElementId))
                    {
                        throw new InvalidOperationException("That element already exists on the target surface.");
                    }

                    if (ContainsInstance(profile.Layouts, instanceId))
                    {
                        throw new InvalidOperationException("The generated layout-element identity is already in use.");
                    }

                    var elements = GetLayoutElements(current, targetAlignment);
                    RequireInsertionIndex(insertionIndex, elements.Length);
                    var element = new LayoutElement(
                        instanceId,
                        definition.ElementId,
                        true,
                        definition.DefaultOverflowBehavior);
                    var updated = SetLayoutElements(current, targetAlignment, elements.Insert(insertionIndex, element));
                    return SetSurface(profile, targetSurface, updated);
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

    internal void MoveElement(
        string instanceId,
        EditorBarSurface targetSurface,
        LayoutAlignment targetAlignment,
        int insertionIndex)
    {
        RequireSurface(targetSurface);
        RequireAlignment(targetAlignment);
        if (!TryFindElement(this.Profile, instanceId, out var sourceSurface, out var selected, out var sourceAlignment, out var sourceIndex))
        {
            throw new InvalidOperationException("The layout element no longer exists.");
        }

        var targetElements = GetLayoutElements(this.GetSurface(targetSurface), targetAlignment);
        RequireInsertionIndex(insertionIndex, targetElements.Length);
        if (!this.CanPlaceElement(selected.ElementId, targetSurface, instanceId))
        {
            throw new InvalidOperationException("That element already exists on the target surface.");
        }

        if (sourceSurface == targetSurface &&
            sourceAlignment == targetAlignment &&
            (insertionIndex == sourceIndex || insertionIndex == sourceIndex + 1))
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
                profile => MoveElement(
                    profile,
                    instanceId,
                    sourceSurface,
                    sourceAlignment,
                    targetSurface,
                    targetAlignment,
                    insertionIndex));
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
        if (!TryFindElement(this.Profile, instanceId, out var surface, out _, out _, out _))
        {
            throw new InvalidOperationException("The layout element no longer exists.");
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
            this._profiles.UpdateSelectedProfile(
                profile =>
                {
                    var current = GetSurface(profile, surface);
                    if (!TryFindElement(current, instanceId, out _, out var alignment, out var index))
                    {
                        throw new InvalidOperationException("The layout element no longer exists.");
                    }

                    return SetSurface(
                        profile,
                        surface,
                        SetLayoutElements(current, alignment, GetLayoutElements(current, alignment).RemoveAt(index)));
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

    internal void MoveSelectedElementToLeading() => this.MoveSelectedElementTo(LayoutAlignment.Leading);

    internal void MoveSelectedElementToTrailing() => this.MoveSelectedElementTo(LayoutAlignment.Trailing);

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
        if (Equals(current, updated))
        {
            return;
        }

        this.UpdateSelectedElement(element => element with { Settings = updated });
    }

    private EditorBarProfile Profile =>
        this._profiles.SelectedProfile ?? throw new InvalidOperationException("Select an existing profile first.");

    private SurfaceLayout Surface => this.GetSurface(this._selectedSurface);

    private SurfaceLayout GetSurface(EditorBarSurface surface) => GetSurface(this.Profile, surface);

    private static void RequireSurface(EditorBarSurface surface)
    {
        if (!Enum.IsDefined(typeof(EditorBarSurface), surface))
        {
            throw new ArgumentOutOfRangeException(nameof(surface));
        }
    }

    private static void RequireAlignment(LayoutAlignment alignment)
    {
        if (!Enum.IsDefined(typeof(LayoutAlignment), alignment))
        {
            throw new ArgumentOutOfRangeException(nameof(alignment));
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

    private static int CountEnabledElements(SurfaceLayout surface)
    {
        var count = 0;
        foreach (var alignment in new[] { LayoutAlignment.Leading, LayoutAlignment.Trailing })
        {
            foreach (var element in GetLayoutElements(surface, alignment))
            {
                if (element?.Enabled == true)
                {
                    count++;
                }
            }
        }

        return count;
    }

    private static int CountElements(SurfaceLayout surface) =>
        GetLayoutElements(surface, LayoutAlignment.Leading).Length +
        GetLayoutElements(surface, LayoutAlignment.Trailing).Length;

    private static string GetSurfaceDisplayName(EditorBarSurface surface) => surface switch
    {
        EditorBarSurface.Top => "Top",
        EditorBarSurface.Bottom => "Bottom",
        EditorBarSurface.BottomControl => "Bottom Control",
        _ => throw new ArgumentOutOfRangeException(nameof(surface)),
    };

    private static void AddElementTypes(ImmutableArray<LayoutElement> elements, HashSet<string> target)
    {
        if (elements.IsDefault)
        {
            return;
        }

        foreach (var element in elements)
        {
            if (element?.ElementId != null)
            {
                target.Add(element.ElementId);
            }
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
        var selectedInstanceId = surface == this._selectedSurface
            ? this.ResolveSelectedElementInstanceId()
            : null;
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
                element.Enabled,
                element.OverflowBehavior,
                definition != null,
                surface == this._selectedSurface &&
                    string.Equals(element.InstanceId, selectedInstanceId, StringComparison.Ordinal)));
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

    private static SurfaceLayout GetSurface(EditorBarProfile profile, EditorBarSurface surface) => surface switch
    {
        EditorBarSurface.Top => profile.Layouts.Top,
        EditorBarSurface.Bottom => profile.Layouts.Bottom,
        EditorBarSurface.BottomControl => profile.Layouts.BottomControl,
        _ => throw new ArgumentOutOfRangeException(nameof(surface)),
    };

    private static ImmutableArray<LayoutElement> GetLayoutElements(
        SurfaceLayout surface,
        LayoutAlignment alignment)
    {
        var elements = alignment switch
        {
            LayoutAlignment.Leading => surface.Leading,
            LayoutAlignment.Trailing => surface.Trailing,
            _ => throw new ArgumentOutOfRangeException(nameof(alignment)),
        };
        return elements.IsDefault ? ImmutableArray<LayoutElement>.Empty : elements;
    }

    private static SurfaceLayout SetLayoutElements(
        SurfaceLayout surface,
        LayoutAlignment alignment,
        ImmutableArray<LayoutElement> elements) => alignment switch
    {
        LayoutAlignment.Leading => surface with { Leading = elements },
        LayoutAlignment.Trailing => surface with { Trailing = elements },
        _ => throw new ArgumentOutOfRangeException(nameof(alignment)),
    };

    private static EditorBarProfile SetSurface(
        EditorBarProfile profile,
        EditorBarSurface surface,
        SurfaceLayout layout) => surface switch
    {
        EditorBarSurface.Top => profile with { Layouts = profile.Layouts with { Top = layout } },
        EditorBarSurface.Bottom => profile with { Layouts = profile.Layouts with { Bottom = layout } },
        EditorBarSurface.BottomControl => profile with { Layouts = profile.Layouts with { BottomControl = layout } },
        _ => throw new ArgumentOutOfRangeException(nameof(surface)),
    };

    private static bool ContainsElementType(SurfaceLayout surface, string elementId)
    {
        foreach (var alignment in new[] { LayoutAlignment.Leading, LayoutAlignment.Trailing })
        {
            foreach (var element in GetLayoutElements(surface, alignment))
            {
                if (element != null && string.Equals(element.ElementId, elementId, StringComparison.Ordinal))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool ContainsInstance(EditorBarLayouts layouts, string? instanceId) =>
        ContainsInstance(layouts.Top, instanceId) ||
        ContainsInstance(layouts.Bottom, instanceId) ||
        ContainsInstance(layouts.BottomControl, instanceId);

    private static bool ContainsInstance(SurfaceLayout surface, string? instanceId) =>
        TryFindElement(surface, instanceId, out _, out _, out _);

    private static bool TryFindElement(
        SurfaceLayout surface,
        string? instanceId,
        out LayoutElement element,
        out LayoutAlignment alignment,
        out int index)
    {
        foreach (var candidateAlignment in new[] { LayoutAlignment.Leading, LayoutAlignment.Trailing })
        {
            var elements = GetLayoutElements(surface, candidateAlignment);
            for (var candidateIndex = 0; candidateIndex < elements.Length; candidateIndex++)
            {
                var candidate = elements[candidateIndex];
                if (candidate != null && string.Equals(candidate.InstanceId, instanceId, StringComparison.Ordinal))
                {
                    element = candidate;
                    alignment = candidateAlignment;
                    index = candidateIndex;
                    return true;
                }
            }
        }

        element = null!;
        alignment = default;
        index = -1;
        return false;
    }

    private static bool TryFindElement(
        EditorBarProfile profile,
        string? instanceId,
        out EditorBarSurface surface,
        out LayoutElement element,
        out LayoutAlignment alignment,
        out int index)
    {
        foreach (var candidateSurface in new[]
        {
            EditorBarSurface.Top,
            EditorBarSurface.Bottom,
            EditorBarSurface.BottomControl,
        })
        {
            if (TryFindElement(GetSurface(profile, candidateSurface), instanceId, out element, out alignment, out index))
            {
                surface = candidateSurface;
                return true;
            }
        }

        surface = default;
        element = null!;
        alignment = default;
        index = -1;
        return false;
    }

    private static EditorBarProfile MoveElement(
        EditorBarProfile profile,
        string instanceId,
        EditorBarSurface expectedSourceSurface,
        LayoutAlignment expectedSourceAlignment,
        EditorBarSurface targetSurface,
        LayoutAlignment targetAlignment,
        int insertionIndex)
    {
        if (!TryFindElement(profile, instanceId, out var sourceSurface, out var element, out var sourceAlignment, out var sourceIndex) ||
            sourceSurface != expectedSourceSurface ||
            sourceAlignment != expectedSourceAlignment)
        {
            throw new InvalidOperationException("The layout element moved before this edit could be applied.");
        }

        var targetBeforeMove = GetSurface(profile, targetSurface);
        var targetBeforeMoveElements = GetLayoutElements(targetBeforeMove, targetAlignment);
        RequireInsertionIndex(insertionIndex, targetBeforeMoveElements.Length);
        if (ContainsElementTypeOtherThan(targetBeforeMove, element.ElementId, instanceId))
        {
            throw new InvalidOperationException("That element already exists on the target surface.");
        }

        var source = GetSurface(profile, sourceSurface);
        source = SetLayoutElements(
            source,
            sourceAlignment,
            GetLayoutElements(source, sourceAlignment).RemoveAt(sourceIndex));
        profile = SetSurface(profile, sourceSurface, source);

        if (sourceSurface == targetSurface &&
            sourceAlignment == targetAlignment &&
            sourceIndex < insertionIndex)
        {
            insertionIndex--;
        }

        var target = GetSurface(profile, targetSurface);
        var targetElements = GetLayoutElements(target, targetAlignment);
        RequireInsertionIndex(insertionIndex, targetElements.Length);
        target = SetLayoutElements(target, targetAlignment, targetElements.Insert(insertionIndex, element));
        return SetSurface(profile, targetSurface, target);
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

        profile = SetSurface(
            profile,
            sourceSurface,
            source with
            {
                Leading = ImmutableArray<LayoutElement>.Empty,
                Trailing = ImmutableArray<LayoutElement>.Empty,
            });
        return SetSurface(
            profile,
            targetSurface,
            target with
            {
                Leading = source.Leading,
                Trailing = source.Trailing,
            });
    }

    private static EditorBarProfile SwapSurfaceContents(
        EditorBarProfile profile,
        EditorBarSurface firstSurface,
        EditorBarSurface secondSurface)
    {
        var first = GetSurface(profile, firstSurface);
        var second = GetSurface(profile, secondSurface);
        profile = SetSurface(
            profile,
            firstSurface,
            first with
            {
                Leading = second.Leading,
                Trailing = second.Trailing,
            });
        return SetSurface(
            profile,
            secondSurface,
            second with
            {
                Leading = first.Leading,
                Trailing = first.Trailing,
            });
    }

    private static bool ContainsElementTypeOtherThan(
        SurfaceLayout surface,
        string elementId,
        string exceptInstanceId)
    {
        foreach (var alignment in new[] { LayoutAlignment.Leading, LayoutAlignment.Trailing })
        {
            foreach (var element in GetLayoutElements(surface, alignment))
            {
                if (element != null &&
                    string.Equals(element.ElementId, elementId, StringComparison.Ordinal) &&
                    !string.Equals(element.InstanceId, exceptInstanceId, StringComparison.Ordinal))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private string CreateUniqueInstanceId()
    {
        for (var attempt = 0; attempt < MaximumIdentityAttempts; attempt++)
        {
            var candidate = this._createInstanceId();
            if (!string.IsNullOrWhiteSpace(candidate) && !ContainsInstance(this.Profile.Layouts, candidate))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException("A unique layout-element identity could not be created.");
    }

    private string? ResolveSelectedElementInstanceId()
    {
        var surface = this.Surface;
        if (ContainsInstance(surface, this._selectedElementInstanceId))
        {
            return this._selectedElementInstanceId;
        }

        this._selectedElementInstanceId = !surface.Leading.IsDefaultOrEmpty
            ? surface.Leading[0]?.InstanceId
            : !surface.Trailing.IsDefaultOrEmpty
                ? surface.Trailing[0]?.InstanceId
                : null;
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

    private bool TryFindSelectedElement(
        out LayoutElement element,
        out LayoutAlignment alignment,
        out int index) =>
        TryFindElement(this.Surface, this.ResolveSelectedElementInstanceId(), out element, out alignment, out index);

    private LayoutElement RequireSelectedElement()
    {
        if (this.TryFindSelectedElement(out var element, out _, out _))
        {
            return element;
        }

        throw new InvalidOperationException("Select an existing layout element first.");
    }

    private void MoveSelectedElement(int offset)
    {
        if (!this.TryFindSelectedElement(out var selected, out var alignment, out var index))
        {
            throw new InvalidOperationException("Select an existing layout element first.");
        }

        var targetIndex = index + offset;
        if (targetIndex < 0 || targetIndex >= GetLayoutElements(this.Surface, alignment).Length)
        {
            return;
        }

        this.MoveElement(
            selected.InstanceId,
            this._selectedSurface,
            alignment,
            offset < 0 ? targetIndex : targetIndex + 1);
    }

    private void MoveSelectedElementTo(LayoutAlignment targetAlignment)
    {
        RequireAlignment(targetAlignment);
        if (!this.TryFindSelectedElement(out var selected, out var alignment, out _))
        {
            throw new InvalidOperationException("Select an existing layout element first.");
        }

        if (alignment == targetAlignment)
        {
            return;
        }

        this.MoveElement(
            selected.InstanceId,
            this._selectedSurface,
            targetAlignment,
            GetLayoutElements(this.Surface, targetAlignment).Length);
    }

    private void UpdateSelectedElement(Func<LayoutElement, LayoutElement> update)
    {
        var selected = this.RequireSelectedElement();
        var surface = this._selectedSurface;
        this._profiles.UpdateSelectedProfile(
            profile =>
            {
                var current = GetSurface(profile, surface);
                if (!TryFindElement(current, selected.InstanceId, out var latest, out var alignment, out var index))
                {
                    throw new InvalidOperationException("The selected layout element no longer exists.");
                }

                return SetSurface(
                    profile,
                    surface,
                    SetLayoutElements(current, alignment, GetLayoutElements(current, alignment).SetItem(index, update(latest))));
            });
    }
}
