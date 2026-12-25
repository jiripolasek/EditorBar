// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Drawing;
using JPSoftworks.EditorBar.Configuration.Migration;
using JPSoftworks.EditorBar.Configuration.Persistence;
using JPSoftworks.EditorBar.Options;
using Newtonsoft.Json.Linq;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class ConfigurationValidationTests
{
    [Theory]
    [InlineData("null-document")]
    [InlineData("schema")]
    [InlineData("general")]
    [InlineData("missing-profiles")]
    [InlineData("empty-profiles")]
    [InlineData("null-profile")]
    [InlineData("profile-id")]
    [InlineData("duplicate-profile")]
    [InlineData("profile-name")]
    [InlineData("appearance")]
    [InlineData("dark-colors")]
    [InlineData("light-colors")]
    [InlineData("display-style")]
    [InlineData("visual-style")]
    [InlineData("element-settings")]
    [InlineData("location-settings")]
    [InlineData("breadcrumb-style")]
    [InlineData("file-display")]
    [InlineData("file-action")]
    [InlineData("alternate-action")]
    [InlineData("member-view")]
    [InlineData("known-settings")]
    [InlineData("unavailable-settings")]
    [InlineData("layouts")]
    [InlineData("top")]
    [InlineData("bottom")]
    [InlineData("bottom-control")]
    [InlineData("elements")]
    [InlineData("null-element")]
    [InlineData("instance-id")]
    [InlineData("duplicate-instance")]
    [InlineData("duplicate-element-type")]
    [InlineData("element-type")]
    [InlineData("overflow-behavior")]
    [InlineData("missing-options-entry-point")]
    [InlineData("default-profile")]
    [InlineData("missing-rules")]
    [InlineData("null-rule")]
    [InlineData("rule-id")]
    [InlineData("duplicate-rule")]
    [InlineData("rule-pattern")]
    [InlineData("rule-profile")]
    [InlineData("rule-kind")]
    public void InvalidPortableGraphsProduceRoutableErrorsAndAreRejectedByPersistence(string damage)
    {
        var portable = ConfigurationDefaults.CreatePortable();
        var profile = portable.Profiles[0];
        profile = profile with
        {
            Layouts = profile.Layouts with
            {
                Top = [profile.Layouts.Top[0] with
                {
                    Elements = profile.Layouts.Top[0].Elements.Insert(
                        profile.Layouts.Top[0].Elements.Length - 1,
                        new LayoutElement("top/file-label", BuiltInElementIds.FileLabel)),
                }],
            },
        };
        var rule = new ProfileRule("rule", ProfileMatchKind.FileExtension, ".cs", profile.Id);
        var badProfile = damage switch
        {
            "profile-id" => profile with { Id = string.Empty },
            "profile-name" => profile with { Name = " " },
            "appearance" => profile with { Appearance = null! },
            "dark-colors" => profile with { Appearance = profile.Appearance with { DarkColors = null! } },
            "light-colors" => profile with { Appearance = profile.Appearance with { LightColors = null! } },
            "display-style" => profile with { Layouts = profile.Layouts with { Top = [profile.Layouts.Top[0] with { Density = (DisplayStyle)999 }] } },
            "visual-style" => profile with { Appearance = profile.Appearance with { Row = profile.Appearance.Row with { Background = (VisualStyle)999 } } },
            "element-settings" => UpdateElement(profile, BuiltInElementIds.LocationBreadcrumbs, element => element with { Settings = null! }),
            "location-settings" => UpdateElement(profile, BuiltInElementIds.LocationBreadcrumbs, element => element with { Settings = NoLayoutElementSettings.Instance }),
            "file-display" => UpdateElement(profile, BuiltInElementIds.FileLabel, element => element with { Settings = ((FileLabelElementSettings)element.Settings) with { Display = (FileLabelDisplay)999 } }),
            "file-action" => UpdateElement(profile, BuiltInElementIds.FileLabel, element => element with { Settings = ((FileLabelElementSettings)element.Settings) with { DoubleClickAction = (FileAction)999 } }),
            "alternate-action" => UpdateElement(profile, BuiltInElementIds.FileLabel, element => element with { Settings = ((FileLabelElementSettings)element.Settings) with { ControlDoubleClickAction = (FileAction)999 } }),
            "breadcrumb-style" => UpdateElement(profile, BuiltInElementIds.LocationBreadcrumbs, element => element with
            {
                Settings = ((BreadcrumbElementSettings)element.Settings) with { BreadcrumbStyle = (BreadcrumbStyle)999 },
            }),
            "member-view" => UpdateElement(profile, BuiltInElementIds.LocationBreadcrumbs, element => element with { Settings = ((LocationBreadcrumbElementSettings)element.Settings) with { SearchResultViewDefault = (MemberTreeSearchResultView)999 } }),
            "known-settings" => UpdateElement(profile, BuiltInElementIds.Options, element => element with { Settings = LayoutElementCatalog.CreateDefaultSettings(BuiltInElementIds.LocationBreadcrumbs) }),
            "unavailable-settings" => UpdateElement(profile, BuiltInElementIds.Options, element => element with { ElementId = "future-element", Settings = NoLayoutElementSettings.Instance }),
            "layouts" => profile with { Layouts = null! },
            "top" => profile with { Layouts = profile.Layouts with { Top = default } },
            "bottom" => profile with { Layouts = profile.Layouts with { Bottom = default } },
            "bottom-control" => profile with { Layouts = profile.Layouts with { BottomControl = default } },
            "elements" => profile with { Layouts = profile.Layouts with { Top = [profile.Layouts.Top[0] with { Elements = default }] } },
            "null-element" => profile with { Layouts = profile.Layouts with { Top = [profile.Layouts.Top[0] with { Elements = [null!] }] } },
            "instance-id" => profile with { Layouts = profile.Layouts with { Top = [profile.Layouts.Top[0] with { Elements = [new LayoutElement(" ", "known")] }] } },
            "element-type" => profile with { Layouts = profile.Layouts with { Top = [profile.Layouts.Top[0] with { Elements = [new LayoutElement("unique", " ")] }] } },
            "overflow-behavior" => profile with { Layouts = profile.Layouts with { Top = [profile.Layouts.Top[0] with { Elements = [new LayoutElement("unique", "known", (LayoutOverflowBehavior)999)] }] } },
            "missing-options-entry-point" => profile with
            {
                Layouts = new EditorBarLayouts(
                    [new SurfaceLayout("top", DisplayStyle.Normal, [new LayoutElement("location", BuiltInElementIds.LocationBreadcrumbs)])],
                    [new SurfaceLayout("bottom", DisplayStyle.Normal, [])],
                    [new SurfaceLayout("bottom-control", DisplayStyle.Normal, [])],
                    [new SurfaceLayout("bottom-control-right", DisplayStyle.Normal, [])],
                    [StatusBarLayout.Empty]),
            },
            "duplicate-instance" => profile with { Layouts = profile.Layouts with { BottomControl = [profile.Layouts.Top[0] with { Id = "other" }] } },
            "duplicate-element-type" => profile with
            {
                Layouts = profile.Layouts with
                {
                    Top = [profile.Layouts.Top[0] with
                    {
                        Elements = profile.Layouts.Top[0].Elements.Add(profile.Layouts.Top[0].Elements[0] with { InstanceId = "duplicate-type" }),
                    }],
                },
            },
            _ => profile,
        };
        var damaged = damage switch
        {
            "null-document" => null,
            "schema" => portable with { SchemaVersion = 999 },
            "general" => portable with { General = null! },
            "missing-profiles" => portable with { Profiles = default },
            "empty-profiles" => portable with { Profiles = [] },
            "null-profile" => portable with { Profiles = [null!] },
            "duplicate-profile" => portable with { Profiles = [profile, profile] },
            "default-profile" => portable with { DefaultProfileId = "missing" },
            "missing-rules" => portable with { Rules = default },
            "null-rule" => portable with { Rules = [null!] },
            "rule-id" => portable with { Rules = [rule with { Id = " " }] },
            "duplicate-rule" => portable with { Rules = [rule, rule] },
            "rule-pattern" => portable with { Rules = [rule with { Pattern = " " }] },
            "rule-profile" => portable with { Rules = [rule with { ProfileId = "missing" }] },
            "rule-kind" => portable with { Rules = [rule with { Kind = (ProfileMatchKind)999 }] },
            _ => portable with { Profiles = [badProfile] },
        };
        var errors = ConfigurationValidator.GetErrors(damaged);
        Assert.NotEmpty(errors);
        Assert.All(errors, error =>
        {
            Assert.Equal(ConfigurationScope.Portable, error.Scope);
            Assert.False(string.IsNullOrWhiteSpace(error.Message));
        });
        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.SerializePortable(damaged!));
    }

    [Fact]
    public void ValidationReportsIndependentErrorsEvenWhenOtherBranchesAreMissing()
    {
        var portable = ConfigurationDefaults.CreatePortable();
        var profile = portable.Profiles[0] with { Appearance = null!, Name = string.Empty, Layouts = null! };
        portable = portable with
        {
            General = null!,
            Profiles = [profile, null!],
            Rules = [new ProfileRule("rule", (ProfileMatchKind)999, string.Empty, "missing")],
        };
        var errors = ConfigurationValidator.GetErrors(portable);
        Assert.Equal(8, errors.Length);
        Assert.Contains(errors, error => error.Path == "General");
        Assert.Contains(errors, error => error.Path == "Profiles[0].Appearance");
        Assert.Contains(errors, error => error.Path == "Profiles[0].Name");
        Assert.Contains(errors, error => error.Path == "Profiles[0].Layouts");
        Assert.Contains(errors, error => error.Path == "Profiles[1]");
        Assert.Contains(errors, error => error.Path == "Rules[0].Kind");
        Assert.Contains(errors, error => error.Path == "Rules[0].Pattern");
        Assert.Contains(errors, error => error.Path == "Rules[0].ProfileId");
    }

    private static EditorBarProfile UpdateElement(
        EditorBarProfile profile,
        string elementId,
        Func<LayoutElement, LayoutElement> update)
    {
        var top = profile.Layouts.Top[0];
        var index = FindElementIndex(top.Elements, elementId);
        top = top with { Elements = top.Elements.SetItem(index, update(top.Elements[index])) };

        return profile with { Layouts = profile.Layouts with { Top = [top] } };
    }

    private static int FindElementIndex(System.Collections.Immutable.ImmutableArray<LayoutElement> elements, string elementId)
    {
        for (var index = 0; index < elements.Length; index++)
        {
            if (elements[index].ElementId == elementId)
            {
                return index;
            }
        }

        return -1;
    }

    [Fact]
    public void MachineValidationReportsBothSchemaAndEnumButRetainsNullableAndEmptyCommands()
    {
        var machine = ConfigurationDefaults.CreateMachine() with { SchemaVersion = 999, TerminalProfile = (TerminalProfile)999 };
        var errors = ConfigurationValidator.GetErrors(machine);
        Assert.Equal(new[] { "SchemaVersion", "TerminalProfile" }, errors.Select(error => error.Path));
        Assert.All(errors, error => Assert.Equal(ConfigurationScope.Machine, error.Scope));
        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.SerializeMachine(machine));
        Assert.Single(ConfigurationValidator.GetErrors((MachineConfiguration?)null));
        var valid = ConfigurationDefaults.CreateMachine() with { ExternalEditorCommand = null, TerminalCommand = string.Empty };
        Assert.Empty(ConfigurationValidator.GetErrors(valid));
        Assert.Equal(valid, ConfigurationJsonSerializer.DeserializeMachine(ConfigurationJsonSerializer.SerializeMachine(valid)));
    }

    [Fact]
    public void ErrorsNeverIncludeUserSuppliedIdsNamesPatternsOrArguments()
    {
        var portable = ConfigurationDefaults.CreatePortable();
        var profile = portable.Profiles[0] with { Id = "secret-profile", Name = "private-name" };
        portable = portable with
        {
            Profiles = [profile, profile],
            DefaultProfileId = "secret-missing-profile",
            Rules = [new ProfileRule("private-rule", (ProfileMatchKind)999, "private-pattern", "secret-rule-target")],
        };
        var errors = ConfigurationValidator.GetErrors(portable);
        foreach (var error in errors)
        {
            Assert.DoesNotContain("secret", error.ToString());
            Assert.DoesNotContain("private", error.ToString());
        }

        var failure = Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.SerializePortable(portable));
        Assert.DoesNotContain("secret", failure.ToString());
        Assert.DoesNotContain("private", failure.ToString());
    }

    [Fact]
    public void UnavailableElementsAndOrderedRulesRemainValidAndPreserved()
    {
        var portable = ConfigurationDefaults.CreatePortable();
        var profile = portable.Profiles[0];
        profile = profile with
        {
            Layouts = profile.Layouts with
            {
                BottomControl = [new SurfaceLayout("sample", DisplayStyle.Normal, [new LayoutElement("custom-instance", "unavailable-element")])],
            },
        };
        portable = portable with
        {
            Profiles = [profile, profile with { Id = "second", Name = "Second" }],
            Rules = [new ProfileRule("first", ProfileMatchKind.ContentType, "text", "second"), new ProfileRule("last", ProfileMatchKind.FileExtension, ".CS", profile.Id)],
        };
        Assert.Empty(ConfigurationValidator.GetErrors(portable));
        var json = ConfigurationJsonSerializer.SerializePortable(portable);
        Assert.Equal(json, ConfigurationJsonSerializer.SerializePortable(ConfigurationJsonSerializer.DeserializePortable(json)));
    }

    [Fact]
    public void CurrentResetDefaultsStartAtTheExistingProductDefaultsWithoutUsingMigrationAtRuntime()
    {
        var legacyDefaults = LegacyConfigurationMigrator.Migrate(LegacySettingsDecoder.Decode(PersistenceTestData.Backup())).Configuration;
        var portable = ConfigurationDefaults.CreatePortable();
        var machine = ConfigurationDefaults.CreateMachine();
        Assert.Empty(ConfigurationValidator.GetErrors(portable));
        Assert.Empty(ConfigurationValidator.GetErrors(machine));
        Assert.Equal(ConfigurationJsonSerializer.SerializePortable(legacyDefaults.Portable), ConfigurationJsonSerializer.SerializePortable(portable));
        Assert.Equal(legacyDefaults.Machine, machine);
        Assert.Equal(DisplayStyle.Normal, portable.Profiles[0].Layouts.Top[0].Density);
        Assert.Equal(DisplayStyle.Normal, portable.Profiles[0].Layouts.Bottom[0].Density);
        Assert.Equal(DisplayStyle.Normal, portable.Profiles[0].Layouts.BottomControl[0].Density);
        Assert.True(portable.Profiles[0].Layouts.Top[0].IsDisplayed);
        Assert.Empty(portable.Profiles[0].Layouts.Bottom[0].Elements);
        Assert.Empty(portable.Profiles[0].Layouts.BottomControl[0].Elements);
    }

    [Fact]
    public void EmptyOrSpacerOnlySurfacesHaveNoRuntimePresence()
    {
        Assert.False(new SurfaceLayout("sample", DisplayStyle.Normal, []).IsDisplayed);
        Assert.False(new SurfaceLayout("sample", DisplayStyle.Normal, [new LayoutElement("space", BuiltInElementIds.FlexibleSpace, LayoutOverflowBehavior.KeepVisible)]).IsDisplayed);
        Assert.True(new SurfaceLayout("sample", DisplayStyle.Compact, [new LayoutElement("visible", "known")]).IsDisplayed);
    }

    [Fact]
    public async Task DirtyTrackingPreservesKnownColorIdentityEvenWhenArgbIsUnchanged()
    {
        var context = await ServiceTestContext.CreateAsync();
        var session = new OptionsEditingSession(context.Service, context.Reports.Enqueue);
        var document = JObject.Parse(ConfigurationJsonSerializer.SerializePortable(session.Draft.Portable));
        var original = session.Draft.Portable.Profiles[0].Appearance.LightColors.SolutionBackground;
        Assert.Equal(Color.Purple, original);
        document["profiles"]![0]!["appearance"]!["lightColors"]!["solutionBackground"] = new JObject
        {
            ["kind"] = "argb",
            ["value"] = original.ToArgb(),
        };
        var edited = ConfigurationJsonSerializer.DeserializePortable(document.ToString());
        Assert.Equal(original.ToArgb(), edited.Profiles[0].Appearance.LightColors.SolutionBackground.ToArgb());
        session.UpdateDraft(draft => draft with { Portable = edited });
        Assert.True(session.IsPortableDirty);
        var saved = await session.ApplyAsync();
        Assert.False(saved.Configuration.Portable.Profiles[0].Appearance.LightColors.SolutionBackground.IsKnownColor);
        Assert.False(session.IsDirty);
    }
}
