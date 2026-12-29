# Copyright (c) Jiří Polášek. All rights reserved.
# Run with Windows PowerShell 5.1 after building the VSIX. No Visual Studio hive is opened.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string] $AssemblyPath,
    [switch] $VerifyPackage,
    [string] $ReleaseTag
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSEdition -ne 'Desktop') {
    throw 'This check must run under Windows PowerShell 5.1 / .NET Framework.'
}

$resolvedAssembly = (Resolve-Path -LiteralPath $AssemblyPath).ProviderPath
$assemblyDirectory = Split-Path -Parent $resolvedAssembly
# WPF can request assemblies on threads without a PowerShell runspace.
if (-not ('EditorBarSmokeResolver' -as [type])) {
    Add-Type -TypeDefinition @"
using System;
using System.IO;
using System.Reflection;

public static class EditorBarSmokeResolver
{
    public static ResolveEventHandler Create(string directory)
    {
        return (sender, args) =>
        {
            string name = new AssemblyName(args.Name).Name;
            switch (name)
            {
                case "System.Memory":
                case "System.Buffers":
                case "System.Runtime.CompilerServices.Unsafe":
                case "Microsoft.Bcl.HashCode":
                case "Microsoft.VisualStudio.Threading":
                case "Microsoft.VisualStudio.Imaging":
                case "Microsoft.VisualStudio.ImageCatalog":
                    string path = Path.Combine(directory, name + ".dll");
                    return File.Exists(path) ? Assembly.LoadFrom(path) : null;
                default:
                    return null;
            }
        };
    }
}
"@
}
$dependencyResolver = [EditorBarSmokeResolver]::Create($assemblyDirectory)
[AppDomain]::CurrentDomain.add_AssemblyResolve($dependencyResolver)
Add-Type -AssemblyName System.Drawing
[void][Reflection.Assembly]::LoadFrom((Join-Path $assemblyDirectory 'Newtonsoft.Json.dll'))
[void][Reflection.Assembly]::LoadFrom((Join-Path $assemblyDirectory 'System.Collections.Immutable.dll'))
$configurationAssembly = [Reflection.Assembly]::LoadFrom($resolvedAssembly)

if ($VerifyPackage -or $ReleaseTag) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $package = [IO.Compression.ZipFile]::OpenRead([IO.Path]::ChangeExtension($resolvedAssembly, '.vsix'))
    try {
        $manifest = [xml]::new()
        $stream = $package.GetEntry('extension.vsixmanifest').Open()
        try { $manifest.Load($stream) } finally { $stream.Dispose() }

        $packageVersion = $manifest.PackageManifest.Metadata.Identity.Version
        if ($ReleaseTag -and $ReleaseTag -cne "v$packageVersion") {
            throw "Release tag $ReleaseTag does not match the packaged VSIX version $packageVersion."
        }

        $fileVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo($resolvedAssembly).FileVersion
        if ($packageVersion -ne $fileVersion) {
            throw "VSIX version $packageVersion does not match the assembly file version $fileVersion."
        }

        $tags = $manifest.PackageManifest.Metadata.Tags -split ';'
        foreach ($tag in $tags) {
            if ([string]::IsNullOrWhiteSpace($tag) -or $tag -match '[,|\t\r\n]') {
                throw 'Use semicolons to separate non-empty tags in source.extension.vsixmanifest.'
            }
            if ($tag.Length -gt 50) {
                throw "VSIX tag '$tag' is $($tag.Length) characters long. The Marketplace limit is 50 characters per tag."
            }
        }

        $expectedDlls = @(
            'Community.VisualStudio.Toolkit.dll'
            [IO.Path]::GetFileName($resolvedAssembly)
            'Microsoft.Bcl.HashCode.dll'
            'Microsoft.IO.Redist.dll'
            'System.Reactive.dll'
        )
        $workerFiles = @('TreeSitter/EditorBar.TreeSitter.exe', 'TreeSitter/TreeSitter.dll', 'TreeSitter/YamlDotNet.dll')
        foreach ($arch in 'win-x64', 'win-arm64') {
            foreach ($suffix in '', '-bash', '-c', '-cpp', '-css', '-go', '-html', '-java', '-javascript', '-php', '-python', '-razor', '-ruby', '-rust', '-typescript', '-tsx') {
                $workerFiles += "TreeSitter/runtimes/$arch/native/tree-sitter$suffix.dll"
            }
        }

        $actualWorkerFiles = @($package.Entries | Where-Object { $_.FullName -like 'TreeSitter/*' } | ForEach-Object { $_.FullName })
        if (!$actualWorkerFiles -or (Compare-Object $workerFiles $actualWorkerFiles -CaseSensitive)) {
            throw "Unexpected outline worker payload: $($actualWorkerFiles -join ', ')."
        }

        foreach ($file in $workerFiles) {
            $stream = $package.GetEntry($file).Open()
            try { $packagedHash = (Get-FileHash -InputStream $stream).Hash } finally { $stream.Dispose() }
            if ($packagedHash -ne (Get-FileHash -LiteralPath (Join-Path $assemblyDirectory $file)).Hash) {
                throw "Packaged $file differs from the worker under test."
            }
        }

        $packagedDlls = @($package.Entries | Where-Object { $_.FullName -like '*.dll' -and $_.FullName -notin $workerFiles } | ForEach-Object { $_.FullName })
        if (Compare-Object $expectedDlls $packagedDlls) {
            throw "Expected VSIX DLLs $($expectedDlls -join ', '). Found $($packagedDlls -join ', ')."
        }

        # Revisit the exclusions if a shipped assembly starts using one directly.
        $project = [xml]::new()
        $project.Load((Join-Path $PSScriptRoot '..\..\JPSoftworks.EditorBar.csproj'))
        $suppressedDlls = $project.Project.ItemGroup.SuppressFromVsix.Include
        foreach ($dll in $packagedDlls) {
            $path = Join-Path $assemblyDirectory $dll
            $stream = $package.GetEntry($dll).Open()
            try { $packagedHash = (Get-FileHash -InputStream $stream).Hash } finally { $stream.Dispose() }
            if ($packagedHash -ne (Get-FileHash -LiteralPath $path).Hash) {
                throw "Packaged $dll differs from the assembly under test."
            }

            $references = [Reflection.Assembly]::ReflectionOnlyLoadFrom($path).GetReferencedAssemblies()
            foreach ($reference in $references) {
                if (($reference.Name + '.dll') -in $suppressedDlls) {
                    throw "$dll directly references $($reference.Name).dll, which is excluded from the VSIX."
                }
            }
        }

        # VS indexes named image IDs. Verify the packaged manifest and its compiled XAML together.
        Add-Type -AssemblyName PresentationFramework
        $imageManifest = [xml]::new()
        $stream = $package.GetEntry('EditorBar.imagemanifest').Open()
        try { $imageManifest.Load($stream) } finally { $stream.Dispose() }
        $symbols = $imageManifest.ImageManifest.Symbols
        $provider = $configurationAssembly.GetType('JPSoftworks.EditorBar.Services.StructureProviders.Outline.OutlineStructureProvider', $true)
        $headingGuid = $provider.GetField('MarkdownHeadingImages', [Reflection.BindingFlags]'NonPublic,Static').GetValue($null)
        $guid = $symbols.Guid | Where-Object { [guid]$_.Value -eq $headingGuid }
        $icons = $symbols.String | Where-Object Name -eq 'Icons'
        foreach ($level in 1..6) {
            $id = $symbols.ID | Where-Object Value -eq $level
            $image = $imageManifest.ImageManifest.Images.Image | Where-Object {
                $_.Guid -ceq ('$({0})' -f $guid.Name) -and $_.ID -ceq ('$({0})' -f $id.Name)
            }
            $uri = ([string]$image.Source.Uri).Replace('$(Icons)', $icons.Value)
            if ($uri -cne "/EditorBar;Component/Resources/Markdown/H$level.xaml" -or
                [Windows.Application]::LoadComponent([Uri]::new($uri, [UriKind]::Relative)) -isnot [Windows.FrameworkElement]) {
                throw "Missing or invalid packaged Markdown H$level icon."
            }
        }

        $reader = [IO.StreamReader]::new($package.GetEntry('UnifiedSettings/registration.json').Open())
        try { $settings = $reader.ReadToEnd() | ConvertFrom-Json } finally { $reader.Dispose() }
        $reader = [IO.StreamReader]::new($package.GetEntry('EditorBar.pkgdef').Open())
        try { $registration = $reader.ReadToEnd() } finally { $reader.Dispose() }

        # The 17.4 SDK and the Unified Settings attribute write separate sections for the same Options page.
        function Get-RegistrationValues([string] $Key) {
            $inSection = $false
            foreach ($line in $registration -split '\r?\n') {
                if ($line.StartsWith('[')) {
                    $inSection = $line -eq $Key
                } elseif ($inSection) {
                    $line
                }
            }
        }

        if (!$registration.Contains('"editorBarEnabled"="UserSettingsStoreQuery:JPSoftworks.EditorBar.Options.GeneralPage\Enabled"')) {
            throw 'The packaged autoload query must use the historical Enabled key.'
        }

        $fixture = [xml]::new()
        $fixture.Load((Join-Path $PSScriptRoot 'Fixtures\v5\disabled.vssettings'))
        $category = $fixture.UserSettings.Category
        $profileRegistration = Get-RegistrationValues ('[$RootKey$\UserSettings\' + $category.name + ']')
        $adapter = $configurationAssembly.GetType('JPSoftworks.EditorBar.Configuration.VisualStudio.VisualStudioPortableSettings', $true)
        $settingName = $adapter.GetField('SettingName', [Reflection.BindingFlags]'NonPublic,Static').GetRawConstantValue()
        if ($profileRegistration -notcontains ('"Category"="' + $category.Category + '"') -or
            $profileRegistration -notcontains ('"Package"="' + $category.Package + '"') -or
            $settingName -cne $category.PropertyValue.name) {
            throw 'The VSIX must still recognize the v5 Editor Bar settings export.'
        }

        $optionsPage = Get-RegistrationValues '[$RootKey$\ToolsOptionsPages\Editor Bar\General]'
        if ($optionsPage -notcontains ('"Package"="' + $category.Package + '"') -or
            $optionsPage -notcontains ('"Page"="' + $category.Category + '"') -or
            $optionsPage -notcontains '"IsInUnifiedSettings"=dword:00000001') {
            throw 'The classic Editor Bar Options page must be registered and marked for Unified Settings.'
        }

        $guids = $configurationAssembly.GetType('JPSoftworks.EditorBar.PackageGuids', $true)
        $ids = $configurationAssembly.GetType('JPSoftworks.EditorBar.PackageIds', $true)
        $packageId = $guids.GetField('EditorBarString').GetRawConstantValue()
        $category = $settings.categories.editorBar
        $command = $category.commands[0].vsct
        if (!$category.canBeVisibleWhenEmpty -or $category.commands.Count -ne 1 -or
            $command.set -ne $guids.GetField('EditorBarCmdSetString').GetRawConstantValue() -or
            $command.id -ne $ids.GetField('EditorBarOptionsCommand').GetRawConstantValue()) {
            throw 'Unified Settings must open the existing Editor Bar Options command directly.'
        }

        $manifestValues = Get-RegistrationValues ('[$RootKey$\SettingsManifests\{' + $packageId + '}]')
        if ($manifestValues -notcontains '@="JPSoftworks.EditorBar.EditorBarPackage"' -or
            $manifestValues -notcontains '"ManifestPath"="$PackageFolder$\UnifiedSettings\registration.json"' -or
            !($manifestValues -match '^"CacheTag"=qword:[0-9a-f]+$')) {
            throw 'Missing Editor Bar Unified Settings manifest registration.'
        }

        Write-Output "Verified VSIX version $packageVersion, $($tags.Count) Marketplace tags, $($packagedDlls.Count) DLLs, packaged assembly, Markdown icons and Unified Settings command."
    } finally {
        $package.Dispose()
    }
}

$staticFlags = [Reflection.BindingFlags]'NonPublic,Static'
$instanceFlags = [Reflection.BindingFlags]'NonPublic,Instance'
# Inline names and signatures raise mouse events from a Run, not from a Visual.
$outlineAncestor = $configurationAssembly.GetType('JPSoftworks.EditorBar.Controls.MemberTree', $true).GetMethod('FindNearestAncestor', $staticFlags)
$findRow = $outlineAncestor.MakeGenericMethod([Windows.Controls.TreeViewItem])
$outlineParent = [Windows.Controls.TreeViewItem]::new()
$outlineRow = [Windows.Controls.TreeViewItem]::new()
[void]$outlineParent.Items.Add($outlineRow)
$outlineHeader = [Windows.Controls.StackPanel]::new()
$outlineRow.Header = $outlineHeader
$outlineLabel = [Windows.Controls.TextBlock]::new()
$outlineIcon = [Windows.Controls.Image]::new()
$outlineArrow = [Windows.Controls.Primitives.ToggleButton]::new()
[void]$outlineHeader.Children.Add($outlineIcon)
[void]$outlineHeader.Children.Add($outlineLabel)
[void]$outlineHeader.Children.Add($outlineArrow)
$outlineName = [Windows.Documents.Run]::new('Estimate')
$outlineSignature = [Windows.Documents.Run]::new('(int value)')
$outlineLabel.Inlines.Add($outlineName)
$outlineLabel.Inlines.Add($outlineSignature)
foreach ($origin in $outlineName, $outlineSignature, $outlineIcon) {
    if ($findRow.Invoke($null, [object[]]@($origin)) -ne $outlineRow) { throw 'Outline hit missed the nested row.' }
}
$findToggle = $outlineAncestor.MakeGenericMethod([Windows.Controls.Primitives.ToggleButton])
if ($findToggle.Invoke($null, [object[]]@($outlineName)) -or
    $findToggle.Invoke($null, [object[]]@($outlineArrow)) -ne $outlineArrow) { throw 'Outline expander hit is ambiguous.' }

$snapshotType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Configuration.Migration.LegacySettingsSnapshot', $true)
$migratorType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Configuration.Migration.LegacyConfigurationMigrator', $true)
$serializerType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Configuration.Persistence.ConfigurationJsonSerializer', $true)
$decoderType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Configuration.Migration.LegacySettingsDecoder', $true)

function Invoke-ConfigurationMethod([Type] $Type, [string] $Name, [object] $Value) {
    $Type.GetMethod($Name, $staticFlags).Invoke($null, [object[]]@($Value.PSObject.BaseObject))
}

$roamingType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Configuration.Persistence.RoamingDocument', $true)
foreach ($release in Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'Fixtures\Roaming') -Directory) {
    $payload = [IO.File]::ReadAllText((Join-Path $release.FullName 'published.json'))
    $edited = [IO.File]::ReadAllText((Join-Path $release.FullName 'edited.json'))
    $next = $edited | ConvertFrom-Json
    $received = Invoke-ConfigurationMethod $roamingType 'Read' $payload
    $original = $roamingType.GetProperty('SourceHash', $instanceFlags).GetValue($received)
    if (!$original -or $original -cne $next.previous[0]) {
        throw "The packaged reader lost the $($release.Name) roaming history."
    }

    $updated = Invoke-ConfigurationMethod $roamingType 'Read' $edited
    $sent = $roamingType.GetMethod('Write', $instanceFlags).Invoke($updated, [object[]]@($received))
    $upload = $sent | ConvertFrom-Json
    $restored = Invoke-ConfigurationMethod $roamingType 'Read' $sent
    $hash = $roamingType.GetProperty('Hash', $instanceFlags)
    if ($upload.schemaVersion -ne 8 -or $upload.previous[0] -cne $original -or
        $hash.GetValue($restored) -cne $hash.GetValue($updated)) {
        throw "The packaged writer failed to upgrade $($release.Name) preferences and preserve the original history."
    }
}

$localValues = New-Object 'System.Collections.Generic.Dictionary[string,object]'
$profileValues = New-Object 'System.Collections.Generic.Dictionary[string,object]'
$localValues['Version'] = 9
$localValues['VsixVersion'] = '4.2.0'
$localValues['Enabled'] = $false
$colors = @([Drawing.Color]::Empty, [Drawing.SystemColors]::Control, [Drawing.Color]::FromName('CustomBrand'), [Drawing.Color]::FromArgb(47, 23, 41, 53))

foreach ($color in $colors) {
    $localValues['SolutionBackground'] = $color
    $snapshot = $snapshotType.GetConstructors($instanceFlags)[0].Invoke([object[]]@($localValues.PSObject.BaseObject, $profileValues.PSObject.BaseObject))
    $proposal = Invoke-ConfigurationMethod $migratorType 'Migrate' $snapshot
    $configuration = $proposal.Configuration
    foreach ($scope in @('Portable', 'Machine', 'State')) {
        $document = Invoke-ConfigurationMethod $serializerType ('Serialize' + $scope) $configuration.$scope
        $restored = Invoke-ConfigurationMethod $serializerType ('Deserialize' + $scope) $document
        $roundTrip = Invoke-ConfigurationMethod $serializerType ('Serialize' + $scope) $restored
        if ($document -cne $roundTrip) { throw "The $scope document did not round-trip under .NET Framework." }
        if ($scope -eq 'Portable' -and !$color.Equals($restored.Profiles[0].Appearance.DarkColors.SolutionBackground)) {
            throw 'Color identity did not survive the .NET Framework round-trip.'
        }
    }
}

$backupJson = '{"schemaVersion":1,"local":{"collectionPath":"Local","properties":{"Version":{"type":"Int32","value":9},"Enabled":{"type":"Int32","value":0}}},"profile":{"collectionPath":"Profile","properties":{"DarkSolutionBackground":{"type":"String","value":"Control"}}}}'
$backup = Invoke-ConfigurationMethod $serializerType 'DeserializeBackup' $backupJson
$decoded = Invoke-ConfigurationMethod $decoderType 'Decode' $backup
$proposal = Invoke-ConfigurationMethod $migratorType 'Migrate' $decoded
if (!$proposal.Configuration.Portable.Profiles[0].Appearance.DarkColors.SolutionBackground.Equals([Drawing.SystemColors]::Control)) {
    throw 'The legacy profile color did not decode under .NET Framework.'
}
if ($proposal.Configuration.Portable.General.Enabled) { throw 'The legacy boolean did not decode under .NET Framework.' }

$sharedBackupJson = '{"schemaVersion":1,"local":{"collectionPath":"Local","properties":{}},"profile":{"collectionPath":"SharedProfile","properties":{"Enabled":{"type":"Boolean","value":false},"DarkSolutionBackground":{"type":"Color","value":{"kind":"known","name":"Control"}},"FutureNull":{"type":"Null","value":null}}}}'
$sharedBackup = Invoke-ConfigurationMethod $serializerType 'DeserializeBackup' $sharedBackupJson
$sharedDecoded = Invoke-ConfigurationMethod $decoderType 'Decode' $sharedBackup
$sharedProposal = Invoke-ConfigurationMethod $migratorType 'Migrate' $sharedDecoded
if ($sharedProposal.Configuration.Portable.General.Enabled -or
    !$sharedProposal.Configuration.Portable.Profiles[0].Appearance.DarkColors.SolutionBackground.Equals([Drawing.SystemColors]::Control)) {
    throw 'Native shared settings did not survive the .NET Framework backup/decoding path.'
}

$defaultsType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Configuration.ConfigurationDefaults', $true)
$validatorType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Configuration.Persistence.ConfigurationValidator', $true)
foreach ($scope in @('Portable', 'Machine')) {
    $defaults = $defaultsType.GetMethod(('Create' + $scope), $staticFlags).Invoke($null, @())
    $validateDefaults = $validatorType.GetMethod('GetErrors', $staticFlags, $null, [Type[]]@($defaults.GetType()), $null)
    $defaultErrors = $validateDefaults.Invoke($null, [object[]]@($defaults.PSObject.BaseObject))
    if ($defaultErrors.Length -ne 0) { throw "The $scope fresh-install defaults failed net48 validation." }
    $defaultsJson = Invoke-ConfigurationMethod $serializerType ('Serialize' + $scope) $defaults
    $restoredDefaults = Invoke-ConfigurationMethod $serializerType ('Deserialize' + $scope) $defaultsJson
    if ((Invoke-ConfigurationMethod $serializerType ('Serialize' + $scope) $restoredDefaults) -cne $defaultsJson) {
        throw "The $scope fresh-install defaults did not round-trip under .NET Framework."
    }
    if ($scope -eq 'Portable') {
        $v5Json = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Fixtures\v5\portable.json'))
        $fromV5 = Invoke-ConfigurationMethod $serializerType 'DeserializePortable' $v5Json
        if ($fromV5.SchemaVersion -ne $defaults.SchemaVersion -or $fromV5.Profiles.Length -ne 2 -or $fromV5.GitBranch.Rules.Length -ne 0) {
            throw 'The Editor Bar 5.0 export must upgrade from schema 6 to the current schema and keep both layouts.'
        }

        $future = $defaultsJson | ConvertFrom-Json
        $future | Add-Member -NotePropertyName extras -NotePropertyValue ([ordered]@{ z = 'futureNumber'; a = $true })
        $future.profiles[0] | Add-Member -NotePropertyName extras -NotePropertyValue ([ordered]@{ nested = @{ value = 42 } })
        $number = '0.123456789012345678901234567890'
        $futureJson = ($future | ConvertTo-Json -Depth 64).Replace('"futureNumber"', $number)
        $preserved = Invoke-ConfigurationMethod $serializerType 'DeserializePortable' $futureJson
        $saved = Invoke-ConfigurationMethod $serializerType 'SerializePortable' $preserved
        if (!$saved.Contains($number) -or ($saved | ConvertFrom-Json).profiles[0].extras.nested.value -ne 42) {
            throw 'The .NET Framework serializer lost future settings or changed their digits.'
        }

        $versionOne = $defaultsJson | ConvertFrom-Json
        $versionOne.schemaVersion = 1
        $versionOne.PSObject.Properties.Remove('gitBranch')
        foreach ($profile in $versionOne.profiles) {
            $profile.PSObject.Properties.Remove('inheritAppearance')
            $profile.appearance.PSObject.Properties.Remove('defaultBreadcrumbStyle')
            $profile.appearance.PSObject.Properties.Remove('breadcrumbSeparator')
            $profile.appearance.PSObject.Properties.Remove('breadcrumbIcons')
            $profile.appearance | Add-Member -MemberType NoteProperty -Name visualStyle -Value $profile.appearance.row.background
            $profile.appearance.PSObject.Properties.Remove('row')
            $profile.layouts.PSObject.Properties.Remove('bottomControlRight')
            $profile.layouts.PSObject.Properties.Remove('statusBar')
            $profile.appearance | Add-Member -MemberType NoteProperty -Name displayStyle -Value $profile.layouts.top[0].density
            $layoutElements = @()
            foreach ($surfaceName in @('top', 'bottom', 'bottomControl')) {
                $surface = $profile.layouts.$surfaceName[0]
                $surface.PSObject.Properties.Remove('id')
                $profile.layouts.$surfaceName = $surface
                $leading = @()
                $trailing = @()
                $afterFlexibleSpace = $false
                foreach ($element in @($surface.elements)) {
                    $element | Add-Member -MemberType NoteProperty -Name enabled -Value $true
                    if ($element.elementId -ceq 'flexible-space') {
                        $afterFlexibleSpace = $true
                    }
                    elseif ($afterFlexibleSpace) {
                        $trailing += $element
                    }
                    else {
                        $leading += $element
                    }
                }

                if ($surfaceName -ceq 'top') {
                    $leading += [pscustomobject]@{
                        instanceId = 'top/file-label'
                        elementId = 'file-label'
                        enabled = $false
                        overflowBehavior = 'OverflowFirst'
                        settings = [pscustomobject]@{
                            display = 'FileName'
                            doubleClickAction = 'OpenContainingFolder'
                            controlDoubleClickAction = 'OpenInExternalEditor'
                        }
                    }
                }

                $hasElements = $leading.Count -gt 0 -or $trailing.Count -gt 0
                $surface | Add-Member -MemberType NoteProperty -Name enabled -Value $hasElements
                $surface | Add-Member -MemberType NoteProperty -Name leading -Value $leading
                $surface | Add-Member -MemberType NoteProperty -Name trailing -Value $trailing
                $surface.PSObject.Properties.Remove('elements')
                $surface.PSObject.Properties.Remove('density')
                $layoutElements += $leading + $trailing
            }

            $location = $layoutElements | Where-Object { $_.elementId -ceq 'location-breadcrumbs' } | Select-Object -First 1
            $fileLabel = $layoutElements | Where-Object { $_.elementId -ceq 'file-label' } | Select-Object -First 1
            $structure = $layoutElements | Where-Object { $_.elementId -ceq 'structure-breadcrumbs' } | Select-Object -First 1
            if ($null -eq $location -or $null -eq $fileLabel -or $null -eq $structure) {
                throw 'The current defaults do not contain the classic configurable elements.'
            }

            $profile | Add-Member -MemberType NoteProperty -Name breadcrumbs -Value ([pscustomobject]@{
                showSolutionFolders = $location.settings.showSolutionFolders
                showProjectFolders = $location.settings.showProjectFolders
                showParentFolder = $location.settings.showParentFolder
                showSolutionRoot = $location.settings.showSolutionRoot
                showProject = $location.settings.showProject
                showFileNameBreadcrumb = $location.settings.showFileName
            })
            $profile | Add-Member -MemberType NoteProperty -Name fileLabel -Value ([pscustomobject]@{
                style = if ($fileLabel.enabled) { $fileLabel.settings.display } else { 'Hidden' }
                showPathRelativeToSolutionRoot = $true
                action = $fileLabel.settings.doubleClickAction
                alternateAction = $fileLabel.settings.controlDoubleClickAction
            })
            $profile | Add-Member -MemberType NoteProperty -Name memberList -Value ([pscustomobject]@{
                showFilterBoxWhenEmpty = $structure.settings.showFilterBoxWhenEmpty
                searchResultViewDefault = $location.settings.searchResultViewDefault
            })

            foreach ($surface in @($profile.layouts.top, $profile.layouts.bottom, $profile.layouts.bottomControl)) {
                foreach ($element in @($surface.leading) + @($surface.trailing)) {
                    $element.PSObject.Properties.Remove('overflowBehavior')
                    $element.PSObject.Properties.Remove('settings')
                }
            }
        }

        $upgraded = Invoke-ConfigurationMethod $serializerType 'DeserializePortable' ($versionOne | ConvertTo-Json -Depth 20 -Compress)
        if ($upgraded.SchemaVersion -ne $defaults.SchemaVersion) {
            throw 'The net48 portable v1 document did not upgrade to the current schema.'
        }
        $defaultStatusPlacement = $restoredDefaults.Profiles[0].Layouts.StatusBar[0].Placement
        if ($defaultStatusPlacement -ne 'Right' -or $upgraded.Profiles[0].Layouts.StatusBar[0].Placement -ne 'Right') {
            throw 'Both new and upgraded layouts must place the status bar row on the right.'
        }
        foreach ($surface in @($upgraded.Profiles[0].Layouts.Top[0], $upgraded.Profiles[0].Layouts.Bottom[0], $upgraded.Profiles[0].Layouts.BottomControl[0])) {
            foreach ($element in @($surface.Elements)) {
                if ($null -eq $element.OverflowBehavior) { throw 'The net48 portable v1 upgrade did not add responsive behavior.' }
            }
        }
    }
}

