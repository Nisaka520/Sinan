# Fixed, local-only route lookups. Never send addresses or process identifiers back to WebView2.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
Import-Module NetTCPIP,NetAdapter,DnsClient -ErrorAction Stop
$fields=[Console]::In.ReadLine().Split('|')
if ($fields.Length -ne 6 -or $fields[5] -notin 'summary','pairs') {throw 'invalid expectation'}
$idx=[int]$fields[0]
$expected=[guid]$fields[1]
$gateway=[ipaddress]$fields[2]
function Assert-ReferencePath {
    $routes=@(Get-NetRoute -AddressFamily IPv4 -PolicyStore ActiveStore)
    $default=@($routes | Where-Object DestinationPrefix -eq '0.0.0.0/0')
    $split=@($routes | Where-Object {$_.DestinationPrefix -in '0.0.0.0/1','128.0.0.0/1'})
    $adapter=Get-NetAdapter -InterfaceIndex $idx
    $sources=@(Get-NetIPAddress -InterfaceIndex $idx -AddressFamily IPv4 | Where-Object AddressState -eq Preferred)
    $servers=(Get-DnsClientServerAddress -AddressFamily IPv4 -InterfaceIndex $idx).ServerAddresses -join ','
    if ($split.Count -or $default.Count -ne 1 -or $default[0].InterfaceIndex -ne $idx -or
        $default[0].NextHop -ne $gateway.ToString() -or [guid]$adapter.InterfaceGuid -ne $expected -or
        $servers -ne $fields[3] -or $sources.Count -ne 1 -or $sources[0].IPAddress -ne $fields[4]) {throw 'reference changed'}
}
Assert-ReferencePath
$codes=@{'ChatGPT'=0;'Codex'=1;'codex-app-server'=2}
$apps=@{}
foreach ($process in (Get-Process -Name 'ChatGPT','Codex','codex-app-server' -ErrorAction SilentlyContinue)) {
    if ($codes.ContainsKey([string]$process.ProcessName)) {$apps[[int]$process.Id]=$codes[$process.ProcessName]}
}
$open=@()
if ($apps.Count) {
    $open=@(Get-NetTCPConnection | Where-Object State -eq Established)
}
$selected=@($open | Where-Object {$apps.ContainsKey([int]$_.OwningProcess)})
if ($fields[5] -eq 'pairs') {
    # Skip ambiguous local signatures even when another process owns the duplicate.
    $seen=@{}
    $pairs=@()
    foreach ($row in $open) {
        if ($row.LocalAddress -ne $fields[4]) {continue}
        $key=[string]$row.LocalPort+':'+$row.RemotePort
        $seen[$key]++
        $owner=[int]$row.OwningProcess
        if ($apps.ContainsKey($owner)) {$pairs+=@{Key=$key;Owner=$apps[$owner]}}
    }
    $unique=@($pairs | Where-Object {$seen[$_.Key] -eq 1} | Select-Object -First 64)
    $keys=($unique | ForEach-Object {$_.Key}) -join ','
    $owners=($unique | ForEach-Object {$_.Owner}) -join ''
    Assert-ReferencePath
    [Console]::Out.WriteLine([string]($selected.Count-$unique.Count)+'|'+$keys+'|'+$owners)
    return
}
$destinations=@($selected | Select-Object -ExpandProperty RemoteAddress -Unique)
$totals=@{via=0;other=0;v6=0;loop=0;unknown=0}
$byTarget=@{}
foreach ($target in ($destinations | Select-Object -First 32)) {
    $kind='unknown'
    $v6Other=$null
    try {
        $ip=[ipaddress]$target
        if ($ip.IsIPv4MappedToIPv6) {$ip=$ip.MapToIPv4()}
        if ([ipaddress]::IsLoopback($ip)) {$kind='loop'}
        elseif ($ip.AddressFamily -eq 'InterNetworkV6') {
            $kind='v6'
            $best=@(Find-NetRoute -RemoteIPAddress $ip.ToString() | Where-Object {$_.PSObject.Properties.Name -contains 'NextHop'})
            if ($best.Count -eq 1 -and $best[0].InterfaceIndex -gt 0) {$v6Other=[int]($best[0].InterfaceIndex -ne $idx)}
        } else {
            $best=@(Find-NetRoute -RemoteIPAddress $ip.ToString() | Where-Object {$_.PSObject.Properties.Name -contains 'NextHop'})
            if ($best.Count -eq 1 -and $best[0].InterfaceIndex -gt 0) {
                $kind=if ($best[0].NextHop -eq $gateway.ToString() -and $best[0].InterfaceIndex -eq $idx) {'via'}else{'other'}
            }
        }
    }catch{}
    $totals[$kind]++
    $byTarget[$target]=@{Kind=$kind;V6Other=$v6Other}
}
$appStats=@(0..2 | ForEach-Object {
    @{App=$_;via=0;other=0;v6=0;loop=0;unknown=0;udp4=0;udp6=0;V6Other=0}
})
foreach ($row in $selected) {
    $stat=$appStats[$apps[[int]$row.OwningProcess]]
    $answer=$byTarget[[string]$row.RemoteAddress]
    if (!$answer) {
        $stat.unknown++
        $ip=$null
        if ([ipaddress]::TryParse([string]$row.RemoteAddress,[ref]$ip) -and
            $ip.AddressFamily -eq 'InterNetworkV6' -and !$ip.IsIPv4MappedToIPv6 -and ![ipaddress]::IsLoopback($ip)) {
            $stat.V6Other=$null
        }
        continue
    }
    $stat[$answer.Kind]++
    if ($answer.Kind -eq 'v6') {
        if ($null -eq $answer.V6Other) {$stat.V6Other=$null}
        elseif ($null -ne $stat.V6Other) {$stat.V6Other+=$answer.V6Other}
    }
}
if ($apps.Count) {
    try {
        foreach ($row in @(Get-NetUDPEndpoint -ErrorAction Stop)) {
            $owner=[int]$row.OwningProcess
            if (!$apps.ContainsKey($owner)) {continue}
            $ip=[ipaddress]$row.LocalAddress
            if ($ip.IsIPv4MappedToIPv6) {$ip=$ip.MapToIPv4()}
            if ([ipaddress]::IsLoopback($ip)) {continue}
            $stat=$appStats[$apps[$owner]]
            if ($ip.AddressFamily -eq 'InterNetworkV6') {$stat.udp6++}
            else {$stat.udp4++}
        }
    } catch {
        foreach ($stat in $appStats) {$stat.udp4=$null;$stat.udp6=$null}
    }
}
$appInfo=($appStats | ForEach-Object {
    ($_.App,$_.via,$_.other,$_.v6,$_.loop,$_.unknown,$_.udp4,$_.udp6,$_.V6Other | ForEach-Object {
        if ($null -eq $_) {'-'}else{$_}
    }) -join ','
}) -join ';'
$peer='unknown'
$v6info='-|-|-|-|-'
try {
    $all6=@(Get-NetRoute -AddressFamily IPv6 -PolicyStore ActiveStore)
    $routes6=@($all6 | Where-Object DestinationPrefix -eq '::/0')
    $others=@($routes6 | Where-Object InterfaceIndex -ne $idx)
    $halves=@($all6 | Where-Object {$_.DestinationPrefix -in '::/1','8000::/1'})
    $global6=@(Get-NetIPAddress -AddressFamily IPv6 | Where-Object {
        $_.IPAddress -match '^[23][0-9a-f]{3}:' -and $_.AddressState -eq 'Preferred' -and !$_.SkipAsSource
    })
    $active6=@($selected | Where-Object {
        $addr=[ipaddress]$_.RemoteAddress
        $addr.AddressFamily -eq 'InterNetworkV6' -and !$addr.IsIPv4MappedToIPv6 -and ![ipaddress]::IsLoopback($addr)
    })
    $v6info=@($routes6.Count,$others.Count,$halves.Count,$global6.Count,$active6.Count) -join '|'
    if (!$routes6.Count) {$peer='none'}
    elseif ($routes6.Count -eq 1 -and $routes6[0].InterfaceIndex -eq $idx) {
        $addresses=@($gateway.ToString(),$routes6[0].NextHop)
        $entries=@(Get-NetNeighbor -InterfaceIndex $idx | Where-Object {
            $_.IPAddress -in $addresses -and $_.State -in 'Reachable','Stale','Delay','Probe','Permanent' -and
            $_.LinkLayerAddress -match '^([0-9a-f]{2}-){5}[0-9a-f]{2}$' -and $_.LinkLayerAddress -ne '00-00-00-00-00-00'
        })
        if ($entries.Count -eq 2 -and $entries[0].IPAddress -ne $entries[1].IPAddress) {
            $peer=if ($entries[0].LinkLayerAddress -eq $entries[1].LinkLayerAddress) {'same'}else{'different'}
        }
    }
}catch{$peer='unknown'}
Assert-ReferencePath
$remaining=[Math]::Max(0,$destinations.Count-32)
[Console]::Out.WriteLine((@($totals.via,$totals.other,$totals.v6,$totals.loop,$totals.unknown,$remaining,$peer,$v6info,$appInfo) -join '|'))
