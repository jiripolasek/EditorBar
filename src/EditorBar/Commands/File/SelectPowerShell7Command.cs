// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using Community.VisualStudio.Toolkit;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

namespace JPSoftworks.EditorBar.Commands;

[Command(PackageGuids.EditorBarCmdSetString, PackageIds.EditorBarDialect_PowerShell7)]
internal sealed class SelectPowerShell7Command()
    : SelectDialectCommand<SelectPowerShell7Command>(OutlineDialect.PowerShell7)
{
}
