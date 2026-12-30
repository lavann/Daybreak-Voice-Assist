#requires -Version 7.3
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Directory,[switch]$Desktop)
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
$dir=(Resolve-Path -LiteralPath $Directory).Path
$version=Split-Path -Leaf $dir
$name="Daybreak-MCP-$version-win-x64"
if(@(Get-ChildItem -LiteralPath $dir -File).Count -ne 3){throw 'Expected three assets'}
$sums=@(Get-Content -LiteralPath "$dir/SHA256SUMS.txt")
if($sums.Count -ne 2){throw 'Expected two checksums'}
foreach($ext in 'exe','zip'){
    $hash=(Get-FileHash -LiteralPath "$dir/$name.$ext").Hash.ToLowerInvariant()
    if ($sums -cnotcontains "$hash  $name.$ext"){throw 'Release checksum mismatch'}
}
$fixture=Join-Path (Split-Path -Parent $dir) ("verified-"+[guid]::NewGuid().ToString('N'))
[IO.Compression.ZipFile]::ExtractToDirectory("$dir/$name.zip",$fixture)
$expected=(Get-FileHash "$dir/$name.exe").Hash
$exe="$fixture/Daybreak.Mcp.exe"
if((Get-FileHash $exe).Hash -ne $expected){throw 'Bundle and EXE mismatch'}
if((Get-Item $exe).VersionInfo.FileVersion -ne ($version.TrimStart('v')+'.0')){throw 'Wrong EXE version'}
if(Compare-Object @('Daybreak.Mcp.exe','Register-Daybreak.ps1','Start-Daybreak.ps1','SETUP.md','TABLET-CHECK.md','LICENSE','NOTICE.md') (Get-ChildItem -LiteralPath $fixture -Force).Name){throw 'Wrong bundle contents'}
& "$fixture/Start-Daybreak.ps1" -Check
$setup=[Diagnostics.ProcessStartInfo]::new($exe,'--mcp')
$setup.UseShellExecute=$false
$setup.CreateNoWindow=$true
$setup.RedirectStandardInput=$true
$setup.RedirectStandardOutput=$true
$setup.WorkingDirectory=$fixture
$server=[Diagnostics.Process]::Start($setup)
$script:requestId=0
function Send-Packet($data){
    $server.StandardInput.WriteLine(($data|ConvertTo-Json -Compress -Depth 12))
}
function Read-Packet {
    $line=$server.StandardOutput.ReadLineAsync()
    if(!$line.Wait(12000) -or !$line.Result){throw 'MCP timed out'}
    return ($line.Result|ConvertFrom-Json -Depth 32)
}
function Invoke-Rpc([string]$Method,$Parameters){
    $script:requestId++
    Send-Packet @{jsonrpc='2.0';id=$script:requestId;method=$Method;params=$Parameters}
    return Read-Packet
}
function Invoke-FixtureTool([string]$Tool,$Arguments,[string]$ExpectedText,[bool]$Allow){
    if(!$Desktop -or $null -eq $sample -or $sample.HasExited){throw 'No test application'}
    $first=Invoke-Rpc 'tools/call' @{name="daybreak_$Tool";arguments=$Arguments}
    if($first.method -ne 'elicitation/create' -or !$first.params.message.Contains($ExpectedText) -or
        $first.params.requestedSchema.properties.approve.type -ne 'boolean'){throw "Unexpected review for $Tool"}
    if($Tool -ne 'windows' -and !$first.params.message.Contains('Daybreak test target')){throw 'Wrong target in review'}
    Send-Packet @{jsonrpc='2.0';id=$first.id;result=@{action='accept';content=@{approve=$Allow}}}
    $second=Read-Packet
    if($second.id -ne $script:requestId -or $second.error -or $second.result.isError -ne (!$Allow)){
        throw "Unexpected response to $Tool in the fixture. $($second.result.content[0].text)"
    }
    return $second.result.content[0].text
}
function Test-PrivateConnection([bool]$Control){
    $mode=if($Control){'--chatgpt'}else{'--chatgpt-probe'}
    $setup.Arguments="$mode --label Studio"
    $server=[Diagnostics.Process]::Start($setup)
    function Invoke-Chat([string]$Name,[hashtable]$Values=@{},[string]$Session='test-a'){
        $packet=Invoke-Rpc 'tools/call' @{name="daybreak_$Name";arguments=$Values;_meta=@{'openai/session'=$Session}}
        if($packet.error){throw "Unexpected error for $Name"}
        return $packet.result
    }
    function Request-Review([string]$Name,$Values,[string]$Expected){
        $request=Invoke-Chat $Name $Values
        $card=$request._meta.daybreakReview
        if(!$card.ticket -or $card.host -ne 'Studio' -or !$card.review.Contains($Expected)){throw "Unexpected $Name review"}
        if($request.content[0].text.Contains($card.ticket)){throw 'Ticket in model output'}
        if(!(Invoke-Chat review @{ticket=$card.ticket;choice='allow'} 'test-b').isError){throw 'Cross-chat decision'}
        $answer=Invoke-Chat review @{ticket=$card.ticket;choice='allow'}
        if($answer.isError -or !(Invoke-Chat review @{ticket=$card.ticket;choice='allow'}).isError){throw "Review failed for $Name"}
        $result=Invoke-Chat result
        if($result.content[0].text -ne $answer.content[0].text){throw 'Receipt mismatch'}
        return $result.content[0].text
    }
    try {
        $null=Invoke-Rpc initialize @{protocolVersion='2025-11-25';capabilities=@{}}
        Send-Packet @{jsonrpc='2.0';method='notifications/initialized'}
        $tools=(Invoke-Rpc 'tools/list' @{}).result.tools
        $expectedCount=if($Control){13}else{4}
        if($tools.Count -ne $expectedCount){throw 'Wrong ChatGPT tool set'}
        $resource=($tools|Where-Object name -eq 'daybreak_check_approval')._meta.ui.resourceUri
        $page=(Invoke-Rpc 'resources/read' @{uri=$resource}).result.contents[0].text
        if(!$page.Contains('daybreak_review')){throw 'Missing review resource'}
        $status=(Invoke-Chat status).content[0].text|ConvertFrom-Json
        if(!$status.sessionAvailable -or $status.reviewTestPassed){throw 'Unexpected chat state'}
        if(!(Invoke-Chat windows).isError){throw 'Missing test gate'}
        if(!$Control){
            if($status.mode -ne 'probe'){throw 'Probe unavailable'}
            'PASS packaged private connection, status and card resource'
            return
        }
        if(!$Desktop -or !$sample -or $sample.HasExited){throw 'Requires an isolated Windows test window'}
        $null=Request-Review check_approval @{} 'Test approval only'
        $items=(Request-Review windows @{} 'eligible window titles'|ConvertFrom-Json).untrustedWindowLabels
        $target=@($items|Where-Object {$_.app -eq 'VoiceChecks' -and $_.caption -eq 'Daybreak test target'})
        if($target.Count -ne 1){throw 'Missing Windows fixture'}
        $prior=$w.Current.BoundingRectangle.Left
        $null=Request-Review window @{window=$target[0].window;action='left'} 'Snap left'
        for($j=0;$j -lt 30 -and $w.Current.BoundingRectangle.Left -ge $prior;$j++){Start-Sleep -Milliseconds 100}
        if($w.Current.BoundingRectangle.Left -ge $prior){throw 'Windows fixture did not move left'}
        'PASS private card protocol, isolated session, replay refusal and real window move on Windows'
    } finally {
        $server.StandardInput.Close()
        if(!$server.WaitForExit(5000)){throw 'ChatGPT server did not exit'}
    }
}
$sample=$null
try{
    $hello=Invoke-Rpc initialize @{protocolVersion='2025-11-25';capabilities=@{elicitation=@{form=@{}}};clientInfo=@{name='test';version='1'}}
    if(('v'+$hello.result.serverInfo.version) -ne $version){throw 'Version mismatch'}
    Send-Packet @{jsonrpc='2.0';method='notifications/initialized'}
    $listing=Invoke-Rpc 'tools/list' @{}
    if($listing.result.tools.Count -ne 11){throw 'Tool count mismatch'}
    $status=Invoke-Rpc 'tools/call' @{name='daybreak_status';arguments=@{}}
    if(!($status.result.content[0].text|ConvertFrom-Json).formSupport){throw 'No elicitation support'}
    "PASS single-file MCP handshake, 11 tools and release digests"
    Test-PrivateConnection $false
    if($Desktop){
        if($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted'){throw 'Disposable hosted Windows desktop required'}
        Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
        $testApp=(Resolve-Path "$PSScriptRoot/../tests/bin/Release/net10.0-windows/VoiceChecks.exe").Path
        $sample=Start-Process -FilePath $testApp -WorkingDirectory $fixture -ArgumentList '--sample' -WindowStyle Hidden -PassThru
        $root=[System.Windows.Automation.AutomationElement]::RootElement
        $tree=[System.Windows.Automation.TreeScope]
        $owner=[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ProcessIdProperty,[int]$sample.Id)
        for($i=0;$i -lt 75;$i++){
            Start-Sleep -Milliseconds 150
            $w=$root.FindFirst($tree::Children,$owner)
            if($w -and $w.Current.Name -eq 'Daybreak test target'){break}
        }
        if(!$w -or $w.Current.Name -ne 'Daybreak test target'){throw 'Test window missing'}
        $windows=(Invoke-FixtureTool windows @{} 'eligible window titles' $true|ConvertFrom-Json).untrustedWindowLabels
        $match=@($windows|Where-Object {$_.app -eq 'VoiceChecks' -and $_.caption -eq 'Daybreak test target'})
        if($match.Count -ne 1){throw 'Test target unavailable'}
        $key=$match[0].window
        $targets=(Invoke-FixtureTool controls @{window=$key} 'accessible button' $true | ConvertFrom-Json).untrustedControlLabels
        if($targets.label -contains 'Hidden example'){throw 'Password exposed'}
        $field=($targets|Where-Object label -eq 'Sample field').control
        $null=Invoke-FixtureTool type @{control=$field;text='Should never appear'} 'Should never appear' $false
        $null=Invoke-FixtureTool type @{control=$field;text='Hello studio'} 'Hello studio' $true
        $targets=(Invoke-FixtureTool controls @{window=$key} 'accessible button' $true | ConvertFrom-Json).untrustedControlLabels
        $button=($targets|Where-Object label -eq 'Press sample').control
        $null=Invoke-FixtureTool click @{control=$button} 'Press sample' $true
        $label=[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty,'Completed')
        for($i=0;$i -lt 30;$i++){
            if($w.FindFirst($tree::Descendants,$label)){break}
            Start-Sleep -Milliseconds 100
        }
        if(!$w.FindFirst($tree::Descendants,$label)){throw 'Incorrect text or click'}
        $null=Invoke-FixtureTool window @{window=$key;action='right'} 'Snap right' $true
        'PASS packaged MCP, unchecked refusal, client-approved entry, button and window layout, independent app result verified'
        Test-PrivateConnection $true
    }
} finally {
    $server.StandardInput.Close()
    if(!$server.WaitForExit(5000)){throw 'MCP did not exit on EOF'}
    if($sample -and !$sample.HasExited){[void]$sample.CloseMainWindow();if(!$sample.WaitForExit(5000)){throw 'Sample still running'}}
}
"Verified $expected"
