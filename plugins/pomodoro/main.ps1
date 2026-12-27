# 点一行时，Portside 会带着那一行的 run 参数再运行一次这个文件。
param([string]$do, [int]$minutes)
$file = Join-Path $env:PORTSIDE_DATA 'end.txt'
if ($do -eq 'start') { (Get-Date).AddMinutes($minutes).ToString('o') | Set-Content $file }
if ($do -eq 'stop' -and (Test-Path $file)) { Remove-Item $file }

if (Test-Path $file) {
    $left = [datetime]::Parse((Get-Content $file)) - (Get-Date)
    if ($left.TotalSeconds -gt 0) {
        $rows = @(@{ key = 'now'; title = '点一下停止'; sub = "还剩 $([math]::Ceiling($left.TotalMinutes)) 分钟"; glyph = 'E71A'; run = 'stop' })
    } else {
        $rows = @(@{ key = 'now'; title = '时间到了，点一下收起'; glyph = 'E73E'; run = 'stop' })
    }
} else {
    $rows = @(
        @{ title = '开始专注'; sub = '25 分钟'; glyph = 'E768'; run = @('start', '25') },
        @{ title = '休息一下'; sub = '5 分钟'; glyph = 'EC32'; run = @('start', '5') }
    )
}
@{ rows = $rows } | ConvertTo-Json -Depth 4 -Compress