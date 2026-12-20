# Offline entry-point checks. All system and receipt reads are synthetic.
$ErrorActionPreference='Stop'
$scriptFile=Join-Path (Split-Path -Parent $PSScriptRoot) 'scripts\boot-evidence.ps1'
$folder=Join-Path (Split-Path -Parent $PSScriptRoot) ('work\evidence-fixture-'+[guid]::NewGuid().ToString('N'))
$record=Join-Path $folder 'baseline.json'
$key='a'*32
$first=[datetime]::SpecifyKind([datetime]'2025-01-01',[DateTimeKind]::Utc)
$second=$first.AddDays(1)
function Get-CimInstance {
    if($stage -eq 'After' -and $case -ne 'same-boot'){@{LastBootUpTime=$second}}
    else{@{LastBootUpTime=$first}}
}
function Get-ScheduledTask {
    if($stage -eq 'Armed' -or $case -eq 'task'){
        [pscustomobject]@{TaskName="Sinan-Recover-$key";State='Ready';Actions=@(@{Arguments=$key})
            Triggers=@(@{CimClass=@{CimClassName='MSFT_TaskBootTrigger'};Enabled=$true})}
    }
}
function Test-Path($LiteralPath){
    if($LiteralPath.EndsWith('armed.bin')){return ($stage -eq 'Armed' -and $case -ne 'no-machine') -or $case -eq 'machine'}
    if($LiteralPath.EndsWith('pending.bin')){return ($stage -eq 'Armed' -and $case -ne 'no-user') -or $case -eq 'user'}
    if($LiteralPath.EndsWith('.result')){return $case -eq 'early-result'}
    throw 'Unexpected fixture path'
}
function Get-NetAdapter {[pscustomobject]@{ifIndex=7;InterfaceGuid='fixture';Status='Up';Name='fixture'}}
function Get-NetRoute {
    $metric=if(($stage -eq 'Armed' -and $case -ne 'unchanged') -or $case -eq 'drift'){2}else{1}
    [pscustomobject]@{DestinationPrefix='0.0.0.0/0';NextHop='fixture';RouteMetric=$metric}
    $gateway=if($case -eq 'v6-route'){'fe80::2'}else{'fe80::1'}
    [pscustomobject]@{DestinationPrefix='::/0';NextHop=$gateway;RouteMetric=1}
}
function Get-NetIPAddress {}
function Get-DnsClientServerAddress($InterfaceIndex,$AddressFamily){
    $v4=if($case -eq 'v4-order'){'192.0.2.2','192.0.2.1'}else{'192.0.2.1','192.0.2.2'}
    [pscustomobject]@{AddressFamily=2;ServerAddresses=$v4}
    if($AddressFamily -ne 'IPv4'){
        $v6=if($case -eq 'v6-dns'){'2001:db8::2'}else{'2001:db8::1'}
        [pscustomobject]@{AddressFamily=23;ServerAddresses=@($v6)}
    }
}
function Get-NetIPInterface {}
function Get-NetAdapterBinding {@{Enabled=$true}}
function Get-Item($LiteralPath){
    if(!$LiteralPath.EndsWith("$key.result")){throw 'Unknown receipt'}
    $created=$second.AddSeconds(1)
    $modified=$created
    if($case -eq 'old-created'){$created=$first}
    if($case -eq 'old-modified'){$modified=$first}
    @{Name="$key.result";FullName=$LiteralPath;CreationTimeUtc=$created;LastWriteTimeUtc=$modified}
}
function Get-Content($LiteralPath,[switch]$Raw){
    if($LiteralPath.EndsWith("$key.ready")){return 'OK'}
    if($LiteralPath.EndsWith("$key.result")){
        if($case -eq 'original'){return 'Original'}
        return 'Restored'
    }
    if($LiteralPath -eq $record){return [IO.File]::ReadAllText($record)}
    if($LiteralPath -ne "$record.armed" -or $case -eq 'missing'){throw 'Missing fixture'}
    $data=[IO.File]::ReadAllText($LiteralPath) | ConvertFrom-Json
    if($case -eq 'other-run'){$data.runId='other'}
    if($case -eq 'wrong-id'){$data.id='b'*32}
    $data | ConvertTo-Json -Compress
}
function Check-Phase($stage,$case,$expected){
    $global:LASTEXITCODE=0
    $result=& $scriptFile -Phase $stage -Record $record -TaskId $key 2>$null
    $actual=$LASTEXITCODE
    if($actual -ne $expected -or (!$expected -and !$result)){throw "Unexpected status for $stage $case"}
    "PASS $stage $case exit=$actual"
}
$null=[IO.Directory]::CreateDirectory($folder)
try{
    Check-Phase Before clean 0
    foreach($case in 'unchanged','no-machine','no-user','early-result'){
        Check-Phase Armed $case 2
    }
    Check-Phase Armed ready 0
    Check-Phase After restored 0
    Check-Phase After v6-dns 0
    Check-Phase After v4-order 2
    Check-Phase After v6-route 2
    foreach($case in 'original','missing','wrong-id','other-run','same-boot','old-created','old-modified','drift','task','machine','user'){
        Check-Phase After $case 2
    }
}finally{
    # Only remove the two files owned by this invocation. Never recurse into unexpected content.
    [IO.File]::Delete("$record.armed")
    [IO.File]::Delete($record)
    [IO.Directory]::Delete($folder,$false)
}
exit 0
