# 点一行时，Portside 会带着那一行的 run 参数再运行一次这个文件。
param([string]$do, [int]$minutes)
# 设置里选的东西在 PORTSIDE_SETTINGS 里。旧版 Portside 没有这一项，所以都留了默认值。
$set = if ($env:PORTSIDE_SETTINGS) { $env:PORTSIDE_SETTINGS | ConvertFrom-Json }
$focus = if ($set.focus) { $set.focus } else { 25 }
$rest = if ($set.rest) { $set.rest } else { 5 }
$file = Join-Path $env:PORTSIDE_DATA 'end.txt'
# 文件里两行：什么时候结束，一共几分钟。
if ($do -eq 'start') { (Get-Date).AddMinutes($minutes).ToString('o'), $minutes | Set-Content $file }
if ($do -eq 'stop' -and (Test-Path $file)) { Remove-Item $file }

if (Test-Path $file) {
    $line = @(Get-Content $file)
    $end = [datetime]::Parse($line[0])
    $left = $end - (Get-Date)
    $until = ([DateTimeOffset]$end).ToUnixTimeSeconds()
    $total = if ($line.Count -gt 1) { [int]$line[1] } else { $focus }
    if ($left.TotalSeconds -gt 0) {
        # until 和 from 让 Portside 自己一秒一秒地倒数，button 是卡片右边的按钮。
        $rows = @(
            @{ key = 'now'; title = '计时中'; sub = "还剩 $([math]::Ceiling($left.TotalMinutes)) 分钟"; glyph = 'E916'; until = $until; from = $until - 60 * $total },
            @{ title = '停止'; glyph = 'E73B'; run = 'stop'; button = $true }
        )
    } else {
        $rows = @(
            @{ key = 'now'; title = '时间到了'; sub = '休息一下吧'; glyph = 'E73E' },
            @{ title = '好的'; glyph = 'E73E'; run = 'stop'; button = $true }
        )
    }
} else {
    $rows = @(
        @{ key = 'now'; title = '番茄钟'; sub = "$focus 分钟"; glyph = 'E916' },
        @{ title = '开始专注'; sub = "$focus 分钟"; glyph = 'F5B0'; run = @('start', "$focus"); button = $true },
        @{ title = '休息一下'; sub = "$rest 分钟"; glyph = 'EC32'; run = @('start', "$rest"); button = $true }
    )
}
@{ rows = $rows } | ConvertTo-Json -Depth 4 -Compress