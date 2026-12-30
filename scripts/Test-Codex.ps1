#requires -Version 7.3
# Only the temporary profile is modified. No chat or model request is made.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Bundle)
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
$root=(Resolve-Path -LiteralPath $Bundle).Path
if(!(Test-Path -LiteralPath "$root/plugins/daybreak-voice/bin/Daybreak.VoiceAssist.exe")){throw 'Pass the extracted release directory'}
$cli=(Get-Command codex.exe -CommandType Application|Select-Object -First 1).Source
$original=$env:CODEX_HOME
$profileRoot=(New-Item -ItemType Directory -Force -Path (Join-Path $PSScriptRoot ("../artifacts/voice-test-"+[guid]::NewGuid().ToString("N")))).FullName
$child=$null
try{
    $env:CODEX_HOME=$profileRoot
    $null=& $cli plugin marketplace add $root --json
    $null=& $cli plugin add daybreak-voice@harten-daybreak --json
    $info=[Diagnostics.ProcessStartInfo]::new($cli)
    $info.UseShellExecute=$false
    $info.CreateNoWindow=$true
    $info.RedirectStandardInput=$info.RedirectStandardOutput=$true
    $info.WorkingDirectory=$profileRoot
    foreach($arg in 'app-server','--listen','stdio://'){$info.ArgumentList.Add($arg)}
    $child=[Diagnostics.Process]::Start($info)
    function Invoke-VoiceDiscovery([int]$Id,[string]$Method,$Parameters){
        $payload=@{jsonrpc='2.0';method=$Method;params=$Parameters}
        if($Id){$payload.id=$Id}
        $child.StandardInput.WriteLine(($payload|ConvertTo-Json -Depth 8 -Compress))
        if(!$Id){return}
        $deadline=[DateTime]::UtcNow.AddSeconds(45)
        while([DateTime]::UtcNow -lt $deadline){
            $line=$child.StandardOutput.ReadLineAsync()
            if(!$line.Wait(45000) -or !$line.Result){throw 'App server unavailable'}
            $reply=$line.Result|ConvertFrom-Json -Depth 80
            if($reply.id -eq $Id){
                if($reply.error){throw 'Request failed'}
                return $reply.result
            }
        }
        throw 'Tool discovery timed out'
    }
    $null=Invoke-VoiceDiscovery 1 initialize @{clientInfo=@{name='daybreak_test';title='Daybreak test';version='0.1.0'};capabilities=@{experimentalApi=$true}}
    Invoke-VoiceDiscovery 0 initialized @{}
    $list=Invoke-VoiceDiscovery 2 'mcpServerStatus/list' @{limit=100}
    $voice=@($list.data|Where-Object name -eq 'daybreak-voice')
    if($voice.Count -ne 1 -or $voice[0].toolsError){throw 'Missing Daybreak plugin'}
    $expected='daybreak_status','daybreak_open_app','daybreak_open_browser','daybreak_search_web','daybreak_browser_control','daybreak_pause','daybreak_command','daybreak_controls','daybreak_window','daybreak_panel','daybreak_agents','daybreak_review_status'
    if(Compare-Object $expected $voice[0].tools.PSObject.Properties.Name){throw 'Unexpected Daybreak tool list'}
    "PASS Codex discovered all $($expected.Count) Daybreak tools in an isolated profile"
}finally{
    $env:CODEX_HOME=$original
    if($child){
        $child.StandardInput.Close()
        if(!$child.WaitForExit(7000)){throw 'Test app server is still stopping'}
    }
}