# Deliberately malformed, isolated in-memory values exercise aggregate validation in the built assembly.
$defaults.GetType().GetProperty('SchemaVersion').SetValue($defaults.PSObject.BaseObject, 999)
$terminalProperty = $defaults.GetType().GetProperty('TerminalProfile')
$terminalProperty.SetValue($defaults.PSObject.BaseObject, [Enum]::ToObject($terminalProperty.PropertyType, 999))
$defaultErrors = $validateDefaults.Invoke($null, [object[]]@($defaults.PSObject.BaseObject))
if ($defaultErrors.Length -ne 2) { throw 'The net48 validator did not aggregate independent machine errors.' }

function Invoke-ConfigurationInstanceMethod([object] $Target, [string] $Name, [object[]] $Values) {
    $arguments = [object[]]@($Values | ForEach-Object { if ($null -eq $_) { $null } else { $_.PSObject.BaseObject } })
    $Target.GetType().GetMethod($Name, [Reflection.BindingFlags]'Public,NonPublic,Instance').Invoke($Target.PSObject.BaseObject, $arguments)
}

# Exercise the built net48 File.Replace implementation only in this process's unique temporary directory.
$smokeParent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([IO.Path]::DirectorySeparatorChar)
$smokeId = 'EditorBar.Configuration.Smoke.' + [Guid]::NewGuid().ToString('N')
$smokeDirectory = [IO.Path]::Combine($smokeParent, $smokeId)
$storeType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Configuration.Persistence.FileConfigurationStore', $true)
$repositoryType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Configuration.Persistence.ConfigurationRepository', $true)
$scopeType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Configuration.ConfigurationScope', $true)
$hashType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Configuration.Persistence.ConfigurationContentHash', $true)
$documentType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Configuration.EditorBarConfiguration', $true)
$store = $storeType.GetConstructors($instanceFlags)[0].Invoke([object[]]@($smokeDirectory))
$lease = $null
try {
    $lease = Invoke-ConfigurationInstanceMethod $store 'AcquireWriteLock' @()
    Invoke-ConfigurationInstanceMethod $store 'WriteLegacyBackup' @($backupJson)
    $generation = [Guid]::NewGuid().ToString('N')
    $documents = @{}
    foreach ($scope in @('Portable', 'Machine', 'State')) {
        $documents[$scope] = Invoke-ConfigurationMethod $serializerType ('Serialize' + $scope) $proposal.Configuration.$scope
        $scopeName = if ($scope -eq 'State') { 'ApplicationState' } else { $scope }
        Invoke-ConfigurationInstanceMethod $store 'WriteDocument' @($generation, [Enum]::Parse($scopeType, $scopeName), $documents[$scope])
    }

    $marker = @{
        schemaVersion = 1
        generation = $generation
        legacySchemaVersion = 9
        legacyBackupHash = Invoke-ConfigurationMethod $hashType 'Compute' $backupJson
        portableHash = Invoke-ConfigurationMethod $hashType 'Compute' $documents['Portable']
        machineHash = Invoke-ConfigurationMethod $hashType 'Compute' $documents['Machine']
        applicationStateHash = Invoke-ConfigurationMethod $hashType 'Compute' $documents['State']
        conflictingSettings = @()
        unknownLocalKeys = @()
        unknownProfileKeys = @()
    } | ConvertTo-Json -Depth 3 -Compress
    Invoke-ConfigurationInstanceMethod $store 'CreateCommit' @($marker)
    $repository = $repositoryType.GetConstructors($instanceFlags)[0].Invoke([object[]]@($store.PSObject.BaseObject))
    $current = Invoke-ConfigurationInstanceMethod $repository 'ReadCurrent' @()
    $editedState = $documents['State'] | ConvertFrom-Json
    $editedState.ratingRequests = 99
    $state = Invoke-ConfigurationMethod $serializerType 'DeserializeState' ($editedState | ConvertTo-Json -Compress)
    $documentConstructor = $documentType.GetConstructors() | Where-Object { $_.GetParameters().Count -eq 3 }
    $edited = $documentConstructor.Invoke([object[]]@(
        $current.Snapshot.Configuration.Portable.PSObject.BaseObject,
        $current.Snapshot.Configuration.Machine.PSObject.BaseObject,
        $state.PSObject.BaseObject))
    $saved = Invoke-ConfigurationInstanceMethod $repository 'Save' @($current, $edited, [Threading.CancellationToken]::None)
    $reloaded = Invoke-ConfigurationInstanceMethod $repository 'ReadCurrent' @()
    if ($saved.Snapshot.Revision -eq $generation -or $reloaded.Snapshot.Configuration.State.RatingRequests -ne 99) {
        throw 'The net48 ordinary-save transaction did not publish and reload the new generation.'
    }

    $draftType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Configuration.ConfigurationDraft', $true)
    $draft = Invoke-ConfigurationMethod $draftType 'FromSnapshot' $reloaded.Snapshot
    if ($null -ne $draftType.GetProperty('State')) { throw 'The options draft exposes editable lifecycle state.' }
    foreach ($scope in @('Portable', 'Machine')) {
        if ((Invoke-ConfigurationMethod $serializerType ('Serialize' + $scope) $draft.$scope) -cne $documents[$scope]) {
            throw "The net48 options draft did not retain the $scope preferences."
        }
    }

    $historyPath = [IO.Path]::Combine($smokeDirectory, 'history', $generation + '.json')
    if ([IO.File]::ReadAllText($historyPath) -cne $marker) { throw 'The previous head was not retained for recovery.' }
    if ((Invoke-ConfigurationInstanceMethod $store 'ReadLegacyBackup' @()) -cne $backupJson) { throw 'The source backup changed.' }

    # Model the flattened branch list exposed by the Git Repository window.
    class TestBranchItem {
        [string] $RepositoryPath
        [string] $Category
        [object] $Worktree
        [string] $ItemText
        [string] $RefName
        [object] $Parent
        [object[]] $Children
        [bool] $IsExpanded
    }

    Add-Type -AssemblyName PresentationFramework
    $tree = [Windows.Controls.ListBox]::new()
    $repo = [TestBranchItem]@{ RepositoryPath = 'C:\src\project' }
    $folder = [TestBranchItem]@{ ItemText = 'feature'; Parent = $repo }
    $leaf = [TestBranchItem]@{ ItemText = 'search'; Parent = $folder; RefName = 'refs/heads/feature/search' }
    $repo.Children = @($folder)
    $folder.Children = @($leaf)
    $tree.ItemsSource = @($repo, $folder, $leaf)
    $navigator = $configurationAssembly.GetType('JPSoftworks.EditorBar.Helpers.VisualStudio.GitBranchNavigator', $true)
    $selectBranch = $navigator.GetMethod('SelectBranch', $staticFlags)
    if ($selectBranch.Invoke($null, @($tree, 'C:\other\project', 'feature/search', $null)) -or
        $selectBranch.Invoke($null, @($tree, $repo.RepositoryPath, 'feature/Search', $null))) {
        throw 'Branch navigation should match the repository path and exact branch case.'
    }
    $leaf.RefName = 'refs/remotes/origin/feature/search'
    if ($selectBranch.Invoke($null, @($tree, $repo.RepositoryPath, 'feature/search', $null))) {
        throw 'Branch navigation should not select a remote with the same leaf name.'
    }
    $leaf.RefName = 'refs/heads/feature/search'
    if (!$selectBranch.Invoke($null, @($tree, $repo.RepositoryPath, 'feature/search', $null)) -or
        !$repo.IsExpanded -or !$folder.IsExpanded -or $tree.SelectedItem -ne $leaf) {
        throw 'Branch navigation must expand the path and select the local branch.'
    }

    class TestWorktree {
        [string] $WorktreePath
        [string] $HeadCommitId
    }

    $group = [TestBranchItem]@{ Parent = $repo; Category = 'DetachedWorktrees' }
    $one = [TestBranchItem]@{ Parent = $group; Worktree = [TestWorktree]@{ WorktreePath = 'C:\src\one'; HeadCommitId = 'same' } }
    $two = [TestBranchItem]@{ Parent = $group; Worktree = [TestWorktree]@{ WorktreePath = 'C:\src\two'; HeadCommitId = 'same' } }
    $repo.Children = @($group)
    $group.Children = @($one, $two)
    $tree.ItemsSource = @($repo, $group, $one, $two)
    $selectDetached = $navigator.GetMethod('SelectDetached', $staticFlags)
    if ($selectDetached.Invoke($null, @($tree, $repo.RepositoryPath, 'C:\src\missing', $null)) -or
        !$selectDetached.Invoke($null, @($tree, $repo.RepositoryPath, 'C:\src\TWO', $null)) -or
        !$group.IsExpanded -or $tree.SelectedItem -ne $two) {
        throw 'Detached worktrees at identical commits must be selected by full path.'
    }

    # Check worktree filtering and actions without opening a Visual Studio window.
    $gitRoot = [IO.Path]::Combine($smokeDirectory, 'main')
    $gitMetadata = [IO.Path]::Combine($gitRoot, '.git')
    $gitFile = [IO.Path]::Combine($gitRoot, 'sample.txt')
    [void][IO.Directory]::CreateDirectory($gitMetadata)
    [IO.File]::WriteAllText((Join-Path $gitMetadata 'HEAD'), 'ref: refs/heads/main')
    [IO.File]::WriteAllText($gitFile, 'main')
    foreach ($checkout in 'first', 'second') {
        $peerRoot = Join-Path $smokeDirectory $checkout
        $registration = Join-Path $gitMetadata "worktrees\$checkout"
        [void][IO.Directory]::CreateDirectory($peerRoot)
        [void][IO.Directory]::CreateDirectory($registration)
        [IO.File]::WriteAllText((Join-Path $peerRoot '.git'), "gitdir: $registration")
        [IO.File]::WriteAllText((Join-Path $registration 'gitdir'), (Join-Path $peerRoot '.git'))
        [IO.File]::WriteAllText((Join-Path $registration 'commondir'), '../..')
        [IO.File]::WriteAllText((Join-Path $registration 'HEAD'), "ref: refs/heads/topic/$checkout")
    }
    [IO.File]::WriteAllText((Join-Path $smokeDirectory 'first\sample.txt'), 'first')
    $gitType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Helpers.GitRepository', $true)
    $git = $gitType.GetMethod('FindAsync', $staticFlags).Invoke($null, @($gitFile)).GetAwaiter().GetResult()
    $fileMenuType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Commands.FileActionMenuContext', $true)
    $menuIds = $configurationAssembly.GetType('JPSoftworks.EditorBar.PackageIds', $true)
    $anchor = [Drawing.Point]::new(120, 80)
    $gitMenu = $fileMenuType.GetConstructor($instanceFlags, $null, [Type[]]@($gitType, [Nullable[Drawing.Point]]), $null).Invoke(@($git, $anchor))
    $null = $gitMenu.PrepareAsync().GetAwaiter().GetResult()
    $key = $fileMenuType.GetProperty('ContextId', $instanceFlags).GetValue($gitMenu)
    if (!$gitMenu.Validate() -or $gitMenu.MenuId.CommandId -ne $menuIds::EditorBarGitContextMenu -or
        $key.CommandId -ne $menuIds::EditorBarFileActionMenu -or $gitMenu.ScreenLocation -ne $anchor -or
        $fileMenuType.GetProperty('Repository', $instanceFlags).GetValue($gitMenu) -ne $git) {
        throw 'The branch popup must share file menu commands and target the displayed worktree.'
    }
    $peers = $gitType.GetMethod('GetOtherWorktreesAsync', $instanceFlags).Invoke($git, @()).GetAwaiter().GetResult()
    $pickerType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Dialogs.GitWorktreePicker', $true)
    $viewType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Configuration.Persistence.WorktreeViewSettings', $true)
    $defaultView = $viewType.GetProperty('Default', $staticFlags).GetValue($null)
    $picker = $pickerType.GetConstructors($instanceFlags)[0].Invoke([object[]]@($git, $peers, $defaultView))
    $picker.Measure([Windows.Size]::new(700, 460))
    $picker.Arrange([Windows.Rect]::new(0, 0, 700, 460))
    $picker.UpdateLayout()
    $choices = $picker.FindName('Worktrees')
    function Assert-WorktreeActions($dialog, [bool] $fileMode) {
        $menu = $dialog.FindName('Worktrees').ContextMenu
        $items = @($menu.Items | Where-Object { $_ -is [Windows.Controls.MenuItem] -and $_.Visibility -eq 'Visible' })
        $expected = 'OpenCurrent,OpenNew,CopyPath,OpenFolder,OpenTerminal,ShowBranch,ViewHistory,Checkout,CherryPick,Delete'
        if ($fileMode) { $expected = "OpenFile,Compare,$expected" }
        if (($items.Tag -join ',') -cne $expected -or ($items | Where-Object HasItems)) {
            throw "Worktree actions should appear once in a flat menu. Found $($items.Tag -join ',')."
        }

        $shortcuts = @{ CopyPath = 'CopyPath'; Folder = 'OpenFolder'; Terminal = 'OpenTerminal'; ShowBranch = 'ShowBranch' }
        if ($fileMode) { $shortcuts.OpenFile = 'OpenFile'; $shortcuts.Compare = 'Compare' }
        else { $shortcuts.OpenWorktree = 'OpenCurrent' }
        foreach ($name in $shortcuts.Keys) {
            $button = $dialog.FindName($name)
            $item = $items | Where-Object { $_.Tag.ToString() -eq $shortcuts[$name] }
            if ($button.DataContext -ne $item -or $button.IsEnabled -ne $item.IsEnabled) {
                throw "Worktree shortcut $name must use its menu action and enabled state."
            }
        }
    }

    Assert-WorktreeActions $picker $true
    if ($choices.Items.Count -ne 3 -or !$choices.Items[0].IsCurrent -or $choices.SelectedIndex -ne 1 -or
        $picker.FindName('Count').Text -ne '3 worktrees' -or !$picker.FindName('Compare').IsEnabled -or !$picker.FindName('OpenFile').IsEnabled) {
        throw 'Show the current checkout first and select the first other worktree for file actions.'
    }
    $picker.FindName('Filter').Text = 'CURRENT'
    if ($choices.Items.Count -ne 1 -or !$choices.SelectedItem.IsCurrent -or $choices.SelectedItem.Repository.Root -ne $gitRoot -or
        $picker.FindName('Count').Text -ne '1 of 3' -or $picker.FindName('Compare').IsEnabled -or $picker.FindName('OpenFile').IsEnabled -or
        $picker.FindName('OpenCurrentItem').IsEnabled -or $picker.FindName('CheckoutItem').IsEnabled -or $picker.FindName('CherryPickItem').IsEnabled -or
        !$picker.FindName('CopyPath').IsEnabled -or !$picker.FindName('ShowBranch').IsEnabled -or !$picker.FindName('ViewHistoryItem').IsEnabled) {
        throw 'The current worktree should be searchable and only offer applicable actions.'
    }
    $picker.FindName('Filter').Text = ''
    $rowType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Helpers.GitWorktreeStatus', $true)
    $requestType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Helpers.PullRequestInfo', $true)
    $requestConstructor = $requestType.GetConstructors()[0]
    $merged = [Enum]::Parse($requestConstructor.GetParameters()[1].ParameterType, 'Merged')
    $request = $requestConstructor.Invoke(@(42, $merged, 'https://github.com/example/project/pull/42', 'abc', 'main', 'def'))
    $rows = [Array]::CreateInstance($rowType, 3)
    $rows.SetValue($rowType.GetConstructors()[0].Invoke(@($git)), 0)
    $rows.SetValue($choices.Items[1], 1)
    $rows.SetValue($choices.Items[2], 2)
    foreach ($row in $rows[0..1]) {
        $rowType.GetProperty('PullRequest').SetValue($row, $request)
        $rowType.GetProperty('Description').SetValue($row, 'Matches PR tip - Target main')
    }
    $choices.SelectedIndex = 2
    $pickerType.GetMethod('ShowStatus', $instanceFlags).Invoke($picker, [object[]]@($rows, 'Checked'))
    $picker.UpdateLayout()
    if ($choices.SelectedIndex -ne 2 -or !$choices.Items[0].IsCurrent -or $choices.Items[0].PullRequest.Label -ne 'PR #42 - Merged') {
        throw 'Status updates must cover the current worktree and preserve the selected peer.'
    }
    $actionWidths = @{}
    foreach ($width in 780, 540) {
        $picker.Measure([Windows.Size]::new($width, 380))
        $picker.Arrange([Windows.Rect]::new(0, 0, $width, 380))
        $picker.UpdateLayout()
        foreach ($name in 'OpenFile','Compare','ShowBranch','CopyPath','Folder','Terminal','More','CheckStatus','SortBy','GroupBy') {
            $button = $picker.FindName($name)
            $end = $button.TranslatePoint([Windows.Point]::new($button.ActualWidth, $button.ActualHeight), $picker)
            if ($width -eq 780) { $actionWidths[$name] = $button.ActualWidth }
            if ($button.ActualWidth -lt 28 -or $button.ActualWidth -lt $actionWidths[$name] -or $end.X -gt $width -or $end.Y -gt 380) {
                throw "Worktrees action $name was clipped at width $width."
            }
        }
    }
    $picker.FindName('Filter').Text = '#42'
    if ($choices.Items.Count -ne 2 -or !$choices.SelectedItem.IsCurrent -or $picker.FindName('Compare').IsEnabled) {
        throw 'The PR filter should include the current worktree when it matches.'
    }
    $choices.SelectedIndex = 1
    if (!$picker.FindName('Compare').IsEnabled) {
        throw 'Selecting the other matching worktree must restore its file actions.'
    }
    $picker.FindName('Filter').Text = 'TOPIC/second'
    Assert-WorktreeActions $picker $true
    if ($choices.Items.Count -ne 1 -or $picker.FindName('Compare').IsEnabled -or $picker.FindName('OpenFile').IsEnabled -or
        !$picker.FindName('CopyPath').IsEnabled -or !$picker.FindName('Folder').IsEnabled -or !$picker.FindName('Terminal').IsEnabled -or
        !$picker.FindName('ShowBranch').IsEnabled) {
        throw 'A missing file should disable only file actions in the selected worktree.'
    }
    $picker.FindName('Filter').Text = 'no matching worktree'
    if ($choices.Items.Count -or $picker.FindName('More').IsEnabled -or $picker.FindName('Terminal').IsEnabled -or $picker.FindName('ShowBranch').IsEnabled -or
        $picker.FindName('EmptyMessage').Visibility -ne 'Visible') {
        throw 'An empty worktree search should clear the selection and show a message.'
    }

    $workspace = $gitType.GetMethod('FindWorkspaceAsync', $staticFlags).Invoke($null, @($gitRoot)).GetAwaiter().GetResult()
    $roots = $gitType.GetMethod('GetOtherWorktreesAsync', $instanceFlags).Invoke($workspace, @()).GetAwaiter().GetResult()
    $browser = $pickerType.GetConstructors($instanceFlags)[0].Invoke([object[]]@($workspace, $roots, $defaultView))
    $browser.Measure([Windows.Size]::new(540, 380))
    $browser.Arrange([Windows.Rect]::new(0, 0, 540, 380))
    $browser.UpdateLayout()
    Assert-WorktreeActions $browser $false
    if (!$browser.FindName('OpenWorktree').IsDefault -or !$browser.FindName('OpenWorktree').IsEnabled -or
        $browser.FindName('OpenFile').Visibility -ne 'Collapsed' -or $browser.FindName('Compare').Visibility -ne 'Collapsed') {
        throw 'Standalone Worktrees should default to switching and hide file shortcuts.'
    }

    if ($pickerType.GetField('_activity', $instanceFlags).GetValue($browser)) {
        throw 'The disabled picker must not schedule activity refreshes.'
    }
    $sorts = $browser.FindName('SortBy')
    $groups = $browser.FindName('GroupBy')
    if (($sorts.Items -join ',') -ne 'Default,Branch,Path,PR number' -or ($groups.Items -join ',') -ne 'None,PR status,Worktree type' -or
        $sorts.ToolTip -match 'activity|chat' -or $browser.FindName('FilterHint').Text -ne 'Filter by branch, path or PR' -or
        [Windows.Automation.AutomationProperties]::GetName($browser.FindName('Filter')) -ne $browser.FindName('FilterHint').Text -or
        ($browser.FindName('Worktrees').ContextMenu.Items | Where-Object { $_.Header -match 'chat' })) {
        throw 'Worktrees must offer only Git and pull request controls.'
    }

    $viewSettings = $pickerType.GetProperty('ViewSettings', $instanceFlags)
    $legacySort = [Enum]::Parse($defaultView.Sort.GetType(), 'LastActivity')
    $legacyGroup = [Enum]::Parse($defaultView.Group.GetType(), 'Activity')
    $legacyView = [Activator]::CreateInstance($viewType, [object[]]@($legacySort, $legacyGroup, $true))
    $legacyPicker = $pickerType.GetConstructors($instanceFlags)[0].Invoke([object[]]@($workspace, $roots, $legacyView))
    if ($legacyPicker.FindName('SortBy').Text -ne 'Default' -or $legacyPicker.FindName('GroupBy').Text -ne 'None' -or
        !$legacyView.Equals($viewSettings.GetValue($legacyPicker))) {
        throw 'Old activity views must fall back without overwriting the saved preferences.'
    }
    $legacyPicker.FindName('SortBy').Text = 'Branch'
    $changed = $viewSettings.GetValue($legacyPicker)
    if ($changed.Sort -ne 'Branch' -or $changed.Descending -or $changed.Group -ne $legacyGroup) {
        throw 'Changing sort should retain the unavailable group.'
    }

    $browser.FindName('SortBy').Text = 'PR number'
    $browser.FindName('GroupBy').Text = 'PR status'
    $prView = $viewSettings.GetValue($browser)
    $opening = $pickerType.GetConstructors($instanceFlags)[0].Invoke([object[]]@($workspace, $roots, $prView))
    $list = $opening.FindName('Worktrees')
    if ($list.SelectedItem.Repository -ne $roots[0]) { throw 'Expected the first linked worktree before PRs load.' }
    $prRows = [Array]::CreateInstance($rowType, 3)
    $prRows[0] = $rowType.GetConstructors()[0].Invoke(@($workspace))
    $prRows[1] = $rowType.GetConstructors()[0].Invoke(@($roots[0]))
    $prRows[2] = $rowType.GetConstructors()[0].Invoke(@($roots[1]))
    $rowType.GetProperty('PullRequest').SetValue($prRows[2], $request)
    $showStatus = $pickerType.GetMethod('ShowStatus', $instanceFlags)
    $showStatus.Invoke($opening, [object[]]@($prRows, 'PRs loaded'))
    if ($list.Items.Groups[0].Name.Label -ne 'Merged' -or $list.SelectedItem -ne $prRows[2]) {
        throw 'Opening Worktrees must select the first visible alternative after PRs load.'
    }
    $list.SelectedItem = $prRows[1]
    $prRows[1] = $rowType.GetConstructors()[0].Invoke(@($roots[0]))
    $showStatus.Invoke($opening, [object[]]@($prRows, 'Refreshed'))
    if ($list.SelectedItem -ne $prRows[1]) { throw 'Refreshing must preserve the worktree selected by the user.' }
    $detached = $gitType.GetConstructors($instanceFlags)[0].Invoke(@($gitRoot, $gitRoot, $gitMetadata, ('a' * 40)))
    $detachedRow = $rowType.GetConstructors()[0].Invoke(@($detached))
    $tipRow = $rowType.GetConstructors()[0].Invoke(@($workspace))
    $rowType.GetProperty('StatusText').SetValue($tipRow, 'Tip in origin/main')
    foreach ($width in 490, 730) {
        $right = $null
        foreach ($statusRow in $rows[0], $tipRow, $detachedRow) {
            $presenter = [Windows.Controls.ContentPresenter]::new()
            $presenter.ContentTemplate = $choices.ItemTemplate
            $presenter.Content = $statusRow
            $presenter.Measure([Windows.Size]::new($width, 90))
            $presenter.Arrange([Windows.Rect]::new(0, 0, $width, $presenter.DesiredSize.Height))
            $presenter.UpdateLayout()
            $part = if ($statusRow.PullRequest) { 'Review' } else { 'OtherStatus' }
            $status = $choices.ItemTemplate.FindName($part, $presenter)
            $edge = $status.TranslatePoint([Windows.Point]::new($status.ActualWidth, $status.ActualHeight / 2), $presenter)
            if ($status.Visibility -ne 'Visible' -or ($null -ne $right -and [Math]::Abs($edge.X - $right) -gt 1) -or
                [Math]::Abs($edge.Y - $presenter.ActualHeight / 2) -gt 1) {
                throw "Worktree status $part should be centered and share the right edge at width $width."
            }
            $right = $edge.X
        }
    }
    if ($choices.ItemTemplate.FindName('Chat', $presenter).Visibility -ne 'Collapsed' -or
        $choices.ItemTemplate.FindName('ChatTitle', $presenter).Visibility -ne 'Collapsed') {
        throw 'The worktree row must hide chat details.'
    }
    if ($choices.ItemTemplate.FindName('Revision', $presenter).Visibility -ne 'Visible' -or $status.Text) {
        throw 'Without a chat title, the detached revision should remain the primary label.'
    }
    $linked = $gitType.GetMethod('FindWorkspaceAsync', $staticFlags).Invoke($null, @($roots[0].Root)).GetAwaiter().GetResult()
    $others = $gitType.GetMethod('GetOtherWorktreesAsync', $instanceFlags).Invoke($linked, @()).GetAwaiter().GetResult()
    $linkedBrowser = $pickerType.GetConstructors($instanceFlags)[0].Invoke([object[]]@($linked, $others, $defaultView))
    $linkedChoices = $linkedBrowser.FindName('Worktrees')
    $linkedBrowser.FindName('Filter').Text = $linked.Revision
    if ($linkedChoices.Items.Count -ne 1 -or !$linkedChoices.SelectedItem.IsCurrent -or $linkedChoices.SelectedItem.Repository.IsMain -or
        $linkedBrowser.FindName('OpenWorktree').IsEnabled -or $linkedBrowser.FindName('DeleteItem').IsEnabled) {
        throw 'A linked current branch must be searchable and protected from switching to itself or deletion.'
    }
    $emptyRoots = [Array]::CreateInstance($gitType, 0)
    $single = $pickerType.GetConstructors($instanceFlags)[0].Invoke([object[]]@($workspace, $emptyRoots, $defaultView))
    if ($single.FindName('Count').Text -ne '1 worktree' -or !$single.FindName('Worktrees').SelectedItem.IsCurrent -or
        $single.FindName('EmptyMessage').Visibility -ne 'Collapsed' -or $single.FindName('OpenWorktree').IsEnabled) {
        throw 'Repositories with only one worktree must still show the current row.'
    }

    $sortBy = $picker.FindName('SortBy')
    $groupBy = $picker.FindName('GroupBy')
    $direction = $picker.FindName('SortDirection')
    $filter = $picker.FindName('Filter')
    $filter.Text = ''
    if ($direction.IsEnabled -or $direction.Visibility -ne 'Collapsed') { throw 'Default worktree order has no sort direction.' }
    $groupBy.Text = 'PR status'
    $filter.Text = 'absent'
    if ($choices.Items.Groups.Count -or $choices.SelectedItem -or $picker.FindName('More').IsEnabled) {
        throw 'Empty grouped search must clear groups and actions.'
    }
    $filter.Text = ''
    $sortBy.Text = 'Branch'
    $direction.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
    $pickerType.GetMethod('ShowStatus', $instanceFlags).Invoke($picker, [object[]]@($rows, 'Refreshed'))
    if ($choices.Items.Groups[0].Name.Label -ne 'Merged' -or $choices.Items.Groups[0].ItemCount -ne 2 -or
        $choices.Items[0] -ne $rows[1] -or !$choices.Items[1].IsCurrent -or $choices.SelectedItem -ne $rows[1] -or !$picker.FindName('Compare').IsEnabled) {
        throw 'Refresh must retain grouped branch order, selection and actions.'
    }
    $groupBy.Text = 'Worktree type'
    if ($choices.Items.Groups[0].Name.Label -ne 'Main worktree' -or $choices.Items.Groups[1].ItemCount -ne 2) {
        throw 'Group linked branches separately from the main worktree.'
    }
    $savedView = $pickerType.GetProperty('ViewSettings', $instanceFlags).GetValue($picker)
    $reopened = $pickerType.GetConstructors($instanceFlags)[0].Invoke([object[]]@($workspace, $roots, $savedView))
    if ($reopened.FindName('SortBy').Text -ne 'Branch' -or $reopened.FindName('GroupBy').Text -ne 'Worktree type' -or
        $reopened.FindName('Worktrees').Items[1].Repository.Revision -ne 'topic/second') {
        throw 'Restore the saved group, sort and direction across standalone and file dialogs.'
    }
    $groupBy.Text = 'None'
    $sortBy.Text = 'Default'
    if ($choices.Items.Groups -or !$choices.Items[0].IsCurrent -or $choices.SelectedItem -ne $rows[1]) {
        throw 'Resetting the view must restore the original flat order without losing selection.'
    }

    $groupBy.Text = 'Worktree type'
    $picker.Measure([Windows.Size]::new(780, 500))
    $picker.Arrange([Windows.Rect]::new(0, 0, 780, 500))
    $picker.UpdateLayout()
    $expander = $choices.ItemContainerGenerator.ContainerFromIndex(1)
    while ($expander -and $expander -isnot [Windows.Controls.Expander]) {
        $expander = [Windows.Media.VisualTreeHelper]::GetParent($expander)
    }
    if ($expander -isnot [Windows.Controls.Expander] -or !$expander.IsExpanded) {
        throw 'Linked branches should have an accessible, expanded header.'
    }
    $choices.Foreground = [Windows.Media.Brushes]::AliceBlue
    $picker.UpdateLayout()
    if ($expander.Foreground -ne $choices.Foreground) { throw 'Groups must inherit the themed worktree list foreground.' }
    $choices.ClearValue([Windows.Controls.Control]::ForegroundProperty)
    $expander.SetCurrentValue([Windows.Controls.Expander]::IsExpandedProperty, $false)
    $picker.UpdateLayout()
    if ($expander.Template.FindName('ExpandSite', $expander).Visibility -ne 'Collapsed') {
        throw 'The collapsed header must hide its rows.'
    }
    if (!$choices.SelectedItem.IsCurrent -or $picker.FindName('Compare').IsEnabled) {
        throw 'Collapsing the selected group must stop actions from targeting hidden worktrees.'
    }
    $choices.Items.Groups[0].Name.IsExpanded = $false
    if ($choices.SelectedItem -or $picker.FindName('More').IsEnabled) { throw 'All groups collapsed must clear selection.' }
    $filter.Text = 'topic'
    if (!$choices.Items.Groups[0].Name.IsExpanded -or $choices.SelectedItem -ne $rows[1]) {
        throw 'Searching must temporarily reveal matches inside collapsed groups.'
    }
    $filter.Text = ''
    $pickerType.GetMethod('ShowStatus', $instanceFlags).Invoke($picker, [object[]]@($rows, 'Refreshed'))
    if ($choices.SelectedItem -or $choices.Items.Groups[1].Name.IsExpanded) { throw 'Restore collapsed groups after clearing search and refreshing.' }
    $choices.Items.Groups[0].Name.IsExpanded = $true
    $groupBy.Text = 'PR status'
    if (!$choices.Items.Groups[0].Name.IsExpanded) { throw 'Different grouping modes have independent expansion states.' }
    $groupBy.Text = 'Worktree type'
    $savedView = $pickerType.GetProperty('ViewSettings', $instanceFlags).GetValue($picker)
    $restored = $pickerType.GetConstructors($instanceFlags)[0].Invoke([object[]]@($workspace, $roots, $savedView))
    $restoredList = $restored.FindName('Worktrees')
    if (!$restoredList.Items.Groups[0].Name.IsExpanded -or $restoredList.Items.Groups[1].Name.IsExpanded -or !$restoredList.SelectedItem.IsCurrent) {
        throw 'Opening the browser must restore group visibility and select only a visible worktree.'
    }

    Add-Type -TypeDefinition @'
using System;
using System.Windows.Input;
public class TestGitCommand : ICommand {
    public bool Enabled = true;
    public int Calls;
    public bool CanExecute(object value) { return Enabled; }
    public void Execute(object value) { Calls++; }
    public event EventHandler CanExecuteChanged { add {} remove {} }
}
public class TestGitSelection {
    public object SelectedItem { get; set; }
    public object Worktree { get; set; }
    private object GetWorktreeForSelectedNode() { return Worktree; }
    public TestGitCommand CheckoutBranchCommand { get; set; }
    public TestGitCommand CherryPickCommand { get; set; }
    public TestGitCommand ViewHistoryCommand { get; set; }
    public TestGitCommand OpenWorktreeCurrentWindowCommand { get; set; }
    public TestGitCommand OpenWorktreeNewWindowCommand { get; set; }
    public TestGitCommand DeleteWorktreeCommand { get; set; }
}
'@
    $target = $roots[0]
    $selection = [TestGitSelection]@{ SelectedItem = $tree.SelectedItem; Worktree = [TestWorktree]@{ WorktreePath = $target.Root } }
    $tree.DataContext = $selection
    $execute = $navigator.GetMethod('TryExecute', $staticFlags)
    $actionType = $execute.GetParameters()[2].ParameterType
    $commands = @{
        Checkout = 'CheckoutBranchCommand'; CherryPick = 'CherryPickCommand'; ViewHistory = 'ViewHistoryCommand'
        OpenCurrent = 'OpenWorktreeCurrentWindowCommand'; OpenNew = 'OpenWorktreeNewWindowCommand'; Delete = 'DeleteWorktreeCommand'
    }
    foreach ($operation in $commands.Keys) {
        $action = [Enum]::Parse($actionType, $operation)
        $property = $commands[$operation]
        $command = [TestGitCommand]::new()
        $selection.$property = $command
        if (!$execute.Invoke($null, @($tree, $target, $action, $null)) -or $command.Calls -ne 1) {
            throw "Failed to route $operation to its Visual Studio command."
        }
        $command.Enabled = $false
        if ($execute.Invoke($null, @($tree, $target, $action, $null)) -or $command.Calls -ne 1) {
            throw "Disabled Visual Studio command executed for $operation."
        }
        $command.Enabled = $true
    }
    $delete = [Enum]::Parse($actionType, 'Delete')
    $selection.Worktree.WorktreePath = $workspace.Root
    if ($execute.Invoke($null, @($tree, $target, $delete, $null)) -or
        $execute.Invoke($null, @($tree, $workspace, $delete, $null)) -or $selection.DeleteWorktreeCommand.Calls -ne 1) {
        throw 'Delete must refuse a mismatched path and the main worktree.'
    }
}
finally {
    if ($null -ne $lease) { $lease.Dispose() }
    $resolvedSmokeDirectory = [IO.Path]::GetFullPath($smokeDirectory)
    if ([IO.Path]::GetDirectoryName($resolvedSmokeDirectory) -cne $smokeParent -or [IO.Path]::GetFileName($resolvedSmokeDirectory) -cne $smokeId) {
        throw 'Refusing cleanup outside the exact temporary smoke directory.'
    }
    if ([IO.Directory]::Exists($resolvedSmokeDirectory)) { Remove-Item -LiteralPath $resolvedSmokeDirectory -Recurse -Force }
}

