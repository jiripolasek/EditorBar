// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Security.Cryptography;
using System.Text;

namespace JPSoftworks.EditorBar.Configuration.Persistence;

internal static class ConfigurationContentHash
{
    internal static string Compute(string contents)
    {
        using var hash = SHA256.Create();
        return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(contents))).Replace("-", string.Empty);
    }
}
