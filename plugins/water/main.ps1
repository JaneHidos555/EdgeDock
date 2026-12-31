# 点一行时，Portside 会带着那一行的 run 参数再运行一次这个文件。
param([string]$do)
$set = if ($env:PORTSIDE_SETTINGS) { $env:PORTSIDE_SETTINGS | ConvertFrom-Json }
function Pick($value, $default) { if ($null -ne $value) { [int]$value } else { $default } }
$every = Pick $set.every 45
$goal = Pick $set.goal 8
$from = Pick $set.from 9
$to = Pick $set.to 22

$now = Get-Date
$today = $now.ToString('yyyy-MM-dd')
$file = Join-Path $env:PORTSIDE_DATA 'water.json'
$old = if (Test-Path $file) { Get-Content $file -Raw | ConvertFrom-Json }
# 记下来的只有三样：哪一天、喝了几杯、从什么时候开始算下一次。
$cups = if ($old -and $old.day -eq $today) { [int]$old.cups } else { 0 }
$since = if ($old) { [datetime]::Parse($old.since) } else { $now }
if ($do -eq 'drink') { $cups++; $since = $now }
if ($do -eq 'undo' -and $cups -gt 0) { $cups-- }

$start = $now.Date.AddHours($from)
$end = $now.Date.AddHours($(if ($to -gt $from) { $to } else { 24 }))
if ($since -lt $start -and $now -ge $start) { $since = $start }
if (-not $old -or $do -or $old.day -ne $today) {
    @{ day = $today; cups = $cups; since = $since.ToString('o') } | ConvertTo-Json | Set-Content $file
}

function Unix($t) { ([DateTimeOffset]$t).ToUnixTimeSeconds() }
$due = $since.AddMinutes($every)
$tomorrow = $now.Date.AddDays(1).AddHours($from)
$drink = @{ key = 'drink'; title = '喝了一杯'; glyph = 'EB42'; run = 'drink'; button = $true }
$undo = @{ key = 'undo'; title = '多记了，减一杯'; glyph = 'E7A7'; run = 'undo'; button = $true }

# until 让 Portside 自己倒数；wake 是下次什么时候再运行；remind 会弹出提醒，面板收起时也会。
if ($cups -ge $goal) {
    $row = @{ key = 'now'; title = '今天喝够了'; sub = "$cups / $goal 杯"; glyph = 'E73E'; wake = Unix $tomorrow }
} elseif ($now -lt $start) {
    $row = @{ key = 'now'; title = "$from 点开始提醒"; sub = "$cups / $goal 杯"; glyph = 'EB42'; wake = Unix $start }
} elseif ($now -ge $end -or $due -ge $end) {
    $row = @{ key = 'now'; title = '今天不再提醒'; sub = "$cups / $goal 杯"; glyph = 'EB42'; wake = Unix $tomorrow }
} elseif ($now -lt $due) {
    $row = @{ key = 'now'; title = "喝水 $cups / $goal 杯"; glyph = 'EB42'; until = Unix $due; from = Unix $since }
} else {
    # 没有喝的话，隔同样久再提醒一次：key 换了，就是新的一次。
    $times = [math]::Floor(($now - $due).TotalMinutes / $every)
    $row = @{ key = "due$times"; title = '该喝水了'; sub = "$cups / $goal 杯"; glyph = 'EB42'; run = 'drink'; remind = '该喝水了，点一下记一杯'; wake = Unix $due.AddMinutes($every * ($times + 1)) }
}
$rows = @($row, $drink)
if ($cups -gt 0) { $rows += $undo }
@{ rows = $rows } | ConvertTo-Json -Depth 4 -Compress