# Copyright (c) Jiří Polášek. All rights reserved.
# Run with Windows PowerShell 5.1 after building the VSIX. No Visual Studio hive is opened.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string] $AssemblyPath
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
    if ($dependencyName -in @('System.Memory', 'System.Buffers', 'System.Runtime.CompilerServices.Unsafe', 'Microsoft.Bcl.HashCode')) {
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

[AppDomain]::CurrentDomain.remove_AssemblyResolve($dependencyResolver)
Write-Output 'PASS: built VSIX assembly on .NET Framework; all three document scopes, four color identities, raw backup, and legacy decoding.'
