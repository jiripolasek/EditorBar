// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.IO;
using Microsoft.VisualStudio.Shell;

namespace JPSoftworks.EditorBar;

// Register the launcher without requiring VS 17.10 shell attributes at load time.
[AttributeUsage(AttributeTargets.Class)]
internal sealed class RegisterEditorBarSettingsAttribute : RegistrationAttribute
{
    private const string Page = @"ToolsOptionsPages\Editor Bar\General";

    public override void Register(RegistrationContext context)
    {
        using var key = context.CreateKey(GetManifestKey(context));
        key.SetValue(string.Empty, context.ComponentType.FullName);
        key.SetValue("ManifestPath", @"$PackageFolder$\UnifiedSettings\registration.json");
        key.SetValue("CacheTag", File.GetLastWriteTimeUtc(context.ComponentType.Assembly.Location).Ticks);

        using var page = context.CreateKey(Page);
        page.SetValue("IsInUnifiedSettings", 1);
    }

    public override void Unregister(RegistrationContext context)
    {
        context.RemoveKey(GetManifestKey(context));
        context.RemoveValue(Page, "IsInUnifiedSettings");
    }

    private static string GetManifestKey(RegistrationContext context) =>
        @"SettingsManifests\" + context.ComponentType.GUID.ToString("B").ToUpperInvariant();
}
