# Read the local IPv4 routing decision with and without the intended source.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
Import-Module NetTCPIP -ErrorAction Stop
$fields = [Console]::In.ReadLine().Split('|')
if ($fields.Length -ne 2) {throw 'invalid expectation'}
$source, $destination = foreach ($field in $fields) {
    $address = [ipaddress]$field
    if ($address.AddressFamily -ne 'InterNetwork' -or $address.ToString() -cne $field) {throw 'invalid IPv4'}
    $address.ToString()
}
function Format-Decision($decision) {
    $addresses = @($decision | Where-Object {$_.CimClass.CimClassName -eq 'MSFT_NetIPAddress'})
    $routes = @($decision | Where-Object {$_.CimClass.CimClassName -eq 'MSFT_NetRoute'})
    if ($decision.Count -ne 2 -or $addresses.Count -ne 1 -or $routes.Count -ne 1 -or
        $addresses[0].InterfaceIndex -ne $routes[0].InterfaceIndex -or $addresses[0].SkipAsSource -or
        $addresses[0].AddressState -ne 'Preferred') {throw 'unknown route'}
    $route = $routes[0]
    $addresses[0].IPAddress, $route.InterfaceIndex, $route.NextHop -join '|'
}
$default = @(Find-NetRoute -RemoteIPAddress $destination)
$bound = @(Find-NetRoute -RemoteIPAddress $destination -LocalIPAddress $source)
[Console]::Out.WriteLine((Format-Decision $default))
[Console]::Out.WriteLine((Format-Decision $bound))
