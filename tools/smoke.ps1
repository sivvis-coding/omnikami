# Opens the real program and closes it, which no unit test does. Usage: tools/smoke.ps1 path\to\SoraKami.exe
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

$first = $null; $hidden = $null; $next = $null; $before = $null; $after = $null; $asked = $null; $demo = $null; $second = $null; $warned = $null; $wrong = $null
$place = Join-Path ([IO.Path]::GetTempPath()) "sorakami smoke $PID"
$fake = Join-Path (Split-Path $Exe) 'dxgi.dll' # what a mod would leave there
try {
    Set-Content $fake 'not a library'
    $warned = Open
    WaitWindow $warned
    [void]$warned.CloseMainWindow()
    if (-not $warned.WaitForExit(10000) -or $warned.ExitCode -ne 1) { throw 'It starts beside a library that pretends to be of Windows.' }
    Remove-Item $fake

    $demo = Open '--demo'
    WaitWindow $demo
    [void]$demo.CloseMainWindow()
    if (-not $demo.WaitForExit(10000)) { throw 'Closing the window does not end the demo.' }
    if ($demo.ExitCode -ne 0) { throw "The demo ended with code $($demo.ExitCode)." }

    $asked = Open '--starts' # what the version before asks of a new one
    if (-not $asked.WaitForExit(60000) -or $asked.ExitCode -ne 0) { throw 'It does not say that it starts.' }

    # Any page can write a link. Alone, a wrong one would stay open.
    foreach ($link in 'sorakami:settings', 'sorakami:panel --demo') {
        $wrong = Open $link
        if (-not $wrong.WaitForExit(20000) -or $wrong.ExitCode -ne 0) { throw "It pays attention to $link." }
    }

    $first = Open
    WaitWindow $first
    $second = Open
    if (-not $second.WaitForExit(10000)) { throw 'A second copy stays open.' }
    if ($second.ExitCode -ne 0) { throw "The second copy ended with code $($second.ExitCode)." }
    if ($first.HasExited) { throw 'The second copy ended the first one.' }
    $first.Kill(); $first.WaitForExit()

    # As Windows opens it when the player signs in, and then the player.
    $hidden = Open '--background'
    Start-Sleep -Seconds 8
    $hidden.Refresh()
    if ($hidden.HasExited) { throw "In the background it ends by itself with code $($hidden.ExitCode)." }
    if ($hidden.MainWindowHandle -ne 0) { throw 'In the background it shows a window.' }
    $second = Open 'sorakami:panel'
    if (-not $second.WaitForExit(10000) -or $second.ExitCode -ne 0) { throw 'The copy that the link opens stays open.' }
    Start-Sleep -Seconds 3
    if ($hidden.HasExited) { throw 'It ends when the link asks for the panel.' }
    $second = Open
    if (-not $second.WaitForExit(10000)) { throw 'A second copy stays open beside the one in the background.' }
    WaitWindow $hidden

    $hidden.Kill(); $hidden.WaitForExit()

    # An update, from one copy to another. Only what is published is a single file that can be moved.
    if (-not (Test-Path (Join-Path (Split-Path $Exe) 'SoraKami.dll'))) {
        [void](New-Item -ItemType Directory $place)
        $program = Join-Path $place 'My SoraKami (1).exe'
        Copy-Item $Exe $program; Copy-Item $Exe "$program.new"
        $before = Start-Process $program -PassThru
        WaitWindow $before
        $next = Open '--replace', "`"$program`"", $before.Id
        Start-Sleep -Seconds 5
        if ($next.HasExited -or -not (Test-Path "$program.new")) { throw 'The new version does not wait for the old one to end.' }
        $before.Kill()
        if (-not $next.WaitForExit(30000) -or $next.ExitCode -ne 0) { throw 'The new version could not take the place of the old one.' }
        if ((Test-Path "$program.new") -or -not (Test-Path "$program.old")) { throw 'The versions are not where they should be.' }
        $after = Get-Process | Where-Object Path -eq $program | Select-Object -First 1
        if (-not $after) { throw 'After an update nothing is open.' }
        $null = $after.Handle
        WaitWindow $after
        'It gives way to a new version.'
    }
    'It opens, waits out of sight, closes, keeps to one copy and does not let others in.'
}
finally {
    foreach ($p in $warned, $wrong, $demo, $second, $asked, $next, $before, $after, $hidden, $first) { if ($p -and -not $p.HasExited) { $p.Kill() } }
    Remove-Item $fake -ErrorAction SilentlyContinue
}
