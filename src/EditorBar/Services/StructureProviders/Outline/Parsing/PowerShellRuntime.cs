// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Diagnostics;
using System.IO;
using System.Security;
using Microsoft.Win32;

namespace JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

internal static class PowerShellRuntime
{
    private const string Family = "Microsoft.PowerShell_8wekyb3d8bbwe";

    // Start the same managed worker under pwsh. Only the binary protocol reads document text.
    private const string Arguments = "-NoLogo -NoProfile -NonInteractive -Command \"" +
        "if ($PSVersionTable.PSVersion.Major -ne 7 -or $PSVersionTable.PSVersion.PreReleaseLabel) { exit 1 }; " +
        "$PSModuleAutoLoadingPreference = 'None'; " +
        $"exit [Reflection.Assembly]::LoadFrom([IO.Path]::GetFullPath('{OutlineWorker.ExecutableName}')).EntryPoint.Invoke($null, $null)\"";

    public static IReadOnlyList<ProcessStartInfo> FindPowerShell7()
    {
#if NET8_0_OR_GREATER
        if (!OperatingSystem.IsWindows())
        {
            return [];
        }
#endif
        var installs = new List<(string Path, string? Version)>();
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
        {
            string root = Environment.GetFolderPath(folder);
            if (root.Length > 0)
            {
                paths.Add(Path.Combine(root, @"PowerShell\7\pwsh.exe"));
            }
        }

        // A disabled registry view must not hide a working installation.
        try
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var installsKey = machine.OpenSubKey(@"SOFTWARE\Microsoft\PowerShellCore\InstalledVersions");
                if (installsKey == null)
                {
                    continue;
                }

                foreach (string id in installsKey.GetSubKeyNames())
                {
                    using var install = installsKey.OpenSubKey(id);
                    if (install?.GetValue("InstallLocation") is string directory && directory.Length >= 3 &&
                        directory[1] == ':' && directory[2] == '\\')
                    {
                        paths.Add(Path.Combine(directory, "pwsh.exe"));
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            Debug.WriteLine(ex.Message);
        }

        foreach (string path in paths)
        {
            try
            {
                if (File.Exists(path))
                {
                    installs.Add((path, FileVersionInfo.GetVersionInfo(path).ProductVersion));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
            {
                Debug.WriteLine(ex.Message);
            }
        }

        // App execution aliases do not carry the version of the package they start.
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string alias = Path.Combine(local, @"Microsoft\WindowsApps", Family, "pwsh.exe");
        foreach (string name in InstalledPackage.ForCurrentUser(Family))
        {
            string[] parts = name.Split('_');
            if (parts.Length != 5 || parts[3].Length != 0)
            {
                continue;
            }

            if (local.Length > 0 && File.Exists(alias))
            {
                installs.Add((alias, parts[1]));
            }
            else if (InstalledPackage.GetDirectory(name) is { } directory)
            {
                string path = Path.Combine(directory, "pwsh.exe");
                if (File.Exists(path))
                {
                    installs.Add((path, parts[1]));
                }
            }
        }

        return Rank(installs);
    }

    internal static IReadOnlyList<ProcessStartInfo> Rank(IEnumerable<(string Path, string? Version)> installs)
    {
        var candidates = new List<(string Path, Version Version)>();
        foreach (var (path, product) in installs)
        {
            if (product is null or "")
            {
                continue;
            }

            // Ignore build metadata, but reject prereleases such as 7.8.0-preview.1.
            int end = product.IndexOfAny([' ', '+']);
            if (Version.TryParse(end < 0 ? product : product.Substring(0, end), out var version) &&
                version.Major == 7 && version.Build >= 0)
            {
                candidates.Add((path, new Version(7, version.Minor, version.Build, Math.Max(0, version.Revision))));
            }
        }

        return candidates.OrderByDescending(c => c.Version)
            .Select(c => c.Path)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(path => new ProcessStartInfo(path, Arguments))
            .ToArray();
    }
}
