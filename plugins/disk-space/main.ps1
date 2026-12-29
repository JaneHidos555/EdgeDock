# 设置里选的东西在 PORTSIDE_SETTINGS 里。旧版 Portside 没有这一项，所以都留了默认值。
$set = if ($env:PORTSIDE_SETTINGS) { $env:PORTSIDE_SETTINGS | ConvertFrom-Json }
$limit = if ($set.low) { $set.low } else { 10 }
$types = if ($set.usb) { 'Fixed', 'Removable' } else { 'Fixed' }

$rows = @([IO.DriveInfo]::GetDrives() | Where-Object { $types -contains $_.DriveType -and $_.IsReady } | ForEach-Object {
    $free = $_.AvailableFreeSpace
    $low = $free -lt $_.TotalSize * $limit / 100
    $name = if ($_.VolumeLabel) { $_.VolumeLabel } else { '本地磁盘' }
    @{
        title = "$name ($($_.Name.TrimEnd('\')))"
        sub   = if ($set.show -eq 'used') { '已用 {0:N0}%' -f (100 - 100 * $free / $_.TotalSize) } else { '剩 {0:N0} GB' -f ($free / 1GB) }
        short = "$($_.Name.Substring(0, 1)) 盘"
        percent = [math]::Round(100 - 100 * $free / $_.TotalSize)
        warn  = $low
        glyph = if ($low) { 'E7BA' } else { 'EDA2' }
        open  = $_.Name
    }
})
@{ rows = $rows } | ConvertTo-Json -Depth 4 -Compress