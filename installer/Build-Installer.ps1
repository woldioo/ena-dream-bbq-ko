[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$StockData,
    [Parameter(Mandatory = $true)][string]$PatchedData,
    [string]$OutputDirectory,
    [string]$PatchManifest,
    [ValidatePattern('^\d+\.\d+(?:\.\d+)?(?:-[a-zA-Z0-9.-]*)?$')][string]$PatchVersion = '1.1.1'
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
if (!$OutputDirectory) { $OutputDirectory = Join-Path $repo 'dist' }
if (!$PatchManifest) { $PatchManifest = Join-Path $repo 'patch\manifest.tsv' }
$manifest = (Resolve-Path -LiteralPath $PatchManifest).Path
$stock = (Resolve-Path -LiteralPath $StockData).Path
$patched = (Resolve-Path -LiteralPath $PatchedData).Path
$license = Join-Path $repo 'licenses\Galmuri-OFL-1.1.md'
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
    $deltaBuilder = Join-Path $work 'Build-Delta.exe'
    $delta = Join-Path $PSScriptRoot 'BinaryDelta.cs'
    $bundle = Join-Path $PSScriptRoot 'UnityBundle.cs'
    & $compiler /nologo /optimize+ ("/out:" + $deltaBuilder) $delta $bundle (Join-Path $PSScriptRoot 'Build-Delta.cs')
    if ($LASTEXITCODE -ne 0) { throw '파일 변경분 생성 도구를 빌드하지 못했습니다.' }

    $seen = @{}
    $rows = [Collections.Generic.List[string]]::new()
    New-Item -ItemType Directory -Path (Join-Path $stage 'delta') | Out-Null
    foreach ($line in [IO.File]::ReadAllLines($manifest)) {
        $columns = $line.Split([char]9)
        $path = $columns[0]
        if ($columns.Count -lt 3 -or $path -cnotmatch '^(?:[A-Za-z0-9_.-]+/)*[A-Za-z0-9_.-]+$' -or
            ($path.Split('/') -contains '.') -or ($path.Split('/') -contains '..') -or $seen.ContainsKey($path) -or
            $columns[2] -notmatch '^[0-9a-f]{64}$') { throw '패치 매니페스트 형식이 올바르지 않습니다.' }
        $seen.Add($path, $true)
        $originalFile = Join-Path $stock $path
        $patchedFile = Get-Item -LiteralPath (Join-Path $patched $path)
        $originalHash = (Get-FileHash -LiteralPath $originalFile).Hash.ToLowerInvariant()
        if ($originalHash -ne $columns[2]) { throw "순정 게임 파일의 SHA-256이 일치하지 않습니다. $path" }
        $patchedHash = (Get-FileHash -LiteralPath $patchedFile.FullName).Hash.ToLowerInvariant()
        $target = Join-Path $stage ('delta/' + $rows.Count + '.bin')
        & $deltaBuilder ([IO.Path]::GetFullPath($originalFile)) $patchedFile.FullName $target | Write-Host
        if ($LASTEXITCODE -ne 0) { throw "파일 변경분 생성 실패. $path" }
        $rows.Add((@($path, $patchedHash, $originalHash, $patchedFile.Length) -join [char]9))
    }
    if ($rows.Count -ne 6) { throw '패치 파일 목록이 올바르지 않습니다.' }
    [IO.File]::WriteAllLines((Join-Path $stage 'manifest.txt'), $rows, [Text.UTF8Encoding]::new($false))
    $zip = Join-Path $work 'payload.zip'
    [IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip)
    New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
    $output = Join-Path (Resolve-Path -LiteralPath $OutputDirectory).Path "ENA-Dream-BBQ-KO-Setup-v$PatchVersion.exe"
    $versionSource = Join-Path $work 'PatchBuildInfo.cs'
    [IO.File]::WriteAllText($versionSource, ('internal static class PatchBuildInfo { public const string Version = "' + $PatchVersion + '"; }'))
    & $compiler /nologo /target:winexe /optimize+ /codepage:65001 /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.IO.Compression.dll ("/resource:" + $zip + ",EnaKo.Payload") ("/resource:" + $license + ",EnaKo.GalmuriLicense") ("/out:" + $output) (Join-Path $PSScriptRoot 'Installer.cs') $delta $bundle $versionSource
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
