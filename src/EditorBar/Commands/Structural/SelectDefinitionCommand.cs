// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using Community.VisualStudio.Toolkit;

namespace JPSoftworks.EditorBar.Commands;

[Command(PackageGuids.EditorBarCmdSetString, PackageIds.EditorBarStructureBreadcrumbMenuSelectDefinition)]
internal sealed class SelectDefinitionCommand() : DefinitionCommand<SelectDefinitionCommand>(copy: false)
{
}
