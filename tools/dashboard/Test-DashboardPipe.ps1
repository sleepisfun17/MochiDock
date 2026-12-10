<#
.SYNOPSIS
  Connects to MochiDock's dashboard pipe (\\.\pipe\MochiDock.Dashboard), prints the JSON state lines it sends and,
  optionally, sends one command and prints the ack.

.DESCRIPTION
  Run it while MochiDock is running (start MochiDock yourself; this script never launches it). It works from a normal,
  non-elevated PowerShell as the same Windows user, once "Local dashboard pipe" is on in Settings > Updates & Data.
  Album art is shortened in the output.

.EXAMPLE
  pwsh -NoProfile -File tools/dashboard/Test-DashboardPipe.ps1
  pwsh -NoProfile -File tools/dashboard/Test-DashboardPipe.ps1 -Command '{"cmd":"set_volume","value":25}' -Lines 3
  pwsh -NoProfile -File tools/dashboard/Test-DashboardPipe.ps1 -Command '{"cmd":"custom_action","actionId":"show:Weather"}'
#>
param(
    [string]$PipeName = 'MochiDock.Dashboard',
    [int]$Lines = 5,
    [string]$Command = '',
    [int]$TimeoutMs = 5000
)
$ErrorActionPreference = 'Stop'

$pipe = [System.IO.Pipes.NamedPipeClientStream]::new('.', $PipeName, [System.IO.Pipes.PipeDirection]::InOut, [System.IO.Pipes.PipeOptions]::Asynchronous)
try {
    try { $pipe.Connect($TimeoutMs) }
    catch { Write-Error "Could not connect to \\.\pipe\$PipeName within $TimeoutMs ms. Is MochiDock running with Settings > Updates & Data > Local dashboard pipe on? ($($_.Exception.Message))" }
    Write-Host "Connected to \\.\pipe\$PipeName" -ForegroundColor Green

    $utf8 = [System.Text.UTF8Encoding]::new($false)
    $reader = [System.IO.StreamReader]::new($pipe, $utf8)
    $writer = [System.IO.StreamWriter]::new($pipe, $utf8)
    $writer.AutoFlush = $true
    $writer.NewLine = "`n"

    function Read-PipeLine {
        $task = $reader.ReadLineAsync()
        if (-not $task.Wait($TimeoutMs)) { throw "No line within $TimeoutMs ms." }
        $task.Result
    }

    function Show-PipeLine([string]$line) {
        if ($null -eq $line) { Write-Host '(pipe closed)' -ForegroundColor Yellow; return $false }
        $obj = $line | ConvertFrom-Json
        if ($obj.type -eq 'state' -and $obj.media.thumbnailBase64) {
            $obj.media.thumbnailBase64 = "<$($obj.media.thumbnailBase64.Length) Base64 chars>"
        }
        $obj | ConvertTo-Json -Depth 5 -Compress | Write-Host
        return $true
    }

    # The first line is the immediate snapshot.
    $first = Read-PipeLine
    if (-not (Show-PipeLine $first)) { exit 1 }
    $snapshot = $first | ConvertFrom-Json
    foreach ($section in 'media', 'system', 'status') {
        if (-not $snapshot.PSObject.Properties[$section]) { Write-Error "Snapshot has no '$section' object." }
    }
    Write-Host 'Snapshot OK (media, system, status present).' -ForegroundColor Green

    if ($Command) {
        $writer.WriteLine($Command)
        # States keep arriving; read until the ack shows up.
        for ($i = 0; $i -lt 50; $i++) {
            $line = Read-PipeLine
            if ($null -eq $line) { break }
            $obj = $line | ConvertFrom-Json
            if ($obj.type -eq 'ack') { Write-Host "Ack: $line" -ForegroundColor Cyan; break }
        }
    }

    # Further states arrive only when something changes (a playing track changes about every 0.15 s).
    for ($i = 1; $i -lt $Lines; $i++) {
        try { if (-not (Show-PipeLine (Read-PipeLine))) { break } }
        catch { Write-Host "No further state within $TimeoutMs ms (nothing changed)." -ForegroundColor DarkGray; break }
    }
}
finally {
    $pipe.Dispose()
}
