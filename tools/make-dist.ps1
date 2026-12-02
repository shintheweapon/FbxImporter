<#
.SYNOPSIS
Builds a release zip of FbxImporter into dist\ (Windows PowerShell 5.1 or later).

.DESCRIPTION
The version is FbxImporterVersion in Directory.Build.props at the repository root, the same value the build writes
into the app. The script rebuilds the solution (Release, x64) with the flags that keep local paths out of the
binaries, checks that the built FbxImporter.dll carries that version, copies the app's files without .pdb files to
dist\FbxImporter.v<Version>\win-x64\, checks every copied file for the repository's path and the user profile path,
zips them as dist\FbxImporter.v<Version>.zip (one top folder win-x64/) and writes dist\FbxImporter.v<Version>.txt
with the commit, file count, zip size and SHA-256.

It refuses to run when tracked files have uncommitted changes, or when the output folder, zip or .txt already exists.
dist\ is ignored by git.

.EXAMPLE
powershell -ExecutionPolicy Bypass -File tools\make-dist.ps1
#>
param(
    [string]$MSBuild
)

$ErrorActionPreference = 'Stop'

function Get-RepoRoot {
    (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
}

# FbxImporterVersion from Directory.Build.props, checked against SemVer (1.2.3 or 1.2.3-er.1).
function Get-AppVersion([string]$Root) {
    $props = [xml](Get-Content -LiteralPath (Join-Path $Root 'Directory.Build.props') -Raw)
    $node = $props.SelectSingleNode('/Project/PropertyGroup/FbxImporterVersion')
    $version = if ($node) { $node.InnerText.Trim() } else { '' }
    if ($version -notmatch '^\d+\.\d+\.\d+(-[0-9A-Za-z.]+)?$') {
        throw "FbxImporterVersion in Directory.Build.props must look like 1.2.3 or 1.2.3-er.1; it is '$version'."
    }
    $version
}

# The built app's version as its file properties show it, without the "+<commit>" the build adds.
function Get-BuiltVersion([string]$DllPath) {
    ((Get-Item -LiteralPath $DllPath).VersionInfo.ProductVersion -split '\+')[0]
}

function Assert-CleanTree([string]$Root) {
    $changes = git -C $Root status --porcelain --untracked-files=no
    if ($LASTEXITCODE -ne 0) { throw 'git status failed.' }
    if ($changes) { throw "Tracked files have uncommitted changes; commit or stash them first:`n$($changes -join "`n")" }
}

function Find-MSBuild {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (-not (Test-Path $vswhere)) { throw 'vswhere.exe not found; pass -MSBuild <path to MSBuild.exe>.' }
    # Build Tools instances may not resolve the .NET SDK for this solution, so only full Visual Studio editions are used.
    $products = 'Microsoft.VisualStudio.Product.Community', 'Microsoft.VisualStudio.Product.Professional',
                'Microsoft.VisualStudio.Product.Enterprise'
    $found = & $vswhere -latest -products $products -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\amd64\MSBuild.exe'
    if (-not $found) { throw 'No Visual Studio Community, Professional or Enterprise with MSBuild found; pass -MSBuild <path>.' }
    @($found)[0]
}

function Invoke-ReleaseBuild([string]$Root, [string]$MSBuildPath) {
    # /PDBALTPATH:%_PDB% keeps the linker from writing the full .pdb path into the native and C++/CLI DLLs.
    $oldLink = $env:LINK
    $env:LINK = '/PDBALTPATH:%_PDB%'
    try {
        & $MSBuildPath (Join-Path $Root 'FbxImporter.sln') -t:Rebuild -restore -p:Configuration=Release -p:Platform=x64 `
            -p:ContinuousIntegrationBuild=true -p:DebugType=none -v:minimal -nologo
        if ($LASTEXITCODE -ne 0) { throw "MSBuild failed with exit code $LASTEXITCODE." }
    }
    finally {
        $env:LINK = $oldLink
    }
}

function Copy-AppFiles([string]$From, [string]$To) {
    $source = (Resolve-Path $From).Path.TrimEnd('\')
    $count = 0
    foreach ($file in Get-ChildItem -LiteralPath $source -Recurse -File | Where-Object { $_.Extension -ne '.pdb' }) {
        $relative = $file.FullName.Substring($source.Length + 1)
        $target = Join-Path $To $relative
        New-Item -ItemType Directory -Force -Path (Split-Path $target) | Out-Null
        Copy-Item -LiteralPath $file.FullName -Destination $target
        $count++
    }
    $count
}

# Returns the files under $Folder that contain any of $Paths, written as UTF-8 or UTF-16LE, with \ or /, in any case.
function Test-NoLocalPaths([string]$Folder, [string[]]$Paths) {
    $latin1 = [System.Text.Encoding]::GetEncoding(28591)
    $needles = foreach ($path in $Paths) {
        foreach ($form in @($path, $path.Replace('\', '/'))) {
            $latin1.GetString([System.Text.Encoding]::UTF8.GetBytes($form))
            $latin1.GetString([System.Text.Encoding]::Unicode.GetBytes($form))
        }
    }
    foreach ($file in Get-ChildItem -LiteralPath $Folder -Recurse -File) {
        $text = $latin1.GetString([System.IO.File]::ReadAllBytes($file.FullName))
        foreach ($needle in $needles) {
            if ($text.IndexOf($needle, [System.StringComparison]::OrdinalIgnoreCase) -ge 0) {
                $file.FullName
                break
            }
        }
    }
}

# Zips $Folder's files under one top folder named $TopFolder, with '/' in every entry name.
function New-DistZip([string]$Folder, [string]$ZipPath, [string]$TopFolder) {
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $source = (Resolve-Path $Folder).Path.TrimEnd('\')
    $stream = [System.IO.File]::Open($ZipPath, [System.IO.FileMode]::CreateNew)
    try {
        $zip = New-Object System.IO.Compression.ZipArchive($stream, [System.IO.Compression.ZipArchiveMode]::Create)
        try {
            foreach ($file in Get-ChildItem -LiteralPath $source -Recurse -File) {
                $name = $TopFolder + '/' + $file.FullName.Substring($source.Length + 1).Replace('\', '/')
                [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file.FullName, $name,
                    [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
            }
        }
        finally { $zip.Dispose() }
    }
    finally { $stream.Dispose() }
}

function Invoke-MakeDist {
    $root = Get-RepoRoot
    $Version = Get-AppVersion $root
    Write-Host "Version: $Version"
    $dist = Join-Path $root 'dist'
    $name = "FbxImporter.v$Version"
    $folder = Join-Path $dist $name
    $zipPath = Join-Path $dist "$name.zip"
    $infoPath = Join-Path $dist "$name.txt"
    foreach ($path in $folder, $zipPath, $infoPath) {
        if (Test-Path -LiteralPath $path) { throw "$path already exists; nothing was overwritten." }
    }
    Assert-CleanTree $root
    $msbuildPath = if ($MSBuild) { $MSBuild } else { Find-MSBuild }
    Write-Host "MSBuild: $msbuildPath"

    Invoke-ReleaseBuild $root $msbuildPath
    $appFolder = Join-Path $root 'FbxImporter\bin\Release\net9.0\win-x64'
    $built = Get-BuiltVersion (Join-Path $appFolder 'FbxImporter.dll')
    if ($built -ne $Version) { throw "The built FbxImporter.dll says '$built', not '$Version'; no files copied." }
    $count = Copy-AppFiles $appFolder (Join-Path $folder 'win-x64')

    $hits = @(Test-NoLocalPaths $folder @($root, $env:USERPROFILE))
    if ($hits.Count -gt 0) {
        throw "Local paths found in $($hits.Count) file(s); no zip made:`n$($hits -join "`n")"
    }

    New-DistZip (Join-Path $folder 'win-x64') $zipPath 'win-x64'
    $commit = git -C $root rev-parse HEAD
    $size = (Get-Item -LiteralPath $zipPath).Length
    $hash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash
    $info = @("name: $name", "commit: $commit", "files: $count", "zip bytes: $size", "zip sha256: $hash")
    Set-Content -LiteralPath $infoPath -Value $info -Encoding ASCII
    $info | ForEach-Object { Write-Host $_ }
}

# Dot-sourcing the script (". .\make-dist.ps1") loads the functions without building.
if ($MyInvocation.InvocationName -ne '.') { Invoke-MakeDist }
