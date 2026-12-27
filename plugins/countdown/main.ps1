# 日期存在 Portside 给插件准备的文件夹里，更新插件时不会丢。
$file = Join-Path $env:PORTSIDE_DATA '日期.txt'
if (-not (Test-Path $file)) {
    "$((Get-Date).Year + 1)-01-01 元旦" | Set-Content $file -Encoding UTF8
}

$today = (Get-Date).Date
$rows = @(Get-Content $file -Encoding UTF8 | ForEach-Object {
    $day = [datetime]::MinValue
    $part = $_.Trim() -split '\s+', 2
    if ($part.Count -eq 2 -and [datetime]::TryParse($part[0], [ref]$day)) {
        $n = ($day.Date - $today).Days
        $text = if ($n -gt 0) { "还有 $n 天" } elseif ($n -eq 0) { '就是今天' } else { "过了 $(-$n) 天" }
        [pscustomobject]@{ title = $part[1]; sub = $text; n = $n }
    }
} | Sort-Object { if ($_.n -lt 0) { 100000 - $_.n } else { $_.n } })

$rows += [pscustomobject]@{ title = '修改日期…'; glyph = 'E70F'; open = $file }
@{ rows = $rows } | ConvertTo-Json -Depth 4 -Compress