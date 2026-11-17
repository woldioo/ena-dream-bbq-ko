[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$CecilDll,
    [Parameter(Mandatory = $true)][string]$Assembly,
    [Parameter(Mandatory = $true)][string]$OriginalManaged,
    [Parameter(Mandatory = $true)][string]$Plan
)
$ErrorActionPreference = 'Stop'
[void][Reflection.Assembly]::Load([IO.File]::ReadAllBytes($CecilDll))

function Get-Methods($Module, $Symbol) {
    $separator = $Symbol.LastIndexOf('.')
    if ($Symbol[$separator - 1] -eq '.') { $separator-- }
    $type = $Module.GetType($Symbol.Substring(0, $separator))
    if ($null -eq $type) { return }
    $name = $Symbol.Substring($separator + 1)
    $type.Methods | Where-Object { $_.HasBody -and $_.Name -ceq $name }
}

function Find-Literal($Target, $Stock, $Task) {
    $symbol = $Task.loc.symbol
    $matches = @()
    $preferred = [Collections.Generic.List[object]]::new()
    $targetMethods = @(Get-Methods $Target $symbol)
    $stockMethods = @(Get-Methods $Stock $symbol)
    foreach ($method in $targetMethods) {
        $candidates = @($method.Body.Instructions | Where-Object { $_.OpCode.Code -eq 'Ldstr' })
        $matches += @($candidates | Where-Object { $_.Operand -ceq $Task.old })
        $stockMethod = @($stockMethods | Where-Object { $_.FullName -ceq $method.FullName })
        if ($stockMethod.Count -ne 1) { continue }
        $stockStrings = @($stockMethod[0].Body.Instructions | Where-Object { $_.OpCode.Code -eq 'Ldstr' })
        if ($stockStrings.Count -ne $candidates.Count) { continue }
        for ($i = 0; $i -lt $candidates.Count; $i++) {
            if (($stockStrings[$i].Operand -ceq $Task.loc.key -or $stockStrings[$i].Operand -ceq $Task.en) -and
                $candidates[$i].Operand -ceq $Task.old) {
                $preferred.Add($candidates[$i])
            }
        }
    }
    if ($preferred.Count -gt 0) {
        return @{ Instructions = $preferred.ToArray(); MatchesStock = $true }
    }
    return @{ Instructions = $matches; MatchesStock = $false }
}

function Find-Lookup($Method, $Task) {
    $steps = $Method.Body.Instructions
    for ($i = 0; $i + 4 -lt $steps.Count; $i++) {
        if ($steps[$i].OpCode.Code -eq 'Ldstr' -and $steps[$i].Operand -ceq $Task.loc.key -and
            $steps[$i + 1].OpCode.Code -eq 'Call' -and $steps[$i + 1].Operand.Name -eq 'op_Equality' -and
            $steps[$i + 2].OpCode.Code -in 'Brfalse', 'Brfalse_S' -and
            $steps[$i + 3].OpCode.Code -eq 'Ldstr' -and $steps[$i + 4].OpCode.Code -eq 'Ret') {
            $steps[$i + 3]
        }
    }
}

function Insert-Lookup($Method, $Key, $Value) {
    $il = $Method.Body.GetILProcessor()
    $first = $Method.Body.Instructions[0]
    $equality = $Method.Body.Instructions | Where-Object {
        $_.OpCode.Code -eq 'Call' -and $_.Operand.Name -eq 'op_Equality'
    } | Select-Object -First 1
    if ($null -eq $equality) { throw "문자열 비교를 찾지 못했습니다. $($Method.FullName)" }
    $il.InsertBefore($first, $il.Create([Mono.Cecil.Cil.OpCodes]::Ldarg_0))
    $il.InsertBefore($first, $il.Create([Mono.Cecil.Cil.OpCodes]::Ldstr, [string]$Key))
    $il.InsertBefore($first, $il.Create([Mono.Cecil.Cil.OpCodes]::Call, [Mono.Cecil.MethodReference]$equality.Operand))
    $il.InsertBefore($first, $il.Create([Mono.Cecil.Cil.OpCodes]::Brfalse, $first))
    $il.InsertBefore($first, $il.Create([Mono.Cecil.Cil.OpCodes]::Ldstr, [string]$Value))
    $il.InsertBefore($first, $il.Create([Mono.Cecil.Cil.OpCodes]::Ret))
}

