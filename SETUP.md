# Use Daybreak on another Windows PC

Set up the **Windows PC you want to control** once, then start the host whenever you want it online. The tablet needs only ChatGPT. There is no device pairing in the tunnel setup, no Codex installation required and no inbound firewall rule.

**Check availability before installing.** On ChatGPT web, look for **Plugins → + → Add custom MCP server → Tunnel**. Check access to [Platform Tunnels](https://platform.openai.com/settings/organization/tunnels). Both permissions are necessary. Signing in on two devices alone cannot register a PC. Skip this setup if you cannot restrict the connection to yourself.

[ChatGPT Voice](https://help.openai.com/en/articles/20001274-chatgpt-voice) can use plugins available in that conversation. Approvals happen on screen. OpenAI's [custom MCP help](https://help.openai.com/en/articles/12584461-connecting-custom-mcp-servers-in-chatgpt) describes mobile connections as web-only. **Android app and Voice availability are unconfirmed.** Start on the web. Check the Android app separately with the harmless test below. If the app lacks Daybreak or cannot show cards, try ChatGPT web in the tablet browser with keyboard dictation, or use a supported desktop browser.

## 1. Prepare the Windows PC

Use a normal, non-elevated account on Windows 11 x64 with [PowerShell 7.3+](https://learn.microsoft.com/powershell/scripting/install/installing-powershell-on-windows) and the [.NET 10 Desktop Runtime x64](https://dotnet.microsoft.com/download/dotnet/10.0). Use a private folder only you can write to. Keep the PC awake and signed in while using it. Never disable your screen lock for this.

Download the **Windows ZIP** and **SHA256SUMS.txt** from the [same 2.4.0 release](https://github.com/lavann/Daybreak-Voice-Assist/releases/tag/v2.4.0) into Downloads. The EXE alone lacks the launcher. The build is unsigned. Comparing hashes checks the download against the release.

```powershell
$ErrorActionPreference = 'Stop'
$downloads = Join-Path $env:USERPROFILE 'Downloads'
$archive = 'Daybreak-MCP-v2.4.0-win-x64.zip'
$zip = Join-Path $downloads $archive
$sums = Get-Content -LiteralPath (Join-Path $downloads 'SHA256SUMS.txt')
$sum = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash
if ($sums -notcontains "$sum  $archive") { throw 'ZIP checksum mismatch' }
$target = Join-Path $env:LOCALAPPDATA 'Harten\Daybreak-MCP\2.4.0'
if (Test-Path -LiteralPath $target) { throw 'Destination already exists' }
Expand-Archive -LiteralPath $zip -DestinationPath $target
Set-Location -LiteralPath $target
./Start-Daybreak.ps1 -Check
./Start-Daybreak.ps1 -Prepare
```

`-Check` works offline. `-Prepare` downloads the [official OpenAI client v0.0.23](https://github.com/openai/tunnel-client/releases/tag/v0.0.23), checks the pinned ZIP and EXE hashes, and extracts only `tunnel-client.exe`. Neither command contacts your account. If Windows policy prevents scripts, follow your organisation's software policy. Do not disable security controls.

## 2. Assign one private tunnel to this PC

1. In [Platform Tunnels](https://platform.openai.com/settings/organization/tunnels) create an MCP tunnel for this PC. Give it a recognisable name such as **Study**. Use your own single-user Platform organisation and associate only the intended private ChatGPT workspace. Check **every** association. Copy the `tunnel_…` ID. Creating a tunnel needs Tunnels Read and Manage. Selecting and using it needs Read and Use. See [OpenAI's tunnel guide](https://developers.openai.com/api/docs/guides/secure-mcp-tunnels).
2. Create a dedicated [runtime key](https://platform.openai.com/settings/organization/api-keys) restricted to Tunnels Read and Use. Enter it only at the masked prompt on this Windows PC. Keep it out of chats, shell commands and plugin settings. The launcher uses the child process environment. By default it never saves the key.
3. **Only you should be able to use this tunnel**, including via API keys and other clients. Daybreak accepts decisions from the connected host. A client with raw MCP access can read a ticket and send a decision directly. The review card protects against ordinary model calls in a compatible host. It cannot establish the identity of a person using an arbitrary client. Do not use a shared organisation, publish the plugin or expose the process through a public URL.

## 3. Connect in test mode

In the extracted folder on Windows, replace the example ID with yours. Use a short label containing only letters, digits and hyphens.

```powershell
./Start-Daybreak.ps1 -TunnelId 'tunnel_REPLACE_ME' -Label Study
```

Leave the console open. The client connects outbound to OpenAI and starts Daybreak over standard input and output. The local health listener uses a random loopback port. No PC action tools are available in this mode. Use only one running client per tunnel.

On **ChatGPT web** in the intended account, open **Plugins → + → Add custom MCP server**. Name it **Daybreak Study**, select **Tunnel**, then select the tunnel or enter its ID. Daybreak has no extra server login. Choose no additional authentication only inside your restricted tunnel. Review the warning and tools and choose **Create as a plugin**. Keep the plugin private. Follow [OpenAI's connection guide](https://developers.openai.com/plugins/deploy/connect-chatgpt) if the controls differ. If only a public endpoint or workspace-wide sharing is available, stop.

### Optional saved profile and sign-in

The default command prompts for the key each time. To save a profile instead, stop the launcher with **Ctrl+C**, then run the first command below. It saves your label and tunnel ID plus the runtime key protected by Windows DPAPI under your account in `%LOCALAPPDATA%\Harten\VoiceAssist`. Programs running as you can also decrypt it. Use this only on your own trusted PC. The profile cannot grant standing action permission.

```powershell
./Start-Daybreak.ps1 -TunnelId 'tunnel_REPLACE_ME' -Label Study -SaveProfile
```

From the extracted folder in another PowerShell window you can check the host and opt in to sign-in startup.

```powershell
./Start-Daybreak.ps1 -Status
./Start-Daybreak.ps1 -EnableStartup
```

Startup creates a visible, per-user **probe only** shortcut. To reverse it, run `./Start-Daybreak.ps1 -DisableStartup`. Before moving to a newer release, disable the shortcut, close the old host and re-enable from the new extracted directory. Use `./Start-Daybreak.ps1 -Resume` to start manually with the saved profile. Only one VA launcher runs at a time.

A ready local client confirms its own health. Confirm the full path in ChatGPT with `daybreak_status`. The client retries transient network failures and restarts a lost MCP process. If the launcher itself exits, check credentials and network access before restarting. State is lost when the server process restarts. Never retry a desktop action just because its reply was lost.

## 4. Try a new conversation

Use the included [Android check sheet](TABLET-CHECK.md) to record results for web, text and Voice separately.

Start on web. Select Daybreak Study from the tools menu if necessary. Then repeat in a **new chat** in the Android app on the same account and workspace, switching to Voice if the plugin is available there.

> Use Daybreak Study to check my PC. Tell me the host, mode and whether a session is available.

Expect `Study`, `probe`, `desktopAvailable: true` and `sessionAvailable: true`. A real status result confirms that the host answered. A chat reply without a tool result proves nothing.

> Run Daybreak's harmless approval check.

Tap **Decline**. Ask for the Daybreak result. It should say nothing ran. Request another check and tap **Allow test**. Ask for the result again. It should confirm the test without changing Windows. Check that a fresh conversation starts with `reviewTestPassed: false`. A spoken yes never authorises a command.

If Daybreak is missing, confirm the workspace, tunnel status, permissions and plugin selection. If there is no session ID, only status works. If the card is absent or the decision cannot reach the server, stay in test mode. Do not paste tickets or ask the model to approve for you.

## 5. Enable individual actions

Only after the test succeeds on the intended client, press **Ctrl+C** on the Windows host. Start the same tunnel in control mode and confirm the private-access prompt.

```powershell
./Start-Daybreak.ps1 -TunnelId 'tunnel_REPLACE_ME' -Label Study -Actions
```

With a saved profile you can use `./Start-Daybreak.ps1 -Resume -Actions` instead. Confirm private access each time.

**Refresh the plugin's tools on ChatGPT web** after the mode change. Reconnect the private plugin if its tool list is still stale. Start a fresh chat. Check for `control` mode and repeat the harmless approval test. A successful test unlocks requests in that chat. Each action still requires its own review.

> Use Daybreak Study to open Calculator.

Check the PC and exact request, then tap **Allow once**. Ask for the result. Try **Open my browser**, then **Search for Minecraft**, or **Open Minecraft** if the launcher is installed. Navigation requires a supported foreground browser. For window actions, ask for the windows first. Approving a list shares eligible titles with the chat. Each action has its own 90-second expiry. If delivery is uncertain, ask for `daybreak_result` before retrying. After three minutes of inactivity, run the test again.

The PC must be unlocked to act. Windows sign-in, secure prompts, a reboot and reconnecting after shutdown may require access to the host. No Windows service is installed. Sign-in startup is optional. To start another time, change to the extracted folder and repeat the desired launch command.

## 6. Optional window inspection

Vision is off by default and never starts at sign-in. Stop the launcher with Ctrl+C. To enable it with your saved connection run the following command.

```powershell
./Start-Daybreak.ps1 -Resume -Actions -Vision
```

For a one-off session, use `./Start-Daybreak.ps1 -TunnelId 'tunnel_REPLACE_ME' -Label Study -Actions -Vision`. Refresh the plugin tools, start a new chat and check that `daybreak_status` shows `vision=true`. Complete the harmless approval test again.

1. Bring a harmless, non-sensitive app such as Paint to the front on the target PC. Use a test drawing with large shapes you can recognise. Check that the app contains no personal data. The launcher console, Codex and some protected windows are excluded.
2. Ask **“Use Daybreak to tell me which window is in front, without an image.”** Review the request, then ask for `daybreak_result`. This shares the app name, title and a temporary ID. You can also use `daybreak_windows` and select its foreground entry.
3. Ask **“Request one snapshot of that window.”** Check the title and tap **Decline**. Confirm the result contains no image.
4. Request another snapshot only if it is safe. Tap **Allow once**. Ask **“Get the Daybreak result now. What shapes can you see?”** The card can preview the image. The chat can fetch that same image once within 60 seconds, before another request replaces it. A text-only client might not show images. Do not claim success without verifying the drawing.
5. To disable this feature, stop VA, restart without `-Vision` and refresh the plugin. Any new snapshot always needs fresh approval.

VA requests the client area from that specific window. It never falls back to a monitor screenshot or video. Window contents may change while the card is open. VA rechecks the foreground window, process and title and refuses detected password fields, protected windows, unavailable capture checks and blank images. These checks **cannot identify every secret or change inside the same app**. Assume anything the app draws can be shared with ChatGPT. Daybreak writes no image files. Your chat provider can retain submitted images independently. Use accessible controls instead if the app cannot supply a usable picture.

## 7. Optional mouse and keyboard control

Start on the intended Windows PC. First complete the [tablet check](TABLET-CHECK.md) and image test above. Stop the old launcher with **Ctrl+C**. For a saved connection use the first command below. For one-off access use the second instead.

```powershell
./Start-Daybreak.ps1 -Resume -Actions -Vision -InputControl
./Start-Daybreak.ps1 -TunnelId 'tunnel_REPLACE_ME' -Label Study -Actions -Vision -InputControl
```

Refresh the private plugin's tools on ChatGPT web, open a new chat, check `inputEnabled=true` and complete the harmless approval check. Only you should operate this PC or have access to this tunnel. Do not use this mode with sensitive apps or on a shared desktop. The actual mouse will move, and another person or app could change focus during input. A click or Enter may submit a form. Keep your hands off the PC while the action runs.

1. Ask **“Show me the active window and request one screenshot.”** Review the title request and the separate snapshot request. If you just launched VA, bring a harmless app to the front first.
2. On the approved **Daybreak card**, choose **Click** and tap the target in the image. Use **Zoom** to enlarge the picture and scroll to small targets. Tap again to adjust the marker. No input is sent while selecting.
3. Tap **Review click**. Check the frozen marker and window title, then tap **Allow once** or **Decline**. Ask for the Daybreak result. A dispatch receipt does not establish that the app responded as intended. Check the result with a fresh snapshot if necessary.
4. For **Drag**, tap the start and then the destination. The amber marker is the start and the mint marker is the end. To change them, tap again to restart. You can also move, double-click, right-click or scroll one notch.
5. Choose **Press key** for Tab, Shift+Tab, Enter, Escape, Space, Backspace, arrows, Home, End, PageUp, PageDown, Ctrl+F, Ctrl+A or Ctrl with Plus, Minus or 0. Choose **Fill empty field** for up to 320 characters of plain, non-sensitive text. This requires an accessible focused empty edit field. It does not press Enter. Credentials, arbitrary key sequences and clipboard commands are out of scope.

For voice targeting, ask **“Read the latest Daybreak result and propose a click on the Play button. Wait for me to approve.”** The client must support image understanding. Verify the marker yourself. A downloaded picture or ordinary chat attachment cannot control VA.

Each snapshot supports one proposal, including declined requests, in the original conversation. Finish the review within 60 seconds of capture. If a new request replaces the snapshot, the window moves, focus changes or the contents change, request a fresh image. VA re-renders the selected window locally to compare it. That check sends no second image to the chat. Animated content, games, tooltips and some browsers may fail this check. Use accessible controls or a supported browser action instead. Never automatically retry an uncertain action.

To disable input, stop VA and relaunch without `-InputControl`. The saved profile and Windows sign-in shortcut never enable it.

## Disconnect or remove

Press **Ctrl+C** in the Windows console. Stop the client before switching modes. Run `./Start-Daybreak.ps1 -Forget` to remove the saved profile and sign-in link. Remove the private plugin from ChatGPT, revoke the dedicated key and remove the tunnel in Platform settings. Delete the extracted folder when finished. These steps leave existing Codex registrations alone.

## Optional local Codex alternative

For an existing Codex workflow, use the ZIP's `Register-Daybreak.ps1` instead of the tunnel launcher with the Codex CLI installed. It runs `codex mcp add daybreak -- <absolute-path-to-Daybreak.Mcp.exe> --mcp` for your Windows user. A different existing registration is left intact. Review it with `codex mcp get daybreak` before replacing it. Start a new Codex conversation, check `daybreak_status` and use `daybreak_check_approval` to test the client form. This mode uses 45-second forms. Remote use of this local registration requires [Codex remote connections](https://learn.chatgpt.com/docs/remote-connections). For optional vision on a fresh local registration use `./Register-Daybreak.ps1 -Vision`. This adds `--vision` after `--mcp`. For reviewed keyboard and mouse tools on a fresh local registration, use `./Register-Daybreak.ps1 -Vision -InputControl`, equivalent to `--mcp --vision --input`. Local Codex uses approval forms with text and image coordinates. Interactive markers are part of the ChatGPT card. Existing registrations are never overwritten. To unregister, end the task and run `codex mcp remove daybreak`. Revoke any paired remote access separately in Connections.
