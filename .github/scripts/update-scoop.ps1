#Requires -Version 7.5
param(
    [Parameter(Mandatory)][string]$Manifest,
    [Parameter(Mandatory)]$Release,
    [Parameter(Mandatory)][string]$Tag,
    [string]$ArtifactDirectory = 'dist'
)

$ErrorActionPreference = 'Stop'
if ($Tag -cnotmatch '^v[0-9]+\.[0-9]+\.[0-9]+$' -or $Release.tag_name -cne $Tag -or $Release.draft -or $Release.prerelease) {
    throw "Expected a published stable release for $Tag."
}

$package = [System.Text.Json.Nodes.JsonNode]::Parse($Manifest)
$version = $Tag.Substring(1)
$current = [version]$package['version'].ToString()
if ([version]$version -lt $current) {
    Write-Host "Skipping $Tag because Scoop already has $current."
    return
}

foreach ($arch in '64bit', 'arm64') {
    $name = if ($arch -eq '64bit') { 'Lertaro-Setup.exe' } else { 'Lertaro-Setup-arm64.exe' }
    $assets = @($Release.assets | Where-Object name -CEQ $name)
    $hash = (Get-FileHash -LiteralPath (Join-Path $ArtifactDirectory $name) -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($assets.Count -ne 1 -or $assets[0].state -ne 'uploaded' -or $assets[0].digest -ne "sha256:$hash") {
        throw "Missing or mismatched release asset: $name"
    }

    $entry = $package['architecture'][$arch]
    if ([version]$version -eq $current -and $entry['hash'].ToString() -ne $hash) {
        throw "The hash for $name changed in $Tag. Publish a new version."
    }
    $entry['url'] = "https://github.com/Lertaro/Lertaro/releases/download/$Tag/$name#/setup.exe"
    $entry['hash'] = $hash
}

$package['version'] = $version
$options = [System.Text.Json.JsonSerializerOptions]@{
    WriteIndented = $true
    IndentSize = 4
    NewLine = "`n"
    Encoder = [System.Text.Encodings.Web.JavaScriptEncoder]::UnsafeRelaxedJsonEscaping
}
$updated = $package.ToJsonString($options) + "`n"
if ($updated -cne $Manifest) { $updated }
