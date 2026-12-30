#requires -Version 7.3
# Simulate PC approval only in a disposable VM against a synthetic application.
param([Parameter(Mandatory)][int]$VoiceProcess)
$ErrorActionPreference='Stop'
if($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or
    (Get-Process -Id $VoiceProcess).ProcessName -ne 'Daybreak.VoiceAssist'){throw 'Expected packaged host in CI'}
$testApp=(Resolve-Path "$PSScriptRoot/../tests/bin/Release/net10.0-windows/VoiceChecks.exe").Path
$sample=Start-Process -FilePath $testApp -ArgumentList '--sample' -WindowStyle Hidden -PassThru
$automation=[System.Windows.Automation.AutomationElement]
$tree=[System.Windows.Automation.TreeScope]
$root=$automation::RootElement
function Find-VoiceTestElement([int]$Owner,[string]$Label,[string]$Class){
    $match=[System.Windows.Automation.AndCondition]::new(
        [System.Windows.Automation.PropertyCondition]::new($automation::ProcessIdProperty,$Owner),
        [System.Windows.Automation.PropertyCondition]::new($automation::NameProperty,$Label))
    for($i=0;$i -lt 50;$i++){
        $element=$root.FindFirst($tree::Children,$match)
        # Owned WPF windows are often exposed beneath their owner in UI Automation.
        if(!$element -and $Owner -eq $VoiceProcess){$element=$w.FindFirst($tree::Descendants,$match)}
        if($element -and $element.Current.ClassName -eq $Class){return $element}
        Start-Sleep -Milliseconds 150
    }
    $filter=[System.Windows.Automation.PropertyCondition]::new($automation::ProcessIdProperty,$Owner)
    $windows=$root.FindAll($tree::Children,$filter)|ForEach-Object { $_.Current.ClassName+' '+$_.Current.Name }
    throw "Missing fixture: $Label. Top level: $windows"
}
function Invoke-VoiceTestButton($Element){
    if(!$Element -or $Element.Current.ProcessId -ne $VoiceProcess -or !$Element.Current.IsEnabled){throw 'Unknown test control'}
    $Element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}
function Wait-VoiceResponse([string]$Tool,[string]$Message){
    for($i=0;$i -lt 30;$i++){
        $reply=Invoke-VoiceTool $Tool
        if(!$reply.isError -and $reply.content[0].text.Contains($Message)){return}
        Start-Sleep -Milliseconds 180
    }
    throw "Missing $Tool result, expected $Message"
}
try{
    $sampleWindow=Find-VoiceTestElement $sample.Id 'Daybreak test target' 'Window'
    Invoke-VoiceTestButton (Select-VoiceButton Share)
    $shareDialog=Find-VoiceTestElement $VoiceProcess 'Share a window · Daybreak' 'Window'
    Start-Sleep -Milliseconds 1200
    $byId=[System.Windows.Automation.PropertyCondition]::new($automation::AutomationIdProperty,'WindowPicker')
    $list=$shareDialog.FindFirst($tree::Descendants,$byId)
    $popup=$list.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
    $popup.Expand()
    Start-Sleep -Milliseconds 350
    $name='VoiceChecks — Daybreak test target'
    $choice=$list.FindFirst($tree::Descendants,[System.Windows.Automation.PropertyCondition]::new($automation::NameProperty,$name))
    if(!$choice){
        $internals=$list.FindAll($tree::Descendants,[System.Windows.Automation.PropertyCondition]::new($automation::ControlTypeProperty,[System.Windows.Automation.ControlType]::ListItem))
        throw "Fixture missing from window picker. Item count: $($internals.Count)"
    }
    $choice.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    $popup.Collapse()
    $byId=[System.Windows.Automation.PropertyCondition]::new($automation::AutomationIdProperty,'ShareSelection')
    Invoke-VoiceTestButton ($shareDialog.FindFirst($tree::Descendants,$byId))
    Wait-VoiceResponse daybreak_controls 'Press sample'
    foreach($phrase in 'type Hello studio into Sample field','click Press sample'){
        $request=Invoke-VoiceTool daybreak_command @{command=$phrase}
        if($request.isError -or $request.content[0].text -notmatch 'Pending local review'){throw 'Expected review'}
        if(!(Invoke-VoiceTool daybreak_command @{command='confirm action'}).isError){throw 'Remote granted its own approval'}
        Wait-VoiceResponse daybreak_review_status 'Waiting'
        Invoke-VoiceTestButton (Select-VoiceButton Approve)
        if($phrase.StartsWith('type')) {Wait-VoiceResponse daybreak_review_status 'Set the empty field'}
        else {Wait-VoiceResponse daybreak_review_status 'Invoked'}
    }
    $label=[System.Windows.Automation.PropertyCondition]::new($automation::NameProperty,'Completed')
    if(!$sampleWindow.FindFirst($tree::Descendants,$label)){throw 'Synthetic app did not observe the correct text and click'}
    'PASS packaged MCP to reviewed entry and button, independent app result verified'
} finally{
    if(!$sample.HasExited){[void]$sample.CloseMainWindow();if(!$sample.WaitForExit(4000)){throw 'Test window still running'}}
}
