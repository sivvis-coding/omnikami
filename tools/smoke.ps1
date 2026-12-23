# Opens the real program and closes it, which no unit test does. Usage: tools/smoke.ps1 path\to\OmniKami.exe
param([Parameter(Mandatory)][string]$Exe)
$ErrorActionPreference = 'Stop'
$Exe = (Resolve-Path $Exe).Path

function Open([string[]]$Arguments) {
    $p = if ($Arguments) { Start-Process $Exe -ArgumentList $Arguments -PassThru } else { Start-Process $Exe -PassThru }
    $null = $p.Handle # without it there is no exit code later
    $p
}
function WaitWindow($p) {
    foreach ($i in 1..150) {
        $p.Refresh()
        if ($p.HasExited) { throw "It ended by itself with code $($p.ExitCode)." }
        if ($p.MainWindowHandle -ne 0) { Start-Sleep -Seconds 2; $p.Refresh(); return }
        Start-Sleep -Milliseconds 200
    }
    throw 'No window after 30 seconds.'
}

$first = $null; $demo = $null; $second = $null
try {
    $demo = Open '--demo'
    WaitWindow $demo
    [void]$demo.CloseMainWindow()
    if (-not $demo.WaitForExit(10000)) { throw 'Closing the window does not end the demo.' }
    if ($demo.ExitCode -ne 0) { throw "The demo ended with code $($demo.ExitCode)." }

    $first = Open
    WaitWindow $first
    $second = Open
    if (-not $second.WaitForExit(10000)) { throw 'A second copy stays open.' }
    if ($second.ExitCode -ne 0) { throw "The second copy ended with code $($second.ExitCode)." }
    if ($first.HasExited) { throw 'The second copy ended the first one.' }
    'It opens, closes and keeps to one copy.'
}
finally { foreach ($p in $demo, $second, $first) { if ($p -and -not $p.HasExited) { $p.Kill() } } }
