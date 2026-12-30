# Connect another Windows PC to your Android tablet

Use the **ChatGPT app** as your interface. Install Daybreak only on the Windows PC you want to control. Keep using one **Codex conversation on that host** for commands, approvals and follow-ups. An ordinary cloud chat does not automatically inherit the PC's tools.

## 1. Prepare the Windows host once

Use Windows 11 x64, the current [ChatGPT desktop app](https://chatgpt.com/download), the [Windows Codex CLI](https://developers.openai.com/codex/cli/) and the [Microsoft .NET 10 Desktop Runtime for x64](https://dotnet.microsoft.com/en-us/download/dotnet/10.0). Use the same Windows account and local Codex configuration for the CLI and desktop app. Run as a normal user in Windows PowerShell, outside WSL.

Download the **Windows ZIP** and **SHA256SUMS.txt** from the [v2.0.0 release](https://github.com/lavann/Daybreak-Voice-Assist/releases/tag/v2.0.0) into Downloads. Compare the ZIP digest with the published checksum before running anything. The binary is unsigned. If upgrading from v1, close the old app and remove its plugin first using the [v1 removal instructions](https://github.com/lavann/Daybreak-Voice-Assist/blob/v1.0.0/SETUP.md#stop-and-remove).

The following block assumes both downloads are in your normal Downloads folder. It stops if a destination already exists. The checksum compares the two downloaded files. It does not verify publisher identity.

```powershell
$ErrorActionPreference = 'Stop'
$downloads = Join-Path $env:USERPROFILE 'Downloads'
$archive = 'Daybreak-MCP-v2.0.0-win-x64.zip'
$zip = Join-Path $downloads $archive
$sums = Get-Content -LiteralPath (Join-Path $downloads 'SHA256SUMS.txt')
$sum = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash
if ($sums -notcontains "$sum  $archive") { throw 'ZIP checksum mismatch' }
$target = Join-Path $env:LOCALAPPDATA 'Harten\Daybreak-MCP\2.0.0'
if (Test-Path -LiteralPath $target) { throw 'Destination already exists' }
Expand-Archive -LiteralPath $zip -DestinationPath $target
Set-Location -LiteralPath $target
codex --version
if ($LASTEXITCODE) { throw 'Check the Codex CLI' }
dotnet --list-runtimes | Select-String 'Microsoft.WindowsDesktop.App 10\.'
if (-not (dotnet --list-runtimes | Select-String 'Microsoft.WindowsDesktop.App 10\.')) {
    throw 'Install the .NET 10 Desktop Runtime (x64)'
}
& .\Register-Daybreak.ps1
codex mcp get daybreak
```

If Windows policy restricts downloaded scripts, leave that policy in place. In the extracted directory, run `codex mcp list` and check there is no existing server called `daybreak`. Then register directly with the CLI.

```powershell
codex mcp add daybreak -- (Resolve-Path -LiteralPath .\Daybreak.Mcp.exe).Path --mcp
codex mcp get daybreak
```

Keep this folder in place. **Codex starts the local server automatically over standard input and output.** Double-clicking the EXE, running a terminal continuously, installing a service and opening network ports are unnecessary. Start a fresh local Codex task after registration. If it cannot see the tools, restart the desktop client after saving work.

## 2. Pair the tablet with this host once

1. On the Windows PC, sign in to the ChatGPT desktop app and go to **Settings → Connections → Control this PC**. Select **Set up** or **Add** and follow the verification steps.
2. Use the Android tablet to scan the displayed QR code. Complete sign-in with the same account and workspace. If the PC is already paired, use the existing connection.
3. In ChatGPT on the tablet, open **Codex** or **Remote**, select that Windows PC, and open or start a Codex conversation there. Keep the PC awake, online and unlocked. Do not disable the Windows lock screen to accomplish this.

See [OpenAI remote connections](https://learn.chatgpt.com/docs/remote-connections). Pairing, elicitation forms and voice support vary by client and workplace policy. If voice chat is unavailable, use the Android keyboard microphone to dictate into this same conversation.

## 3. Check tablet approvals without changing Windows

Use this first message in the connected conversation.

> Use the daybreak MCP tools on this connected PC. Only do what I explicitly ask. Use daybreak_status, then call daybreak_check_approval once. Do not use a different tool to bypass a declined or unavailable approval.

- Look for `desktopAvailable` and `formSupport` in the result. The latter means the host advertises forms. It does not prove your tablet can display one.
- **Decline the first test** on the tablet. The result should report no action. Ask to repeat the test. Check **Allow this action once** and accept the second test. Both tests leave the PC unchanged.
- If the review never reaches your tablet, an automatic reviewer answers it, or you cannot decline it, **stop at this test**. Check the connected host, account, current app versions and workspace policies. Keep approvals routed to a person. A regular typed “yes” cannot replace the form. Never ask Codex to click its own approval.
- Daybreak asks for each action separately. Confirm the host name, target and exact action within 45 seconds. A host policy may show an additional prompt. Windows can still require physical sign-in, elevation or other protected input.

## 4. Continue in the same chat

> Open my default browser.

> Search for Minecraft.

> Scroll down one page.

> List my windows, then put the browser on the right.

> Show the buttons in that browser window. Wait for me to pick one.

> Click the button labelled Downloads.

> Open Minecraft.

Codex should use the result IDs from this session and re-list targets if needed. Opening a search may create a new tab. The browser must be in front for navigation. Some games, canvas views and browser pages expose few accessible controls. Do not use these tools for passwords, payments or sensitive data. They do not unlock a PC.

## Disconnect

Stop the task and revoke the tablet's access in the host's **Settings → Connections**. To remove Daybreak from the host configuration, run the following as the Windows account that registered it.

```powershell
codex mcp remove daybreak
```

End existing tasks or restart the desktop client before removing the extracted directory. Registration applies to this Windows user's Codex host, not exclusively to one tablet or chat. The server relies on a trusted MCP client for the user's decision. It cannot authenticate a particular device independently.
