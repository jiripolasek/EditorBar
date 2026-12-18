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
# Visual Studio supplies assembly redirects; this isolated PowerShell process has no VS application configuration.
# Resolve only these known runtime dependencies from the build output, without loading any VS services.
$dependencyResolver = [ResolveEventHandler] {
    param($sender, $eventArgs)
    $dependencyName = (New-Object Reflection.AssemblyName($eventArgs.Name)).Name
    if ($dependencyName -in @(
        'System.Memory',
        'System.Buffers',
        'System.Runtime.CompilerServices.Unsafe',
        'Microsoft.Bcl.HashCode',
        'Microsoft.VisualStudio.Imaging',
        'Microsoft.VisualStudio.ImageCatalog')) {
        $dependencyPath = Join-Path $assemblyDirectory ($dependencyName + '.dll')
        if (Test-Path -LiteralPath $dependencyPath) { return [Reflection.Assembly]::LoadFrom($dependencyPath) }
    }
    return $null
}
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
        $packagedDlls = @($package.Entries | Where-Object { $_.FullName -like '*.dll' } | ForEach-Object { $_.FullName })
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

        Write-Output "Verified VSIX version $packageVersion, $($tags.Count) Marketplace tags, $($packagedDlls.Count) DLLs, packaged assembly and Unified Settings command."
    } finally {
        $package.Dispose()
    }
}

$staticFlags = [Reflection.BindingFlags]'NonPublic,Static'
$instanceFlags = [Reflection.BindingFlags]'NonPublic,Instance'
$snapshotType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Configuration.Migration.LegacySettingsSnapshot', $true)
$migratorType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Configuration.Migration.LegacyConfigurationMigrator', $true)
$serializerType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Configuration.Persistence.ConfigurationJsonSerializer', $true)
$decoderType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Configuration.Migration.LegacySettingsDecoder', $true)

function Invoke-ConfigurationMethod([Type] $Type, [string] $Name, [object] $Value) {
    $Type.GetMethod($Name, $staticFlags).Invoke($null, [object[]]@($Value.PSObject.BaseObject))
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
        $versionOne = $defaultsJson | ConvertFrom-Json
        $versionOne.schemaVersion = 1
        foreach ($profile in $versionOne.profiles) {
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
                searchResultViewDefault = $structure.settings.searchResultViewDefault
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
    param($element)
    $child = New-Object Windows.Controls.Border
    $child.Height = 20
    if ($element.ElementId -ne 'flexible-space') { $child.Width = 40 }
    return $child
}, $factoryType)
$more = New-Object Windows.Controls.Button
$more.Width = 24
$panel = $panelConstructor.Invoke([object[]]@($layout.PSObject.BaseObject, $factory.PSObject.BaseObject, $more.PSObject.BaseObject))
foreach ($width in @(800, 115, 800)) {
    $panel.Measure([Windows.Size]::new($width, 24))
    $panel.Arrange([Windows.Rect]::new(0, 0, $width, 24))
    $overflow = @($panelType.GetProperty('OverflowElements', $instanceFlags).GetValue($panel, $null))
    if ($width -eq 115) {
        if ($overflow.Count -eq 0 -or $more.Visibility -ne 'Visible' -or $more.ActualWidth -ne 24) {
            throw 'The narrow row did not reserve the More button.'
        }
    } elseif ($overflow.Count -ne 0 -or $more.Visibility -ne 'Hidden' -or $panel.Children[2].ActualWidth -le 0) {
        throw 'The wide row did not restore its items and flexible space.'
    }
}

