# 设置里选的东西在 PORTSIDE_SETTINGS 里。旧版 Portside 没有这一项，所以都留了默认值。
$set = if ($env:PORTSIDE_SETTINGS) { $env:PORTSIDE_SETTINGS | ConvertFrom-Json }
$past = if ($set) { $set.past } else { $true }

# 1.0 版把日期写在这个文件里，设置里还没有日期时继续用它。
$file = Join-Path $env:PORTSIDE_DATA '日期.txt'
$lines = @($set.days | Where-Object { $_ })
if ($lines.Count -eq 0 -and (Test-Path $file)) { $lines = @(Get-Content $file -Encoding UTF8) }
if ($lines.Count -eq 0) { $lines = @("$((Get-Date).Year + 1)-01-01 元旦") }

$today = (Get-Date).Date
$rows = @($lines | ForEach-Object {
    $day = [datetime]::MinValue
    $part = $_.Trim() -split '\s+', 2
    if ($part.Count -eq 2 -and [datetime]::TryParse($part[0], [ref]$day)) {
        $n = ($day.Date - $today).Days
        $text = if ($n -gt 0) { "还有 $n 天" } elseif ($n -eq 0) { '就是今天' } else { "过了 $(-$n) 天" }
        if ($n -ge 0 -or $past) { [pscustomobject]@{ title = $part[1]; sub = $text; n = $n } }
    } elseif ($_.Trim()) {
        [pscustomobject]@{ title = $_.Trim(); sub = '日期看不懂'; glyph = 'E7BA'; n = 99999 }
    }
} | Sort-Object { if ($_.n -lt 0) { 100000 - $_.n } else { $_.n } })

@{ rows = $rows } | ConvertTo-Json -Depth 4 -Compress