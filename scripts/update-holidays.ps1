# Updates Japan's dates in data/holidays.json from the Cabinet Office's official list (syukujitsu.csv).
# Used by .github/workflows/holidays.yml; run it locally with: pwsh scripts/update-holidays.ps1
# The file is rewritten only when the dates changed. An unknown holiday name stops the script, so a person can add its translation.
param([string]$Csv, [string]$File = (Join-Path (Split-Path $PSScriptRoot -Parent) 'data/holidays.json'))
$ErrorActionPreference = 'Stop'

[Text.Encoding]::RegisterProvider([Text.CodePagesEncodingProvider]::Instance)
$bytes = if ($Csv) { [IO.File]::ReadAllBytes((Resolve-Path $Csv)) }
    else { (Invoke-WebRequest 'https://www8.cao.go.jp/chosei/shukujitsu/syukujitsu.csv' -TimeoutSec 60).RawContentStream.ToArray() }
$text = [Text.Encoding]::GetEncoding(932).GetString($bytes)

$english = @{
    '元日' = "New Year's Day"; '成人の日' = 'Coming of Age Day'; '建国記念の日' = 'National Foundation Day'
    '天皇誕生日' = "Emperor's Birthday"; '春分の日' = 'Vernal Equinox Day'; '昭和の日' = 'Showa Day'
    '憲法記念日' = 'Constitution Memorial Day'; 'みどりの日' = 'Greenery Day'; 'こどもの日' = "Children's Day"
    '海の日' = 'Marine Day'; '山の日' = 'Mountain Day'; '敬老の日' = 'Respect for the Aged Day'
    '秋分の日' = 'Autumnal Equinox Day'; 'スポーツの日' = 'Sports Day'; '文化の日' = 'Culture Day'
    '勤労感謝の日' = 'Labor Thanksgiving Day'; '振替休日' = 'Substitute Holiday'; '国民の休日' = "Citizens' Holiday"
}

$rows = foreach ($line in $text -split "\r?\n") {
    if ($line -notmatch '^(\d{4})/(\d{1,2})/(\d{1,2}),(.+)$' -or [int]$Matches[1] -lt 2025) { continue }
    [pscustomobject]@{ Date = [datetime]::new([int]$Matches[1], [int]$Matches[2], [int]$Matches[3]); Name = $Matches[4].Trim() }
}
$rows = @($rows | Sort-Object Date)
if ($rows.Count -lt 40) { throw "The official list looks incomplete: $($rows.Count) dates since 2025." }
$named = @{}
foreach ($row in $rows) { $named[$row.Date] = $row.Name }

$holidays = foreach ($row in $rows) {
    $name = $row.Name
    if ($name -eq '休日') {
        # The list calls both kinds "休日": a weekday between two holidays, or the substitute for a holiday on a Sunday.
        $before = $named[$row.Date.AddDays(-1)]; $after = $named[$row.Date.AddDays(1)]
        $between = $before -and $after -and $before -ne '休日' -and $row.Date.AddDays(-1).DayOfWeek -ne 'Sunday'
        $name = if ($between) { '国民の休日' } else { '振替休日' }
    }
    if (-not $english.ContainsKey($name)) { throw "Unknown holiday name '$name' on $($row.Date.ToString('yyyy-MM-dd')): add its English name to this script." }
    '        { "date": "' + $row.Date.ToString('yyyy-MM-dd') + '", "local": "' + $name + '", "en": "' + $english[$name] + '" }'
}
$through = $rows[-1].Date.Year

$old = [IO.File]::ReadAllText($File) -replace "`r`n", "`n"
$block = "    `"jp`": {`n      `"through`": $through,`n      `"holidays`": [`n" + ($holidays -join ",`n") + "`n      ]`n    }"
$pattern = '(?s)    "jp": \{.*?\n    \}'
if (-not [regex]::IsMatch($old, $pattern)) { throw "$File has no Japanese section." }
$new = [regex]::Replace($old, $pattern, { param($m) $block })
if ($new -ceq $old) { Write-Output "Japan's dates are already current (to $through)."; return }

$today = [datetime]::UtcNow.ToString('yyyy-MM-dd')
$new = [regex]::Replace($new, '"updated": "[^"]*"', "`"updated`": `"$today`"")
[IO.File]::WriteAllText($File, $new, [Text.UTF8Encoding]::new($false))
Write-Output "Japan's dates updated (to $through)."
