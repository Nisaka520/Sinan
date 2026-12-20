# Compare the original interface across boots without writing adapter settings.
[CmdletBinding()]
param([Parameter(Mandatory)][ValidateSet('Before','Armed','After','Compare','Simulate')][string]$Phase,
      [string]$Record, [string]$TaskId)
$ErrorActionPreference='Stop'
function Save-Evidence($path,$value){
    $data=[Text.Encoding]::UTF8.GetBytes(($value | ConvertTo-Json -Compress))
    $stream=[IO.File]::Open($path,'CreateNew','Write','None')
    try{$stream.Write($data,0,$data.Length);$stream.Flush($true)}finally{$stream.Dispose()}
}
function Assert-Armed($task,$expected,$ready,$hasResult){
    if($expected -cnotmatch '\A[a-f0-9]{32}\z' -or $task.TaskName -cne "Sinan-Recover-$expected" -or
       $task.State -notin 'Running','Ready' -or @($task.Actions).Count -ne 1 -or
       $task.Actions[0].Arguments -cne $expected -or $hasResult -or $ready -cne 'OK'){
        throw 'Standby handshake mismatch'
    }
    if(!($task.Triggers | Where-Object { $_.CimClass.CimClassName -eq 'MSFT_TaskBootTrigger' -and $_.Enabled -eq $true })){
        throw 'Missing boot trigger'
    }
}
function Assert-After($base,$armed,$runId,$boot,$digest,$dirty,$receipt,$content){
    if($base.runId -isnot [string] -or $armed.runId -isnot [string] -or $armed.target -isnot [string] -or
       $base.taskId -isnot [string] -or $armed.task -isnot [string] -or $armed.id -isnot [string] -or
       $content -isnot [string] -or $dirty -or !$armed -or !$runId -or $base.runId -cne $runId -or $armed.runId -cne $runId -or
       [long]$base.boot -le 0 -or $armed.boot -cne $base.boot -or [long]$boot -le [long]$base.boot -or
       !$digest -or $digest -cne $base.digest -or $armed.baseline -cne $digest -or
       !$armed.target -or $armed.target -ceq $digest){throw 'Incomplete boot evidence'}
    if($base.taskId -cne $armed.id -or $armed.id -cnotmatch '\A[a-f0-9]{32}\z' -or $armed.task -cne "Sinan-Recover-$($armed.id)" -or
       $receipt.Name -cne "$($armed.id).result" -or $receipt.CreationTimeUtc.Ticks -le [long]$boot -or
       $receipt.LastWriteTimeUtc.Ticks -le [long]$boot -or $content -cnotmatch '\ARestored( |$)'){
        throw 'No matching post-boot restore receipt'
    }
}
function Test-Evidence {
    # Exercise the production predicates without reading the machine or scheduler.
    $id='a'*32
    $task=@{TaskName="Sinan-Recover-$id";State='Ready';Actions=@(@{Arguments=$id})
        Triggers=@(@{CimClass=@{CimClassName='MSFT_TaskBootTrigger'};Enabled=$true})}
    Assert-Armed $task $id 'OK' $false
    $task.State='Running'
    Assert-Armed $task $id 'OK' $false
    $badTasks=@(
        {$t.State='Disabled'}, {$t.Triggers[0].Enabled=$false}, {$t.Triggers[0].CimClass=@{CimClassName='Other'}},
        {$t.Actions=@(@{Arguments='other'})}, {$t.TaskName='other'}, {$inputArgs[2]='Failed'}, {$inputArgs[3]=$true}
    )
    foreach($case in $badTasks){
        $t=$task.Clone()
        $t.Triggers=@($task.Triggers[0].Clone())
        $inputArgs=@($t,$id,'OK',$false)
        & $case
        try{Assert-Armed @inputArgs}catch{continue}
        throw 'Accepted invalid task'
    }
    $base=@{taskId=$id;runId='trial';boot='100';digest='ABC'}
    $armed=@{runId='trial';boot='100';baseline='ABC';target='XYZ';task=$task.TaskName;id=$id}
    $receipt=@{Name="$id.result";CreationTimeUtc=[datetime]201;LastWriteTimeUtc=[datetime]202}
    $valid=@($base,$armed,'trial','200','ABC',$false,$receipt,'Restored')
    Assert-After @valid
    $cases=@(
        {$v[7]=$null}, {$v[7]='RestoredLater'}, {$v[7]='Original'}, {$v[1]=$null}, {$v[2]='other'}, {$v[3]='100'}, {$v[4]='abc'}, {$v[5]=$true},
        {$v[6].Name=('b'*32)+'.result'}, {$v[6].CreationTimeUtc=[datetime]199}, {$v[6].LastWriteTimeUtc=[datetime]199},
        {$v[6].CreationTimeUtc=[datetime]200}, {$v[6].LastWriteTimeUtc=[datetime]200},
        {$v[1].id='b'*32;$v[1].task='Sinan-Recover-'+$v[1].id;$v[6].Name=$v[1].id+'.result'},
        {$v[1].task='Sinan-Recover-'+('b'*32)}, {$v[1].baseline='other'}, {$v[1].target='ABC'}, {$v[1].runId='other'}
    )
    foreach($case in $cases){
        $v=$valid.Clone()
        $v[1]=$armed.Clone()
        $v[6]=$receipt.Clone()
        & $case
        try{Assert-After @v}catch{continue}
        throw 'Accepted invalid evidence'
    }
    "PASS $($cases.Count+$badTasks.Count+3) simulated evidence checks"
}
if($Phase -eq 'Simulate'){Test-Evidence;return}
try{
    if(!$Record){throw 'Record required'}
    $Record=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Record)
    $runId=[IO.Directory]::GetParent($Record).Name
    $root=Join-Path $env:ProgramFiles 'Sinan Network Recovery'
    $boot=(Get-CimInstance Win32_OperatingSystem).LastBootUpTime.ToUniversalTime().Ticks.ToString()
    $tasks=@(Get-ScheduledTask -TaskPath '\' | Where-Object TaskName -like 'Sinan-Recover-*')
    $pending=Test-Path -LiteralPath "$env:ProgramFiles\Sinan Network Recovery\armed.bin"
    $userPending=Test-Path -LiteralPath "$env:LOCALAPPDATA\RouteDeck\Live\pending.bin"
    if($Phase -eq 'Before'){
        $nic=@(Get-NetAdapter -Physical | Where-Object { $_.Status -eq 'Up' -and (Get-NetRoute -InterfaceIndex $_.ifIndex -AddressFamily IPv4 | Where-Object DestinationPrefix -eq '0.0.0.0/0') })
    }else{
        $base=Get-Content -LiteralPath $Record -Raw | ConvertFrom-Json
        $nic=@(Get-NetAdapter -Physical | Where-Object { $_.InterfaceGuid -eq $base.guid -and $_.Status -eq 'Up' })
    }
    if($nic.Count -ne 1){throw 'Expected one active physical adapter with a unique identity'}
    $index=$nic[0].ifIndex
    $state=[ordered]@{
        ip=@(Get-NetIPAddress -InterfaceIndex $index -AddressFamily IPv4 | Sort-Object IPAddress | Select-Object IPAddress,PrefixLength)
        routes=@(Get-NetRoute -InterfaceIndex $index | Where-Object DestinationPrefix -in '0.0.0.0/0','::/0' | Sort-Object NextHop | Select-Object DestinationPrefix,NextHop,RouteMetric)
        # Match State.V6Same. Dynamic IPv6 resolvers are diagnostic only.
        # Keep the full IPv4 sequence in the digest, including server order.
        dns=@(Get-DnsClientServerAddress -InterfaceIndex $index -AddressFamily IPv4 | Select-Object AddressFamily,ServerAddresses)
        interfaces=@(Get-NetIPInterface -InterfaceIndex $index | Sort-Object AddressFamily | Select-Object AddressFamily,Dhcp,InterfaceMetric,AutomaticMetric)
        ipv6=(Get-NetAdapterBinding -Name $nic[0].Name -ComponentID ms_tcpip6).Enabled
    }
    $bytes=[Text.Encoding]::UTF8.GetBytes(($state | ConvertTo-Json -Depth 6 -Compress))
    $digest=[Convert]::ToBase64String([Security.Cryptography.SHA256]::Create().ComputeHash($bytes))
    if($Phase -eq 'Armed'){
        if($base.taskId -cne $TaskId -or $base.runId -cne $runId -or $boot -ne $base.boot -or $tasks.Count -ne 1 -or !$pending -or !$userPending -or
           $digest -ceq $base.digest -or $TaskId -cnotmatch '\A[a-f0-9]{32}\z'){throw 'No distinct protected change'}
        Assert-Armed $tasks[0] $TaskId (Get-Content -LiteralPath "$root\$TaskId.ready" -Raw) (Test-Path -LiteralPath "$root\$TaskId.result")
        Save-Evidence "$Record.armed" @{runId=$runId;boot=$boot;task=$tasks[0].TaskName;id=$TaskId;baseline=$base.digest;target=$digest}
        return 'Protected change observed. This check does not extend the rollback timer.'
    }
    if($Phase -eq 'After'){
        $armed=Get-Content -LiteralPath "$Record.armed" -Raw | ConvertFrom-Json
        if($armed.id -isnot [string] -or $armed.id -cnotmatch '\A[a-f0-9]{32}\z'){throw 'Invalid task ID'}
        $receipt=Get-Item -LiteralPath "$root\$($armed.id).result"
        Assert-After $base $armed $runId $boot $digest ($tasks.Count -or $pending -or $userPending) $receipt (Get-Content -LiteralPath $receipt.FullName -Raw)
        return 'PASS post-boot recovery receipt, original profile and cleanup'
    }
    if($tasks.Count -or $pending -or $userPending){throw 'Recovery state still pending'}
    if($Phase -eq 'Before'){
        Save-Evidence $Record @{taskId=$TaskId;runId=$runId;boot=$boot;guid=$nic[0].InterfaceGuid.ToString();index=$index;digest=$digest}
        return 'Baseline saved. No network changes.'
    }
    if($base.boot -ne $boot -or $digest -cne $base.digest){throw 'Network or session changed'}
    'PASS original network profile and recovery cleanup'
}catch{
    [Console]::Error.WriteLine("Evidence check failed ($Phase).")
    exit 2
}
