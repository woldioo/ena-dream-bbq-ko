[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$BaselineZip,
    [Parameter(Mandatory = $true)][string]$StockData,
    [Parameter(Mandatory = $true)][ValidatePattern('^\d+\.\d+(?:\.\d+)?(?:-[a-zA-Z0-9][a-zA-Z0-9.-]*)?$')][string]$PatchVersion,
    [string]$Translations,
    [string]$OutputDirectory,
    [string]$CecilDll,
    [string[]]$PreviousManifest = @()
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
if (!$OutputDirectory) { $OutputDirectory = Join-Path $repo 'dist' }
if (!$Translations) { $Translations = Join-Path $repo 'translations' }
$baselineHash = '3a7baadc3dccdfd656beed35d8668dc4627f9e95924d41457b4ccd27ca32b5b6'
$cecilHash = 'd2a23832aaa948ba9a01acc42b5726e34c5f995958f1b30d45c0e7c70b3a72d5'
$cecilDllHash = 'c41bdb9ffd3c5f6e17d2382c1012d73703e035e3f1100245fdd4e08c8dc6eb5b'
$baselinePath = (Resolve-Path -LiteralPath $BaselineZip).Path
$stock = (Resolve-Path -LiteralPath $StockData).Path
$translationsPath = (Resolve-Path -LiteralPath $Translations).Path
$node = Get-Command node -CommandType Application -ErrorAction SilentlyContinue
if (!$node) { throw 'Node.js 22.2 이상을 설치한 뒤 다시 실행하세요.' }
& $node.Source -e "if (typeof require('node:zlib').crc32 !== 'function') process.exit(1)"
if ($LASTEXITCODE -ne 0) { throw '이 빌드에는 Node.js 22.2 이상이 필요합니다.' }

function Assert-Hash($Path, $Hash, $Label) {
    if (!(Test-Path -LiteralPath $Path -PathType Leaf)) { throw "$Label 파일을 찾을 수 없습니다. $Path" }
    if ((Get-FileHash -LiteralPath $Path).Hash -ine $Hash) { throw "$Label SHA-256 불일치. $Path" }
}
function Read-Manifest($Path, [int]$MinimumColumns) {
    $rows = [ordered]@{}
    foreach ($line in [IO.File]::ReadAllLines($Path)) {
        $fields = $line.Split([char]9)
        if ($fields.Count -lt $MinimumColumns -or $rows.Contains($fields[0]) -or
            @($fields | Select-Object -Skip 1 | Where-Object { $_ -notmatch '^[a-fA-F0-9]{64}$' }).Count) {
            throw "매니페스트 행 형식 또는 경로가 올바르지 않습니다. $Path"
        }
        $rows.Add($fields[0], @($fields | Select-Object -Skip 1))
    }
    return ,$rows
}

Assert-Hash $baselinePath $baselineHash 'v1.1.1 수동 ZIP'
$baseline = Read-Manifest (Join-Path $repo 'patch\manifest.tsv') 3
$lockPath = Join-Path $repo 'patch\baseline-v1.1.1.json'
$anchors = ([IO.File]::ReadAllText($lockPath) | ConvertFrom-Json).files
if ($baseline.Count -ne @($anchors.PSObject.Properties).Count) { throw '기준 파일 목록의 수가 다릅니다.' }
foreach ($name in $baseline.Keys) {
    $anchor = $anchors.PSObject.Properties[$name]
    if ($null -eq $anchor -or $anchor.Value -ine $baseline[$name][0]) {
        throw "기준 매니페스트와 번역 기준표의 해시가 다릅니다. $name"
    }
    Assert-Hash (Join-Path $stock $name) $baseline[$name][1] '순정 게임 데이터'
}

$previous = [Collections.Generic.List[object]]::new()
foreach ($path in $PreviousManifest) {
    $fullPath = (Resolve-Path -LiteralPath $path).Path
    $prior = Read-Manifest $fullPath 3
    if ($prior.Count -ne $baseline.Count) { throw "이전 매니페스트의 파일 수가 다릅니다. $fullPath" }
    foreach ($name in $baseline.Keys) {
        if (!$prior.Contains($name) -or $prior[$name][1] -ine $baseline[$name][1]) {
            throw "이전 매니페스트의 게임 경로 또는 순정 해시가 다릅니다. $fullPath · $name"
        }
    }
    $previous.Add($prior)
}
$directory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$result = Join-Path $directory "v$PatchVersion"
if (Test-Path -LiteralPath $result) { throw "출력 폴더가 이미 있습니다. 다른 버전 또는 출력 경로를 사용하세요. $result" }

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$tempParent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([char]92)
$work = Join-Path $tempParent ('ena-ko-source-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
$publish = $null
try {
    $data = Join-Path $work 'ENA-4-DreamBBQ_Data'
    $zip = [IO.Compression.ZipFile]::OpenRead($baselinePath)
    try {
        foreach ($name in $baseline.Keys) {
            $entryName = 'ENA-4-DreamBBQ_Data/' + $name
            $entry = $zip.GetEntry($entryName)
            if ($null -eq $entry) { throw "기준 ZIP에서 파일을 찾지 못했습니다. $entryName" }
            $target = Join-Path $data $name
            New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target) | Out-Null
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $target)
        }
    } finally { $zip.Dispose() }

    $plan = Join-Path $work 'assembly-plan.json'
    & $node.Source (Join-Path $PSScriptRoot 'patch-build.mjs') $translationsPath $lockPath $data $plan
    if ($LASTEXITCODE -ne 0) { throw '번역 데이터 검증 또는 Unity 파일 생성에 실패했습니다.' }

    if (!$CecilDll) {
        $package = Join-Path $work 'mono.cecil.nupkg'
        Invoke-WebRequest -UseBasicParsing -Uri 'https://api.nuget.org/v3-flatcontainer/mono.cecil/0.11.6/mono.cecil.0.11.6.nupkg' -OutFile $package
        Assert-Hash $package $cecilHash 'Mono.Cecil 패키지'
        $dependency = [IO.Compression.ZipFile]::OpenRead($package)
        try {
            $CecilDll = Join-Path $work 'Mono.Cecil.dll'
            [IO.Compression.ZipFileExtensions]::ExtractToFile($dependency.GetEntry('lib/net40/Mono.Cecil.dll'), $CecilDll)
        } finally { $dependency.Dispose() }
    }
    $cecilPath = (Resolve-Path -LiteralPath $CecilDll).Path
    Assert-Hash $cecilPath $cecilDllHash 'Mono.Cecil 0.11.6 net40 DLL'
    $windowsPowerShell = Join-Path $env:WINDIR 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $assemblyScript = Join-Path $PSScriptRoot 'Update-PatchAssembly.ps1'
    $assembly = Join-Path $data 'Managed\JoelG.ENA4.dll'
    $managed = Join-Path $stock 'Managed'
    & $windowsPowerShell -NoProfile -ExecutionPolicy Bypass -File $assemblyScript -CecilDll $cecilPath -Assembly $assembly -OriginalManaged $managed -Plan $plan
    if ($LASTEXITCODE -ne 0) { throw 'DLL 표시 문구 검증 또는 생성에 실패했습니다.' }

    $deliverables = Join-Path $work 'output'
    New-Item -ItemType Directory -Path $deliverables | Out-Null
    $manual = Join-Path $deliverables "ENA-Dream-BBQ-KO-Manual-v$PatchVersion.zip"
    $manifest = Join-Path $deliverables 'manifest.tsv'
    $manifestLines = [Collections.Generic.List[string]]::new()
    $zip = [IO.Compression.ZipFile]::Open($manual, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($name in $baseline.Keys) {
            $source = Join-Path $data $name
            $hash = (Get-FileHash -LiteralPath $source).Hash.ToLowerInvariant()
            $accepted = @($baseline[$name] | Select-Object -Skip 1)
            $accepted += $baseline[$name][0]
            foreach ($prior in $previous) { $accepted += $prior[$name][0] }
            $accepted = @($accepted | Select-Object -Unique)
            $manifestLines.Add((@($name, $hash) + $accepted) -join [char]9)
            $entry = $zip.CreateEntry(('ENA-4-DreamBBQ_Data/' + $name), [IO.Compression.CompressionLevel]::Optimal)
            $entry.LastWriteTime = [DateTimeOffset]::new(2000, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
            $inputFile = [IO.File]::OpenRead($source)
            try {
                $entryStream = $entry.Open()
                try { $inputFile.CopyTo($entryStream) } finally { $entryStream.Dispose() }
            } finally { $inputFile.Dispose() }
        }
    } finally { $zip.Dispose() }
    $utf8 = [Text.UTF8Encoding]::new($false)
    [IO.File]::WriteAllLines($manifest, $manifestLines, $utf8)
    $exe = & (Join-Path $PSScriptRoot 'Build-Installer.ps1') -ManualZip $manual -OutputDirectory $deliverables -PatchManifest $manifest -PatchVersion $PatchVersion
    $checksums = Get-Item -LiteralPath $manual, $exe.FullName | ForEach-Object {
        (Get-FileHash -LiteralPath $_.FullName).Hash.ToLowerInvariant() + '  ' + $_.Name
    }
    [IO.File]::WriteAllLines((Join-Path $deliverables 'SHA256SUMS.txt'), $checksums, $utf8)
    New-Item -ItemType Directory -Force -Path $directory | Out-Null
    $publish = Join-Path $directory ('.ena-ko-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $publish | Out-Null
    Get-ChildItem -LiteralPath $deliverables -File | Copy-Item -Destination $publish
    [IO.Directory]::Move($publish, $result)
    Write-Host "빌드 완료 · $result"
    Get-ChildItem -LiteralPath $result -File
} finally {
    if ($publish -and (Test-Path -LiteralPath $publish) -and
        (Split-Path -Parent ([IO.Path]::GetFullPath($publish))).TrimEnd([char]92) -ieq $directory.TrimEnd([char]92) -and
        (Split-Path -Leaf $publish) -match '^\.ena-ko-[a-f0-9]{32}$') {
        Remove-Item -LiteralPath $publish -Recurse -Force
    }
    if ((Split-Path -Parent ([IO.Path]::GetFullPath($work))) -ieq $tempParent -and
        (Split-Path -Leaf $work) -match '^ena-ko-source-[a-f0-9]{32}$') {
        Remove-Item -LiteralPath $work -Recurse -Force
    }
}