# Exercise the WPF panel with fixed-size elements and no running editor.
$portable = $defaultsType.GetMethod('CreatePortable', $staticFlags).Invoke($null, @())
$machine = $defaultsType.GetMethod('CreateMachine', $staticFlags).Invoke($null, @())
$layoutType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Configuration.RowLayout', $true)
$panelType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Controls.EditorBarRowPanel', $true)
$layout = $layoutType.GetConstructors($instanceFlags)[0].Invoke([object[]]@($portable.Profiles[0].Layouts.Top[0], $machine.PSObject.BaseObject))
$panelConstructor = $panelType.GetConstructors($instanceFlags)[0]
$factoryType = $panelConstructor.GetParameters()[1].ParameterType
$factory = [Management.Automation.LanguagePrimitives]::ConvertTo({
    param($item)
    $child = New-Object Windows.Controls.Border
    $child.Height = 20
    if ($item.Element.ElementId -eq 'separator') { $child.Width = 1 }
    elseif ($item.Element.ElementId -ne 'flexible-space') { $child.Width = 40 }
    return $child
}, $factoryType)
$more = New-Object Windows.Controls.Button
$more.Width = 24
$panel = $panelConstructor.Invoke([object[]]@($layout.PSObject.BaseObject, $factory.PSObject.BaseObject, $more.PSObject.BaseObject))
foreach ($width in @(800, 115, 800)) {
    $panel.Measure([Windows.Size]::new($width, 24))
    $panel.Arrange([Windows.Rect]::new(0, 0, $width, 24))
    $overflow = @($panelType.GetProperty('OverflowItems', $instanceFlags).GetValue($panel, $null))
    if ($width -eq 115) {
        if ($overflow.Count -eq 0 -or $more.Visibility -ne 'Visible' -or $more.ActualWidth -ne 24) {
            throw 'The narrow row did not reserve the More button.'
        }
    } elseif ($overflow.Count -ne 0 -or $more.Visibility -ne 'Hidden' -or $panel.Children[1].ActualWidth -le 0) {
        throw 'The wide row did not restore its items and flexible space.'
    }
}

# The bottom controls bar is arranged at its desired width.
$dividerDoc = (Invoke-ConfigurationMethod $serializerType 'SerializePortable' $portable) | ConvertFrom-Json
$dividerDoc.profiles[0].layouts.bottomControl[0].elements = @(
    @{instanceId='worktrees'; elementId='show-git-worktrees'; overflowBehavior='Automatic'; settings=@{}}
    @{instanceId='first'; elementId='separator'; overflowBehavior='KeepVisible'; settings=@{}}
    @{instanceId='file'; elementId='file-label'; overflowBehavior='OverflowFirst'; settings=@{
        display='FileName'; doubleClickAction='OpenContainingFolder'; controlDoubleClickAction='OpenInExternalEditor'}}
    @{instanceId='second'; elementId='separator'; overflowBehavior='KeepVisible'; settings=@{}}
    @{instanceId='branch'; elementId='git-branch-label'; overflowBehavior='Automatic'; settings=@{}}
)
$dividerSettings = Invoke-ConfigurationMethod $serializerType 'DeserializePortable' ($dividerDoc | ConvertTo-Json -Depth 50)
$dividerLayout = $layoutType.GetConstructors($instanceFlags)[0].Invoke([object[]]@($dividerSettings.Profiles[0].Layouts.BottomControl[0], $machine.PSObject.BaseObject))
$dividerPanel = $panelConstructor.Invoke([object[]]@($dividerLayout.PSObject.BaseObject, $factory.PSObject.BaseObject, [Windows.Controls.Button]::new()))
foreach ($available in 800, 122, 800) {
    $dividerPanel.Measure([Windows.Size]::new($available, 22))
    $dividerPanel.Arrange([Windows.Rect]::new(0, 0, $dividerPanel.DesiredSize.Width, 22))
    $dividerPanel.UpdateLayout()
    if ($dividerPanel.Children[1].Visibility -ne 'Visible' -or $dividerPanel.Children[3].Visibility -ne 'Visible' -or
        $dividerPanel.DesiredSize.Width -ne [Math]::Min($available, 138)) {
        throw "Both separators must fit the bottom controls bar. Available $available, desired $($dividerPanel.DesiredSize.Width), dividers $($dividerPanel.Children[1].Visibility), $($dividerPanel.Children[3].Visibility)."
    }
}

