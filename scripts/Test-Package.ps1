#requires -Version 7.3
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Directory,[switch]$Desktop)
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
$dir=(Resolve-Path -LiteralPath $Directory).Path
$version=Split-Path -Leaf $dir
$name="Daybreak-Voice-Assist-$version-win-x64"
$assets=Get-ChildItem -LiteralPath $dir -File
if($assets.Count -ne 3){throw 'Expected three assets'}
$sums=@(Get-Content -LiteralPath "$dir/SHA256SUMS.txt")
if($sums.Count -ne 2){throw 'Expected two checksums'}
foreach($ext in 'exe','zip'){
    $hash=(Get-FileHash -LiteralPath "$dir/$name.$ext").Hash.ToLowerInvariant()
    if ($sums -cnotcontains "$hash  $name.$ext"){throw 'Release checksum mismatch'}
}
$fixture=Join-Path (Split-Path -Parent $dir) ("verified-"+[guid]::NewGuid().ToString('N'))
[IO.Compression.ZipFile]::ExtractToDirectory("$dir/$name.zip",$fixture)
$expected=(Get-FileHash "$dir/$name.exe").Hash
$exe="$fixture/Daybreak.VoiceAssist.exe"
$adapter="$fixture/plugins/daybreak-voice/bin/Daybreak.VoiceAssist.exe"
foreach($item in $exe,$adapter){if((Get-FileHash $item).Hash -ne $expected){throw 'Different adapter or host'}}
if((Get-Item $exe).VersionInfo.FileVersion -ne ($version.TrimStart('v')+'.0')){throw 'Wrong exe version'}
if(!(Test-Path -LiteralPath "$fixture/.agents/plugins/marketplace.json")){throw 'Missing marketplace'}
if(!(Test-Path -LiteralPath "$fixture/plugins/daybreak-voice/skills/voice-control/SKILL.md")){throw 'Missing skill'}
$setup=[Diagnostics.ProcessStartInfo]::new($adapter,'--mcp')
$setup.UseShellExecute=$false
$setup.CreateNoWindow=$true
$setup.RedirectStandardInput=$true
$setup.RedirectStandardOutput=$true
$setup.WorkingDirectory=$fixture
$server=[Diagnostics.Process]::Start($setup)
$script:requestId=0
function Send-VoiceRpc([string]$Method,$Arguments) {
    $script:requestId++
    $message=@{jsonrpc='2.0';id=$script:requestId;method=$Method;params=$Arguments}
    $server.StandardInput.WriteLine(($message|ConvertTo-Json -Compress -Depth 8))
    $response=$server.StandardOutput.ReadLineAsync()
    if(!$response.Wait(10000)){throw 'MCP timed out'}
    $reply=$response.Result|ConvertFrom-Json
    if(!$reply -or $reply.error -or $reply.id -ne $script:requestId){throw "Bad reply from $Method"}
    return $reply.result
}
function Invoke-VoiceTool([string]$Tool,$Arguments=@{}){
    Send-VoiceRpc 'tools/call' @{name=$Tool;arguments=$Arguments}
}
function Select-VoiceButton([string]$Id){
    $cond=[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty,$Id)
    $w.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$cond)
}
$windowProcess=$null
try{
    $hello=Send-VoiceRpc initialize @{protocolVersion='2025-11-25';capabilities=@{};clientInfo=@{name='daybreak-test';version='1.0'}}
    if(('v'+$hello.serverInfo.version) -ne $version){throw 'Version mismatch'}
    $server.StandardInput.WriteLine('{"jsonrpc":"2.0","method":"notifications/initialized"}')
    $listing=Send-VoiceRpc 'tools/list' @{}
    if($listing.tools.Count -ne 12){throw 'Tool count mismatch'}
    $panel=Send-VoiceRpc 'resources/read' @{uri='ui://daybreak/remote.html'}
    if($panel.contents[0].text -notmatch 'const embedded=true;' -or
        (Get-Content -Raw -LiteralPath "$fixture/Voice-Remote.html") -notmatch 'const embedded=false;'){throw 'Remote resource mismatch'}
    "PASS single-file MCP handshake, $($listing.tools.Count) tools and release digests"
    if($Desktop){
        if($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted'){throw 'Use a disposable GitHub runner for the desktop test.'}
        Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
        $windowProcess=Start-Process -FilePath $exe -WorkingDirectory $fixture -WindowStyle Hidden -PassThru
        $root=[System.Windows.Automation.AutomationElement]::RootElement
        $process=[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ProcessIdProperty,[int]$windowProcess.Id)
        $limit=[DateTime]::UtcNow.AddSeconds(30)
        do{
            Start-Sleep -Milliseconds 300
            $w=$root.FindFirst([System.Windows.Automation.TreeScope]::Children,$process)
            if($w){$button=Select-VoiceButton Enable}
        }while((!$button -or !$button.Current.IsEnabled) -and [DateTime]::UtcNow -lt $limit)
        if(!$button -or !$button.Current.IsEnabled){throw 'Voice window unavailable'}
        $status=Invoke-VoiceTool daybreak_status
        if($status.isError -or $status.content[0].text -notmatch 'paused'){throw "Expected paused bridge. $($status.content[0].text)"}
        if(!(Invoke-VoiceTool daybreak_open_browser).isError){throw 'Bridge accepted a command before enable'}
        $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        Start-Sleep -Milliseconds 500
        $status=Invoke-VoiceTool daybreak_status
        if($status.isError -or $status.content[0].text -notmatch 'minutes left'){throw "Consent not recognised. $($status.content[0].text)"}
        if(!(Invoke-VoiceTool daybreak_open_app @{name='Imaginary Test App 312'}).isError){throw 'Unshared app allowed'}
        & "$PSScriptRoot/Test-ReviewedAction.ps1" -VoiceProcess $windowProcess.Id
        if((Invoke-VoiceTool daybreak_pause).isError -or !(Invoke-VoiceTool daybreak_open_browser).isError){throw 'Pause failed'}
        "PASS packaged window and separate plugin client, opt-in, missing app and pause"
    }
}finally{
    $server.StandardInput.Close()
    if(!$server.WaitForExit(5000)){throw 'MCP did not exit on EOF'}
    if($windowProcess -and !$windowProcess.HasExited){
        [void]$windowProcess.CloseMainWindow()
        if(!$windowProcess.WaitForExit(5000)){throw 'Window did not exit'}
    }
}
"Verified $expected"
