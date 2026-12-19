# Fixed, local-only route lookups. Never send addresses or process identifiers back to WebView2.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
Import-Module NetTCPIP,NetAdapter,DnsClient -ErrorAction Stop
$fields=[Console]::In.ReadLine().Split('|')
if ($fields.Length -ne 4) {throw 'invalid expectation'}
$idx=[int]$fields[0]
$expected=[guid]$fields[1]
$gateway=[ipaddress]$fields[2]
function Assert-ReferencePath {
    $routes=@(Get-NetRoute -AddressFamily IPv4 -PolicyStore ActiveStore)
    $default=@($routes | Where-Object DestinationPrefix -eq '0.0.0.0/0')
    $split=@($routes | Where-Object {$_.DestinationPrefix -in '0.0.0.0/1','128.0.0.0/1'})
    $adapter=Get-NetAdapter -InterfaceIndex $idx
    $servers=(Get-DnsClientServerAddress -AddressFamily IPv4 -InterfaceIndex $idx).ServerAddresses -join ','
    if ($split.Count -or $default.Count -ne 1 -or $default[0].InterfaceIndex -ne $idx -or
        $default[0].NextHop -ne $gateway.ToString() -or [guid]$adapter.InterfaceGuid -ne $expected -or
        $servers -ne $fields[3]) {throw 'reference changed'}
}
Assert-ReferencePath
$apps=@(Get-Process -Name 'ChatGPT','Codex','codex-app-server' -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Id)
$destinations=@()
if ($apps.Count) {
    $destinations=@(Get-NetTCPConnection | Where-Object {$_.State -eq 'Established' -and $_.OwningProcess -in $apps} |
        Select-Object -ExpandProperty RemoteAddress -Unique)
}
$via=0
$other=0
$v6=0
$loop=0
$unknown=0
foreach ($target in ($destinations | Select-Object -First 32)) {
    try {
        $ip=[ipaddress]$target
        if ($ip.IsIPv4MappedToIPv6) {$ip=$ip.MapToIPv4()}
        if ([ipaddress]::IsLoopback($ip)) {$loop++;continue}
        if ($ip.AddressFamily -eq 'InterNetworkV6') {$v6++;continue}
        $best=@(Find-NetRoute -RemoteIPAddress $ip.ToString() | Where-Object {$_.PSObject.Properties.Name -contains 'NextHop'})
        if ($best.Count -ne 1) {$unknown++;continue}
        if ($best[0].NextHop -eq $gateway.ToString() -and $best[0].InterfaceIndex -eq $idx) {$via++}else{$other++}
    }catch{$unknown++}
}
$peer='unknown'
try {
    $routes6=@(Get-NetRoute -AddressFamily IPv6 -PolicyStore ActiveStore | Where-Object DestinationPrefix -eq '::/0')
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
[Console]::Out.WriteLine((@($via,$other,$v6,$loop,$unknown,$remaining,$peer) -join '|'))
