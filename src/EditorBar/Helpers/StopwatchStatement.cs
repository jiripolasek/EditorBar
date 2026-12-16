// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace JPSoftworks.EditorBar.Helpers;

internal readonly struct StopwatchStatement(string name) : IDisposable
{
    private readonly long _timestamp = Stopwatch.GetTimestamp();

    public static StopwatchStatement Start([CallerMemberName] string name = "")
    {
        return new StopwatchStatement(name);
    }

    public void Dispose()
    {
        Debug.WriteLine($"[{name}] took {(Stopwatch.GetTimestamp() - this._timestamp) * 1000 / Stopwatch.Frequency} ms");
    }
}
