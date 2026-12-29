// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Runtime.InteropServices;
using System.Text;

namespace JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

internal static class InstalledPackage
{
    private const int InsufficientBuffer = 122;

    internal static IReadOnlyList<string> ForCurrentUser(string family)
    {
        uint count = 0;
        uint length = 0;
        if (GetPackagesByPackageFamily(family, ref count, null, ref length, IntPtr.Zero) != InsufficientBuffer)
        {
            return [];
        }

        // All the returned name pointers refer to the caller's UTF-16 buffer.
        var names = new IntPtr[count];
        IntPtr buffer = Marshal.AllocHGlobal(checked((int)length * sizeof(char)));
        try
        {
            if (GetPackagesByPackageFamily(family, ref count, names, ref length, buffer) != 0)
            {
                return [];
            }

            var results = new List<string>();
            for (int i = 0; i < count; i++)
            {
                if (Marshal.PtrToStringUni(names[i]) is { } name)
                {
                    results.Add(name);
                }
            }

            return results;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    internal static string? GetDirectory(string fullName)
    {
        uint length = 0;
        if (GetPackagePathByFullName(fullName, ref length, null) != InsufficientBuffer)
        {
            return null;
        }

        var path = new StringBuilder(checked((int)length));
        return GetPackagePathByFullName(fullName, ref length, path) == 0 ? path.ToString() : null;
    }

    [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int GetPackagesByPackageFamily(
        string family, ref uint count, [Out] IntPtr[]? names, ref uint bufferLength, IntPtr buffer);

    [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int GetPackagePathByFullName(string fullName, ref uint pathLength, [Out] StringBuilder? path);
}