$tasks = [IO.File]::ReadAllText($Plan) | ConvertFrom-Json
$resolver = [Mono.Cecil.DefaultAssemblyResolver]::new()
$resolver.AddSearchDirectory($OriginalManaged)
$resolver.AddSearchDirectory([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory())
$params = [Mono.Cecil.ReaderParameters]::new()
$params.AssemblyResolver = $resolver
$params.InMemory = $true
$target = $null
$stock = $null
$written = $null
$output = $Assembly + '.build'
try {
    $target = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($Assembly, $params)
    $stock = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $OriginalManaged 'JoelG.ENA4.dll'), $params)
    $replacements = [Collections.Generic.Dictionary[object, string]]::new()
    $inserts = [Collections.Generic.List[object]]::new()
    $checks = [Collections.Generic.List[object]]::new()
    foreach ($task in $tasks) {
        $symbol = $task.loc.symbol
        $label = "$($task.id) · $symbol"
        if ($task.loc.role -eq 'display_lookup') {
            $methods = @(Get-Methods $target.MainModule $symbol)
            if ($methods.Count -ne 1) { throw "번역 조회 메서드를 확정할 수 없습니다. $label" }
            $slots = @(Find-Lookup $methods[0] $task)
            if ($slots.Count -eq 0 -and $task.old -ceq $task.loc.key) {
                if ($task.old -cne $task.next) { $inserts.Add(@{ Method = $methods[0]; Task = $task }) }
                continue
            }
            if ($slots.Count -ne 1 -or $slots[0].Operand -cne $task.old) {
                throw "조회용 번역의 기준 위치 또는 값이 다릅니다. $label / $($task.loc.key)"
            }
        } else {
            $match = Find-Literal $target.MainModule $stock.MainModule $task
            $slots = $match.Instructions
            if (!$slots.Count) { throw "메서드의 기준 번역을 찾지 못했습니다. $label / $($task.loc.key)" }
            if ($slots.Count -gt 1 -and !$match.MatchesStock -and $task.old -cne $task.next) {
                throw "메서드의 기준 번역이 여러 곳에 있습니다. $label / $($task.loc.key)"
            }
        }
        foreach ($slot in $slots) {
            if ($replacements.ContainsKey($slot) -and $replacements[$slot] -cne $task.next) {
                throw "같은 DLL 위치에 서로 다른 번역이 지정되었습니다. $label"
            }
            $replacements[$slot] = $task.next
        }
        if ($task.old -cne $task.next) { $checks.Add($task) }
    }
    $count = 0
    foreach ($pair in $replacements.GetEnumerator()) {
        if ($pair.Key.Operand -ceq $pair.Value) { continue }
        $count++
        $pair.Key.Operand = [string]$pair.Value
    }
    foreach ($item in $inserts) {
        Insert-Lookup $item.Method $item.Task.loc.key $item.Task.next
        $checks.Add($item.Task)
    }
    if ($count -or $inserts.Count) {
        $writer = [Mono.Cecil.WriterParameters]::new()
        $writer.Timestamp = [uint32]0
        $writer.DeterministicMvid = $true
        $target.Write($output, $writer)
        $written = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($output, $params)
        foreach ($task in $checks) {
            $methods = @(Get-Methods $written.MainModule $task.loc.symbol)
            $matching = foreach ($method in $methods) {
                if ($task.loc.role -eq 'display_lookup') {
                    Find-Lookup $method $task | Where-Object { $_.Operand -ceq $task.next }
                } else {
                    $method.Body.Instructions | Where-Object { $_.OpCode.Code -eq 'Ldstr' -and $_.Operand -ceq $task.next }
                }
            }
            if (!$matching) { throw "기록된 DLL에서 새 번역을 찾지 못했습니다. $($task.id)" }
        }
        [IO.File]::Copy($output, $Assembly, $true)
    }
    Write-Host "DLL 조회·문자열 적용 $($count + $inserts.Count)곳"
} finally {
    if ($null -ne $written) { $written.Dispose() }
    if ($null -ne $target) { $target.Dispose() }
    if ($null -ne $stock) { $stock.Dispose() }
    $resolver.Dispose()
    if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output }
}
