# 把每个插件文件夹打包成 zip，并更新社区列表 index.json。收到新插件或改了插件以后运行一次，再一起上传。
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$list = foreach ($dir in Get-ChildItem $PSScriptRoot -Directory | Sort-Object Name) {
    $json = Join-Path $dir.FullName 'plugin.json'
    if (-not (Test-Path $json)) { continue }
    $p = [IO.File]::ReadAllText($json) | ConvertFrom-Json
    if ($p.id -cne $dir.Name) { throw "$($dir.Name)：文件夹名要和 id 一样" }
    $zip = Join-Path $PSScriptRoot "$($p.id).zip"
    if (Test-Path $zip) { Remove-Item $zip }
    [IO.Compression.ZipFile]::CreateFromDirectory($dir.FullName, $zip, 'Optimal', $true)
    [ordered]@{
        id = $p.id; name = $p.name; author = $p.author; version = $p.version; description = $p.description
        win7 = $p.win7 -ne $false; file = "$($p.id).zip"; sha256 = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower()
    }
}
[IO.File]::WriteAllText("$PSScriptRoot\index.json", (ConvertTo-Json @($list) -Depth 4), (New-Object Text.UTF8Encoding $false))
"$(@($list).Count) 个插件"