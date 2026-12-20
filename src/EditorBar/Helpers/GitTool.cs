// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace JPSoftworks.EditorBar.Helpers;

internal static class GitTool
{
    internal static async Task<string?> RunAsync(string program, string arguments, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();

        // Avoid resolving tools from the solution's working directory.
        var executable = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(';')
            .Select(path => path.Trim('"'))
            .Where(path => path.Length >= 3 && path[1] == ':' && path[2] is '\\' or '/' && path.IndexOfAny(Path.GetInvalidPathChars()) < 0)
            .Select(path => Path.Combine(path, program))
            .FirstOrDefault(File.Exists);
        if (executable == null)
        {
            return null;
        }

        var start = new ProcessStartInfo(executable, arguments)
        {
            WorkingDirectory = Environment.SystemDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        start.EnvironmentVariables["GH_PROMPT_DISABLED"] = "1";
        start.EnvironmentVariables["GIT_TERMINAL_PROMPT"] = "0";
        start.EnvironmentVariables["GIT_NO_LAZY_FETCH"] = "1";

        try
        {
            using var process = Process.Start(start);
            if (process == null)
            {
                return null;
            }

            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            while (!process.WaitForExit(100))
            {
                if (token.IsCancellationRequested)
                {
                    process.Kill();
                    token.ThrowIfCancellationRequested();
                }
            }

            var streams = await Task.WhenAll(output, error);
            return process.ExitCode == 0 ? streams[0].TrimEnd('\r', '\n') : null;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            return null;
        }
    }
}