$optionsShellType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Controls.OptionsShellControl', $true)
$optionsShell = [Activator]::CreateInstance($optionsShellType)
if ($null -eq $optionsShell) { throw 'The WPF options shell constructor returned null.' }
if ($optionsShell.FindName('SettingsListBox').Items.Title -notcontains 'Languages') {
    throw 'The Settings navigation must include Languages.'
}
$layoutPadding = $optionsShell.FindName('LayoutHeader').Padding
$assignmentKind = $optionsShell.FindName('AssignmentKind')
$assignmentBox = $optionsShell.FindName('AssignmentPatterns')
$matchKindType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Configuration.ProfileMatchKind', $true)
if (($assignmentKind.Items.DisplayName -join ',') -ne 'File name,Content type') { throw 'Unexpected inline matching choices.' }
foreach ($kind in @('FileNamePattern', 'ContentType', 'FileNamePattern')) {
    $assignmentKind.SelectedValue = [int][Enum]::Parse($matchKindType, $kind)
    if ($assignmentBox.GetType().GetProperty('Kind', $instanceFlags).GetValue($assignmentBox, $null).ToString() -ne $kind) {
        throw "The inline assignment editor did not select $kind."
    }
    if ($kind -eq 'FileNamePattern' -and !$optionsShell.FindName('AssignmentHint').Text.Contains('Ctrl+Space')) {
        throw 'The file name completion hint is missing.'
    }
}
$optionsShell.Dispose()
$composedOptionsType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Controls.EditorBarOptionsControl', $true)
$composedOptions = [Activator]::CreateInstance($composedOptionsType)
if ($null -eq $composedOptions) { throw 'The composed WPF options control constructor returned null.' }
$composedOptions.Dispose()
$generalSectionType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Controls.GeneralOptionsSectionControl', $true)
$generalConfigurationType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Configuration.GeneralConfiguration', $true)
$generalSchemaProperties = @($generalConfigurationType.GetProperties() | Where-Object { $_.PropertyType -eq [bool] } | ForEach-Object Name | Sort-Object)
$generalControlProperties = @($generalSectionType.GetProperties([Reflection.BindingFlags]'Public,Instance,DeclaredOnly') | Where-Object { $_.PropertyType -eq [bool] } | ForEach-Object Name | Sort-Object)
if (@(Compare-Object $generalSchemaProperties $generalControlProperties).Count -ne 0) {
    throw 'The WPF General section does not cover the complete GeneralConfiguration schema.'
}
$generalSection = [Activator]::CreateInstance($generalSectionType)
if ($null -eq $generalSection) { throw 'The WPF General options section constructor returned null.' }
$generalSection.Dispose()
$languagesType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Controls.LanguagesOptionsSectionControl', $true)
$languagesSection = [Activator]::CreateInstance($languagesType, $true)
$languageRows = $languagesSection.FindName('Languages')
$languageDefaults = $languagesSection.FindName('Defaults')
if ($languageRows -isnot [Windows.Controls.ItemsControl] -or $languageRows -is [Windows.Controls.ComboBox] -or
    $languageRows.ItemTemplate -ne $languageDefaults.ContentTemplate) {
    throw 'The language list and pinned defaults must use the same row template.'
}
$languageRow = $languageRows.ItemTemplate.LoadContent()
$toggle = $languageRow.FindName('DocumentStructure')
$reset = $languageRow.FindName('Reset')
if ($toggle -isnot [Windows.Controls.CheckBox] -or @($languageRow.Children | Where-Object { $_ -is [Windows.Controls.CheckBox] }).Count -ne 1) {
    throw 'Each language must have one Document structure checkbox.'
}
$languageRow.DataContext = [pscustomobject]@{ Name = 'JSON'; Label = 'Document structure for JSON'; Enabled = $false; IsOverride = $true; HelpText = 'Custom'; ResetLabel = 'Reset JSON' }
$languageRow.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::Loaded, [Action]{})
if ($toggle.IsChecked -or $reset.Visibility -ne 'Visible' -or
    [Windows.Automation.AutomationProperties]::GetName($toggle) -cne 'Document structure for JSON') {
    throw 'An override must show the language, effective state and reset action.'
}
$languageRow.DataContext = [pscustomobject]@{ Name = 'JSON'; Label = 'Document structure for JSON'; Enabled = $true; IsOverride = $false; HelpText = 'Default'; ResetLabel = 'Reset JSON' }
$languageRow.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::Loaded, [Action]{})
if (!$toggle.IsChecked -or $reset.Visibility -ne 'Collapsed') {
    throw 'An inherited setting must follow the default and hide its reset action.'
}
$languagesSection.Dispose()
$profilesSectionType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Controls.ProfilesOptionsSectionControl', $true)
$profilesSection = [Activator]::CreateInstance($profilesSectionType)
if ($null -eq $profilesSection) { throw 'The WPF Profiles options section constructor returned null.' }
$separatorBox = $profilesSection.FindName('SeparatorBox')
$separatorBox.DataContext = [pscustomobject]@{ SeparatorSuggestions = $profilesSection.SeparatorSuggestions; BreadcrumbSeparator = '::' }
$separatorBox.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::Loaded, [Action]{})
$separatorBox.Measure([Windows.Size]::new(200, 32))
if (!$separatorBox.IsEditable -or $separatorBox.Text -cne '::' -or
    $profilesSection.BreadcrumbStyles.DisplayName -notcontains 'Tags' -or $profilesSection.BreadcrumbStyles.DisplayName -contains 'Inherit') {
    throw 'Appearance must offer Tags and preserve a custom path separator.'
}
foreach ($separator in @([string][char]0xFE65, '/', '\', [string][char]0x2022, '-', '')) {
    $choice = $separatorBox.Items | Where-Object { $_.Value -ceq $separator }
    if ($null -eq $choice) { throw "Missing path separator suggestion '$separator'." }
    $separatorBox.SelectedItem = $choice
    if ($separatorBox.DataContext.BreadcrumbSeparator -cne $separator) { throw 'A preset must save only its symbol.' }
}
$separatorBox.Template.FindName('PART_EditableTextBox', $separatorBox).Text = '->'
if ($separatorBox.DataContext.BreadcrumbSeparator -cne '->') { throw 'Typing must replace a suggested separator.' }
$profilesSection.Dispose()
# Exercise the shell layout without subscribing to Visual Studio events.
$statusHostType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Controls.StatusBarHost', $true)
$statusHost = $statusHostType.GetConstructors($instanceFlags)[0].Invoke([object[]]@($null))
$statusPanel = [Windows.Controls.DockPanel]::new()
$statusPanel.Name = 'StatusBarPanel'
$indicator = [Windows.Controls.Border]::new()
$indicator.Width = 100
$indicator.Height = 22
$indicator.Background = [Windows.Media.Brushes]::Black
[Windows.Controls.DockPanel]::SetDock($indicator, 'Right')
$messageArea = [Windows.Controls.Border]::new()
[void]$statusPanel.Children.Add($indicator)
[void]$statusPanel.Children.Add($messageArea)
if ((Invoke-ConfigurationInstanceMethod $statusHost 'TryAttach' @($statusPanel)) -or $statusPanel.Children.Count -ne 2) {
    throw 'An unrecognized shell layout must be left alone.'
}
$messageArea.Name = 'StatusBarContainer'
if (!(Invoke-ConfigurationInstanceMethod $statusHost 'TryAttach' @($statusPanel)) -or
    $statusPanel.Children[1] -ne $statusHost -or $statusPanel.Children[2] -ne $messageArea) {
    throw 'The status row must follow native indicators and leave the message area last.'
}
$statusHost.Child = [Windows.Controls.Border]::new()
$statusHost.Child.Width = 1800
$statusHost.Child.Height = 40
foreach ($width in @(1100, 420, 350, 1100)) {
    $statusPanel.Measure([Windows.Size]::new($width, [double]::PositiveInfinity))
    $statusPanel.Arrange([Windows.Rect]::new(0, 0, $width, 22))
    $statusPanel.UpdateLayout()
    $expectedWidth = switch ($width) { 1100 { 600 } 420 { 80 } 350 { 0 } }
    if ($statusPanel.DesiredSize.Height -ne 22 -or $indicator.ActualWidth -ne 100 -or
        $statusHost.ActualWidth -ne $expectedWidth -or $messageArea.ActualWidth -ne $width - 100 - $expectedWidth -or
        ($statusHost.Child.Visibility -eq 'Collapsed') -ne ($expectedWidth -eq 0)) {
        throw "The status row did not preserve native height, indicators and message space at width $width."
    }
}

$placementType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Configuration.StatusBarPlacement', $true)
$statusHost.Child.Width = 220
foreach ($placement in @('Left', 'Center', 'Right')) {
    Invoke-ConfigurationInstanceMethod $statusHost 'SetPlacement' @([Enum]::Parse($placementType, $placement))
    foreach ($width in @(1100, 700, 420, 350, 1100)) {
        $statusPanel.Measure([Windows.Size]::new($width, [double]::PositiveInfinity))
        $statusPanel.Arrange([Windows.Rect]::new(0, 0, $width, 22))
        $statusPanel.UpdateLayout()
        $slot = [Windows.Controls.Primitives.LayoutInformation]::GetLayoutSlot($statusHost.Child)
        $expectedWidth = switch ($width) { 420 { 80 } 350 { 0 } default { 220 } }
        if ($slot.Width -ne $expectedWidth -or $messageArea.ActualWidth -lt 240 -or
            $indicator.TranslatePoint([Windows.Point]::new(0, 0), $statusPanel).X -ne $width - 100) {
            throw "$placement placement lost message space, indicator position or row width at width $width."
        }
        if ($expectedWidth -gt 0) {
            $expectedX = switch ($placement) {
                'Left' { 0 }
                'Center' { if ($width -eq 1100) { 390 } else { 240 } }
                'Right' { $width - 100 - $expectedWidth }
            }
            $actualX = $statusHost.TranslatePoint([Windows.Point]::new($slot.X, 0), $statusPanel).X
            if ($actualX -ne $expectedX) {
                throw "$placement placement at width $width started at $actualX instead of $expectedX."
            }
        }
    }
}

$statusItem = [Windows.Controls.Border]::new()
$statusItem.Width = 220
$messageArea.Height = 22
$messageArea.Child = [Windows.Controls.Border]::new()
$messageArea.Child.Width = 50
Invoke-ConfigurationInstanceMethod $statusHost 'SetRow' @($statusItem)
$leadingEdge = $statusHost.Child.Children[0]
$trailingEdge = $statusHost.Child.Children[2]
function Assert-StatusBarEdges([string] $Placement, [int] $Width, [bool] $Before, [bool] $After) {
    Invoke-ConfigurationInstanceMethod $statusHost 'SetPlacement' @([Enum]::Parse($placementType, $Placement))
    $statusPanel.Measure([Windows.Size]::new($Width, [double]::PositiveInfinity))
    $statusPanel.Arrange([Windows.Rect]::new(0, 0, $Width, 22))
    $statusPanel.UpdateLayout()
    if (($leadingEdge.Visibility -eq 'Visible') -ne $Before -or ($trailingEdge.Visibility -eq 'Visible') -ne $After) {
        throw "$Placement at width $Width has unexpected separators: $($leadingEdge.Visibility), $($trailingEdge.Visibility)."
    }
    if ($statusPanel.DesiredSize.Height -ne 22 -or $messageArea.ActualWidth -lt 240 -or
        $leadingEdge.IsHitTestVisible -or $trailingEdge.IsHitTestVisible) {
        throw 'Status separators must leave the native height, message space and pointer interaction intact.'
    }
}
Assert-StatusBarEdges Right 1100 $false $true

# VS 2022 reserves a fixed slot for right-aligned source control indicators.
$sourceControl = [Windows.Controls.ContentControl]::new()
$sourceControl.Width = 400
$sourceControl.Background = [Windows.Media.Brushes]::Transparent
$sourceControl.HorizontalContentAlignment = 'Stretch'
[Windows.Controls.DockPanel]::SetDock($sourceControl, 'Right')
$statusPanel.Children.Insert(1, $sourceControl)
Assert-StatusBarEdges Right 1100 $false $false
$gitControls = [Windows.Controls.Border]::new()
$gitControls.Width = 173.5
$gitControls.HorizontalAlignment = 'Right'
$gitControls.Background = [Windows.Media.Brushes]::Black
$sourceControl.Content = $gitControls
Assert-StatusBarEdges Right 1100 $false $false
Assert-StatusBarEdges Center 820 $false $false
$gitControls.HorizontalAlignment = 'Left'
Assert-StatusBarEdges Right 1100 $false $true
$gitControls.HorizontalAlignment = 'Right'
$gitControls.Width = 400
Assert-StatusBarEdges Right 1100 $false $true
$gitControls.Visibility = 'Collapsed'
Assert-StatusBarEdges Right 1100 $false $false
$gitControls.Visibility = 'Visible'
$sourceControl.Visibility = 'Hidden'
Assert-StatusBarEdges Right 1100 $false $false
$sourceControl.Visibility = 'Collapsed'
Assert-StatusBarEdges Right 1100 $false $true
$statusPanel.Children.Remove($sourceControl)

Assert-StatusBarEdges Left 1100 $false $true
$leftIndicator = [Windows.Controls.Border]::new()
$leftIndicator.Width = 28
[Windows.Controls.DockPanel]::SetDock($leftIndicator, 'Left')
$statusPanel.Children.Insert(0, $leftIndicator)
Assert-StatusBarEdges Left 1100 $true $true
$leftIndicator.Visibility = 'Collapsed'
$messageArea.Child.Width = 0
Assert-StatusBarEdges Left 1100 $false $false
$messageArea.Child.Width = 50
Assert-StatusBarEdges Center 1100 $false $false
Assert-StatusBarEdges Center 420 $false $true
Assert-StatusBarEdges Center 1100 $false $false
$messageArea.Child.Width = 1800
Assert-StatusBarEdges Right 1100 $true $true
$messageArea.Child.Width = 50
$indicator.Visibility = 'Collapsed'
Assert-StatusBarEdges Right 1100 $false $false
$indicator.Visibility = 'Visible'
$statusItem.Width = 0
Assert-StatusBarEdges Right 1100 $false $false
$statusHostType.GetMethod('SetRow', $instanceFlags).Invoke($statusHost, [object[]]@($null))
$statusPanel.UpdateLayout()
if ($statusHost.ActualWidth -ne 0 -or $null -ne $statusHost.Child) {
    throw 'Removing the row must leave no separators or reserved space behind.'
}

$designerSectionType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Controls.DesignerOptionsSectionControl', $true)
$designerSection = [Activator]::CreateInstance($designerSectionType)
if ($null -eq $designerSection) { throw 'The WPF Designer options section constructor returned null.' }
if (($designerSection.AgentStatusDisplays.DisplayName -join ',') -ne 'Icon and text,Icon only' -or
    ($designerSection.AgentStatusDisplays.Value -join ',') -ne 'True,False') {
    throw 'The Designer must offer both Agent status display modes.'
}
$primaryAction = $designerSection.FindName('FileLabelDoubleClickLabel')
$secondaryAction = $designerSection.FindName('FileLabelControlDoubleClickLabel')
if (!$primaryAction.Parent -or $primaryAction.Parent -ne $secondaryAction.Parent -or
    $designerSection.FindName('AdvancedSettings').IsAncestorOf($secondaryAction)) {
    throw 'Both file label actions must be together outside Advanced.'
}
$toolboxPane = $designerSection.FindName('ToolboxPane')
$toolboxSearch = $designerSection.FindName('ToolboxSearch')
$toolboxGroups = $designerSection.FindName('ToolboxGroups')
$toolboxActions = $designerSection.FindName('ToolboxActionsButton')
$clearSearch = $designerSection.FindName('ClearToolboxSearch')
$toolboxSearch.Text = 'file label'
$filePresets = @($toolboxGroups.Items[0].Elements)
if ($toolboxGroups.Items.Count -ne 1 -or ($filePresets.DisplayName -join ',') -ne 'File name,Relative path,Full path' -or
    ($filePresets.ElementId -join ',') -ne 'file-label,file-label,file-label') {
    throw 'The Toolbox must offer three presets of the same file label.'
}
$toolboxSearch.Text = 'layout divider'
if ($toolboxGroups.Items.Count -ne 1 -or $toolboxGroups.Items[0].Title -ne 'LAYOUT' -or
    @($toolboxGroups.Items[0].Elements)[0].ElementId -ne 'separator') {
    throw 'Toolbox search must find the separator by category and alias.'
}
$toolboxSearch.Text = 'missing-tool'
if ($toolboxGroups.Items.Count -ne 0 -or $toolboxActions.IsEnabled -or $designerSection.FindName('NoToolboxResults').Visibility -ne 'Visible') {
    throw 'An empty Toolbox search must show the no-results message.'
}
$designerSection.FindName('ClearToolboxSearch').RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
if ($toolboxSearch.Text -or $toolboxGroups.Items.Count -ne 5) { throw 'Clearing the search must restore all Toolbox groups.' }
$rowsPane = $designerSection.FindName('RowsPane')
$workspace = $designerSection.FindName('RowsWorkspace')
$propertiesPane = $designerSection.FindName('PropertiesPane')
$propertiesHeader = $designerSection.FindName('PropertiesHeader')
$rowsHeader = $designerSection.FindName('RowsHeader')
$rowsScroll = $designerSection.FindName('RowsScrollViewer')
$toolboxScroll = $designerSection.FindName('ToolboxScrollViewer')
$propertiesScroll = $designerSection.FindName('PropertiesScrollViewer')
$designerRows = $designerSection.FindName('RowsControl')
$controlsHeading = $designerSection.FindName('BottomControlsHeading')
$controlsHint = $designerSection.FindName('BottomControlsHint')
$leftRows = $designerSection.FindName('LeftControls')
$rightRows = $designerSection.FindName('RightControls')
$statusRows = $designerSection.FindName('StatusBarRows')
$summaryCtor = $configurationAssembly.GetType('JPSoftworks.EditorBar.Configuration.LayoutElementSummary', $true).GetConstructors()[0]
$overflow = $portable.Profiles[0].Layouts.Top[0].Elements[0].OverflowBehavior
$spacer = $summaryCtor.Invoke(@('space', 'flexible-space', 'Space', '', $overflow, $true, $false, $true, $false, $false))
$button = $summaryCtor.Invoke(@('options', 'options', 'Options', '', $overflow, $true, $false, $false, $true, $false))
$locationTile = $summaryCtor.Invoke(@('location', 'location-breadcrumbs', 'Location breadcrumbs', 'Project', $overflow, $true, $false, $false, $false, $false))
$structureTile = $summaryCtor.Invoke(@('structure', 'structure-breadcrumbs', 'Code structure', 'Type', $overflow, $true, $false, $false, $false, $true))
$leftRows.ItemsSource = @([pscustomobject]@{
    Title = 'Bottom controls bar (left) 1'; CanvasTitle = 'Left 1'; IsControlsRow = $true
    PlacementHint = 'Between zoom and the horizontal scrollbar'
    ZoomVisibility = 'Visible'; ScrollbarVisibility = 'Visible'; ScrollbarColumn = 2; AddPrompt = '+  Add segment'
    Density = 'Normal'; Elements = @(); CanReorder = $true
})
$rightRows.ItemsSource = @([pscustomobject]@{
    Title = 'Bottom controls bar (right)'; CanvasTitle = 'Right'; IsControlsRow = $true
    PlacementHint = 'To the right of the horizontal scrollbar'
    ZoomVisibility = 'Collapsed'; ScrollbarVisibility = 'Visible'; ScrollbarColumn = 0; AddPrompt = '+  Add segment'
    Density = 'Compact'; Elements = @($locationTile, $structureTile, $spacer) + @($button) * 24; CanReorder = $false
})
$statusRows.ItemsSource = @([pscustomobject]@{
    Title = 'Status bar'; CanvasTitle = 'Status bar'; IsControlsRow = $false
    RowOptionLabel = 'Status bar placement'; RowOptionValue = $defaultStatusPlacement.ToString()
    PlacementHint = 'One compact row for the active editor'
    ZoomVisibility = 'Collapsed'; ScrollbarVisibility = 'Collapsed'; ScrollbarColumn = 2; AddPrompt = '+  Add segment'
    Density = 'Compact'; Elements = @(); CanReorder = $false
})
if ($designerSection.FindName('AdvancedSettings').IsExpanded -or $designerSection.FindName('RemoveDropZone').Visibility -ne 'Collapsed') {
    throw 'Advanced settings and the drag-to-remove target must start out of the way.'
}
$propertiesScroll.Visibility = 'Visible'
$propertiesScroll.VerticalScrollBarVisibility = 'Visible'
foreach ($width in @(1278, 1222, 1000, 722, 1222)) {
    $stacked = $width -eq 722
    $height = if ($stacked) { 348 } else { 608 }
    $designerSection.Measure([Windows.Size]::new($width, $height))
    $designerSection.Arrange([Windows.Rect]::new(0, 0, $width, $height))
    $designerSection.UpdateLayout()
    foreach ($pane in @($toolboxPane, $rowsPane, $propertiesPane)) {
        if ($pane.Visibility -ne 'Visible' -or $pane.ActualHeight -lt 100 -or $pane.ActualWidth -lt 200) {
            throw "A designer pane is hidden or clipped at width $width."
        }
    }
    $origin = [Windows.Point]::new(0, 0)
    $toolbox = $toolboxPane.TranslatePoint($origin, $designerSection)
    $rows = $rowsHeader.TranslatePoint($origin, $designerSection)
    $properties = $propertiesPane.TranslatePoint($origin, $designerSection)
    $minimumWidth = if ($width -eq 1000) { 400 } else { 610 }
    if ($rowsPane.ActualWidth -lt $minimumWidth -or $toolbox.Y -ne $properties.Y -or $toolbox.X + $toolboxPane.ActualWidth -gt $properties.X) {
        throw 'The row canvas is too narrow or the toolbox overlaps the properties.'
    }
    if ($toolbox.X -ne $layoutPadding.Left -or $width - $properties.X - $propertiesHeader.ActualWidth -ne $layoutPadding.Right) {
        throw 'The toolbox and properties must align with the layout toolbar.'
    }
    $searchTop = $toolboxSearch.TranslatePoint($origin, $designerSection).Y
    $propertiesTop = $propertiesScroll.TranslatePoint($origin, $designerSection).Y
    if ($searchTop -ne $propertiesTop) {
        throw "Sidebar content starts at different heights at width $width."
    }
    $statusPresenter = $statusRows.ItemContainerGenerator.ContainerFromIndex(0)
    $placementButton = $statusRows.ItemTemplate.FindName('RowOptionButton', $statusPresenter)
    if ($placementButton.ActualWidth -le 0 -or $placementButton.Content.Children[0].Text -ne 'Right' -or
        [Windows.Automation.AutomationProperties]::GetName($placementButton) -ne 'Status bar placement' -or
        $statusRows.ItemTemplate.FindName('DropArea', $statusPresenter).ActualWidth -le 0) {
        throw 'The status bar must offer a drop target and a placement selector.'
    }
    $rowPresenter = $leftRows.ItemContainerGenerator.ContainerFromIndex(0)
    $rowItems = $leftRows.ItemTemplate.FindName('RowItems', $rowPresenter)
    $zoom = $leftRows.ItemTemplate.FindName('ZoomPreview', $rowPresenter)
    if ($zoom.IsHitTestVisible -or $zoom.Visibility -ne 'Visible' -or $zoom.ActualWidth -le 0 -or
        $zoom.TranslatePoint([Windows.Point]::new($zoom.ActualWidth, 0), $rowPresenter).X -ge $rowItems.TranslatePoint($origin, $rowPresenter).X) {
        throw 'Expected a non-interactive zoom preview before the left controls.'
    }
    $leftBottom = $leftRows.TranslatePoint([Windows.Point]::new(0, $leftRows.ActualHeight), $designerRows).Y
    if ($leftRows.ActualWidth -ne $designerRows.ActualWidth -or $rightRows.ActualWidth -ne $designerRows.ActualWidth -or
        $rightRows.TranslatePoint($origin, $designerRows).Y -lt $leftBottom) {
        throw "Bottom controls must occupy separate full-width rows at width $width."
    }
    $leftTrack = $leftRows.ItemTemplate.FindName('ScrollbarPreview', $rowPresenter)
    if ($controlsHeading.Text -ne 'Bottom controls bar' -or $controlsHeading.ActualHeight -le 0 -or
        $controlsHeading.TranslatePoint($origin, $designerRows).Y + $controlsHeading.ActualHeight -gt $leftRows.TranslatePoint($origin, $designerRows).Y) {
        throw 'The bottom controls heading must appear above both rows.'
    }
    $hintEdge = $controlsHint.TranslatePoint([Windows.Point]::new($controlsHint.ActualWidth, $controlsHint.ActualHeight), $designerRows)
    if ($controlsHint.Text -notlike '*horizontal scrollbar*' -or $controlsHint.Visibility -ne 'Visible' -or
        $controlsHint.ActualHeight -le 0 -or $hintEdge.X -gt $designerRows.ActualWidth -or $hintEdge.Y -gt $leftRows.TranslatePoint($origin, $designerRows).Y) {
        throw "The shared placement hint must fit above the bottom controls at width $width."
    }
    foreach ($sideRows in @($leftRows, $rightRows)) {
        $presenter = $sideRows.ItemContainerGenerator.ContainerFromIndex(0)
        $title = $sideRows.ItemTemplate.FindName('RowTitle', $presenter)
        $hint = $sideRows.ItemTemplate.FindName('PlacementHint', $presenter)
        if ($title.Text -ne $sideRows.Items[0].CanvasTitle -or $hint.Visibility -ne 'Collapsed' -or
            [Windows.Automation.AutomationProperties]::GetName($title) -ne $sideRows.Items[0].Title -or
            [Windows.Automation.AutomationProperties]::GetHelpText($title) -ne $sideRows.Items[0].PlacementHint) {
            throw 'Show just the side and optional row number while retaining full accessible names and placement hints.'
        }
    }
    $leftArea = $leftRows.ItemTemplate.FindName('DropArea', $rowPresenter)
    $leftEdge = $leftArea.TranslatePoint([Windows.Point]::new($leftArea.ActualWidth, 0), $designerRows)
    if ($leftTrack.Visibility -ne 'Visible' -or $leftTrack.IsHitTestVisible -or $leftTrack.ActualWidth -le 0 -or
        $leftTrack.TranslatePoint($origin, $designerRows).X -lt $leftEdge.X) {
        throw 'Expected a non-interactive scrollbar preview after the left controls.'
    }
    if ($rowItems.Template.FindName('DropHint', $rowItems).Visibility -ne 'Visible') {
        throw 'Empty bars must offer a segment picker.'
    }
    $rowPresenter = $rightRows.ItemContainerGenerator.ContainerFromIndex(0)
    $rowItems = $rightRows.ItemTemplate.FindName('RowItems', $rowPresenter)
    if ($rightRows.ItemTemplate.FindName('ZoomPreview', $rowPresenter).Visibility -ne 'Collapsed') {
        throw 'Right controls must not reserve space for zoom.'
    }
    $rightTrack = $rightRows.ItemTemplate.FindName('ScrollbarPreview', $rowPresenter)
    foreach ($preview in @($zoom, $leftTrack, $rightTrack, $leftTrack.Child, $rightTrack.Child)) {
        if ($preview.Opacity -le 0 -or ($preview.Opacity -eq 1) -ne [Windows.SystemParameters]::HighContrast) {
            throw 'Zoom and scrollbar previews should be faded except in high contrast.'
        }
    }
    $rightEdge = $rightRows.ItemTemplate.FindName('DropArea', $rowPresenter).TranslatePoint($origin, $designerRows)
    if ($rightTrack.Visibility -ne 'Visible' -or $rightTrack.IsHitTestVisible -or $rightTrack.ActualWidth -le 0 -or
        $rightTrack.TranslatePoint([Windows.Point]::new($rightTrack.ActualWidth, 0), $designerRows).X -gt $rightEdge.X) {
        throw 'Expected a non-interactive scrollbar preview before the right controls.'
    }
    $rowScroll = $rightRows.ItemTemplate.FindName('DropArea', $rowPresenter).Child
    $first = $rowItems.ItemContainerGenerator.ContainerFromIndex(0)
    $second = $rowItems.ItemContainerGenerator.ContainerFromIndex(1)
    $styleLink = $rowItems.ItemTemplate.FindName('StyleLink', $second)
    $center = $styleLink.TranslatePoint([Windows.Point]::new($styleLink.ActualWidth / 2, $styleLink.ActualHeight / 2), $rowItems)
    $firstTile = $rowItems.ItemTemplate.FindName('Tile', $first)
    $secondTile = $rowItems.ItemTemplate.FindName('Tile', $second)
    $gapStart = $firstTile.TranslatePoint($origin, $rowItems).X + $firstTile.ActualWidth
    $gapEnd = $secondTile.TranslatePoint($origin, $rowItems).X
    if ($rowItems.ItemTemplate.FindName('StyleLink', $first).Visibility -ne 'Collapsed' -or
        $styleLink.Visibility -ne 'Visible' -or !$styleLink.IsHitTestVisible -or !$styleLink.ToolTip -or
        $styleLink.ActualWidth -le 0 -or [Math]::Abs($center.X - ($gapStart + $gapEnd) / 2) -gt 1 -or
        [Math]::Abs($gapEnd - $gapStart - $firstTile.Margin.Right - $secondTile.Margin.Left) -gt 1 -or
        $designerSectionType.GetMethod('GetInsertionIndex', $staticFlags).Invoke($null, @($rowItems, $center)) -ne 1) {
        throw 'The style link must overlay the existing gap and allow insertion between the tiles.'
    }
    $lastTile = $rowItems.ItemContainerGenerator.ContainerFromIndex($rowItems.Items.Count - 1)
    $lastEdge = $lastTile.TranslatePoint([Windows.Point]::new($lastTile.ActualWidth, 0), $rowItems).X
    if ($lastEdge -gt $rowItems.ActualWidth) { throw 'Flexible space clips the last tile.' }
    if ($rowsScroll.ScrollableWidth -gt 0 -or $rowScroll.ScrollableWidth -le 0 -or $rowScroll.ActualWidth -gt $rowsPane.ActualWidth) {
        throw 'Wide bars must scroll independently of their headers and other rows.'
    }
    foreach ($pair in @(@($toolboxScroll, $toolboxPane), @($propertiesScroll, $propertiesPane), @($rowScroll, $rowScroll))) {
        $viewer, $pane = $pair
        $horizontal = $viewer -eq $rowScroll
        $part = if ($horizontal) { 'PART_HorizontalScrollBar' } else { 'PART_VerticalScrollBar' }
        $bar = $viewer.Template.FindName($part, $viewer)
        $edge = $bar.TranslatePoint([Windows.Point]::new($bar.ActualWidth, $bar.ActualHeight), $pane)
        if ($bar.Visibility -ne 'Visible' -or [Math]::Abs($edge.X - $pane.ActualWidth) -gt 1 -or
            [Math]::Abs($edge.Y - $pane.ActualHeight) -gt 1) {
            throw "$($viewer.Name) scrollbar is inset at width $width, corner $edge in $($pane.RenderSize)."
        }
    }
    if ($stacked) {
        if ($toolbox.Y -lt $rowsPane.ActualHeight) { throw 'Tools must sit below the rows in narrow windows.' }
        if ($rows.X -ne $toolbox.X -or $rows.X + $rowsHeader.ActualWidth -ne $properties.X + $propertiesHeader.ActualWidth) {
            throw 'Stacked rows must align with the outside edges of the tools.'
        }
    } else {
        $left = $workspace.TranslatePoint($origin, $designerSection).X
        $right = $left + $workspace.ActualWidth
        $gaps = @(
            $layoutPadding.Left
            $layoutPadding.Right
            $left - $toolbox.X - $toolboxSearch.ActualWidth
            $rows.X - $left - $workspace.BorderThickness.Left
            $right - $workspace.BorderThickness.Right - $rows.X - $rowsHeader.ActualWidth
            $properties.X - $right
        )
        if ($rows.Y -ne $toolbox.Y -or $gaps[0] -le 0 -or @($gaps | Select-Object -Unique).Count -ne 1) {
            throw 'Wide designer panes must have the same inset at the window edges and dividers.'
        }
    }
}
$kindIcons = @{}
for ($i = 0; $i -lt $toolboxGroups.Items.Count; $i++) {
    $group = [Windows.Media.VisualTreeHelper]::GetChild($toolboxGroups.ItemContainerGenerator.ContainerFromIndex($i), 0)
    $tools = $group.Content
    foreach ($tool in $tools.Items) {
        $presenter = $tools.ItemContainerGenerator.ContainerFromItem($tool)
        $button = $tools.ItemTemplate.FindName('ToolButton', $presenter)
        $icon = $tools.ItemTemplate.FindName('KindIcon', $presenter)
        if ([Windows.Automation.AutomationProperties]::GetItemType($button) -ne $tool.ToolboxKind -or $icon.IsHitTestVisible) {
            throw "Toolbox type indicators must be accessible and leave the entire tile clickable."
        }
        if ($tool.ToolboxKind -eq 'Layout') { continue }
        if (!$icon.Data -or $icon.ActualWidth -le 0) { throw "Missing type icon for $($tool.DisplayName)." }
        $kindIcons[$tool.ToolboxKind] = $icon.Data.ToString()
    }
}
if (@($kindIcons.Values | Sort-Object -Unique).Count -ne 3) { throw 'Labels, buttons and dropdowns need distinct icons.' }
$category = [Windows.Media.VisualTreeHelper]::GetChild($toolboxGroups.ItemContainerGenerator.ContainerFromIndex(0), 0)
$header = $category.Template.FindName('HeaderSite', $category)
$tiles = $category.Template.FindName('ExpandSite', $category)
if (!$header.IsChecked -or $tiles.Visibility -ne 'Visible') { throw 'Toolbox groups must initially be open.' }
$header.SetCurrentValue([Windows.Controls.Primitives.ToggleButton]::IsCheckedProperty, $false)
$designerSection.UpdateLayout()
if ($toolboxGroups.Items[0].IsExpanded -or $tiles.Visibility -ne 'Collapsed') { throw 'The category header must hide its tiles.' }
$toolboxSearch.Text = 'divider'
if (!$toolboxGroups.Items[0].IsExpanded) { throw 'Searching must reveal hidden matches.' }
$toolboxSearch.Clear()
if ($toolboxGroups.Items[0].IsExpanded -or !$toolboxGroups.Items[1].IsExpanded) {
    throw 'Clearing search must restore each Toolbox category independently.'
}
function Invoke-ToolboxGroupMenu($index, $action, $expanded) {
    $designerSection.UpdateLayout()
    if ($index -eq 'heading') {
        $menu = $toolboxActions.ContextMenu
    } else {
        $group = [Windows.Media.VisualTreeHelper]::GetChild($toolboxGroups.ItemContainerGenerator.ContainerFromIndex($index), 0)
        $menu = $group.Template.FindName('HeaderSite', $group).ContextMenu
    }
    $menu.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.ContextMenu]::OpenedEvent))
    $item = $menu.Items | Where-Object Header -eq $action
    if (!$item.IsEnabled) { throw "Missing or disabled Toolbox action: $action" }
    $item.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.MenuItem]::ClickEvent))
    $designerSection.UpdateLayout()
    for ($i = 0; $i -lt $toolboxGroups.Items.Count; $i++) {
        $category = [Windows.Media.VisualTreeHelper]::GetChild($toolboxGroups.ItemContainerGenerator.ContainerFromIndex($i), 0)
        if ($category.IsExpanded -ne $expanded) { throw "$action did not update category $i." }
    }
    $menu.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.ContextMenu]::OpenedEvent))
    if ($item.IsEnabled) { throw "$action should be disabled when all categories already match." }
}
Invoke-ToolboxGroupMenu 2 'Collapse all' $false
$toolboxSearch.Text = 'open'
Invoke-ToolboxGroupMenu 'heading' 'Collapse all' $false
foreach ($button in @($toolboxActions, $clearSearch)) {
    if ($button.ActualWidth -ne 24 -or $button.ActualHeight -ne 24) { throw "Toolbox button must be compact: $($button.Name)" }
}
Invoke-ToolboxGroupMenu 0 'Expand all' $true
$toolboxSearch.Clear()
if ($toolboxGroups.Items.IsExpanded -contains $true) { throw 'Filtered bulk actions changed the saved categories.' }
Invoke-ToolboxGroupMenu 'heading' 'Expand all' $true
$customBox = $designerSection.FindName('CustomLabelTextBox')
$customBox.Parent.DataContext = [pscustomobject]@{
    HasSelectedCustomLabelSettings = $true
    SelectedCustomLabelText = 'First'
    SelectedCustomLabelExpandVariables = $false
    SelectedCustomLabelPreview = 'SampleDocument.cs'
}
$customBox.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::Loaded, [Action]{})
if ($customBox.Text -cne 'First' -or $customBox.Parent.Visibility -ne 'Visible' -or $customBox.AcceptsReturn -or
    [Windows.Automation.AutomationProperties]::GetLabeledBy($customBox).Text -ne 'Text') {
    throw 'Custom label properties must show a labeled single-line text field.'
}
$customBox.Text = 'Second'
if ($customBox.DataContext.SelectedCustomLabelText -cne 'Second') { throw 'Custom label edits must update the preview immediately.' }
$expandVariables = $designerSection.FindName('CustomLabelExpandVariables')
$insertVariable = $designerSection.FindName('CustomLabelInsertVariable')
if ($insertVariable.ContextMenu.Style -ne $designerSection.FindResource('FluentContextMenuStyle')) {
    throw 'The variable picker must follow the Visual Studio menu theme.'
}
if ($expandVariables.IsChecked -or $insertVariable.Parent.Visibility -ne 'Collapsed') { throw 'Custom label variables must be opt-in.' }
$expandVariables.IsChecked = $true
if (!$customBox.DataContext.SelectedCustomLabelExpandVariables) { throw 'The variable switch must update the selected label.' }
$customBox.Select(0, 3)
$variables = $insertVariable.ContextMenu.Items
if (($variables.InputGestureText -join ',') -cne '$(FileName),$(SolutionName),$(GitRepository),$(GitBranch),%NAME%') {
    throw 'The custom label variable picker is missing a variable.'
}
$variables[0].RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.MenuItem]::ClickEvent))
if ($customBox.DataContext.SelectedCustomLabelText -cne '$(FileName)ond' -or $customBox.CaretIndex -ne 11) {
    throw 'Inserting a variable must replace the selection and place the caret after the token.'
}
$variables[$variables.Count - 1].RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.MenuItem]::ClickEvent))
if ($customBox.Text -cne '$(FileName)%NAME%ond' -or $customBox.SelectedText -cne 'NAME') {
    throw 'Inserting an environment variable must select its name for replacement.'
}
if ($designerSection.FindName('CustomLabelPreview').Text -cne 'SampleDocument.cs') { throw 'Missing custom label preview binding.' }
$designerSection.Dispose()
$matchingSectionType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Controls.MatchingOptionsSectionControl', $true)
$matchingSection = [Activator]::CreateInstance($matchingSectionType)
if ($null -eq $matchingSection) { throw 'The WPF Matching options section constructor returned null.' }
if (($matchingSection.MatchKinds.DisplayName -join ',') -ne 'File name,Content type') { throw 'Unexpected File types matching choices.' }
$rulesList = $matchingSection.FindName('RulesListBox')
$dialogColors = [Microsoft.VisualStudio.PlatformUI.ThemedDialogColors]
$colorButton = [Activator]::CreateInstance($configurationAssembly.GetType('JPSoftworks.EditorBar.Controls.ColorButton', $true))
$colorButton.SelectedColor = [Windows.Media.Colors]::Purple
$pickerSurface = $colorButton.FindName('PickerSurface')
$pickerActions = $colorButton.FindName('PickerActions').Children
$environmentColors = [Microsoft.VisualStudio.PlatformUI.EnvironmentColors]
if ($pickerActions.Count -ne 2) { throw 'Both color picker commands must be present.' }
foreach ($dark in @($true, $false)) {
    $background = if ($dark) { [Windows.Media.Brushes]::Black } else { [Windows.Media.Brushes]::White }
    $foreground = if ($dark) { [Windows.Media.Brushes]::White } else { [Windows.Media.Brushes]::Black }
    $matchingSection.Resources[$dialogColors::ListBoxBrushKey] = $background
    $matchingSection.Resources[$dialogColors::ListBoxTextBrushKey] = $foreground
    if ($rulesList.Background -ne $background -or $rulesList.Foreground -ne $foreground) {
        throw 'Matching rules do not follow the Visual Studio list colors.'
    }

    $border = if ($dark) { [Windows.Media.Brushes]::DimGray } else { [Windows.Media.Brushes]::LightGray }
    $colorButton.Resources[$environmentColors::ToolWindowBackgroundBrushKey] = $background
    $colorButton.Resources[$environmentColors::ToolWindowBackgroundColorKey] = $background.Color
    $colorButton.Resources[$environmentColors::ToolWindowTextBrushKey] = $foreground
    $colorButton.Resources[$environmentColors::ToolWindowBorderBrushKey] = $border
    if ($pickerSurface.Background -ne $background -or $pickerSurface.BorderBrush -ne $border) {
        throw 'The color picker popup does not follow the Visual Studio theme.'
    }
    if ($colorButton.SelectedColor -ne [Windows.Media.Colors]::Purple) {
        throw 'Changing the Visual Studio theme changed the selected color.'
    }
    foreach ($action in $pickerActions) {
        $icon, $caption = $action.Content.Children
        if ($caption.Foreground -ne $foreground -or [Microsoft.VisualStudio.PlatformUI.ImageThemingUtilities]::GetImageBackgroundColor($icon) -ne $background.Color) {
            throw 'The color picker command text and icons must follow the popup theme.'
        }
    }
}
$matchingSection.Dispose()
$integrationsSectionType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Controls.IntegrationsOptionsSectionControl', $true)
$integrationsSection = [Activator]::CreateInstance($integrationsSectionType)
if ($null -eq $integrationsSection) { throw 'The WPF Integrations options section constructor returned null.' }
$integrationsSection.Dispose()
$advancedSectionType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Controls.AdvancedOptionsSectionControl', $true)
$advancedSection = [Activator]::CreateInstance($advancedSectionType)
if ($null -eq $advancedSection) { throw 'The WPF Advanced options section constructor returned null.' }
$advancedSection.Dispose()

