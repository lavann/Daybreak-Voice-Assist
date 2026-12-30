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
    $mode=if($Control){'--chatgpt --vision --input'}else{'--chatgpt-probe'}
    $setup.Arguments="$mode --label Studio"
    $server=[Diagnostics.Process]::Start($setup)
    function Invoke-Chat([string]$Name,[hashtable]$Values=@{},[string]$Session='test-a'){
        $packet=Invoke-Rpc 'tools/call' @{name="daybreak_$Name";arguments=$Values;_meta=@{'openai/session'=$Session}}
        if($packet.error){throw "Unexpected error for $Name. $($packet.error.message)"}
        return $packet.result
    }
    function Request-Review([string]$Name,$Values,[string]$Expected){
        $request=Invoke-Chat $Name $Values
        $card=$request._meta.daybreakReview
        if(!$card.ticket -or $card.host -ne 'Studio' -or !$card.review.Contains($Expected)){throw "Unexpected $Name review. $($request.content[0].text)"}
        if($request.content[0].text.Contains($card.ticket)){throw 'Ticket in model output'}
        if(!(Invoke-Chat review @{ticket=$card.ticket;choice='allow'} 'test-b').isError){throw 'Cross-chat decision'}
        $answer=Invoke-Chat review @{ticket=$card.ticket;choice='allow'}
        if($answer.isError -or !(Invoke-Chat review @{ticket=$card.ticket;choice='allow'}).isError){throw "Review failed for $Name. $($answer.content[0].text)"}
        $result=Invoke-Chat result
        if($result.content[0].text -ne $answer.content[0].text){throw 'Receipt mismatch'}
        return $result.content[0].text
    }
    try {
        $null=Invoke-Rpc initialize @{protocolVersion='2025-11-25';capabilities=@{}}
        Send-Packet @{jsonrpc='2.0';method='notifications/initialized'}
        $tools=(Invoke-Rpc 'tools/list' @{}).result.tools
        $expectedCount=if($Control){19}else{4}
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
        $w.SetFocus()
        $protected=Invoke-Chat screenshot @{window=$target[0].window}
        if($protected._meta.daybreakReview){
            $blocked=Invoke-Chat review @{ticket=$protected._meta.daybreakReview.ticket;choice='allow'}
            if(!$blocked.isError -or $blocked.content.type -contains 'image'){throw 'Password window was shared'}
        } elseif(!$protected.isError){throw 'Unexpected password review'}
        # Suppress the console only. SW_HIDE also hides the first WinForms window.
        $launch=[Diagnostics.ProcessStartInfo]::new($testApp,'--vision-sample')
        $launch.UseShellExecute=$false
        $launch.CreateNoWindow=$true
        $launch.WorkingDirectory=$fixture
        $picture=[Diagnostics.Process]::Start($launch)
        $verified=$false
        try {
            $owner=[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ProcessIdProperty,[int]$picture.Id)
            for($i=0;$i -lt 60;$i++){
                Start-Sleep -Milliseconds 125
                if($picture.HasExited){throw "Colour fixture exited with $($picture.ExitCode)"}
                $form=$root.FindFirst($tree::Children,$owner)
                if($form -and $form.Current.Name -eq 'Daybreak colour fixture'){break}
            }
            if(!$form -or $form.Current.Name -ne 'Daybreak colour fixture'){throw 'Missing colour fixture'}
            'Found the colour test window'
            $form.SetFocus()
            Start-Sleep -Milliseconds 250
            $active=Request-Review active_window @{} 'current app name'|ConvertFrom-Json
            if($active.untrustedTitle -ne 'Daybreak colour fixture' -or $active.untrustedApp -ne 'VoiceChecks'){throw 'Fixture is not in front'}
            $request=Invoke-Chat screenshot @{window=$active.window}
            if(!$request._meta.daybreakReview.review.Contains('Daybreak colour fixture') -or $request.content.type -contains 'image'){throw 'Invalid visual request'}
            $approved=Invoke-Chat review @{ticket=$request._meta.daybreakReview.ticket;choice='allow'}
            if($approved.isError){throw ('Window image failed. '+$approved.content[0].text)}
            $result=Invoke-Chat result
            if($result.content[1].mimeType -ne 'image/jpeg' -or $result.content[1].data -ne $approved.content[1].data){throw 'Image receipt mismatch'}
            if((Invoke-Chat result).content.type -contains 'image'){throw 'Replayed screenshot'}
            Add-Type -AssemblyName System.Drawing
            $stream=[IO.MemoryStream]::new([Convert]::FromBase64String($result.content[1].data))
            $bitmap=[Drawing.Bitmap]::new($stream)
            try {
                $a=$bitmap.GetPixel([int]($bitmap.Width/4),[int]($bitmap.Height/2))
                $b=$bitmap.GetPixel([int]($bitmap.Width*3/4),[int]($bitmap.Height/2))
                if($a.R -lt 180 -or $a.B -gt 70 -or $b.B -lt 90 -or $b.R -gt 50){throw 'Wrong image contents'}
            } finally {$bitmap.Dispose();$stream.Dispose()}
            'PASS approved active window image, client pixels, password protection and one-use receipt'
            function Confirm-FixtureChange([string]$Caption) {
                for($n=0;$n -lt 30;$n++){
                    if($form.Current.Name -eq $Caption){return}
                    Start-Sleep -Milliseconds 100
                }
                throw "The test window did not confirm $Caption"
            }
            function Get-FixtureImage([string]$Caption) {
                Confirm-FixtureChange $Caption
                $current=Request-Review active_window @{} 'current app name'|ConvertFrom-Json
                if($current.untrustedTitle -ne $Caption -or $current.untrustedApp -ne 'VoiceChecks'){throw 'Wrong test target'}
                $shot=Request-Review screenshot @{window=$current.window} $Caption|ConvertFrom-Json
                if(!$shot.snapshot){throw 'Snapshot has no input binding'}
                return $shot
            }
            $point=$result.content[0].text|ConvertFrom-Json
            if(!$point.snapshot){throw 'Snapshot coordinates unavailable'}
            $x=[int]($point.width/4);$y=[int]($point.height/2)
            $mouse=@{snapshot=$point.snapshot;action='click';x=$x;y=$y}
            $proposal=Invoke-Chat pointer $mouse
            $mark=$proposal._meta.daybreakReview.preview
            if(!$mark -or $mark.x -ne $x -or $mark.y -ne $y -or $mark.image -ne $result.content[1].data){throw 'Wrong target marker'}
            if($form.Current.Name -ne 'Daybreak colour fixture'){throw 'Unapproved click'}
            $clicked=Invoke-Chat review @{ticket=$proposal._meta.daybreakReview.ticket;choice='allow'}
            if($clicked.isError){throw ('Click failed. '+$clicked.content[0].text)}
            Confirm-FixtureChange 'Daybreak clicked'
            'PASS screenshot click reached the selected pixel'
            $point=Get-FixtureImage 'Daybreak clicked'
            $null=Request-Review drag @{snapshot=$point.snapshot;x=$x;y=$y;toX=[int]($point.width*3/4);toY=$y} 'Drag from'
            Confirm-FixtureChange 'Daybreak dragged'
            'PASS drag reached the reviewed endpoint'
            $namedEntry=[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty,'Input fixture')
            $entry=$form.FindFirst($tree::Descendants,$namedEntry)
            if(!$entry){throw 'No keyboard test field'}
            $entry.SetFocus()
            Start-Sleep -Milliseconds 150
            $point=Get-FixtureImage 'Daybreak dragged'
            if(!$point.keyboard){throw 'Could not bind keyboard focus'}
            $null=Request-Review key @{snapshot=$point.snapshot;action='Right'} 'Press Right'
            $point=Get-FixtureImage 'Daybreak key received'
            $null=Request-Review write @{snapshot=$point.snapshot;text='Apricot'} 'Apricot'
            Confirm-FixtureChange 'Daybreak text received'
            $verified=$true
            'PASS keyboard and empty field entry independently confirmed'
        } finally {
            if(!$picture.HasExited){
                $picture.Refresh()
                [void]$picture.CloseMainWindow()
                if(!$picture.WaitForExit(5000)){
                    $picture.Kill()
                    if($verified){throw 'Colour fixture did not stop'}
                }
            }
            $picture.Dispose()
        }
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
