[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$ManualZip,
    [string]$OutputDirectory,
    [string]$PatchManifest,
    [ValidatePattern('^\d+\.\d+(?:\.\d+)?(?:-[a-zA-Z0-9][a-zA-Z0-9.-]*)?$')][string]$PatchVersion = '1.1.1'
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
if (!$OutputDirectory) { $OutputDirectory = Join-Path $repo 'dist' }
if (!$PatchManifest) { $PatchManifest = Join-Path $repo 'patch\manifest.tsv' }
$manifest = (Resolve-Path -LiteralPath $PatchManifest).Path
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (!(Test-Path -LiteralPath $compiler)) { throw '.NET Framework C# 컴파일러를 찾을 수 없습니다.' }

Add-Type -AssemblyName System.IO.Compression.FileSystem
$work = Join-Path ([IO.Path]::GetTempPath()) ('ena-ko-build-' + [Guid]::NewGuid().ToString('N'))
$stage = Join-Path $work 'stage'
New-Item -ItemType Directory -Path $stage | Out-Null
try {
    $expected = @{}
    foreach ($line in [IO.File]::ReadAllLines($manifest)) {
        $columns = $line.Split([char]9)
        if ($columns.Count -lt 3) { throw '패치 매니페스트 형식이 올바르지 않습니다.' }
        $expected.Add(('ENA-4-DreamBBQ_Data/' + $columns[0]), $columns[1])
    }

    $archive = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $ManualZip).Path)
    try {
        $seen = @{}
        foreach ($entry in $archive.Entries) {
            if (!$entry.Name) { continue }
            $name = $entry.FullName.Replace('\', '/')
            if (!$expected.ContainsKey($name) -or $seen.ContainsKey($name)) {
                throw "ZIP에 예상하지 않은 파일이 있거나 같은 경로가 중복됩니다. 대상: $name"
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
                throw "파일의 SHA-256이 매니페스트와 일치하지 않습니다. 대상: $name"
            }
        }
        if ($seen.Count -ne $expected.Count) { throw 'ZIP에 필요한 패치 파일이 모두 들어 있지 않습니다.' }
    } finally { $archive.Dispose() }

    Copy-Item -LiteralPath $manifest -Destination (Join-Path $stage 'manifest.txt')
    $zip = Join-Path $work 'payload.zip'
    [IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip)
    New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
    $output = Join-Path (Resolve-Path -LiteralPath $OutputDirectory).Path "ENA-Dream-BBQ-KO-Setup-v$PatchVersion.exe"
    $versionSource = Join-Path $work 'PatchBuildInfo.cs'
    [IO.File]::WriteAllText($versionSource, ('internal static class PatchBuildInfo { public const string Version = "' + $PatchVersion + '"; }'))
    & $compiler /nologo /target:winexe /optimize+ /codepage:65001 /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.IO.Compression.dll ("/resource:" + $zip + ",EnaKo.Payload") ("/out:" + $output) (Join-Path $PSScriptRoot 'Installer.cs') $versionSource
    if ($LASTEXITCODE -ne 0) { throw "설치기를 빌드하지 못했습니다. 컴파일러 종료 코드: $LASTEXITCODE" }
    Get-Item -LiteralPath $output
} finally {
    $parent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([char]92) + [char]92
    $resolved = [IO.Path]::GetFullPath($work)
    if ($resolved.StartsWith($parent, [StringComparison]::OrdinalIgnoreCase) -and
        [IO.Path]::GetFileName($resolved) -match '^ena-ko-build-[a-f0-9]{32}$') {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
