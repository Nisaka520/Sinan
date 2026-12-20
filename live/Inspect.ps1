# Read-only. Runs from an embedded resource in the Windows build.
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=New-Object System.Text.UTF8Encoding($false)
$env:PSModulePath=[IO.Path]::Combine($PSHOME,'Modules')
Import-Module NetAdapter,NetTCPIP,DnsClient -ErrorAction Stop
function Get-CurrentNetworkSnapshot([int]$Index) {
$table=@(Get-NetRoute -AddressFamily IPv4 -PolicyStore ActiveStore)
$all=@($table | Where-Object DestinationPrefix -eq '0.0.0.0/0')
if(!$Index -and $all.Count){ $Index=($all|Sort-Object {$_.RouteMetric+$_.InterfaceMetric}|Select-Object -First 1).InterfaceIndex }
if(!$Index){throw 'No default route'}
$a=Get-NetAdapter -InterfaceIndex $Index
$binding=Get-NetIPInterface -AddressFamily IPv4 -InterfaceIndex $Index
$ip=@(Get-NetIPAddress -InterfaceIndex $Index -AddressFamily IPv4)
$reg=Get-ItemProperty -LiteralPath ('HKLM:\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\'+$a.InterfaceGuid)
$dnsclient=Get-DnsClient -InterfaceIndex $Index
$dns=@((Get-DnsClientServerAddress -AddressFamily IPv4 -InterfaceIndex $Index).ServerAddresses|Where-Object {$_})
$static=@($reg.NameServer -split '[,;\s]+'|Where-Object {$_})
$dnsSource=($static.Count -gt 0 -and ($static -join ',') -eq ($dns -join ','))
$persist=@(Get-NetRoute -AddressFamily IPv4 -PolicyStore PersistentStore | Where-Object DestinationPrefix -eq '0.0.0.0/0')
function Get-RouteInfo($list){
 foreach($r in $list){
  if($r.InterfaceIndex -eq $Index){
   [ordered]@{ gateway=$r.NextHop; metric=[int]$r.RouteMetric; published=([string]$r.Publish -ne 'No') }
  }
 }
}
$routes6=@(Get-NetRoute -AddressFamily IPv6 -InterfaceIndex $Index -ErrorAction SilentlyContinue|Where-Object DestinationPrefix -eq '::/0'|ForEach-Object NextHop|Sort-Object)
$dns6=@((Get-DnsClientServerAddress -AddressFamily IPv6 -InterfaceIndex $Index -ErrorAction SilentlyContinue).ServerAddresses|Where-Object {$_}|Sort-Object -Unique)
[ordered]@{
 index=[int]$Index
 guid=([guid]$a.InterfaceGuid).ToString('D')
 name=$a.Name
 hardware=($a.HardwareInterface -and !$a.Virtual)
 connected=([string]$a.Status -eq 'Up')
 manual=([string]$binding.Dhcp -eq 'Disabled' -and [string]$ip[0].PrefixOrigin -eq 'Manual')
 addressCount=$ip.Count
 ip=$ip[0].IPAddress
 prefix=[int]$ip[0].PrefixLength
 dns=$dns
 staticDns=$dnsSource
 registration=$(if(!$dnsclient.RegisterThisConnectionsAddress){'none'}elseif($dnsclient.UseSuffixWhenRegistering){'both'}else{'primary'})
 active=@(Get-RouteInfo $all)
 saved=@(Get-RouteInfo $persist)
 otherRoutes=@($all|Where-Object InterfaceIndex -ne $Index).Count
 splitDefault=[bool]($table|Where-Object {$_.DestinationPrefix -in '0.0.0.0/1','128.0.0.0/1'})
 unmanagedLifetime=[bool]($all|Where-Object {$_.InterfaceIndex -eq $Index -and ([string]$_.Protocol -ne 'NetMgmt' -or $_.ValidLifetime -ne [TimeSpan]::MaxValue -or $_.PreferredLifetime -ne [TimeSpan]::MaxValue)})
 v6Gateway=$routes6
 v6Dns=$dns6
} | ConvertTo-Json -Depth 5 -Compress
}

# The adapter index is fixed by the caller before launch. Stdin can request a fresh
# snapshot or close the pipe. It never contains PowerShell source or parameters.
$sequence=0
while ([Console]::ReadLine() -ceq 'read') {
    $sequence++
    $snapshot=Get-CurrentNetworkSnapshot $BoundIndex
    [Console]::WriteLine(('{0}|' -f $sequence)+$snapshot)
}
