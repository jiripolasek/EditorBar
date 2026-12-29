// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Community.VisualStudio.Toolkit;
using Microsoft.VisualStudio.Settings;
using Microsoft.VisualStudio.Shell;

namespace JPSoftworks.EditorBar.Configuration.VisualStudio;

internal static class SolutionExplorerSpacing
{
    private const string Setting = "environment.visualExperience.useCompactSpacing";

    // The Unified Settings service and reader are newer than our VS 17.4 SDK.
    [Guid("E3684F31-344E-42EA-9047-B620FDC7AC25")]
    private sealed class SVsUnifiedSettingsManager
    {
    }

    internal static IDisposable? Observe(Action<bool> apply)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        try
        {
            var getReader = typeof(ISettingsManager).Assembly
                .GetType("Microsoft.VisualStudio.Utilities.UnifiedSettings.ISettingsManager")?.GetMethod("GetReader");
            if (getReader == null || Package.GetGlobalService(typeof(SVsUnifiedSettingsManager)) is not { } manager)
            {
                return null;
            }

            var reader = getReader.Invoke(manager, null);
            var read = getReader.ReturnType.GetMethods().FirstOrDefault(method => method.Name == "GetValue" && !method.IsGenericMethod);
            var value = read?.ReturnType.GetProperty("Value");
            var subscribe = getReader.ReturnType.GetMethod("SubscribeToChanges");
            if (read == null || value == null || subscribe == null)
            {
                return null;
            }

            async Task RefreshAsync()
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                try
                {
                    if (value.GetValue(read.Invoke(reader, [Setting, typeof(bool), Type.Missing])) is bool compact)
                    {
                        apply(compact);
                    }
                }
                catch (Exception exception)
                {
                    exception.Log("Read Solution Explorer spacing");
                }
            }

            Action<object> changed = _ => RefreshAsync().FireAndForget();
            var subscription = (IDisposable?)subscribe.Invoke(reader, [changed, new[] { Setting }]);
            RefreshAsync().FireAndForget();
            return subscription;
        }
        catch (Exception exception)
        {
            exception.Log("Observe Solution Explorer spacing");
            return null;
        }
    }
}
