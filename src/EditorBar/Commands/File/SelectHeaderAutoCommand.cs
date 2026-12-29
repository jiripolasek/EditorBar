// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using Community.VisualStudio.Toolkit;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

namespace JPSoftworks.EditorBar.Commands;

[Command(PackageGuids.EditorBarCmdSetString, PackageIds.EditorBarDialect_HeaderAuto)]
internal sealed class SelectHeaderAutoCommand()
    : SelectDialectCommand<SelectHeaderAutoCommand>(OutlineDialect.Automatic, OutlineDialects.IsCFamily)
{
}