$optionsShellType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Controls.OptionsShellControl', $true)
$optionsShell = [Activator]::CreateInstance($optionsShellType)
if ($null -eq $optionsShell) { throw 'The WPF options shell constructor returned null.' }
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
$profilesSectionType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Controls.ProfilesOptionsSectionControl', $true)
$profilesSection = [Activator]::CreateInstance($profilesSectionType)
if ($null -eq $profilesSection) { throw 'The WPF Profiles options section constructor returned null.' }
$profilesSection.Dispose()
$designerSectionType = $configurationAssembly.GetType('JPSoftworks.EditorBar.Controls.DesignerOptionsSectionControl', $true)
$designerSection = [Activator]::CreateInstance($designerSectionType)
if ($null -eq $designerSection) { throw 'The WPF Designer options section constructor returned null.' }
$toolboxPane = $designerSection.FindName('ToolboxPane')
$rowsPane = $designerSection.FindName('RowsPane')
$workspace = $designerSection.FindName('RowsWorkspace')
$propertiesPane = $designerSection.FindName('PropertiesPane')
foreach ($width in @(1278, 1222, 722, 1222)) {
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
    $rows = $rowsPane.TranslatePoint($origin, $designerSection)
    $properties = $propertiesPane.TranslatePoint($origin, $designerSection)
    if ($rowsPane.ActualWidth -lt 610 -or $toolbox.Y -ne $properties.Y -or $toolbox.X + $toolboxPane.ActualWidth -gt $properties.X) {
        throw 'The row canvas is too narrow or the toolbox overlaps the properties.'
    }
    if ($toolbox.X -ne $layoutPadding.Left -or $width - $properties.X - $propertiesPane.ActualWidth -ne $layoutPadding.Right) {
        throw 'The toolbox and properties must align with the layout toolbar.'
    }
    if ($stacked) {
        if ($toolbox.Y -lt $rows.Y + $rowsPane.ActualHeight) { throw 'Tools must sit below the rows in narrow windows.' }
        if ($rows.X -ne $toolbox.X -or $rows.X + $rowsPane.ActualWidth -ne $properties.X + $propertiesPane.ActualWidth) {
            throw 'Stacked rows must align with the outside edges of the tools.'
        }
    } else {
        $left = $workspace.TranslatePoint($origin, $designerSection).X
        $right = $left + $workspace.ActualWidth
        $gaps = @(
            $left - $toolbox.X - $toolboxPane.ActualWidth
            $rows.X - $left - $workspace.BorderThickness.Left
            $right - $workspace.BorderThickness.Right - $rows.X - $rowsPane.ActualWidth
            $properties.X - $right
        )
        if ($rows.Y -ne $toolbox.Y -or $gaps[0] -le 0 -or @($gaps | Select-Object -Unique).Count -ne 1) {
            throw 'Wide designer panes must line up with equal space on both sides of each divider.'
        }
    }
}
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

# Load the actual chevron template. The closed popup only needs a placeholder VS theme dictionary.
[void][Reflection.Assembly]::LoadFrom((Join-Path $assemblyDirectory 'Community.VisualStudio.Toolkit.dll'))
$app = [Windows.Application]::new()
$app.Resources.Add('ThemedDialogDefaultStylesKey', [Windows.ResourceDictionary]::new())
$theme = [Uri]::new('/EditorBar;component/Themes/Generic.ChevronButton.xaml', [UriKind]::Relative)
$app.Resources.MergedDictionaries.Add([Windows.Application]::LoadComponent($theme))
$crumbFactory = [Management.Automation.LanguagePrimitives]::ConvertTo({
    param($element)
    if ($element.ElementId -in @('location-breadcrumbs', 'structure-breadcrumbs')) {
        $section = [JPSoftworks.EditorBar.Controls.EditorBarBreadcrumbs]::new()
        $section.Background = [Windows.Media.Brushes]::White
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
$location = $row.Children[0].FindName('BreadcrumbsItemsControl')
$structure = $row.Children[1].FindName('BreadcrumbsItemsControl')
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

[void]$location.Items.Add($file)
[void]$location.Items.Add($symbol)
$continuous = Get-BreadcrumbRowPixels
$location.Items.Remove($symbol)
[void]$structure.Items.Add($symbol)
if ((Get-BreadcrumbRowPixels) -cne $continuous -or $location.ActualWidth -le 0 -or $structure.ActualWidth -le $more.Width) {
    throw 'Adjacent location and structure sections must look like one breadcrumb trail.'
}
[void](Get-BreadcrumbRowPixels ([Math]::Ceiling($location.ActualWidth + $more.Width)))
if ($row.Children[1].Visibility -ne 'Hidden' -or $row.Children[1].IsContinuation) {
    throw 'The structure section must overflow independently and lose its join.'
}
if ((Get-BreadcrumbRowPixels) -cne $continuous) { throw 'The breadcrumb join was not restored after overflow.' }
$location.Items.Clear()
[void](Get-BreadcrumbRowPixels)
if ($row.Children[1].IsContinuation) { throw 'An empty location must leave a flat edge on the first symbol.' }

[AppDomain]::CurrentDomain.remove_AssemblyResolve($dependencyResolver)
Write-Output 'PASS: built VSIX assembly on .NET Framework; codec/color identity, legacy decoding, portable v1 upgrade, fresh-install defaults, aggregate validation, preference-only draft, atomic save/reload, bounded head history, WPF row resize/overflow, wide and narrow designer panes, dark/light rules and color picker themes, and composed WPF options-shell/General/Profiles/Designer/Matching/Integrations/Advanced construction.'
