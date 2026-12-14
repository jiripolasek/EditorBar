// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.IO;

namespace JPSoftworks.EditorBar.Configuration.Persistence;

internal sealed class ConfigurationCommitUncertainException : IOException
{
    internal ConfigurationCommitUncertainException()
        : base("The configuration commit outcome could not be verified. Refresh from storage before reading or editing settings.")
    {
    }
}
