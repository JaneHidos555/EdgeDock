# Fallback rows: shown by older Portside builds (which ignore the ui field) or when the view cannot open.
# Kept ASCII-only so Windows PowerShell 5.1 reads it the same way with or without a BOM.
[Console]::OutputEncoding = New-Object Text.UTF8Encoding $false
ConvertTo-Json -Compress @(
    [ordered]@{ title = 'Hello from fallback rows'; sub = 'The embedded view needs a Portside with ui support' },
    [ordered]@{ title = 'Open the view'; sub = 'Settings > Plugins > unfold this plugin > Open UI' }
)