# Load the actual toolbar styles. The closed popup only needs a placeholder VS theme dictionary.
[void][Reflection.Assembly]::LoadFrom((Join-Path $assemblyDirectory 'Community.VisualStudio.Toolkit.dll'))
$app = [Windows.Application]::new()
$app.Resources.Add('ThemedDialogDefaultStylesKey', [Windows.ResourceDictionary]::new())
$theme = [Uri]::new('/EditorBar;component/Themes/Generic.xaml', [UriKind]::Relative)
$app.Resources.MergedDictionaries.Add([Windows.Application]::LoadComponent($theme))

# Apply the top bar settings to a lightweight control without opening an editor.
$applyTopRow = $configurationAssembly.GetType('JPSoftworks.EditorBar.Controls.EditorBarControl', $true).GetMethod('ApplyTopRowAppearance', $staticFlags)
$topBar = [Windows.Controls.UserControl]::new()
$topBar.Resources[[Microsoft.VisualStudio.PlatformUI.SearchControlColors]::PopupBorderBrushKey] = [Windows.Media.Brushes]::Silver
$mode = [JPSoftworks.EditorBar.Options.EditorColorMode]
$defaultRow = $portable.Profiles[0].Appearance.Row
$applyTopRow.Invoke($null, @($topBar, $defaultRow, $mode::Dark, [Windows.Media.Brushes]::Black))
if ($topBar.Background -ne [Windows.Media.Brushes]::Black -or $topBar.BorderBrush -ne [Windows.Media.Brushes]::Silver -or
    $topBar.BorderThickness -ne [Windows.Thickness]::new(0,0,0,1)) {
    throw 'The default top row must retain the editor background and theme edge.'
}
$customRow = $defaultRow.GetType().GetConstructors()[0]
foreach ($showEdge in $true, $false) {
    $appearance = $customRow.Invoke(@(
        [JPSoftworks.EditorBar.Options.VisualStyle]::FullRowCustom, [Drawing.Color]::Navy, [Drawing.Color]::Snow,
        $showEdge, $true, [Drawing.Color]::Orange, [Drawing.Color]::Teal))
    foreach ($editorMode in $mode::Dark, $mode::Light) {
        $applyTopRow.Invoke($null, @($topBar, $appearance, $editorMode, [Windows.Media.Brushes]::Gray))
        $fill = if ($editorMode -eq $mode::Dark) { 'Navy' } else { 'Snow' }
        $edge = if ($editorMode -eq $mode::Dark) { 'Orange' } else { 'Teal' }
        if ($topBar.Background.Color -ne [Windows.Media.Colors]::$fill -or
            ($showEdge -and $topBar.BorderBrush.Color -ne [Windows.Media.Colors]::$edge) -or
            $topBar.BorderThickness.Bottom -ne [int]$showEdge) {
            throw "Unexpected top row fill or edge for $editorMode, show edge $showEdge."
        }
    }
}

# Exercise the compiled label rule editor and the same presenter used by real rows.
function Select-LabelIcon($editor, [string] $name) {
    $choice = $editor.FindName('Symbols').Children | Where-Object { $_.ToolTip -ceq $name }
    $choice.IsChecked = $true
}

$styleEditorType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Dialogs.LabelStylesEditor', $true)
$labelType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Controls.ContextLabel', $true)
$catalog = $configurationAssembly.GetType('JPSoftworks.EditorBar.Configuration.LayoutElementCatalog', $true)
$elementType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Configuration.LayoutElement', $true)
$labelId = 'git-branch-label'
$initialStyles = $portable.GitBranch
$styleEditor = $styleEditorType.GetConstructors($instanceFlags)[0].Invoke([object[]]@($labelId, $initialStyles))
$styleEditor.Measure([Windows.Size]::new(670, 460))
$styleEditor.Arrange([Windows.Rect]::new(0, 0, 670, 460))
$styleEditor.UpdateLayout()
$click = [Windows.Controls.Button]::ClickEvent
$styleEditor.FindName('Add').RaiseEvent([Windows.RoutedEventArgs]::new($click))
$styleEditor.UpdateLayout()
$styleEditor.FindName('Pattern').Text = 'feature/*'
Select-LabelIcon $styleEditor 'Star'
$styleEditor.FindName('NoSymbol').IsChecked = $true
if ($styleEditor.FindName('Rules').SelectedItem.Icon -cne '' -or $styleEditor.FindName('IconSourceLabel').Text -cne 'Icon hidden') {
    throw 'None must hide the selected shape and block icon inheritance.'
}
$styleEditor.FindName('DefaultSymbol').IsChecked = $true
if ($null -ne $styleEditor.FindName('Rules').SelectedItem.Icon -or $styleEditor.FindName('IconScope').Text -cne 'Branch default') {
    throw 'Inherit must clear the explicit icon choice.'
}
Select-LabelIcon $styleEditor 'Rocket'
$styleEditor.FindName('Rules').SelectedItem.Accent = [Windows.Media.Colors]::Orange
$styleEditor.UpdateLayout()
$labelSettings = $styleEditorType.GetProperty('Settings', $instanceFlags).GetValue($styleEditor)
$rule = $labelSettings.Rules[0]
if ($rule.Pattern -cne 'feature/*' -or $rule.Icon -cne [char]::ConvertFromUtf32(0x1F680) -or
    $rule.Accent.ToArgb() -ne [Drawing.Color]::Orange.ToArgb()) {
    throw "The rule editor must retain the pattern, icon and color. Got $rule."
}
$styleEditor.FindName('Add').RaiseEvent([Windows.RoutedEventArgs]::new($click))
$styleEditor.UpdateLayout()
if ($styleEditor.FindName('Save').IsEnabled) { throw 'New global rules must require an explicit pattern.' }
$styleEditor.FindName('Pattern').Text = '*'
$styleEditor.FindName('Up').RaiseEvent([Windows.RoutedEventArgs]::new($click))
$styleEditor.UpdateLayout()
$reordered = $styleEditorType.GetProperty('Settings', $instanceFlags).GetValue($styleEditor)
if ($reordered.Rules[0].Pattern -ne '*' -or $reordered.Rules[1].Pattern -ne 'feature/*' -or $styleEditor.FindName('Message').Text) {
    throw 'A catch-all branch rule can still inherit missing fields from later matches.'
}
$styleEditor.FindName('Remove').RaiseEvent([Windows.RoutedEventArgs]::new($click))
$styleEditor.UpdateLayout()
if ($styleEditor.FindName('Pattern').Text -cne 'feature/*' -or $styleEditor.FindName('Message').Text) {
    throw 'Removing a rule must restore the remaining selection and preview.'
}
$elementConstructor = $elementType.GetConstructors() | Where-Object { $_.GetParameters().Count -eq 4 }
$overflowMode = [Enum]::Parse($elementConstructor.GetParameters()[2].ParameterType, 'Automatic')
$newElement = $elementType.GetConstructors($instanceFlags) | Where-Object { $_.GetParameters().Count -eq 3 }
$labelElement = $newElement.Invoke(@('sample', $labelId, [Type]::Missing))
$label = $labelType.GetConstructors([Reflection.BindingFlags]'Public,NonPublic,Instance')[0].Invoke([object[]]@($labelElement))
$labelType.GetProperty('GlobalBranchRules', $instanceFlags).SetValue($label, $labelSettings)
$setLabel = $labelType.GetMethod('Update', $instanceFlags)
$labelSize = [Windows.Size]::new([double]::PositiveInfinity, 22)
$message = 'Build_1 & <test> ' * 10
$customSettings = Invoke-ConfigurationMethod $catalog 'CreateDefaultSettings' 'custom-label'
$customSettings.Text = $message
$customElement = $elementConstructor.Invoke([object[]]@('sample-custom', 'custom-label', $overflowMode, $customSettings))
$customLabel = [Activator]::CreateInstance($labelType, [object[]]@($customElement))
Invoke-ConfigurationInstanceMethod $customLabel 'ShowCustomText' @($customSettings.Text)
$customLabel.Measure($labelSize)
$customEntry = $labelType.GetProperty('OverflowItem', $instanceFlags).GetValue($customLabel)
if ($customLabel.Content -isnot [Windows.Controls.TextBlock] -or $customLabel.Content.Text -cne $message -or
    $customLabel.Content.ToolTip -cne $message -or $customLabel.Content.TextTrimming -ne 'CharacterEllipsis' -or
    $customLabel.DesiredSize.Width -le 232 -or ![double]::IsPositiveInfinity($customLabel.Content.MaxWidth) -or
    $customEntry.PrimaryName -cne $message -or !$customEntry.SearchText.Contains($message) -or $customEntry.Command) {
    throw 'Custom labels must preserve the full message in the tooltip and searchable overflow without adding an action.'
}
$naturalWidth = $customLabel.DesiredSize.Width
$labelDoc = (Invoke-ConfigurationMethod $serializerType 'SerializePortable' $portable) | ConvertFrom-Json
$labelDoc.profiles[0].layouts.bottom[0].elements = @(
    @{instanceId='sample-custom'; elementId='custom-label'; overflowBehavior='Automatic'; settings=@{text=$message; expandVariables=$false}}
    @{instanceId='sample-terminal'; elementId='open-terminal'; overflowBehavior='KeepVisible'; settings=@{}}
)
$labelSettingsForRow = Invoke-ConfigurationMethod $serializerType 'DeserializePortable' ($labelDoc | ConvertTo-Json -Depth 50)
$labelLayout = $layoutType.GetConstructors($instanceFlags)[0].Invoke([object[]]@($labelSettingsForRow.Profiles[0].Layouts.Bottom[0], $machine.PSObject.BaseObject))
$labelFactory = [Management.Automation.LanguagePrimitives]::ConvertTo({
    param($item)
    if ($item.Element.ElementId -eq 'custom-label') { return $customLabel }
    $action = [Windows.Controls.Border]::new()
    $action.Width = 32
    return $action
}, $factoryType)
$labelMore = [Windows.Controls.Button]::new()
$labelMore.Width = 24
$labelRow = $panelConstructor.Invoke([object[]]@($labelLayout.PSObject.BaseObject, $labelFactory.PSObject.BaseObject, $labelMore))
$wideLabelRow = $naturalWidth + 40
foreach ($available in $wideLabelRow, 420, 190, 110, 420, $wideLabelRow) {
    $labelRow.Measure([Windows.Size]::new($available, 22))
    $labelRow.Arrange([Windows.Rect]::new(0, 0, $available, 22))
    $labelRow.UpdateLayout()
    if ($available -eq 110) {
        if ($labelMore.Visibility -ne 'Visible' -or $customLabel.Visibility -ne 'Hidden') {
            throw 'The long label should enter More before the pinned action.'
        }
    } else {
        $expectedWidth = [Math]::Min($naturalWidth, $available - 32)
        $actionX = $labelRow.Children[1].TranslatePoint([Windows.Point]::new(0, 0), $labelRow).X
        if ($customLabel.Visibility -ne 'Visible' -or $labelMore.Visibility -ne 'Hidden' -or
            [Math]::Abs($customLabel.ActualWidth - $expectedWidth) -gt 0.1 -or
            [Math]::Abs($customLabel.Content.ActualWidth + 12 - $expectedWidth) -gt 0.1 -or
            [Math]::Abs($actionX - $expectedWidth) -gt 0.1 -or $customLabel.Content.ToolTip -cne $message) {
            throw "The label must grow and shrink with its row. Available $available, actual $($customLabel.ActualWidth), natural $naturalWidth."
        }
    }
}
$customSettings.ExpandVariables = $true
$env:EDITORBAR_TEST_LABEL = 'Local'
$customSettings.Text = '%EDITORBAR_TEST_LABEL% $(SolutionName): $(GitRepository)/$(FileName) @ $(GitBranch)'
$rendered = Invoke-ConfigurationInstanceMethod $customSettings 'Render' @('Sample.cs', 'Demo', 'Repo', 'topic')
Invoke-ConfigurationInstanceMethod $customLabel 'ShowCustomText' @($rendered)
$renderedEntry = $labelType.GetProperty('OverflowItem', $instanceFlags).GetValue($customLabel)
if ($customLabel.Content.Text -cne 'Local Demo: Repo/Sample.cs @ topic' -or $customLabel.Content.ToolTip -cne $rendered -or
    $renderedEntry.PrimaryName -cne $rendered -or !$renderedEntry.SearchText.Contains($rendered)) {
    throw 'A custom label update must refresh both the visible and overflow text.'
}
Invoke-ConfigurationInstanceMethod $customLabel 'ShowCustomText' @('')
if ($customLabel.Content -or $labelType.GetProperty('OverflowItem', $instanceFlags).GetValue($customLabel)) {
    throw 'Empty expansions must clear the label and overflow item.'
}
if (Invoke-ConfigurationMethod $catalog 'Find' 'agent-status') { throw 'Agent status must be unavailable.' }
$chatType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Helpers.WorktreeChat', $true)
$chatCtor = $chatType.GetConstructors()[0]
$chats = [Array]::CreateInstance($chatType, 2)
$agents = $chatCtor.GetParameters()[0].ParameterType
$chats[0] = $chatCtor.Invoke(@([Enum]::Parse($agents, 'Codex'), [Guid]::NewGuid(), [DateTimeOffset]::Now, 'Recent chat'))
$chats[1] = $chatCtor.Invoke(@([Enum]::Parse($agents, 'Copilot'), [Guid]::NewGuid(), [DateTimeOffset]::Now.AddHours(-2), 'Earlier chat'))
$chatState = $chatType.GetProperty('State', $instanceFlags)
$chatState.SetValue($chats[0], [Enum]::Parse($chatState.PropertyType, 'Waiting'))
$agentSettings = Invoke-ConfigurationMethod $catalog 'CreateDefaultSettings' 'agent-status'
$agentElement = $elementConstructor.Invoke([object[]]@('sample-agent', 'agent-status', $overflowMode, $agentSettings))
$agentLabel = $labelType.GetConstructors([Reflection.BindingFlags]'Public,NonPublic,Instance')[0].Invoke([object[]]@($agentElement))
$setAgent = $labelType.GetMethod('UpdateAgent', $instanceFlags)
$agentCommand = [TestGitCommand]::new()
$null = $setAgent.Invoke($agentLabel, [object[]]@($chats[0], $agentCommand))
$agentLabel.Measure($labelSize)
$agentLabel.Arrange([Windows.Rect]::new(0, 0, $agentLabel.DesiredSize.Width, 22))
$agentLabel.UpdateLayout()
$agentEntry = $labelType.GetProperty('OverflowItem', $instanceFlags).GetValue($agentLabel)
if ($agentLabel.DesiredSize.Width -le 40 -or $agentLabel.Content.ContentTemplate -ne $app.FindResource('AgentLabel') -or
    $agentLabel.Content.Content -ne $chats[0] -or $agentLabel.Content.Command -ne $agentCommand -or
    $agentEntry.Command -ne $agentCommand -or $agentEntry.PrimaryName -ne 'Codex' -or
    $agentEntry.SecondaryName -ne 'Waiting for input' -or !$agentLabel.Content.ToolTip.Contains('Recent chat')) {
    throw 'The bar and overflow must display and open the same associated agent chat.'
}
$onClick = [Windows.Controls.Button].GetMethod('OnClick', $instanceFlags)
$onClick.Invoke($agentLabel.Content, @())
$agentEntry.Command.Execute($null)
if ($agentCommand.Calls -ne 2) { throw 'Both buttons should invoke the displayed chat command.' }
$iconSettings = [Activator]::CreateInstance($agentSettings.GetType(), [object[]]@($false))
$iconElement = $elementConstructor.Invoke([object[]]@('compact-agent', 'agent-status', $overflowMode, $iconSettings))
$iconLabel = $labelType.GetConstructors([Reflection.BindingFlags]'Public,NonPublic,Instance')[0].Invoke([object[]]@($iconElement))
$null = $setAgent.Invoke($iconLabel, [object[]]@($chats[0], $agentCommand))
$iconLabel.Measure($labelSize)
$iconLabel.Arrange([Windows.Rect]::new(0, 0, $iconLabel.DesiredSize.Width, 22))
$iconLabel.UpdateLayout()
$iconEntry = $labelType.GetProperty('OverflowItem', $instanceFlags).GetValue($iconLabel)
if ($iconLabel.Content.ContentTemplate -ne $app.FindResource('AgentIconOnly') -or
    $iconLabel.Content.ToolTip -ne $chats[0].Tooltip -or
    [Windows.Automation.AutomationProperties]::GetName($iconLabel.Content) -ne $chats[0].Label -or
    $iconEntry.Command -ne $agentCommand -or $iconEntry.SecondaryName -ne 'Waiting for input') {
    throw 'Icon-only mode must preserve chat activity in the tooltip, accessible name and overflow.'
}
$onClick.Invoke($iconLabel.Content, @())
if ($agentCommand.Calls -ne 3) { throw 'The agent icon should open the associated chat.' }
$activityColors = @{ Working = '#FF3999E4'; Waiting = '#FFE3A328'; Finished = '#FF36A66A'; Failed = '#FFD64F49' }
foreach ($state in 'Working', 'Waiting', 'Finished', 'Failed') {
    $chat = $chatType.GetMethod('Snapshot', $instanceFlags).Invoke($chats[0], @())
    $chatState.SetValue($chat, [Enum]::Parse($chatState.PropertyType, $state))
    $null = $setAgent.Invoke($iconLabel, [object[]]@($chat, $agentCommand))
    $iconLabel.Measure($labelSize)
    $iconLabel.Arrange([Windows.Rect]::new(0, 0, $iconLabel.DesiredSize.Width, 22))
    $iconLabel.UpdateLayout()
    $frame = [Windows.Media.VisualTreeHelper]::GetChild($iconLabel.Content, 0)
    $panel = [Windows.Media.VisualTreeHelper]::GetChild($frame.Child, 0)
    $icon = $panel.Children[0]
    $dot = $panel.Children[1]
    $center = $dot.TranslatePoint([Windows.Point]::new($dot.ActualWidth / 2, $dot.ActualHeight / 2), $icon)
    $corner = $dot.TranslatePoint([Windows.Point]::new($dot.ActualWidth, $dot.ActualHeight), $iconLabel)
    if ($iconLabel.DesiredSize.Width -gt 32 -or $panel.Children.Count -ne 2 -or
        $icon.GetType().Name -ne 'AgentIcon' -or $dot -isnot [Windows.Shapes.Ellipse] -or
        $center.X -le $icon.ActualWidth / 2 -or $center.X -gt $icon.ActualWidth -or
        $center.Y -le $icon.ActualHeight / 2 -or $center.Y -gt $icon.ActualHeight -or
        $corner.X -gt $iconLabel.ActualWidth -or $corner.Y -gt $iconLabel.ActualHeight -or
        $dot.ActualWidth -lt 7 -or $dot.DataContext -ne $chat.StatusText -or
        (![Windows.SystemParameters]::HighContrast -and $dot.Fill.Color.ToString() -ne $activityColors[$state])) {
        throw "The $state dot must overlap the bottom right of the compact agent icon without clipping."
    }
}
$null = $setAgent.Invoke($agentLabel, [object[]]@($chats[1], [TestGitCommand]::new()))
if ($agentLabel.Content.Content -ne $chats[1] -or $agentLabel.Content.Command -eq $agentCommand) {
    throw 'Changing chats must replace the click target.'
}
$null = $setAgent.Invoke($agentLabel, [object[]]@($null, $null))
$agentLabel.Measure($labelSize)
if ($agentLabel.DesiredSize.Width -ne 0 -or $labelType.GetProperty('OverflowItem', $instanceFlags).GetValue($agentLabel)) {
    throw 'An unmatched worktree should leave no agent button or overflow item.'
}
$longBranch = 'feature/' + ('abc_' * 30)
$menuCommand = [Windows.Input.ApplicationCommands]::Open
$marksCommand = [Windows.Input.ApplicationCommands]::Properties
$labelType.GetProperty('EditMarksCommand', $instanceFlags).SetValue($label, $marksCommand)
$setLabel.Invoke($label, [object[]]@($longBranch, 'C:\src\example', $menuCommand))
$label.Measure($labelSize)
$entry = $labelType.GetProperty('OverflowItem', $instanceFlags).GetValue($label)
if ($label.Content.Command -ne $menuCommand -or $entry.Command -ne $menuCommand -or
    $entry.ContextCommand -ne $marksCommand -or !$label.Content.ToolTip.Contains('Git menu')) {
    throw 'The branch label and overflow item must expose the Git menu and branch rules.'
}
if ($label.DesiredSize.Width -le 0 -or $label.DesiredSize.Width -gt 300 -or !$entry.SearchText.Contains($longBranch) -or
    !$label.Content.ToolTip.Contains($longBranch) -or $label.Content.Content.Children.Text -notcontains $rule.Icon) {
    throw 'The branch label must trim visually while retaining the complete branch in its tooltip and overflow.'
}
$marksType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Configuration.Persistence.SolutionBranchMarks', $true)
$solutionPath = [IO.Path]::Combine($smokeDirectory, 'Example.slnx')
$local = $marksType.GetMethod('Load', $staticFlags).Invoke($null, @($solutionPath, $gitMetadata))
$forSolution = $styleEditorType.GetMethod('ForSolution', $staticFlags)
$localEditor = $forSolution.Invoke($null, @($local, 'Example.slnx', $gitRoot, $longBranch, $labelSettings))
$localEditor.Measure([Windows.Size]::new(670, 460))
$localEditor.Arrange([Windows.Rect]::new(0, 0, 670, 460))
$localEditor.UpdateLayout()
if ($localEditor.FindName('Pattern').Text -cne $longBranch -or !$localEditor.FindName('DefaultSymbol').IsChecked -or
    !$localEditor.FindName('Rules').SelectedItem.IsSuggested -or
    $localEditor.FindName('ColorScope').Text -cne 'Global rule' -or $localEditor.FindName('ColorPattern').Text -cne 'feature/*' -or
    $styleEditorType.GetProperty('Settings', $instanceFlags).GetValue($localEditor).Rules.Length -ne 0 -or [IO.Directory]::Exists($smokeDirectory)) {
    throw 'Opening the editor must suggest a solution rule without changing or hiding the matching global rule.'
}
$localEditor.FindName('Pattern').Text = 'feature/*'
$localEditor.FindName('Rules').SelectedItem.Accent = [Windows.Media.Colors]::Green
if ($localEditor.FindName('Rules').SelectedItem.IsSuggested -or !$localEditor.FindName('Save').IsEnabled -or
    $localEditor.FindName('Preview').Content.Children.Text -notcontains $longBranch) {
    throw 'Editing a suggestion should create a solution rule and preview the matching current branch.'
}
$localEditor.FindName('Add').RaiseEvent([Windows.RoutedEventArgs]::new($click))
$localEditor.UpdateLayout()
$localEditor.FindName('Pattern').Text = 'feature/*'
if ($localEditor.FindName('Save').IsEnabled) { throw 'Duplicate solution rules should be rejected.' }
$localEditor.FindName('Pattern').Text = 'regex:('
if ($localEditor.FindName('Save').IsEnabled -or !$localEditor.FindName('Message').Text) {
    throw 'Invalid regular expressions should prevent saving with a visible error.'
}
$localEditor.FindName('Pattern').Text = 'regex:^feature/.*-cmdpal-'
Select-LabelIcon $localEditor 'Custom emoji'
$localEditor.FindName('CustomEmoji').Text = '!'
if ($localEditor.FindName('Preview').Content.Children.Text -notcontains '!') {
    throw 'An unmatched regular expression must preview its own rule.'
}
$localEditor.FindName('DefaultSymbol').IsChecked = $true
if (!$localEditor.FindName('Save').IsEnabled -or $localEditor.FindName('Up').Visibility -ne 'Visible') {
    throw 'Valid regular expressions should be accepted and the priority buttons available.'
}
$localEditor.FindName('Up').RaiseEvent([Windows.RoutedEventArgs]::new($click))
$localEditor.UpdateLayout()
$localSettings = $styleEditorType.GetProperty('Settings', $instanceFlags).GetValue($localEditor)
$localRule = $localSettings.Rules[1]
$globalEditor = $forSolution.Invoke($null, @($local, 'Example.slnx', $gitRoot, $longBranch, $labelSettings))
$globalEditor.Measure([Windows.Size]::new(670, 460))
$globalEditor.Arrange([Windows.Rect]::new(0, 0, 670, 460))
$globalEditor.UpdateLayout()
$globalEditor.FindName('AddGlobal').RaiseEvent([Windows.RoutedEventArgs]::new($click))
$globalEditor.UpdateLayout()
if ($globalEditor.FindName('Save').IsEnabled) { throw 'A new global rule must start with an empty pattern.' }
$globalEditor.FindName('Pattern').Text = 'release/*'
Select-LabelIcon $globalEditor 'Star'
$globalRules = $styleEditorType.GetProperty('GlobalRules', $instanceFlags).GetValue($globalEditor).Rules
if (!$globalEditor.FindName('Save').IsEnabled -or $globalEditor.FindName('Rules').Items.Count -ne 2 -or
    $globalRules.Length -ne 2 -or $globalRules[0].Pattern -cne 'feature/*' -or $globalRules[1].Pattern -cne 'release/*' -or
    $globalRules[1].Icon -cne [string][char]0x2605 -or
    $globalEditor.FindName('IconScope').Text -cne 'Global rule' -or
    $styleEditorType.GetProperty('Settings', $instanceFlags).GetValue($globalEditor).Rules.Length -ne 0) {
    throw 'Adding a global rule must drop the untouched suggestion without creating a solution rule.'
}
try {
    $marksType.GetMethod('Save', $instanceFlags).Invoke($local, @($localSettings))
    $savedMarks = $marksType.GetMethod('Load', $staticFlags).Invoke($null, @($solutionPath, $gitMetadata))
    $again = $forSolution.Invoke($null, @($savedMarks, 'Example.slnx', $gitRoot, 'feature/12-cmdpal-test', $labelSettings))
    $rulesList = $again.FindName('Rules')
    if ($rulesList.Items.Count -ne 3 -or $rulesList.SelectedItem.Pattern -cne 'regex:^feature/.*-cmdpal-') {
        throw 'Reopening rules must select the first matching pattern without adding an exact override.'
    }
    $again.Measure([Windows.Size]::new(670, 530))
    $again.Arrange([Windows.Rect]::new(0, 0, 670, 530))
    $again.UpdateLayout()
    $groups = $rulesList.Items.Groups.Name.Title -join ','
    if ($groups -cne 'Solution rules,Global rules' -or $again.FindName('PreviewSources').Visibility -ne 'Visible' -or
        $again.FindName('ColorScope').Text -cne 'Solution rule' -or $again.FindName('ColorPattern').Text -cne 'feature/*' -or
        $again.FindName('IconScope').Text -cne 'Global rule' -or $again.FindName('IconPattern').Text -cne 'feature/*') {
        throw 'The preview must identify each rule and its scope, even when both patterns are identical.'
    }
    if ($again.FindName('AddCurrent').Visibility -ne 'Visible') { throw 'Offer an explicit override for the current branch.' }
    $again.FindName('AddCurrent').RaiseEvent([Windows.RoutedEventArgs]::new($click))
    $again.UpdateLayout()
    Select-LabelIcon $again 'Custom emoji'
    $again.FindName('CustomEmoji').Text = '+'
    $again.UpdateLayout()
    $override = $styleEditorType.GetProperty('Settings', $instanceFlags).GetValue($again).Rules[2]
    $preview = $again.FindName('Preview').Content
    foreach ($width in 750, 558, 750) {
        $again.Measure([Windows.Size]::new($width, 508))
        $again.Arrange([Windows.Rect]::new(0, 0, $width, 508))
        $again.UpdateLayout()
        $add = $again.FindName('Add')
        $addGlobal = $again.FindName('AddGlobal')
        $details = $again.FindName('DetailsScroll')
        $origin = [Windows.Point]::new(0, 0)
        $rightEdge = $details.TranslatePoint($origin, $again).X + $details.ActualWidth
        if ($rightEdge -gt $again.ActualWidth - $again.Content.Margin.Right + 1 -or
            $add.TranslatePoint($origin, $again).Y -ne $addGlobal.TranslatePoint($origin, $again).Y -or
            [Math]::Abs($add.ActualWidth - $addGlobal.ActualWidth) -gt 1 -or $details.ScrollableWidth -gt 0 -or
            $again.FindName('Symbols').ActualWidth -lt 160 -or $again.FindName('IconPattern').ActualWidth -le 0) {
            throw "Rule actions, icon choices and preview sources must fit at width $width."
        }
    }
    if ($override.Pattern -cne 'feature/12-cmdpal-test' -or !$override.Accent.IsEmpty -or $override.Icon -cne '+' -or
        $again.FindName('AddCurrent').Visibility -ne 'Collapsed' -or $preview.Children.Text -notcontains '+' -or
        (![Windows.SystemParameters]::HighContrast -and $preview.Children[0].Background.Color -ne [Windows.Media.Colors]::Green)) {
        throw 'Preview inherited color with a branch-specific emoji without copying the color into the override.'
    }
}
finally {
    if ([IO.Path]::GetDirectoryName($resolvedSmokeDirectory) -cne $smokeParent -or [IO.Path]::GetFileName($resolvedSmokeDirectory) -cne $smokeId) {
        throw 'Refusing cleanup outside the exact temporary smoke directory.'
    }
    if ([IO.Directory]::Exists($resolvedSmokeDirectory)) { Remove-Item -LiteralPath $resolvedSmokeDirectory -Recurse -Force }
}
$markProperty = $labelType.GetProperty('LocalMark', $instanceFlags)
$markProperty.SetValue($label, $localRule)
$setLabel.Invoke($label, [object[]]@($longBranch, 'C:\src\example', $null))
if ($label.Content.Content.Children.Text -notcontains $rule.Icon) { throw 'A solution rule without an icon should inherit the global icon.' }
$markProperty.SetValue($label, $null)
$setLabel.Invoke($label, [object[]]@($longBranch, 'C:\src\example', $null))
if ($label.Content.Content.Children.Text -notcontains $rule.Icon) { throw 'Removing a solution rule must restore the global rule.' }
$setLabel.Invoke($label, [object[]]@($null, $null, $null))
$label.Measure($labelSize)
if ($label.DesiredSize.Width -ne 0 -or $null -ne $labelType.GetProperty('OverflowItem', $instanceFlags).GetValue($label)) {
    throw 'A file outside Git must not reserve space for a branch label.'
}

