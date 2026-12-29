# 一直开着的插件（plugin.json 里写了 "stay": true）。
# 有变化就打印一行 JSON；用户拖了滑块、点了开关，Portside 会从标准输入发来一行 JSON。
Add-Type -Namespace Win -Name Mouse -MemberDefinition @"
[DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] public static extern bool Get(int what, int a, ref int value, int save);
[DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] public static extern bool Get3(int what, int a, int[] value, int save);
[DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] public static extern bool Set(int what, int a, IntPtr value, int save);
[DllImport("user32.dll")] public static extern int GetDoubleClickTime();
"@

function Get-Rows {
    $speed = 0; [void][Win.Mouse]::Get(0x70, 0, [ref]$speed, 0)
    $lines = 0; [void][Win.Mouse]::Get(0x68, 0, [ref]$lines, 0)
    $exact = New-Object int[] 3; [void][Win.Mouse]::Get3(3, 0, $exact, 0)
    $time = [Win.Mouse]::GetDoubleClickTime()
    $double = if ($time -ge 700) { '800' } elseif ($time -ge 400) { '500' } else { '300' }
    $rows = @(
        @{ key = 'speed'; type = 'number'; title = '指针速度'; min = 1; max = 20; value = $speed }
        @{ key = 'lines'; type = 'number'; title = '滚轮一格滚几行'; min = 1; max = 20; value = $lines; unit = '行' }
        @{ key = 'double'; type = 'choice'; title = '双击速度'; value = $double; options = @(
            @{ value = '800'; name = '慢' }, @{ value = '500'; name = '标准' }, @{ value = '300'; name = '快' }) }
        @{ key = 'exact'; type = 'switch'; title = '提高指针精确度'; value = $exact[2] -ne 0 }
    )
    ConvertTo-Json @{ rows = $rows } -Depth 5 -Compress
}

function Set-One($key, $value, $done) {
    # 拖动时先试着变，松手（done）才存下来
    $save = if ($done) { 3 } else { 0 }
    switch ($key) {
        'speed'  { [void][Win.Mouse]::Set(0x71, 0, [IntPtr][int]$value, $save) }
        'lines'  { [void][Win.Mouse]::Set(0x69, [int]$value, [IntPtr]::Zero, $save) }
        'double' { [void][Win.Mouse]::Set(0x20, [int]$value, [IntPtr]::Zero, $save) }
        'exact'  { $v = if ($value) { 6, 10, 1 } else { 0, 0, 0 }; [void][Win.Mouse]::Get3(4, 0, [int[]]$v, $save) }
    }
}

$in = New-Object IO.StreamReader ([Console]::OpenStandardInput())
$next = $in.ReadLineAsync(); $last = ''; $open = $true
while ($true) {
    # 别处改了也能看到；面板收起时就安静等着
    $now = Get-Rows
    if ($now -ne $last) { [Console]::Out.WriteLine($now); $last = $now }
    $wait = if ($open) { 2000 } else { -1 }
    if (-not $next.Wait($wait)) { continue }
    if ($null -eq $next.Result) { break }   # 输入结束：该退出了
    $m = $next.Result | ConvertFrom-Json; $next = $in.ReadLineAsync()
    if ($m.type -eq 'show') { $open = $m.open }
    if ($m.type -eq 'set') { Set-One $m.key $m.value $m.done }
}