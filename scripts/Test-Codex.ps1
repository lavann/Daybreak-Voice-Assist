#requires -Version 7.3
# Run the actual installer and a no-op approval through an isolated Codex profile.
# No model inference, account login, remote connection or real Windows action.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Bundle)
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
$root=(Resolve-Path -LiteralPath $Bundle).Path
$original=$env:CODEX_HOME
$profileRoot=(New-Item -ItemType Directory -Force -Path (Join-Path $PSScriptRoot ("../artifacts/codex-test-"+[guid]::NewGuid().ToString("N")))).FullName
$child=$null
try{
    $env:CODEX_HOME=$profileRoot
    & "$root/Register-Daybreak.ps1"
    & "$root/Register-Daybreak.ps1"
    $info=[Diagnostics.ProcessStartInfo]::new((Get-Command codex.exe -CommandType Application|Select-Object -First 1).Source)
    $info.UseShellExecute=$false
    $info.CreateNoWindow=$true
    $info.RedirectStandardInput=$info.RedirectStandardOutput=$true
    $info.WorkingDirectory=$profileRoot
    foreach($arg in 'app-server','--listen','stdio://'){$info.ArgumentList.Add($arg)}
    $child=[Diagnostics.Process]::Start($info)
    function Send-TestPacket($Packet){
        $child.StandardInput.WriteLine(($Packet|ConvertTo-Json -Depth 10 -Compress))
    }
    function Invoke-TestRequest([int]$Id,[string]$Method,$Parameters,[string]$Answer=''){
        $payload=@{jsonrpc='2.0';method=$Method;params=$Parameters}
        if($Id){$payload.id=$Id}
        Send-TestPacket $payload
        if(!$Id){return}
        $answered=$false
        $deadline=[DateTime]::UtcNow.AddSeconds(30)
        while([DateTime]::UtcNow -lt $deadline){
            $line=$child.StandardOutput.ReadLineAsync()
            if(!$line.Wait(30000) -or !$line.Result){throw 'App server unavailable'}
            $reply=$line.Result|ConvertFrom-Json -Depth 80
            if($null -ne $reply.id -and $reply.method){
                $p=$reply.params
                if(!$Answer -or $answered -or $reply.method -ne 'mcpServer/elicitation/request' -or
                    $p.threadId -ne $testThread -or $p.serverName -ne 'daybreak' -or
                    $p.message -notlike '*Test approval only. Nothing on the PC will change.*' -or
                    $Parameters.tool -ne 'daybreak_check_approval' -or $p.requestedSchema.properties.approve.type -ne 'boolean'){
                    throw 'Unexpected request. No approval sent.'
                }
                $answered=$true
                $choice=if($Answer -eq 'decline'){@{action='decline';content=$null}}else{@{action='accept';content=@{approve=$Answer -eq 'yes'}}}
                Send-TestPacket @{jsonrpc='2.0';id=$reply.id;result=$choice}
                continue
            }
            if($reply.id -eq $Id){
                if($reply.error -or ($Answer -and !$answered)){throw "Missing expected reply to $Method"}
                return $reply.result
            }
        }
        throw 'Test timed out'
    }
    $null=Invoke-TestRequest 1 initialize @{clientInfo=@{name='daybreak_test';title='Daybreak test';version='2.0.0'};capabilities=@{experimentalApi=$true}}
    Invoke-TestRequest 0 initialized @{}
    $testThread=(Invoke-TestRequest 2 'thread/start' @{ephemeral=$true;approvalPolicy='on-request';approvalsReviewer='user';sandbox='read-only';cwd=$profileRoot}).thread.id
    $list=Invoke-TestRequest 3 'mcpServerStatus/list' @{threadId=$testThread;limit=100}
    $server=@($list.data|Where-Object name -eq 'daybreak')
    if($server.Count -ne 1 -or $server[0].toolsError){throw 'Missing Daybreak server'}
    $expected='daybreak_status','daybreak_check_approval','daybreak_open_app','daybreak_open_browser','daybreak_search_web','daybreak_browser_control','daybreak_controls','daybreak_click','daybreak_type','daybreak_windows','daybreak_window'
    if(Compare-Object $expected $server[0].tools.PSObject.Properties.Name){throw 'Unexpected Daybreak tools'}
    $seq=4
    foreach($answer in 'decline','unchecked','yes'){
        $response=Invoke-TestRequest $seq 'mcpServer/tool/call' @{threadId=$testThread;server='daybreak';tool='daybreak_check_approval';arguments=@{}} $answer
        if(($response.isError -ne ($answer -ne 'yes')) -or ($answer -eq 'yes' -and $response.content[0].text -notlike '*Approval received*')){throw "Unexpected result for $answer"}
        $seq++
    }
    'PASS installer, repeated registration, 11 tools, same-thread Codex form, decline, unchecked and accepted no-op'
}finally{
    $env:CODEX_HOME=$original
    if($child){
        $child.StandardInput.Close()
        if(!$child.WaitForExit(7000)){throw 'Test app server is still stopping'}
    }
}