# Exercise WPF's read-only input states without moving the desktop pointer.
$hoverKey = [Windows.UIElement].GetField('IsMouseOverPropertyKey', $staticFlags).GetValue($null)
$pressKey = [Windows.Controls.Primitives.ButtonBase].GetField('IsPressedPropertyKey', $staticFlags).GetValue($null)
$createButton = $configurationAssembly.GetType('JPSoftworks.EditorBar.Controls.EditorBarControl').GetMethod('CreateButton', $staticFlags)
$settingsIcon = [Microsoft.VisualStudio.Imaging.KnownMonikers]::Settings
$settingsButton = $createButton.Invoke($null, [object[]]@('Settings', $settingsIcon.PSObject.BaseObject, $null))
$settingsButton.Measure([Windows.Size]::new(32, 26))
$frame = [Windows.Media.VisualTreeHelper]::GetChild($settingsButton, 0)
$settingsButton.SetValue($hoverKey, $true)
foreach ($dark in $true, $false) {
    $hover = if ($dark) { [Windows.Media.Brushes]::DimGray } else { [Windows.Media.Brushes]::LightGray }
    $pressed = if ($dark) { [Windows.Media.Brushes]::DarkSlateGray } else { [Windows.Media.Brushes]::LightBlue }
    $settingsButton.Resources[$environmentColors::CommandBarMouseOverBackgroundGradientBrushKey] = $hover
    $settingsButton.Resources[$environmentColors::CommandBarMouseOverBackgroundBeginColorKey] = $hover.Color
    $settingsButton.Resources[$environmentColors::CommandBarMouseDownBackgroundGradientBrushKey] = $pressed
    $settingsButton.Resources[$environmentColors::CommandBarMouseDownBackgroundBeginColorKey] = $pressed.Color
    if ($frame.Background -ne $hover -or [Microsoft.VisualStudio.PlatformUI.ImageThemingUtilities]::GetImageBackgroundColor($settingsButton.Content) -ne $hover.Color) {
        throw 'Editor Bar hover and icon colors must follow the Visual Studio command bar.'
    }

    $settingsButton.SetValue($pressKey, $true)
    if ($frame.Background -ne $pressed -or [Microsoft.VisualStudio.PlatformUI.ImageThemingUtilities]::GetImageBackgroundColor($settingsButton.Content) -ne $pressed.Color) {
        throw 'The pressed command bar colors must override hover.'
    }

    $settingsButton.SetValue($pressKey, $false)
}
$settingsButton.SetValue($hoverKey, $false)
if ($frame.Background.Color.A -ne 0) { throw 'The toolbar must return to a transparent background after hover.' }

$location = [Collections.ObjectModel.ObservableCollection[object]]::new()
$structure = [Collections.ObjectModel.ObservableCollection[object]]::new()
$crumbFactory = [Management.Automation.LanguagePrimitives]::ConvertTo({
    param($item)
    if ($item.Element.ElementId -eq 'location-breadcrumbs') {
        if ($item.Continuation.ElementId -ne 'structure-breadcrumbs') { throw 'Expected a combined breadcrumb item.' }
        $section = [JPSoftworks.EditorBar.Controls.EditorBarBreadcrumbs]::new()
        $section.Background = [Windows.Media.Brushes]::White
        $sources = [Windows.Data.CompositeCollection]::new()
        foreach ($source in $location, $structure) {
            $container = [Windows.Data.CollectionContainer]::new()
            $container.Collection = $source
            [void]$sources.Add($container)
        }
        $section.FindName('BreadcrumbsItemsControl').ItemsSource = $sources
        return $section
    }

    return [Windows.Controls.Border]::new()
}, $factoryType)
$more = [Windows.Controls.Button]::new()
$more.Width = 24
$row = $panelConstructor.Invoke([object[]]@($layout.PSObject.BaseObject, $crumbFactory.PSObject.BaseObject, $more.PSObject.BaseObject))
$row.Background = [Windows.Media.Brushes]::White
$row.SnapsToDevicePixels = $true
$row.UseLayoutRounding = $true
$trail = $row.Children[0].FindName('BreadcrumbsItemsControl')
$ellipsis = $row.Children[0].FindName('EllipsisButton')
$moreIcon = [Microsoft.VisualStudio.Imaging.KnownMonikers]::Ellipsis
if ($ellipsis.Content -isnot [Microsoft.VisualStudio.Imaging.CrispImage] -or
    $ellipsis.Content.Moniker.Guid -ne $moreIcon.Guid -or $ellipsis.Content.Moniker.Id -ne $moreIcon.Id) {
    throw 'The breadcrumb overflow button must use the same Visual Studio ellipsis icon as More.'
}
$file = [JPSoftworks.EditorBar.ViewModels.BreadcrumbModel]::new('Sample.cs', [Windows.Media.Brushes]::Teal, [Windows.Media.Brushes]::White)
$symbol = [JPSoftworks.EditorBar.ViewModels.BreadcrumbModel]::new('Sample', [Windows.Media.Brushes]::Navy, [Windows.Media.Brushes]::White)

