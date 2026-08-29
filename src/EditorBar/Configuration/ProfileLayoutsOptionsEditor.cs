// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.Immutable;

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

    internal bool SurfaceEnabled
    {
        get => this.Surface.Enabled;
        set
        {
            if (this.Surface.Enabled == value)
            {
                return;
            }

            var surface = this._selectedSurface;
            this._profiles.UpdateSelectedProfile(
                profile => SetSurface(profile, surface, GetSurface(profile, surface) with { Enabled = value }));
        }
    }

    internal ImmutableArray<LayoutElementSummary> LeadingElements =>
        CreateSummaries(this.Surface.Leading);

    internal ImmutableArray<LayoutElementSummary> TrailingElements =>
        CreateSummaries(this.Surface.Trailing);

    internal ImmutableArray<LayoutElementDefinition> AvailableElements
    {
        get
        {
            var surface = this.Surface;
            var existingTypes = new HashSet<string>(StringComparer.Ordinal);
            AddElementTypes(surface.Leading, existingTypes);
            AddElementTypes(surface.Trailing, existingTypes);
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
    }

    internal string? SelectedElementInstanceId => this.ResolveSelectedElementInstanceId();

    internal string? SelectedAvailableElementId => this.ResolveSelectedAvailableElementId();

    internal bool HasSelectedElement => this.TryFindSelectedElement(out _, out _, out _);

    internal bool HasSelectedAvailableElement =>
        FindDefinition(this.AvailableElements, this.ResolveSelectedAvailableElementId()) != null;

    internal bool CanMoveSelectedElementEarlier
    {
        get
        {
            return this.TryFindSelectedElement(out _, out _, out var index) && index > 0;
        }
    }

    internal bool CanMoveSelectedElementLater
    {
        get
        {
            if (!this.TryFindSelectedElement(out _, out var alignment, out var index))
            {
                return false;
            }

            return index < GetElements(this.Surface, alignment).Length - 1;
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
                return "Select an element to edit its visibility and responsive behavior.";
            }

            var definition = LayoutElementCatalog.Find(element.ElementId);
            return definition?.Description ??
                "This element type is not available in this version. Its identity and position will be preserved.";
        }
    }

    internal string SelectedElementAlignment =>
        this.TryFindSelectedElement(out _, out var alignment, out _)
            ? alignment == LayoutAlignment.Leading ? "Leading side" : "Trailing side"
            : string.Empty;

    internal string SelectedOverflowHelpText => this.SelectedElementOverflowBehavior switch
    {
        LayoutOverflowBehavior.Automatic => "Moves when space runs out; elements nearest the center overflow before elements nearest their anchored edge.",
        LayoutOverflowBehavior.KeepVisible => "Stays on the bar until every Automatic and Overflow first element has moved.",
        LayoutOverflowBehavior.OverflowFirst => "Moves into overflow before elements using Automatic behavior.",
        _ => "Select a supported responsive behavior.",
    };

    internal bool TrySelectSurface(EditorBarSurface surface)
    {
        if (!Enum.IsDefined(typeof(EditorBarSurface), surface))
        {
            throw new ArgumentOutOfRangeException(nameof(surface));
        }

        if (this._selectedSurface == surface)
        {
            return false;
        }

        this._selectedSurface = surface;
        this._selectedElementInstanceId = null;
        this._selectedAvailableElementId = null;
        return true;
    }

    internal bool TrySelectElement(string? instanceId)
    {
        if (!ContainsInstance(this.Surface, instanceId) ||
            string.Equals(this._selectedElementInstanceId, instanceId, StringComparison.Ordinal))
        {
            return false;
        }

        this._selectedElementInstanceId = instanceId;
        return true;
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
        if (!Enum.IsDefined(typeof(LayoutAlignment), alignment))
        {
            throw new ArgumentOutOfRangeException(nameof(alignment));
        }

        var definition = FindDefinition(this.AvailableElements, this.ResolveSelectedAvailableElementId()) ??
            throw new InvalidOperationException("Select an available element first.");
        var surface = this._selectedSurface;
        var instanceId = this.CreateUniqueInstanceId();
        var previousElementSelection = this._selectedElementInstanceId;
        var previousAvailableSelection = this._selectedAvailableElementId;
        this._selectedElementInstanceId = instanceId;
        this._selectedAvailableElementId = null;
        try
        {
            this._profiles.UpdateSelectedProfile(
                profile =>
                {
                    var current = GetSurface(profile, surface);
                    if (ContainsElementType(current, definition.ElementId))
                    {
                        throw new InvalidOperationException("That element already exists on the selected surface.");
                    }

                    if (ContainsInstance(profile.Layouts, instanceId))
                    {
                        throw new InvalidOperationException("The generated layout-element identity is already in use.");
                    }

                    var element = new LayoutElement(
                        instanceId,
                        definition.ElementId,
                        true,
                        definition.DefaultOverflowBehavior);
                    return SetSurface(profile, surface, SetElements(current, alignment, GetElements(current, alignment).Add(element)));
                });
        }
        catch (Exception)
        {
            this._selectedElementInstanceId = previousElementSelection;
            this._selectedAvailableElementId = previousAvailableSelection;
            throw;
        }

        return instanceId;
    }

    internal void RemoveSelectedElement()
    {
        var instanceId = this.RequireSelectedElement().InstanceId;
        var surface = this._selectedSurface;
        var previousSelection = this._selectedElementInstanceId;
        this._selectedElementInstanceId = null;
        try
        {
            this._profiles.UpdateSelectedProfile(
                profile =>
                {
                    var current = GetSurface(profile, surface);
                    if (!TryFindElement(current, instanceId, out _, out var alignment, out var index))
                    {
                        throw new InvalidOperationException("The selected layout element no longer exists.");
                    }

                    return SetSurface(
                        profile,
                        surface,
                        SetElements(current, alignment, GetElements(current, alignment).RemoveAt(index)));
                });
        }
        catch (Exception)
        {
            this._selectedElementInstanceId = previousSelection;
            throw;
        }
    }

    internal void MoveSelectedElementEarlier() => this.MoveSelectedElement(-1);

    internal void MoveSelectedElementLater() => this.MoveSelectedElement(1);

    internal void MoveSelectedElementToLeading() => this.MoveSelectedElementTo(LayoutAlignment.Leading);

    internal void MoveSelectedElementToTrailing() => this.MoveSelectedElementTo(LayoutAlignment.Trailing);

    private EditorBarProfile Profile =>
        this._profiles.SelectedProfile ?? throw new InvalidOperationException("Select an existing profile first.");

    private SurfaceLayout Surface => GetSurface(this.Profile, this._selectedSurface);

    private static void AddElementTypes(ImmutableArray<LayoutElement> elements, HashSet<string> target)
    {
        if (elements.IsDefault)
        {
            return;
        }

        foreach (var element in elements)
        {
            if (element != null && element.ElementId != null)
            {
                target.Add(element.ElementId);
            }
        }
    }

    private static ImmutableArray<LayoutElementSummary> CreateSummaries(ImmutableArray<LayoutElement> elements)
    {
        if (elements.IsDefaultOrEmpty)
        {
            return ImmutableArray<LayoutElementSummary>.Empty;
        }

        var builder = ImmutableArray.CreateBuilder<LayoutElementSummary>(elements.Length);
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
                definition?.PreviewName ?? "Unavailable",
                element.Enabled,
                element.OverflowBehavior,
                definition != null));
        }

        return builder.MoveToImmutable();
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

    private static ImmutableArray<LayoutElement> GetElements(SurfaceLayout surface, LayoutAlignment alignment) => alignment switch
    {
        LayoutAlignment.Leading => surface.Leading,
        LayoutAlignment.Trailing => surface.Trailing,
        _ => throw new ArgumentOutOfRangeException(nameof(alignment)),
    };

    private static SurfaceLayout SetElements(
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
            foreach (var element in GetElements(surface, alignment))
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
            var elements = GetElements(surface, candidateAlignment);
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

        var currentElements = GetElements(this.Surface, alignment);
        var target = index + offset;
        if (target < 0 || target >= currentElements.Length)
        {
            return;
        }

        var surface = this._selectedSurface;
        this._profiles.UpdateSelectedProfile(
            profile =>
            {
                var current = GetSurface(profile, surface);
                if (!TryFindElement(current, selected.InstanceId, out var latest, out var latestAlignment, out var latestIndex) ||
                    latestAlignment != alignment)
                {
                    throw new InvalidOperationException("The selected layout element no longer exists on that side.");
                }

                var latestElements = GetElements(current, latestAlignment);
                var latestTarget = latestIndex + offset;
                if (latestTarget < 0 || latestTarget >= latestElements.Length)
                {
                    return profile;
                }

                var moved = latestElements.RemoveAt(latestIndex).Insert(latestTarget, latest);
                return SetSurface(profile, surface, SetElements(current, latestAlignment, moved));
            });
    }

    private void MoveSelectedElementTo(LayoutAlignment targetAlignment)
    {
        if (!this.TryFindSelectedElement(out var selected, out var alignment, out _))
        {
            throw new InvalidOperationException("Select an existing layout element first.");
        }

        if (alignment == targetAlignment)
        {
            return;
        }

        var surface = this._selectedSurface;
        this._profiles.UpdateSelectedProfile(
            profile =>
            {
                var current = GetSurface(profile, surface);
                if (!TryFindElement(current, selected.InstanceId, out var latest, out var latestAlignment, out var latestIndex))
                {
                    throw new InvalidOperationException("The selected layout element no longer exists.");
                }

                if (latestAlignment == targetAlignment)
                {
                    return profile;
                }

                var without = SetElements(
                    current,
                    latestAlignment,
                    GetElements(current, latestAlignment).RemoveAt(latestIndex));
                var moved = SetElements(
                    without,
                    targetAlignment,
                    GetElements(without, targetAlignment).Add(latest));
                return SetSurface(profile, surface, moved);
            });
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
                    SetElements(current, alignment, GetElements(current, alignment).SetItem(index, update(latest))));
            });
    }
}
