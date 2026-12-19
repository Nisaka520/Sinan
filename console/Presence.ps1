# Read a snapshot of Windows neighbor state. Emit only enrolled IDs and coarse states.
$ErrorActionPreference='Stop'
$ProgressPreference='SilentlyContinue'
Import-Module NetAdapter,NetTCPIP -ErrorAction Stop

$fields=[Console]::In.ReadLine().Split('|')
if ($fields.Length -ne 4) {throw 'invalid expectation'}
$index=[int]$fields[0]
$guid=[guid]$fields[1]
$source=[ipaddress]$fields[2]
$prefix=[int]$fields[3]
$targets=@{}
while ($null -ne ($line=[Console]::In.ReadLine())) {
    $fields=$line.Split('|')
    if ($targets.Count -ge 256 -or $fields.Length -ne 2 -or $fields[0] -notmatch '^[a-f0-9]{32}$') {throw 'invalid asset'}
    $address=[ipaddress]$fields[1]
    $targets.Add($address.ToString(),$fields[0])
}

function Read-Binding {
    $adapter=Get-NetAdapter -InterfaceIndex $index
    if (@($adapter).Count -ne 1 -or [guid]$adapter.InterfaceGuid -ne $guid -or $adapter.Status -ne 'Up') {throw 'adapter changed'}
    $routes=@(Get-NetRoute -AddressFamily IPv4 -DestinationPrefix '0.0.0.0/0' -PolicyStore ActiveStore |
        Sort-Object { [long]$_.RouteMetric+[long]$_.InterfaceMetric })
    if (!$routes.Count) {throw 'default adapter missing'}
    $metric=[long]$routes[0].RouteMetric+[long]$routes[0].InterfaceMetric
    if ($routes[0].InterfaceIndex -ne $index -or ($routes | Where-Object {
        $_.InterfaceIndex -ne $index -and ([long]$_.RouteMetric+[long]$_.InterfaceMetric) -eq $metric
    })) {throw 'default adapter changed or ambiguous'}
    $local=@(Get-NetIPAddress -InterfaceIndex $index -PolicyStore ActiveStore |
        Where-Object AddressState -eq 'Preferred')
    if (!($local | Where-Object { $_.IPAddress -eq $source.ToString() -and $_.PrefixLength -eq $prefix })) {throw 'source changed'}
    return $local
}

function Get-NetworkAddress([string]$value) {
    $address=[ipaddress]$value
    if ($address.AddressFamily -eq 'InterNetworkV6') { $address.ScopeId=0 }
    return $address
}

function Test-OnLink([ipaddress]$target,[ipaddress]$local,[int]$bits) {
    if ($target.AddressFamily -ne $local.AddressFamily -or $target.Equals($local)) {return $false}
    $a=$target.GetAddressBytes()
    $b=$local.GetAddressBytes()
    if ($bits -lt 1 -or $bits -gt $a.Length*8) {return $false}
    $allZero=$true
    $allOne=$true
    for ($i=0;$i -lt $a.Length;$i++) {
        $used=[Math]::Min(8,[Math]::Max(0,$bits-8*$i))
        $mask=(255 -shl (8-$used)) -band 255
        if (($a[$i] -band $mask) -ne ($b[$i] -band $mask)) {return $false}
        $hostBits=255-$mask
        if ($a[$i] -band $hostBits) {$allZero=$false}
        if (($a[$i] -band $hostBits) -ne $hostBits) {$allOne=$false}
    }
    return ($a.Length -eq 16 -or $bits -ge 31 -or (!$allZero -and !$allOne))
}

$local=@(Read-Binding)
$matched=@{}
$byAddress=@{}
foreach ($value in $targets.Keys) {
    $target=[ipaddress]$value
    if ($local | Where-Object { (Get-NetworkAddress $_.IPAddress).Equals($target) }) {continue}
    if ($local | Where-Object { Test-OnLink $target (Get-NetworkAddress $_.IPAddress) $_.PrefixLength }) {
        $byAddress.Add($value,$targets[$value])
    }
}
if ($byAddress.Count) {
    $neighbors=@()
    try {
        $neighbors=@(Get-NetNeighbor -InterfaceIndex $index -PolicyStore ActiveStore)
    } catch {
        if ($_.CategoryInfo.Category -ne 'ObjectNotFound' -or
            $_.FullyQualifiedErrorId -notlike 'CmdletizationQuery_NotFound_InterfaceIndex,*') {throw}
    }
    foreach ($row in $neighbors) {
        if ($row.InterfaceIndex -ne $index) {continue}
        $address=(Get-NetworkAddress $row.IPAddress).ToString()
        if (!$byAddress.ContainsKey($address)) {continue}
        $id=$byAddress[$address]
        # An ambiguous result, incomplete resolution or an unreachable entry conveys no positive evidence.
        if ($matched.ContainsKey($id)) {$matched[$id]='';continue}
        $matched[$id]=switch ([string]$row.State) {
            'Reachable' {'recent'}
            {$_ -in 'Stale','Delay','Probe','Permanent'} {'cached'}
            default {''}
        }
    }
}
$after=@(Read-Binding)
$beforeKey=($local | ForEach-Object { $_.IPAddress+'/'+$_.PrefixLength } | Sort-Object) -join '|'
$afterKey=($after | ForEach-Object { $_.IPAddress+'/'+$_.PrefixLength } | Sort-Object) -join '|'
if ($beforeKey -ne $afterKey) {throw 'interface addresses changed'}
[Console]::Out.WriteLine('presence-v1')
foreach ($id in $matched.Keys) {
    if ($matched[$id]) {[Console]::Out.WriteLine($id+'|'+$matched[$id])}
}