function Get-BreadcrumbRowPixels([int]$width = 400) {
    $row.Measure([Windows.Size]::new($width, 26))
    $row.Arrange([Windows.Rect]::new(0, 0, $width, 26))
    $row.UpdateLayout()
    $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new($width, 26, 96, 96, [Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($row)
    $pixels = [byte[]]::new($width * 26 * 4)
    $bitmap.CopyPixels($pixels, $width * 4, 0)
    return [Convert]::ToBase64String($pixels)
}

$location.Add($file)
$location.Add($symbol)
$continuous = Get-BreadcrumbRowPixels
[void]$location.Remove($symbol)
$structure.Add($symbol)
if ((Get-BreadcrumbRowPixels) -cne $continuous -or $trail.Items.Count -ne 2) {
    throw 'Adjacent location and structure sections must look like one breadcrumb trail.'
}
$filePresenter = $trail.ItemContainerGenerator.ContainerFromIndex(0)
$symbolPresenter = $trail.ItemContainerGenerator.ContainerFromIndex(1)
[void](Get-BreadcrumbRowPixels ([Math]::Ceiling($symbolPresenter.DesiredSize.Width + $ellipsis.Width)))
if ($filePresenter.Visibility -ne 'Hidden' -or $symbolPresenter.Visibility -ne 'Visible' -or
    $ellipsis.Visibility -ne 'Visible' -or $more.Visibility -ne 'Hidden') {
    throw 'The current symbol must stay on the bar when the file fits only behind the ellipsis.'
}
if ((Get-BreadcrumbRowPixels) -cne $continuous) { throw 'The breadcrumb join was not restored after overflow.' }
$location.Clear()
[void](Get-BreadcrumbRowPixels)
if ($trail.Items.Count -ne 1 -or $trail.Items[0] -ne $symbol -or $ellipsis.Visibility -ne 'Hidden') {
    throw 'An empty location must leave a standalone symbol.'
}

# Use the measured chevrons so the cutoffs follow the current font and DPI.
$structure.Clear()
$rootCrumb = [JPSoftworks.EditorBar.ViewModels.BreadcrumbModel]::new('Solution', [Windows.Media.Brushes]::Teal, [Windows.Media.Brushes]::White)
$folderCrumb = [JPSoftworks.EditorBar.ViewModels.BreadcrumbModel]::new('LongFolderName', [Windows.Media.Brushes]::Navy, [Windows.Media.Brushes]::White)
foreach ($crumb in $rootCrumb, $folderCrumb, $file) { $location.Add($crumb) }
$expanded = Get-BreadcrumbRowPixels 700
$overlays = @($row.Children | Where-Object { $_ -is [Windows.Controls.Primitives.ScrollBar] })
if ($overlays.Count -ne 1 -or $overlays[0].Visibility -ne 'Hidden') {
    throw 'Adjacent breadcrumb sections must share one overlay that hides when everything fits.'
}
$overlay = $overlays[0]
$first = $trail.ItemContainerGenerator.ContainerFromIndex(0)
$middle = $trail.ItemContainerGenerator.ContainerFromIndex(1)
$last = $trail.ItemContainerGenerator.ContainerFromIndex(2)
$minimum = $last.DesiredSize.Width + $ellipsis.Width
[void](Get-BreadcrumbRowPixels ([Math]::Ceiling($first.DesiredSize.Width + $minimum)))
if ($ellipsis.Visibility -ne 'Visible' -or $first.Visibility -ne 'Visible' -or $middle.Visibility -ne 'Hidden' -or
    $last.Visibility -ne 'Visible' -or $more.Visibility -ne 'Hidden' -or
    [Windows.Controls.Canvas]::GetLeft($ellipsis) -ne $first.DesiredSize.Width) {
    throw 'The middle ellipsis must keep the root and file on the bar.'
}
$rootChevron = [Windows.Media.VisualTreeHelper]::GetChild($first, 0)
$rootButton = $rootChevron.Template.FindName('PART_Button', $rootChevron)
$join = $ellipsis.Template.FindName('LeadingEdge', $ellipsis)
if ($ellipsis.Template -ne $rootButton.Template -or $join.Visibility -ne 'Visible' -or
    $rootButton.Template.FindName('LeadingEdge', $rootButton).Visibility -ne 'Collapsed') {
    throw 'The inline ellipsis must share the breadcrumb shape and join the preceding tip.'
}
$body = $ellipsis.Template.FindName('PART_CenterRectangle', $ellipsis)
$idleFill = $body.Fill
$ellipsis.SetValue($hoverKey, $true)
$row.UpdateLayout()
if ($body.Fill -eq $idleFill -or $ellipsis.Template.FindName('PART_StartTriangle', $ellipsis).Fill -ne $body.Fill -or
    $ellipsis.Template.FindName('PART_EndTriangle', $ellipsis).Fill -ne $body.Fill) {
    throw 'Hover must highlight the whole overflow chevron.'
}
$ellipsis.SetValue($hoverKey, $false)
[void](Get-BreadcrumbRowPixels ([Math]::Ceiling($minimum)))
if ($join.Visibility -ne 'Collapsed' -or $body.Fill -ne $idleFill) {
    throw 'A leading ellipsis must have a flat left edge and restore its resting color after hover.'
}
if ($ellipsis.Visibility -ne 'Visible' -or [Windows.Controls.Canvas]::GetLeft($ellipsis) -ne 0 -or
    $first.Visibility -ne 'Hidden' -or $middle.Visibility -ne 'Hidden' -or $last.Visibility -ne 'Visible' -or
    $more.Visibility -ne 'Hidden') {
    throw 'The leading ellipsis must keep the file visible.'
}
if ($overlay.Visibility -ne 'Visible' -or $overlay.ActualHeight -ne 8 -or $overlay.Value -ne $overlay.Maximum -or
    $overlay.ViewportSize -ne [Math]::Ceiling($minimum) -or $overlay.Maximum -le 0) {
    throw 'The compact overlay must start at the current file and stay inside the row.'
}
$thumb = $overlay.Template.FindName('PART_Track', $overlay).Thumb
$indicator = $thumb.Template.FindName('Indicator', $thumb)
if ($indicator.ActualHeight -ne 2 -or (![Windows.SystemParameters]::HighContrast -and $indicator.Opacity -gt 0.2)) {
    throw 'The resting scrollbar thumb must stay thin and subtle inside its hit area.'
}
$wheel = $panelType.GetMethod('TryScrollBreadcrumbs', $instanceFlags)
$point = [Windows.Point]::new(4, 12)
$plain = [Windows.Input.ModifierKeys]::None
if ($wheel.Invoke($row, @($point, -120, $plain)) -or
    $wheel.Invoke($row, @($point, 120, [Windows.Input.ModifierKeys]::Control)) -or
    $wheel.Invoke($row, @([Windows.Point]::new($minimum + 1, 12), 120, $plain))) {
    throw 'The row must ignore wheel input past the end, with Ctrl, or outside the breadcrumbs.'
}
if (!$wheel.Invoke($row, @($point, 120, $plain)) -or $overlay.Value -ne ($overlay.Maximum - $overlay.SmallChange)) {
    throw 'A normal wheel notch up must scroll toward the root.'
}
[void](Get-BreadcrumbRowPixels ([Math]::Ceiling($minimum)))
if ($ellipsis.Visibility -ne 'Hidden' -or !$wheel.Invoke($row, @($point, -120, $plain)) -or $overlay.Value -ne $overlay.Maximum) {
    throw 'Wheel down must return the expanded path to the current file.'
}
$overlay.Value = 0
[void](Get-BreadcrumbRowPixels ([Math]::Ceiling($minimum)))
if ($wheel.Invoke($row, @($point, 120, $plain)) -or $ellipsis.Visibility -ne 'Hidden' -or
    $first.Visibility -ne 'Visible' -or $middle.Visibility -ne 'Visible' -or
    $row.Children[0].Clip.Rect.Width -ne $overlay.ViewportSize -or $more.Visibility -ne 'Hidden') {
    throw 'Scrolling to the start must reveal the ancestors inside the same viewport.'
}
$overlay.Value = $overlay.Maximum
[void](Get-BreadcrumbRowPixels ([Math]::Ceiling($minimum)))
if ($ellipsis.Visibility -ne 'Visible' -or $first.Visibility -ne 'Hidden' -or $null -ne $row.Children[0].Clip) {
    throw 'Scrolling back to the file must restore the compact path.'
}
[void](Get-BreadcrumbRowPixels ([Math]::Floor($minimum - 1)))
if ($row.Children[0].Visibility -ne 'Hidden' -or $more.Visibility -ne 'Visible' -or $overlay.Visibility -ne 'Hidden') {
    throw 'A trail that cannot fit its ellipsis and file must go into row overflow.'
}
if ((Get-BreadcrumbRowPixels 700) -cne $expanded -or $ellipsis.Visibility -ne 'Hidden') {
    throw 'The original trail must return intact when space is available.'
}

$structure.Add($symbol)
$member = [JPSoftworks.EditorBar.ViewModels.BreadcrumbModel]::new('_overflow', [Windows.Media.Brushes]::Navy, [Windows.Media.Brushes]::White)
$structure.Add($member)
[void](Get-BreadcrumbRowPixels 700)
$leaf = $trail.ItemContainerGenerator.ContainerFromIndex(4)
$compactWidth = [Math]::Ceiling($first.DesiredSize.Width + $ellipsis.Width + $leaf.DesiredSize.Width)
[void](Get-BreadcrumbRowPixels $compactWidth)
if ($first.Visibility -ne 'Visible' -or $leaf.Visibility -ne 'Visible' -or $ellipsis.Visibility -ne 'Visible' -or
    $trail.ItemContainerGenerator.ContainerFromIndex(2).Visibility -ne 'Hidden' -or
    $trail.ItemContainerGenerator.ContainerFromIndex(3).Visibility -ne 'Hidden' -or $more.Visibility -ne 'Hidden') {
    throw 'A single middle ellipsis must span the file and type while preserving the root and member.'
}
$overlay.Value = 0
[void](Get-BreadcrumbRowPixels $compactWidth)
$structure.Clear()
[void](Get-BreadcrumbRowPixels $compactWidth)
if ($overlay.Value -ne $overlay.Maximum -or $trail.Items.Count -ne 3 -or
    $trail.ItemContainerGenerator.ContainerFromIndex(2).Visibility -ne 'Visible') {
    throw 'Leaving code scope must return the scrolled trail to the file.'
}

$signature = 'EditorBarRowPanel(RowLayout layout, Func<RowItem, FrameworkElement> createElement, Button more)'
$structure.Add([JPSoftworks.EditorBar.ViewModels.BreadcrumbModel]::new($signature, [Windows.Media.Brushes]::Teal, [Windows.Media.Brushes]::White))
$action = $row.Children[2]
$action.Width = 32
$spacer = $row.Children[1]
[void](Get-BreadcrumbRowPixels 360)
$constructor = $trail.ItemContainerGenerator.ContainerFromIndex(3)
$label = [Windows.Media.VisualTreeHelper]::GetChild($constructor, 0).Content.Children[-1]
$memberOffset = $overlay.Value
if ($more.Visibility -ne 'Hidden' -or $constructor.Visibility -ne 'Visible' -or $constructor.ToolTip -ne $signature -or
    $label.TextTrimming -ne 'CharacterEllipsis' -or $memberOffset -le 0 -or $memberOffset -ge $overlay.Maximum) {
    throw 'A long signature must keep its name on the row with the full text available.'
}
if ($overlay.ViewportSize -ne 319 -or $spacer.Visibility -ne 'Visible' -or
    [Windows.Controls.Primitives.LayoutInformation]::GetLayoutSlot($spacer).Width -ne 9) {
    throw 'The scrollable viewport must use all space up to the narrow divider and action.'
}
if (!$wheel.Invoke($row, @($point, -120, $plain)) -or $overlay.Value -le $memberOffset) {
    throw 'Scrolling right from the member name must reveal its parameters.'
}
[void](Get-BreadcrumbRowPixels 360)
if ($ellipsis.Visibility -ne 'Hidden' -or $label.TextTrimming -ne 'None' -or
    $row.Children[0].Clip.Rect.Width -ne 319 -or $action.TranslatePoint([Windows.Point]::new(0, 0), $row).X -ne 328) {
    throw 'The untrimmed signature must pan inside the same viewport without moving the action.'
}
[void](Get-BreadcrumbRowPixels 1800)
if ($overlay.Visibility -ne 'Hidden' -or $spacer.Visibility -ne 'Hidden' -or $null -ne $constructor.ToolTip -or
    $label.TextTrimming -ne 'None' -or $label.Text -ne $signature) {
    throw 'A wide bar must restore the full label and flexible space.'
}
$location.Clear()
[void](Get-BreadcrumbRowPixels 240)
if ($overlay.Value -ne 0 -or $ellipsis.Visibility -ne 'Hidden' -or $more.Visibility -ne 'Hidden' -or
    $trail.ItemContainerGenerator.ContainerFromIndex(0).ToolTip -ne $signature) {
    throw 'A standalone long name must start at its leading edge without a hidden-ancestor button.'
}

# Measure the exact space for the file, type and compact constructor with the current font.
$structure.Clear()
$location.Add($file)
$structure.Add($symbol)
$signature = 'EditorBarRowPanel(RowLayout, Func<RowItem, FrameworkElement>, Button)'
$compact = 'EditorBarRowPanel(' + [char]0x2026 + ')'
$structure.Add([JPSoftworks.EditorBar.ViewModels.BreadcrumbModel]::new($compact, [Drawing.Color]::Teal, [Drawing.Color]::White))
[void](Get-BreadcrumbRowPixels 1800)
$methodWidth = [Math]::Ceiling($trail.ActualWidth + $action.Width + 9)
$anchor = [JPSoftworks.EditorBar.Services.StructureProviders.AnchorPoint]::new('Sample.cs')
$icon = [JPSoftworks.EditorBar.Helpers.StackedImageMoniker]::Empty
$functionModel = [JPSoftworks.EditorBar.Services.StructureProviders.FunctionModel]::new($signature, $icon, $anchor)
$functionModel.GetType().GetProperty('CompactDisplayName', $instanceFlags).SetValue($functionModel, $compact, $null)
$methodModel = [JPSoftworks.EditorBar.ViewModels.StructureBreadcrumbViewModel]::new($functionModel, $signature, [Drawing.Color]::Teal, [Drawing.Color]::White)
$structure[1] = $methodModel
[void](Get-BreadcrumbRowPixels $methodWidth)
$methodPresenter = $trail.ItemContainerGenerator.ContainerFromIndex(2)
$methodContent = [Windows.Media.VisualTreeHelper]::GetChild($methodPresenter, 0).Content
$methodLabel = $methodContent.Children[-1]
if ($ellipsis.Visibility -ne 'Hidden' -or $more.Visibility -ne 'Hidden' -or $overlay.Value -ne 0 -or
    $trail.ItemContainerGenerator.ContainerFromIndex(0).Visibility -ne 'Visible' -or
    $trail.ItemContainerGenerator.ContainerFromIndex(1).Visibility -ne 'Visible' -or
    $methodLabel.Text -ne $compact -or $methodPresenter.ToolTip -ne $signature -or $methodModel.Text -ne $signature) {
    throw 'Method parameters must collapse before hiding the file or type, preserving the original signature.'
}
if (!$wheel.Invoke($row, @($point, -120, $plain))) { throw 'The compact signature must allow horizontal scrolling.' }
[void](Get-BreadcrumbRowPixels $methodWidth)
if ($methodLabel.Text -ne $signature -or $null -ne $methodPresenter.ToolTip) {
    throw 'Scrolling must reveal the full parameter list.'
}
$overlay.Value = 0
[void](Get-BreadcrumbRowPixels $methodWidth)
if ($methodLabel.Text -ne $compact) { throw 'Returning to the compact trail must shorten the parameters again.' }
[void](Get-BreadcrumbRowPixels ($methodWidth + 80))
if ($ellipsis.Visibility -ne 'Hidden' -or $methodContent.Children[-2].Visibility -ne 'Visible' -or
    $methodLabel.TextTrimming -ne 'CharacterEllipsis' -or $methodPresenter.ToolTip -ne $signature) {
    throw 'Spare space should reveal more parameters and keep the closing parenthesis.'
}
[void](Get-BreadcrumbRowPixels 1800)
if ($methodLabel.Text -ne $signature -or $null -ne $methodPresenter.ToolTip -or $overlay.Visibility -ne 'Hidden' -or
    $methodContent.Children[-2].Visibility -ne 'Collapsed') {
    throw 'The full signature must return when the row widens.'
}

# Check both the inherited separator and a custom separator on real WPF buttons.
$pathConstructor = [JPSoftworks.EditorBar.Controls.EditorBarBreadcrumbs].GetConstructors($instanceFlags)[0]
foreach ($styleName in 'Underline', 'Text') {
    $pathStyle = [Enum]::Parse($portable.Profiles[0].Appearance.DefaultBreadcrumbStyle.GetType(), $styleName)
    foreach ($separator in @($portable.Profiles[0].Appearance.BreadcrumbSeparator, '::')) {
        $pathControl = $pathConstructor.Invoke([object[]]@($pathStyle, $separator))
        $pathControl.Background = [Windows.Media.Brushes]::White
        $pathControl.Foreground = [Windows.Media.Brushes]::White
        $pathItems = $pathControl.FindName('BreadcrumbsItemsControl')
        $pathItems.ItemsSource = @($file, $symbol)
        $pathControl.Measure([Windows.Size]::new(500, 24))
        $pathControl.Arrange([Windows.Rect]::new(0, 0, 500, 24))
        $pathControl.UpdateLayout()
        foreach ($index in 0, 1) {
            $container = $pathItems.ItemContainerGenerator.ContainerFromIndex($index)
            $crumb = [Windows.Media.VisualTreeHelper]::GetChild($container, 0)
            $button = $crumb.Template.FindName('PART_Button', $crumb)
            $divider = $button.Template.FindName('PathSeparator', $button)
            $line = $button.Template.FindName('HitArea', $button).Child
            if ($divider.Text -cne $separator -or ($divider.Visibility -eq 'Visible') -ne ($index -gt 0)) {
                throw 'Both text paths must join labels with the chosen separator.'
            }
            if ($divider.Foreground.Color -ne [Windows.Media.Colors]::Black -or
                $button.Content.Children[2].Foreground.Color -ne [Windows.Media.Colors]::Black) {
                throw 'Text and separators must contrast with the actual row fill.'
            }
            if ($styleName -eq 'Underline') {
                if ($line.BorderThickness.Bottom -ne 2 -or $line.BorderBrush -ne $container.Content.Background) {
                    throw 'Each underline must use its breadcrumb background color.'
                }
            } elseif ($line.BorderThickness.Bottom -ne 0 -or $null -ne $line.BorderBrush) {
                throw 'Plain text must not have a colored underline.'
            }
        }
    }
}

$chevrons = [JPSoftworks.EditorBar.Controls.EditorBarBreadcrumbs]::new()
$chevrons.Background = [Windows.Media.Brushes]::White
$plainCrumb = [JPSoftworks.EditorBar.ViewModels.BreadcrumbModel]::new('File', [Windows.Media.Brushes]::Transparent, [Windows.Media.Brushes]::White)
$items = $chevrons.FindName('BreadcrumbsItemsControl')
$items.ItemsSource = @($plainCrumb)
$chevrons.Measure([Windows.Size]::new(200, 26))
$chevrons.Arrange([Windows.Rect]::new(0, 0, 200, 26))
$chevrons.UpdateLayout()
$crumb = [Windows.Media.VisualTreeHelper]::GetChild($items.ItemContainerGenerator.ContainerFromIndex(0), 0)
if ($crumb.Content.Children[2].Foreground.Color -ne [Windows.Media.Colors]::Black) {
    throw 'Transparent chevrons must use the row background for contrast.'
}

$tagStyle = [Enum]::Parse($portable.Profiles[0].Appearance.DefaultBreadcrumbStyle.GetType(), 'Tags')
$tagsControl = $pathConstructor.Invoke([object[]]@($tagStyle, '::'))
$tagsControl.Background = [Windows.Media.Brushes]::White
$tagsControl.Foreground = [Windows.Media.Brushes]::White
$tagItems = $tagsControl.FindName('BreadcrumbsItemsControl')
$tagItems.Height = 22
$tagItems.ItemsSource = @($file, $folderCrumb, $plainCrumb)
$tagsControl.Measure([Windows.Size]::new(500, 22))
$tagsControl.Arrange([Windows.Rect]::new(0, 0, 500, 22))
$tagsControl.UpdateLayout()
$tagCrumb = [Windows.Media.VisualTreeHelper]::GetChild($tagItems.ItemContainerGenerator.ContainerFromIndex(0), 0)
$tagButton = $tagCrumb.Template.FindName('PART_Button', $tagCrumb)
$tagBody = $tagButton.Template.FindName('TagBody', $tagButton)
if ($tagBody.Background -ne $file.Background -or $tagBody.CornerRadius.TopLeft -le 0 -or
    $tagBody.Margin.Right -le 0 -or $null -ne $tagButton.Template.FindName('PathSeparator', $tagButton)) {
    throw 'Tags must have separate rounded fills in the breadcrumb colors without path separators.'
}
$lastTag = $tagItems.ItemContainerGenerator.ContainerFromIndex(2)
$tagCrumb = [Windows.Media.VisualTreeHelper]::GetChild($lastTag, 0)
if ($tagCrumb.CustomBackground -ne $tagsControl.Background -or $tagCrumb.Content.Children[2].Foreground.Color -ne [Windows.Media.Colors]::Black) {
    throw 'Transparent tags must use the row background for contrast.'
}
$tagOverflow = $tagsControl.FindName('EllipsisButton')
$tagWidth = [Math]::Ceiling($lastTag.DesiredSize.Width + $tagOverflow.Width)
$tagsControl.Measure([Windows.Size]::new($tagWidth, 22))
$tagsControl.Arrange([Windows.Rect]::new(0, 0, $tagWidth, 22))
$tagsControl.UpdateLayout()
if ($tagOverflow.Visibility -ne 'Visible' -or $tagOverflow.Template -ne $tagButton.Template -or
    $tagOverflow.Foreground.Color -ne [Windows.Media.Colors]::Black -or $lastTag.Visibility -ne 'Visible') {
    throw 'Overflow must keep the last tag visible and use the same rounded ellipsis.'
}

# Both overflow popups use the member list, including mixed commands and breadcrumbs.
if ($row.Children[0].FindName('HiddenPopup') -isnot [JPSoftworks.EditorBar.Controls.MemberListPopup]) {
    throw 'The breadcrumb ellipsis must use the member list popup.'
}
$folder = [JPSoftworks.EditorBar.ViewModels.BreadcrumbModel]::new('Controls', [Drawing.Color]::Teal, [Drawing.Color]::White)
$folder.TreeItemsProvider = { throw 'Opening the overflow menu must not load a folder tree.' }
$actionItem = [JPSoftworks.EditorBar.ViewModels.MemberListItemViewModel]::new()
$actionItem.PrimaryName = 'Open terminal'
$actionItem.SearchText = $actionItem.PrimaryName
$entries = [object[]]@($actionItem, $folder, $file, $symbol, $methodModel, $customEntry)
$listConstructor = [JPSoftworks.EditorBar.Controls.MemberList].GetConstructors($instanceFlags) | Where-Object {
    $_.GetParameters().Length -eq 3
}
$memberList = $listConstructor.Invoke([object[]]@($entries, $null, 'Filter Editor Bar items'))
$listBox = $memberList.FindName('ListBox')
$listBox.SelectedIndex = 1
$memberList.Measure([Windows.Size]::new(280, 360))
$memberList.Arrange([Windows.Rect]::new(0, 0, 280, $memberList.DesiredSize.Height))
$memberList.UpdateLayout()
if ($listBox.Items.Count -ne $entries.Length -or $listBox.Items[0] -ne $actionItem) {
    throw 'More must retain commands and breadcrumbs in layout order.'
}
for ($i = 1; $i -lt $entries.Length; $i++) {
    $item = $listBox.ItemContainerGenerator.ContainerFromIndex($i)
    $border = $item.Template.FindName('ItemBorder', $item)
    $presenter = $border.Child.Children | Where-Object { $_ -is [Windows.Controls.ContentPresenter] }
    if ($entries[$i] -eq $customEntry) {
        if ([Windows.Media.VisualTreeHelper]::GetChild($presenter, 0).ToolTip -cne $customEntry.PrimaryName) {
            throw 'More must show the full custom label in a tooltip.'
        }
        continue
    }

    if ($item.DataContext -ne $entries[$i] -or $item.Background -ne $entries[$i].Background -or
        $item.Foreground -ne $entries[$i].Foreground -or $item.ActualWidth -ne $listBox.ItemContainerGenerator.ContainerFromIndex(0).ActualWidth) {
        throw 'Each breadcrumb must keep its colors and fill the same width as the command rows.'
    }

    $template = $presenter.ContentTemplateSelector.SelectTemplate($entries[$i], $presenter)
    $caption = $template.FindName('MenuLabel', $presenter)
    $indicator = $template.FindName('SubmenuIndicator', $presenter)
    $labelX = $caption.TranslatePoint([Windows.Point]::new(0, 0), $memberList).X
    if ($i -eq 1) { $firstLabelX = $labelX }
    if ($caption.Text -cne $entries[$i].Text -or $caption.TextTrimming -ne 'CharacterEllipsis' -or
        $labelX -ne $firstLabelX -or ($indicator.Visibility -eq 'Visible') -ne $entries[$i].CanHaveChildren) {
        throw 'Breadcrumbs must align, preserve the full label and only show arrows for submenus.'
    }
}
$selected = $listBox.ItemContainerGenerator.ContainerFromIndex(1)
$stripe = $selected.Template.FindName('SelectionIndicator', $selected)
$outline = $selected.Template.FindName('ItemBorder', $selected)
$fill = $selected.Template.FindName('RowFill', $selected)
if ($stripe.Background -ne $folder.Foreground -or $outline.BorderBrush -ne $folder.Foreground -or
    $fill.Opacity -ge 1 -or $fill.Opacity -le 0) {
    throw 'Colored rows must show a contrasting selection stripe and outline over a tinted fill.'
}
$listBox.SelectedIndex = 0
$memberList.UpdateLayout()
if ($stripe.Background -eq $folder.Foreground -or $outline.BorderBrush -eq $folder.Foreground -or $fill.Opacity -ne 1) {
    throw 'Changing selection must restore the original breadcrumb fill.'
}

function Set-MemberFilter($control, [string]$text) {
    $view = $control.FindName('ListBox').ItemsSource
    $resets = [ref]0
    $handler = [Collections.Specialized.NotifyCollectionChangedEventHandler] {
        param($sender, $change)
        if ($change.Action -eq 'Reset') { $resets.Value++ }
    }
    $changed = [Collections.Specialized.INotifyCollectionChanged].GetEvent('CollectionChanged')
    $changed.AddEventHandler($view, $handler)
    try {
        $control.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::Normal, [Action]{
            $control.FindName('FilterTextBox').Text = $text
        })
        $control.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::Loaded, [Action]{})
    } finally {
        $changed.RemoveEventHandler($view, $handler)
    }
    if ($resets.Value -ne 1) {
        throw "Changing the member filter to '$text' reset the view $($resets.Value) times instead of once."
    }
}

Set-MemberFilter $memberList 'Controls'
if ($listBox.Items.Count -ne 1 -or $listBox.Items[0] -ne $folder) {
    throw 'Filtering hidden breadcrumbs must keep the original matching folder.'
}
Set-MemberFilter $memberList 'terminal'
if ($listBox.Items.Count -ne 1 -or $listBox.Items[0] -ne $actionItem) {
    throw 'Filtering More must include editor commands.'
}
Set-MemberFilter $memberList '*missing'
Set-MemberFilter $memberList '   '
if ($listBox.Items.Count -ne $entries.Length -or $memberList.FindName('FilteredPlaceholder').Visibility -ne 'Collapsed') {
    throw 'Replacing a miss with whitespace must remove the filter and the no-matches placeholder.'
}
Set-MemberFilter $memberList 'Build_1'
if ($listBox.Items.Count -ne 1 -or $listBox.Items[0] -ne $customEntry) {
    throw 'Filtering More must find a custom label by its message.'
}
Set-MemberFilter $memberList ''
if ($listBox.Items.Count -ne $entries.Length -or $listBox.SelectedItem -ne $actionItem) {
    throw 'Clearing the overflow filter must restore all rows and select the first item.'
}

$separator = [JPSoftworks.EditorBar.ViewModels.SeparatorListItemViewModel]::new()
$symbols = [JPSoftworks.EditorBar.Controls.MemberList]::new(
    [JPSoftworks.EditorBar.ViewModels.MemberListItemViewModel[]]@($separator, $actionItem, $customEntry))
$symbolList = $symbols.FindName('ListBox')
Set-MemberFilter $symbols 'term*'
if ($symbolList.Items.Count -ne 1 -or $symbolList.SelectedItem -ne $actionItem) {
    throw 'Filtering members must skip separators and select the matching item.'
}
Set-MemberFilter $symbols '*missing'
if ($symbolList.Items.Count -ne 0 -or $symbolList.SelectedIndex -ne -1 -or
    $symbols.FindName('EmptyPlaceholder').Visibility -ne 'Collapsed' -or
    $symbols.FindName('FilteredPlaceholder').Visibility -ne 'Visible') {
    throw 'A filter with no matches must clear selection and show only the no-matches placeholder.'
}
Set-MemberFilter $symbols ''
if ($symbolList.Items.Count -ne 3 -or $symbolList.SelectedItem -ne $actionItem -or
    $symbols.FindName('FilteredPlaceholder').Visibility -ne 'Collapsed' -or
    $symbols.FindName('FilterTextBox').Visibility -ne 'Collapsed') {
    throw 'Clearing the filter must restore the list and select the first non-separator.'
}

# Retype before the deferred focus change from Clear runs.
$symbols.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::Normal, [Action]{
    $inputBox = $symbols.FindName('FilterTextBox')
    $inputBox.Text = 'term'
    $inputBox.Clear()
    $inputBox.Text = '*'
    $symbolList.SelectedItem = $customEntry
})
$symbols.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::Loaded, [Action]{})
if ($symbolList.SelectedItem -ne $customEntry) {
    throw 'Clearing and immediately retyping must preserve the selection in the new results.'
}

$emptyMembers = [JPSoftworks.EditorBar.Controls.MemberList]::new()
Set-MemberFilter $emptyMembers 'missing'
if ($emptyMembers.FindName('EmptyPlaceholder').Visibility -ne 'Visible' -or
    $emptyMembers.FindName('FilteredPlaceholder').Visibility -ne 'Collapsed') {
    throw 'An empty source must keep its empty-list placeholder when filtered.'
}

# Shared models can have different inline icons in a file row and a combined row.
$iconSettings = $portable.Profiles[0].Appearance.BreadcrumbIcons
$iconConstructor = $iconSettings.GetType().GetConstructors()[0]
$iconsProperty = [JPSoftworks.EditorBar.Controls.EditorBarBreadcrumbs].GetProperty('Icons', $instanceFlags)
$fileModel = [JPSoftworks.EditorBar.Services.StructureProviders.FileModel].GetConstructors($instanceFlags)[0].Invoke(@('Store.cs', $icon, $anchor))
$typeModel = [JPSoftworks.EditorBar.Services.StructureProviders.TypeModel]::new('Store', $icon, $anchor, 'Store')
$fileItem = [JPSoftworks.EditorBar.ViewModels.StructureBreadcrumbViewModel]::new($fileModel, 'Store.cs', [Drawing.Color]::Teal, [Drawing.Color]::White)
$typeItem = [JPSoftworks.EditorBar.ViewModels.StructureBreadcrumbViewModel]::new($typeModel, 'Store', [Drawing.Color]::Teal, [Drawing.Color]::White)
$fileItem.ImageMoniker = [JPSoftworks.EditorBar.Helpers.StackedImageMoniker]::new([Microsoft.VisualStudio.Imaging.KnownMonikers]::Document)
$typeItem.ImageMoniker = [JPSoftworks.EditorBar.Helpers.StackedImageMoniker]::new([Microsoft.VisualStudio.Imaging.KnownMonikers]::Class)
$memberItem = [JPSoftworks.EditorBar.ViewModels.StructureBreadcrumbViewModel]::new($functionModel, 'Run', [Drawing.Color]::Teal, [Drawing.Color]::White)
$memberItem.ImageMoniker = [JPSoftworks.EditorBar.Helpers.StackedImageMoniker]::new([Microsoft.VisualStudio.Imaging.KnownMonikers]::Method)
function New-IconTrail([string]$styleName, [string]$modeName) {
    $style = [Enum]::Parse($portable.Profiles[0].Appearance.DefaultBreadcrumbStyle.GetType(), $styleName)
    $mode = [Enum]::Parse($iconSettings.Mode.GetType(), $modeName)
    $settings = $iconConstructor.Invoke([object[]]@($mode, $iconSettings.Custom.PSObject.BaseObject))
    $control = $pathConstructor.Invoke([object[]]@($style, '/'))
    $iconsProperty.SetValue($control, $settings, $null)
    $control.Background = [Windows.Media.Brushes]::White
    $control.FindName('BreadcrumbsItemsControl').Height = 22
    return $control
}
function Assert-TrailIcons($control, [string]$expected) {
    $control.Measure([Windows.Size]::new(1800, 22))
    $control.Arrange([Windows.Rect]::new(0, 0, 1800, 22))
    $control.UpdateLayout()
    $items = $control.FindName('BreadcrumbsItemsControl')
    $visibleIcons = @()
    for ($i = 0; $i -lt $items.Items.Count; $i++) {
        $element = $items.ItemContainerGenerator.ContainerFromIndex($i)
        $display = [Windows.Media.VisualTreeHelper]::GetChild($element, 0).Content.Children[0]
        if ($display.Visibility -eq 'Visible') {
            if ($display.ImageMoniker.IsEmpty) { throw 'A visible breadcrumb icon must have an image.' }
            $visibleIcons += $element.Content.Text
        } else {
            if ($display.DesiredSize.Width -ne 0) { throw 'A hidden breadcrumb icon must not reserve space.' }
        }
    }
    $actual = $visibleIcons -join ','
    if ($actual -cne $expected) { throw "Expected icons $expected, found $actual." }
}
$iconItems = [Collections.ObjectModel.ObservableCollection[object]]::new()
foreach ($item in $rootCrumb, $fileItem, $typeItem, $memberItem) { $iconItems.Add($item) }
foreach ($case in @(
    @('Chevrons', 'StyleDefault', 'Store.cs,Store,Run'),
    @('Tags', 'StyleDefault', 'Store.cs,Store,Run'),
    @('Underline', 'StyleDefault', ''),
    @('Text', 'StyleDefault', ''),
    @('Tags', 'None', ''),
    @('Text', 'All', 'Solution,Store.cs,Store,Run'),
    @('Underline', 'Location', 'Solution,Store.cs'),
    @('Chevrons', 'Custom', 'Store.cs,Store,Run')
)) {
    $iconTrail = New-IconTrail $case[0] $case[1]
    $iconTrail.FindName('BreadcrumbsItemsControl').ItemsSource = $iconItems
    Assert-TrailIcons $iconTrail $case[2]
}
# The file belongs to Location even though it opens a symbol list.
$popupDoc = (Invoke-ConfigurationMethod $serializerType 'SerializePortable' $portable) | ConvertFrom-Json
$popupLocation = $popupDoc.profiles[0].layouts.top[0].elements | Where-Object elementId -eq 'location-breadcrumbs'
$popupLocation.settings.showFilterBoxWhenEmpty = $true
$popupLocation.settings.searchResultViewDefault = 'List'
$popupProfile = (Invoke-ConfigurationMethod $serializerType 'DeserializePortable' ($popupDoc | ConvertTo-Json -Depth 50)).Profiles[0]
$popupRow = $popupProfile.Layouts.Top[0]
$top = [Enum]::Parse($configurationAssembly.GetType('JPSoftworks.EditorBar.Configuration.EditorBarSurface'), 'Top')
$keyCtor = $configurationAssembly.GetType('JPSoftworks.EditorBar.Configuration.LayoutRowKey').GetConstructors()[0]
$popupKey = $keyCtor.Invoke(@($top, $popupRow.Id))
$rowCtor = $configurationAssembly.GetType('JPSoftworks.EditorBar.Configuration.EditorBarRow').GetConstructors()[0]
$popupOwner = $rowCtor.Invoke(@($popupProfile.Id, $popupKey))
$preferencesType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Controls.BreadcrumbPopupPreferences')
$popupPreferences = $preferencesType.GetConstructors($instanceFlags)[0].Invoke(@($popupOwner, $popupRow))
$iconTrail.GetType().GetProperty('Preferences', $instanceFlags).SetValue($iconTrail, $popupPreferences, $null)
$trailItems = $iconTrail.FindName('BreadcrumbsItemsControl')
for ($i = 0; $i -lt $trailItems.Items.Count; $i++) {
    $crumbButton = [Windows.Media.VisualTreeHelper]::GetChild($trailItems.ItemContainerGenerator.ContainerFromIndex($i), 0)
    $preference = Invoke-ConfigurationInstanceMethod $crumbButton 'GetPreferences' @()
    $isLocation = $i -lt 2
    if ($preference.InitialSettings.ShowFilterBoxWhenEmpty -ne $isLocation -or
        $preference.GetType().GetProperty('PreferList', $instanceFlags).GetValue($preference) -ne $isLocation) {
        throw 'A linked trail must resolve the file and code popup preferences separately.'
    }
}
$folderPreferences = Invoke-ConfigurationInstanceMethod $popupPreferences 'For' @($folder)
$treeConstructor = [JPSoftworks.EditorBar.Controls.MemberTree].GetConstructors($instanceFlags)[0]
$folderPopup = $treeConstructor.Invoke(@([JPSoftworks.EditorBar.ViewModels.MemberTreeItemViewModel[]]@(), $folderPreferences))
$codePopup = $listConstructor.Invoke(@($entries, $preference, 'Filter symbols'))
if ($folderPopup.FindName('FilterTextBox').Visibility -ne 'Visible' -or
    !$folderPopup.GetType().GetProperty('IsListResultsViewChecked', $instanceFlags).GetValue($folderPopup) -or
    $codePopup.FindName('FilterTextBox').Visibility -ne 'Collapsed') {
    throw 'The folder tree and code list must apply the independent filter settings.'
}

