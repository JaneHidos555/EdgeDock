$rows = @([IO.DriveInfo]::GetDrives() | Where-Object { $_.IsReady -and $_.DriveType -eq 'Fixed' } | ForEach-Object {
    $free = $_.AvailableFreeSpace / 1GB
    $low = $_.AvailableFreeSpace -lt $_.TotalSize * 0.1
    $name = if ($_.VolumeLabel) { $_.VolumeLabel } else { '本地磁盘' }
    @{
        title = "$name ($($_.Name.TrimEnd('\')))"
        sub   = '剩 {0:N0} GB' -f $free
        glyph = if ($low) { 'E7BA' } else { 'EDA2' }
        open  = $_.Name
    }
})
@{ rows = $rows } | ConvertTo-Json -Depth 4 -Compress