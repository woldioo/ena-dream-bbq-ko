[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$ManualZip,
    [string]$OutputDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'dist')
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$manifest = Join-Path $repo 'patch\manifest.tsv'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (!(Test-Path -LiteralPath $compiler)) { throw 'The .NET Framework C# compiler was not found.' }

Add-Type -AssemblyName System.IO.Compression.FileSystem
$work = Join-Path ([IO.Path]::GetTempPath()) ('ena-ko-build-' + [Guid]::NewGuid().ToString('N'))
$stage = Join-Path $work 'stage'
New-Item -ItemType Directory -Path $stage | Out-Null
try {
    $expected = @{}
    foreach ($line in [IO.File]::ReadAllLines($manifest)) {
        $columns = $line.Split([char]9)
        if ($columns.Count -lt 3) { throw 'Invalid patch manifest' }
        $expected.Add(('ENA-4-DreamBBQ_Data/' + $columns[0]), $columns[1])
    }

    $archive = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $ManualZip).Path)
    try {
        $seen = @{}
        foreach ($entry in $archive.Entries) {
            if (!$entry.Name) { continue }
            $name = $entry.FullName.Replace('\', '/')
            if (!$expected.ContainsKey($name) -or $seen.ContainsKey($name)) {
                throw "Unexpected archive entry: $name"
            }
            $seen.Add($name, 1)
            $target = Join-Path $stage ($name.Replace('/', '\'))
            New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target) | Out-Null
            $source = $entry.Open()
            try {
                $output = [IO.File]::Create($target)
                try { $source.CopyTo($output) } finally { $output.Dispose() }
            } finally { $source.Dispose() }
            if ((Get-FileHash -LiteralPath $target).Hash -ine $expected[$name]) {
                throw "SHA-256 mismatch: $name"
            }
        }
        if ($seen.Count -ne $expected.Count) { throw 'The archive does not contain all patch files.' }
    } finally { $archive.Dispose() }

    Copy-Item -LiteralPath $manifest -Destination (Join-Path $stage 'manifest.txt')
    $zip = Join-Path $work 'payload.zip'
    [IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip)
    New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
    $output = Join-Path (Resolve-Path -LiteralPath $OutputDirectory).Path 'ENA-Dream-BBQ-KO-Setup-v1.1.exe'
    & $compiler /nologo /target:winexe /optimize+ /codepage:65001 /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.IO.Compression.dll ("/resource:" + $zip + ",EnaKo.Payload") ("/out:" + $output) (Join-Path $PSScriptRoot 'Installer.cs')
    if ($LASTEXITCODE -ne 0) { throw "Compiler exited with $LASTEXITCODE" }
    Get-Item -LiteralPath $output
} finally {
    $parent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([char]92) + [char]92
    $resolved = [IO.Path]::GetFullPath($work)
    if ($resolved.StartsWith($parent, [StringComparison]::OrdinalIgnoreCase) -and
        [IO.Path]::GetFileName($resolved) -match '^ena-ko-build-[a-f0-9]{32}$') {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