function Assert-ResultsView($popup, [bool]$list) {
    $popup.Measure([Windows.Size]::new(510, 480))
    $popup.Arrange([Windows.Rect]::new(0, 0, 510, 480))
    $popup.UpdateLayout()
    if (($popup.FindName('ResultsListBox').Visibility -eq 'Visible') -ne $list -or
        ($popup.FindName('TreeView').Visibility -eq 'Visible') -eq $list -or
        $popup.GetType().GetProperty('IsListResultsViewChecked', $instanceFlags).GetValue($popup) -ne $list -or
        !$popup.SelectedItem) {
        throw "The active results, selection and menu checkmark must agree (List = $list)."
    }
}

function Assert-FolderResults {
    $folderItem = [JPSoftworks.EditorBar.ViewModels.MemberTreeItemViewModel]::new()
    $folderItem.PrimaryName = $folderItem.SearchText = 'Views'
    $folderItem.ExpandOnActivate = $true
    $folderItem.ChildrenProvider = { throw 'Children are already loaded.' }
    $fileItem = [JPSoftworks.EditorBar.ViewModels.MemberTreeItemViewModel]::new()
    $fileItem.PrimaryName = $fileItem.SearchText = 'Views.cs'
    $tree = [JPSoftworks.EditorBar.ViewModels.MemberTreeItemViewModel[]]@($folderItem)
    $list = [Collections.Generic.List[JPSoftworks.EditorBar.ViewModels.MemberTreeItemViewModel]]::new()
    $list.Add($fileItem)
    $folderItem.GetType().GetMethod('SetLoadedChildren', $instanceFlags).Invoke($folderItem, (,$list))
    $list.Insert(0, $folderItem)
    $popup = [JPSoftworks.EditorBar.Controls.MemberTree]::new($tree)
    $show = $popup.GetType().GetMethod('ShowResults', $instanceFlags)
    $show.Invoke($popup, @($tree, $list, $false))
    Assert-ResultsView $popup $false
    Invoke-ConfigurationInstanceMethod $popup 'SetPreferredResultsView' @($true)
    Assert-ResultsView $popup $true
    # Opening a folder temporarily shows the tree without changing the saved preference.
    $null = $popup.GetType().GetMethod('ActivateSelectedItemAsync', $instanceFlags).Invoke($popup, $null).GetAwaiter().GetResult()
    Assert-ResultsView $popup $false
    $show.Invoke($popup, @($tree, $list, $false))
    Assert-ResultsView $popup $true
}

function Show-OutlineResults($popup, $items, $root, [string]$text) {
    $searchType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing.OutlineSearch')
    $result = $searchType.GetMethod('Run').Invoke($null, @($root, $text, [Threading.CancellationToken]::None))
    $popup.GetType().GetMethod('ShowResults', $instanceFlags).Invoke($popup, @(
        $items.FilteredTree($result), $items.FilteredList($result), $result.PreferList))
}

function Assert-OutlinePopup {
    $providers = 'JPSoftworks.EditorBar.Services.StructureProviders'
    $parsing = "$providers.Outline.Parsing"
    $parser = $configurationAssembly.GetType("$parsing.OutlineParser", $true)
    $json = [Enum]::Parse($configurationAssembly.GetType("$parsing.OutlineFormat", $true), 'Json')
    $depth = $configurationAssembly.GetType("$parsing.OutlineSearch", $true).GetField('MaxTreeDepth', $staticFlags).GetRawConstantValue()
    $leaf = '{"target":1,"deep":' + ('[' * 80) + '0' + (']' * 80) + '}'
    $text = '{"items":{"A long parent label with short children":' + ('[' * ($depth - 1)) + $leaf + (']' * ($depth - 1)) + '}}'
    $root = $parser.GetMethod('Parse').Invoke($null, @($json, $text, [Threading.CancellationToken]::None))
    $hierarchy = $configurationAssembly.GetType("$providers.StructureHierarchy", $true)
    $branch = [Activator]::CreateInstance($hierarchy, @($root.Children[0], $root, $json, 0, [Func[bool]]{ $true }, [Action[int]]{}))
    $treeItems = $configurationAssembly.GetType('JPSoftworks.EditorBar.ViewModels.StructureTreeItems', $true)
    $items = [Activator]::CreateInstance($treeItems, $branch)
    $popup = [JPSoftworks.EditorBar.Controls.MemberTree]::new($items)
    if ($popup.FindName('SearchNotice').Text -notlike 'Partial outline*') {
        throw 'A nested popup must warn about incomplete results.'
    }

    $tree = $popup.FindName('TreeView')
    $owner = $tree
    for ($i = 1; $i -le $depth; $i++) {
        $popup.Measure([Windows.Size]::new(510, 480))
        $popup.Arrange([Windows.Rect]::new(0, 0, 510, 480))
        $popup.UpdateLayout()
        $row = $owner.ItemContainerGenerator.ContainerFromIndex(0)
        if (!$row.HasItems -or $row.DataContext.AutoExpand) {
            throw "Expected a manually expandable outline row at depth $i."
        }
        if ($row.Template.FindName('SelectionBorder', $row).ActualHeight -lt 28) {
            throw 'The breadcrumb popup must keep its original row padding.'
        }
        if ($i -gt 1) {
            $indent = $row.TranslatePoint([Windows.Point]::new(0, 0), $owner).X
            if ([Math]::Abs($indent - 18) -gt 0.5) {
                throw "Expected an 18 DIP indent at depth $i, got $indent."
            }
        }
        $row.IsExpanded = $true
        $owner = $row
    }

    $header = $popup.FindName('BranchHeader')
    if ($header.Visibility -ne 'Visible' -or $tree.Items[0].PrimaryName -cne 'target') {
        throw 'Expanding at the layout limit must show the next branch.'
    }

    Show-OutlineResults $popup $items $root.Children[0] 'target'
    Assert-ResultsView $popup $true
    if ($popup.FindName('ResultsListBox').ItemContainerGenerator.ContainerFromIndex(0).ActualHeight -lt 28) {
        throw 'Filtering the breadcrumb popup must keep its original row padding.'
    }
    Invoke-ConfigurationInstanceMethod $popup 'SetPreferredResultsView' @($false)
    Assert-ResultsView $popup $false
    $owner = $tree
    for ($i = 1; $i -le $depth; $i++) {
        $popup.UpdateLayout()
        $owner = $owner.ItemContainerGenerator.ContainerFromIndex(0)
        $owner.IsExpanded = $true
    }
    if ($header.Visibility -ne 'Visible' -or $tree.Items.Count -ne 1 -or $tree.Items[0].PrimaryName -cne 'target') {
        throw 'Deep filtered branches must contain only matches.'
    }
    Invoke-ConfigurationInstanceMethod $popup 'SetPreferredResultsView' @($true)
    Assert-ResultsView $popup $true
    if ($header.Visibility -ne 'Collapsed') { throw 'List results must hide branch navigation.' }
    $clear = $popup.GetType().GetMethod('ApplyFilterAsync', $instanceFlags)
    $null = $clear.Invoke($popup, @(0, [Threading.CancellationToken]::None)).GetAwaiter().GetResult()
    if ($header.Visibility -ne 'Visible' -or $tree.Items.Count -ne 2) { throw 'Clearing must restore the original branch.' }

    $popup.FindName('BranchBackButton').RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
    if ($header.Visibility -ne 'Collapsed' -or $tree.Items[0] -ne $items[0]) {
        throw 'Back must restore the original outline.'
    }

    $text = (1..45 | ForEach-Object { "# Hit $_`n# Other $_`n" }) -join ''
    $markdown = [Enum]::Parse($json.GetType(), 'Markdown')
    $root = $parser.GetMethod('Parse').Invoke($null, @($markdown, $text, [Threading.CancellationToken]::None))
    $branch = [Activator]::CreateInstance($hierarchy, @($root, $root, $markdown, 0, [Func[bool]]{ $true }, [Action[int]]{}))
    $items = [Activator]::CreateInstance($treeItems, $branch)
    $popup = [JPSoftworks.EditorBar.Controls.MemberTree]::new($items)
    Show-OutlineResults $popup $items $root 'Hit'
    Assert-ResultsView $popup $true
    Invoke-ConfigurationInstanceMethod $popup 'SetPreferredResultsView' @($false)
    Assert-ResultsView $popup $false
    $groups = $popup.FindName('TreeView').Items
    if ($groups.Count -ne 5) { throw 'Wide searches must group filtered siblings.' }
    $null = $groups[0].EnsureChildrenLoadedAsync().GetAwaiter().GetResult()
    if ($groups[0].Children.Count -ne 10 -or ($groups[0].Children.PrimaryName -like '*Other*')) {
        throw 'Expanding a result range must keep the filter.'
    }
    Show-OutlineResults $popup $items $root 'Hit*'
    Assert-ResultsView $popup $false
    Invoke-ConfigurationInstanceMethod $popup 'SetPreferredResultsView' @($true)
    Assert-ResultsView $popup $true
    if ($popup.FindName('ResultsListBox').Items.Count -ne 45) { throw 'Switching must preserve all matching headings.' }

    # The popup opens at the caret and searches beyond its initial page.
    $prefix = '{"outside":1,"inside":' + (('{"' + ((1..19 | ForEach-Object { 'k' + $_ + '":0' }) -join ',"') + ',"nested":') * 12)
    $text = $prefix + '123456' + ('}' * 12) + '}'
    $root = $parser.GetMethod('Parse').Invoke($null, @($json, $text, [Threading.CancellationToken]::None))
    $branch = [Activator]::CreateInstance($hierarchy, @($root, $root, $json, $prefix.Length, [Func[bool]]{ $true }, [Action[int]]{}))
    $items = [Activator]::CreateInstance($treeItems, $branch)
    $popup = [JPSoftworks.EditorBar.Controls.MemberTree]::new($items)
    $tree = $popup.FindName('TreeView')
    $header = $popup.FindName('BranchHeader')
    if ($header.Visibility -ne 'Visible' -or $tree.Items.Count -ne 20) { throw 'The caret page must have a Back button.' }
    $popup.Measure([Windows.Size]::new(510, 480))
    $popup.Arrange([Windows.Rect]::new(0, 0, 510, 480))
    $popup.UpdateLayout()
    $first = $tree.ItemContainerGenerator.ContainerFromIndex(0)
    Show-OutlineResults $popup $items $root 'outside'
    Assert-ResultsView $popup $true
    if ($popup.FindName('ResultsListBox').Items[0].PrimaryName -cne 'outside') {
        throw 'Search must include earlier pages.'
    }
    $null = $clear.Invoke($popup, @(0, [Threading.CancellationToken]::None)).GetAwaiter().GetResult()
    $popup.UpdateLayout()
    if ($header.Visibility -ne 'Visible' -or $null -eq $first -or $first -ne $tree.ItemContainerGenerator.ContainerFromIndex(0)) {
        throw 'Clearing list results must restore the caret page without rebuilding its tree.'
    }

    Show-OutlineResults $popup $items $root 'outside'
    Invoke-ConfigurationInstanceMethod $popup 'SetPreferredResultsView' @($false)
    Assert-ResultsView $popup $false
    if ($tree.Items[0].PrimaryName -cne 'outside') { throw 'Tree must show the matching branch.' }
    Show-OutlineResults $popup $items $root 'out*'
    Assert-ResultsView $popup $false
    $null = $clear.Invoke($popup, @(0, [Threading.CancellationToken]::None)).GetAwaiter().GetResult()

    $steps = 0
    while ($header.Visibility -eq 'Visible' -and $steps -lt 12) {
        $popup.FindName('BranchBackButton').RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
        $popup.UpdateLayout()
        $steps++
    }
    if ($steps -eq 0 -or $tree.Items[0].PrimaryName -cne 'outside') { throw 'Back must reach the original outline.' }
}
function Assert-DockedOutline {
    $providers = 'JPSoftworks.EditorBar.Services.StructureProviders'
    $parsing = "$providers.Outline.Parsing"
    $parser = $configurationAssembly.GetType("$parsing.OutlineParser", $true)
    $markdown = [Enum]::Parse($configurationAssembly.GetType("$parsing.OutlineFormat", $true), 'Markdown')
    $source = "# Park`n## Lake`n## Forest`n"
    $root = $parser.GetMethod('Parse').Invoke($null, @($markdown, $source, [Threading.CancellationToken]::None))
    $hierarchy = $configurationAssembly.GetType("$providers.StructureHierarchy", $true)
    $current = [Activator]::CreateInstance($hierarchy, @($root, $root, $markdown, $source.IndexOf('Lake'), [Func[bool]]{ $true }, [Action[int]]{}))
    $control = [Activator]::CreateInstance([JPSoftworks.EditorBar.Controls.MemberTree], $true)
    $treeItems = $configurationAssembly.GetType('JPSoftworks.EditorBar.ViewModels.StructureTreeItems', $true)
    $items = [Activator]::CreateInstance($treeItems, $current)
    $control.GetType().GetMethod('SetOutline', $instanceFlags).Invoke($control, @($items, 'No headings', $true))
    $control.Measure([Windows.Size]::new(220, 320))
    $control.Arrange([Windows.Rect]::new(0, 0, 220, 320))
    $control.UpdateLayout()
    $tree = $control.FindName('TreeView')
    $parent = $tree.ItemContainerGenerator.ContainerFromIndex(0)
    if ($tree.MinWidth -ne 0 -or $control.FindName('FilterTextBox').Visibility -ne 'Visible') {
        throw 'A narrow docked outline must show its filter without a popup width constraint.'
    }

    $parent.IsExpanded = $true
    $control.UpdateLayout()
    $lake = $root.Children[0].Children[0]
    $forest = $root.Children[0].Children[1]
    $track = $control.GetType().GetMethod('TrackCaret', $instanceFlags)
    $track.Invoke($control, @($lake, $false))
    if ($tree.SelectedItem.PrimaryName -cne 'Lake') { throw 'Expected to follow the active heading.' }
    $control.FindName('CollapseAllButton').RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
    if ($parent.IsExpanded) { throw 'Collapse all must close expanded outline rows.' }
    $track.Invoke($control, @($forest, $false))
    if ($parent.IsExpanded -or $tree.SelectedItem.PrimaryName -cne 'Park') {
        throw 'Caret tracking must respect a manually collapsed heading.'
    }

    Invoke-ConfigurationInstanceMethod $control 'ShowCurrentSymbol' @($forest, $true)
    $control.UpdateLayout()
    if (!$parent.IsExpanded -or $tree.SelectedItem.PrimaryName -cne 'Forest') {
        throw 'Locate in outline must expand the parent and select the active heading.'
    }

    $track.Invoke($control, @($lake, $false))
    if ($tree.SelectedItem.PrimaryName -cne 'Lake' -or $parent -ne $tree.ItemContainerGenerator.ContainerFromIndex(0)) {
        throw 'Caret changes must preserve expanded containers.'
    }

    # Long MSBuild signatures must not pan the tree when revealing a nested row.
    $child = $parent.ItemContainerGenerator.ContainerFromIndex(1)
    $child.Template.FindName('PART_Header', $child).Width = 850
    $viewer = $outlineAncestor.MakeGenericMethod([Windows.Controls.ScrollViewer]).Invoke($null, [object[]]@($child))
    $control.Measure([Windows.Size]::new(220, 92))
    $control.Arrange([Windows.Rect]::new(0, 0, 220, 92))
    $control.UpdateLayout()
    foreach ($offset in 0, 120) {
        $viewer.ScrollToTop()
        $viewer.ScrollToHorizontalOffset($offset)
        $control.UpdateLayout()
        $track.Invoke($control, @($forest, $true))
        $control.UpdateLayout()
        if ($viewer.HorizontalOffset -ne $offset -or $viewer.VerticalOffset -le 0 -or $tree.SelectedItem.PrimaryName -cne 'Forest') {
            throw 'Revealing a nested outline row must scroll vertically and preserve the horizontal offset.'
        }
    }

    # A located branch can show an omitted row without replacing the indexed outline.
    $xml = [Enum]::Parse($configurationAssembly.GetType("$parsing.OutlineFormat", $true), 'Xml')
    $page = $parser.GetMethod('Parse').Invoke($null, @($xml, '<LastSummit/>', [Threading.CancellationToken]::None))
    $location = [Activator]::CreateInstance($hierarchy, @($page, $page, $xml, 1, [Func[bool]]{ $true }, [Action[int]]{}))
    $branch = [Activator]::CreateInstance($treeItems, $location)
    $control.GetType().GetMethod('ShowLocatedBranch', $instanceFlags).Invoke($control, @($branch, $page.Children[0]))
    $control.UpdateLayout()
    Invoke-ConfigurationInstanceMethod $control 'RevealCurrentSymbol' @()
    if ($tree.SelectedItem.PrimaryName -cne 'LastSummit' -or $control.FindName('BranchHeader').Visibility -ne 'Visible') {
        throw 'Locate must select the omitted row and expose Back.'
    }

    Invoke-ConfigurationInstanceMethod $control 'GoBack' @()
    $control.UpdateLayout()
    if ($tree.Items[0].PrimaryName -cne 'Park' -or $control.FindName('BranchHeader').Visibility -ne 'Collapsed') {
        throw 'Back must restore the original outline after a focused lookup.'
    }

    # Simulate the shared span of a top-level function and its synthetic parent.
    $wrapper = $parser.GetMethod('Parse').Invoke($null, @($xml, '<OuterGroup/>', [Threading.CancellationToken]::None))
    $wrapper.Children[0].Add($page.Children[0])
    $location = [Activator]::CreateInstance($hierarchy, @($wrapper, $wrapper, $xml, 1, [Func[bool]]{ $true }, [Action[int]]{}))
    $branch = [Activator]::CreateInstance($treeItems, $location)
    $control.GetType().GetMethod('ShowLocatedBranch', $instanceFlags).Invoke($control, @($branch, $page.Children[0]))
    for ($pass = 0; $pass -lt 3; $pass++) {
        $control.UpdateLayout()
        Invoke-ConfigurationInstanceMethod $control 'RevealCurrentSymbol' @()
    }
    if ($tree.SelectedItem.PrimaryName -cne 'LastSummit') { throw 'Locate selected the parent with an identical span.' }

    Invoke-ConfigurationInstanceMethod $control 'ShowCurrentSymbol' @($null, $false)
    $control.UpdateLayout()
    if ($null -ne $tree.SelectedItem -or $control.FindName('BranchHeader').Visibility -ne 'Collapsed') {
        throw 'An empty lookup must clear the previous location.'
    }

    $viewType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Controls.DocumentOutlineView', $true)
    $view = [Activator]::CreateInstance($viewType, $true)
    $hostControl = $view.FindName('OutlineHost')
    $outlineTree = $hostControl.Content.FindName('TreeView')
    $disabledPanel = $view.FindName('DisabledPanel')
    $enableLink = $view.FindName('EnableOutlineLink')
    $hostControl.Content.FontSize = 12
    $hostControl.Content.GetType().GetMethod('SetOutline', $instanceFlags).Invoke($hostControl.Content, @($items, 'No headings', $true))
    $view.Measure([Windows.Size]::new(320, 320))
    $view.Arrange([Windows.Rect]::new(0, 0, 320, 320))
    $view.UpdateLayout()
    $park = $outlineTree.ItemContainerGenerator.ContainerFromIndex(0)
    $park.IsExpanded = $true
    foreach ($compact in $false, $true) {
        Invoke-ConfigurationInstanceMethod $view 'SetCompactSpacing' @($compact)
        $view.UpdateLayout()
        $height = if ($compact) { 20 } else { 24 }
        $child = $park.ItemContainerGenerator.ContainerFromIndex(0)
        if (!$park.IsExpanded -or $park.Template.FindName('SelectionBorder', $park).ActualHeight -ne $height -or
            $child.Template.FindName('SelectionBorder', $child).ActualHeight -ne $height) {
            throw 'Outline spacing must resize existing rows without collapsing the tree.'
        }
    }

    $park.FontSize = 24
    $view.UpdateLayout()
    if ($park.Template.FindName('SelectionBorder', $park).ActualHeight -le 24) {
        throw 'Large text must be able to increase the outline row height.'
    }

    Show-OutlineResults $hostControl.Content $items $root 'Lake'
    Invoke-ConfigurationInstanceMethod $hostControl.Content 'SetPreferredResultsView' @($true)
    $results = $hostControl.Content.FindName('ResultsListBox')
    foreach ($compact in $true, $false) {
        Invoke-ConfigurationInstanceMethod $view 'SetCompactSpacing' @($compact)
        $view.UpdateLayout()
        $height = if ($compact) { 20 } else { 24 }
        if ($results.ItemContainerGenerator.ContainerFromIndex(0).ActualHeight -ne $height) {
            throw 'Filtered outline results must follow Solution Explorer spacing.'
        }
    }

    Invoke-ConfigurationInstanceMethod $view 'ShowDisabled' @($markdown)
    if ($hostControl.Visibility -ne 'Collapsed' -or $outlineTree.HasItems -or $disabledPanel.Visibility -ne 'Visible' -or
        $view.FindName('DisabledMessage').Text -cne 'Document structure is disabled.' -or
        $enableLink -isnot [Windows.Documents.Hyperlink] -or !$enableLink.Focusable -or
        [Windows.Automation.AutomationProperties]::GetName($enableLink) -cne 'Enable for Markdown' -or
        $view.FindName('EnableOutlineText').Text -cne 'Enable for Markdown') {
        throw 'A disabled outline must clear previous symbols and allow enabling the current language.'
    }

    foreach ($background in [Windows.Media.Brushes]::White, [Windows.Media.Brushes]::DimGray) {
        $view.Resources[$dialogColors::ListBoxBrushKey] = $background
        if ($outlineTree.Background -ne $background -or $disabledPanel.Background -ne $outlineTree.Background) {
            throw 'The disabled outline must follow the tree background across theme changes.'
        }
    }

    Invoke-ConfigurationInstanceMethod $view 'Clear' @('Loading outline...')
    if ($hostControl.Visibility -ne 'Visible' -or $disabledPanel.Visibility -ne 'Collapsed') {
        throw 'Changing documents must restore the enabled outline.'
    }
}
Assert-DockedOutline
Assert-OutlinePopup
Assert-FolderResults

$overflowPreferences = $preferencesType.GetMethod('ForOverflow', $instanceFlags)
if ($null -ne $overflowPreferences.Invoke($popupPreferences, (,[object[]]@($fileItem, $typeItem))) -or
    $overflowPreferences.Invoke($popupPreferences, (,[object[]]@($folder, $fileItem))).InstanceId -ne $popupLocation.instanceId -or
    $overflowPreferences.Invoke($popupPreferences, (,[object[]]@($typeItem, $memberItem))).InstanceId -ne $preference.InstanceId) {
    throw 'Only an overflow menu belonging to a single segment can edit its filter setting.'
}

$lastTrail = New-IconTrail 'Text' 'Last'
$lastTrail.FindName('BreadcrumbsItemsControl').ItemsSource = $iconItems
$shortTrail = New-IconTrail 'Tags' 'Last'
$shortTrail.FindName('BreadcrumbsItemsControl').ItemsSource = @($rootCrumb, $fileItem)
Assert-TrailIcons $lastTrail 'Run'
$activeItem = $lastTrail.FindName('BreadcrumbsItemsControl').ItemContainerGenerator.ContainerFromIndex(3)
$hiddenItems = $lastTrail.FindName('EllipsisButton')
$available = [Math]::Ceiling($activeItem.DesiredSize.Width + $hiddenItems.Width)
$lastTrail.Measure([Windows.Size]::new($available, 22))
$lastTrail.Arrange([Windows.Rect]::new(0, 0, $available, 22))
$lastTrail.UpdateLayout()
if ($hiddenItems.Visibility -ne 'Visible' -or $activeItem.Visibility -ne 'Visible' -or
    [Windows.Media.VisualTreeHelper]::GetChild($activeItem, 0).Content.Children[0].Visibility -ne 'Visible') {
    throw 'Show last must preserve the current icon next to a leading ellipsis.'
}
Assert-TrailIcons $shortTrail 'Store.cs'
$iconItems.RemoveAt(3)
Assert-TrailIcons $lastTrail 'Store'
$iconItems.RemoveAt(2)
Assert-TrailIcons $lastTrail 'Store.cs'
$iconItems.Add($typeItem)
Assert-TrailIcons $lastTrail 'Store'
Assert-TrailIcons $shortTrail 'Store.cs'

[AppDomain]::CurrentDomain.remove_AssemblyResolve($dependencyResolver)
Write-Output 'PASS: built VSIX assembly on .NET Framework; codec/color identity, legacy decoding, portable v1 upgrade, cross-version roaming history, fresh-install defaults, aggregate validation, preference-only draft, atomic save/reload, bounded head history, WPF breadcrumb icons and popup preferences, row resize/overflow, status bar placement, sizing and separators, grouped bottom controls, wide and narrow designer panes, dark/light rules and color picker themes, and composed WPF options-shell construction and language overrides.'
