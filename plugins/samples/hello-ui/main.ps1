# 旧宿主（不认识 ui 字段）或者界面打不开时，Portside 会运行这个脚本并显示它输出的行。
[Console]::OutputEncoding = New-Object Text.UTF8Encoding $false
ConvertTo-Json -Compress @(
    [ordered]@{ title = '你好，这是备用行'; sub = '界面需要支持 ui 的 Portside' },
    [ordered]@{ title = '打开方式'; sub = '设置 → 插件 → 展开这个插件的设置 → 打开界面' }
)
