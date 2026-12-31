# 编译示例界面：引用宿主 Portside.exe，生成 bin\HelloUi.dll
# 用法：powershell -ExecutionPolicy Bypass -File .\build.ps1 -HostExe "C:\path\to\Portside.exe"
param([string]$HostExe = "")
$ErrorActionPreference = 'Stop'
if (-not $HostExe) {
    foreach ($guess in @((Join-Path $PSScriptRoot '..\..\..\Portside.exe'), (Join-Path $PSScriptRoot '..\..\..\build\Portside-ui.exe'))) {
        if (Test-Path -LiteralPath $guess) { $HostExe = $guess; break }
    }
}
if (-not $HostExe -or -not (Test-Path -LiteralPath $HostExe)) { throw "请用 -HostExe 指定 Portside.exe 的位置" }
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$bin = Join-Path $PSScriptRoot 'bin'
New-Item -ItemType Directory -Force -Path $bin | Out-Null
& "$fw\csc.exe" /nologo /target:library /platform:x64 /optimize+ /codepage:65001 "/out:$bin\HelloUi.dll" "/r:$HostExe" `
    "/r:$fw\System.dll" "/r:$fw\System.Core.dll" "/r:$fw\System.Xaml.dll" "/r:$fw\WPF\WindowsBase.dll" "/r:$fw\WPF\PresentationCore.dll" "/r:$fw\WPF\PresentationFramework.dll" "$PSScriptRoot\Ui.cs"
if ($LASTEXITCODE) { throw "编译失败" }
"已生成 $bin\HelloUi.dll"
