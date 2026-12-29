// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using Community.VisualStudio.Toolkit;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

namespace JPSoftworks.EditorBar.Commands;

[Command(PackageGuids.EditorBarCmdSetString, PackageIds.EditorBarDialect_WindowsPowerShell)]
internal sealed class SelectWindowsPowerShellCommand()
    : SelectDialectCommand<SelectWindowsPowerShellCommand>(OutlineDialect.WindowsPowerShell)
{
}
