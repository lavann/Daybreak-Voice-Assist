# Connect a Windows PC

Use Windows 11 x64 with the [Microsoft .NET 10 Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) for the release build. Install the Windows English speech pack if you plan to speak directly to the PC. The Windows app also accepts typed commands.

## Local voice

1. Download the ZIP from [Releases](https://github.com/lavann/Daybreak-Voice-Assist/releases) and extract it to a permanent directory. Keep the hidden `.agents` folder. Verify the ZIP against SHA256SUMS.txt with `Get-FileHash`.
2. Open `Daybreak.VoiceAssist.exe` at the top of the extracted folder. The microphone and Codex control both start off.
3. Click the microphone and say “Open browser”. For a sequence, check **Hands-free**, click the microphone and say “Daybreak open browser”, then “Daybreak search for Minecraft”. Allow a pause between instructions. Say “Daybreak stop listening” or use **Pause all** to stop this app.
4. Check **Allowed apps**. Click a name to remove it. Add installed apps from the drop-down only if you want both local voice and authorised Codex sessions to be able to launch them. App choices reset when the window closes.

The separate EXE download supports local use. The ZIP includes both the app and the Codex plugin.

Say “What can I say?” for help. **Speak local replies** optionally reads local feedback with Windows text-to-speech. During spoken feedback Voice Assist closes its recogniser. It only resumes an existing hands-free session if its original deadline is still valid. Stop listening, lock or pause to cancel. Spoken replies can be audible to bystanders.

## Windows and controls

Use **Share a window**, choose the exact target and press **Share**. Repeat for up to eight windows. The most recent one becomes the active target. Say “list windows”, “switch to window two”, “snap right”, “next monitor”, “restore window” or “maximise window”. With hands-free mode, prefix each command with “Daybreak”. Window titles and processes must still match. If an app changes its title, reselect it and share it again.

Say “show controls” or inspect the numbered list on the PC. “Click two” and “type Hello into three” create a 30-second proposal. Review the exact proposal on the PC and choose **Allow once**. Only local requests support a spoken “confirm action”. Nothing is submitted automatically. Voice Assist cannot see every control, especially in custom-rendered windows. Use an authorised Codex Computer Use session when appropriate.

After a Codex request, ask “review status” on the same connection. Check the target app after dispatch. A completed invocation reports that Windows accepted the action. The next page or business outcome still needs verification.

Use **Stop sharing all** to clear the shared list, or **Pause all** to end the Daybreak session as well.

## Install the Codex host plugin

Use a recent Windows [Codex CLI](https://developers.openai.com/codex/cli/) with plugin marketplace support. From PowerShell in the **extracted ZIP root** run the following commands.

```powershell
codex plugin marketplace add (Get-Location).Path
codex plugin add daybreak-voice@harten-daybreak
```

Check the plugin in your desktop client and enable it if required. Restart the client after saving work if it hasn't picked up the plugin. Start a fresh task on the host and ask “Use Daybreak Voice to check whether my PC is online”. The status command should report that controls are paused. If the tools are missing, check that you installed the built ZIP and the host selected in Codex is this Windows PC.

## From a phone, tablet or laptop

1. On the Windows host, open the desktop app’s **Settings → Connections → Control this PC**. Choose **Set up** or **Add**. Scan the QR code on your device and finish account verification. Use the same account and workspace. Pair each supported device separately.
2. Select the connected PC in **Codex** or **Remote** in the mobile app. For a supported laptop use **Settings → Connections → Control other devices**. Available controls vary by client and workspace. See [Remote connections](https://learn.chatgpt.com/docs/remote-connections).
3. On the PC, check the listed apps and choose **Enable** for a limited session. Leave Voice Assist running. This allows the Daybreak tools for local Codex clients in your Windows session. It does not restrict access to one particular phone.
4. Use [voice chat](https://learn.chatgpt.com/docs/features/voice) where available, or use your device keyboard’s dictation to send the request in the same Codex task. Say “Use Daybreak Voice to open my browser”, then “Search for Minecraft”.
5. For screen reading, clicks and text entry, review **Settings → Computer use** separately on the host. Ask “Use Computer Use to read the results. Tell me which one is the official site.” Approve access only to apps you intend to share. Keep Windows awake, unlocked and visible. Don't use the keyboard and mouse at the same time as Computer Use.

Voice Assist has no public listener, independent mobile app or remote unlock feature. Pairing and voice availability depend on OpenAI’s supported host and client features. Windows speech recognition runs on the host for local commands. Voice, prompts and approvals sent using Codex use your existing service and account limits. Search phrases go to Google. Visual work is governed by [Computer Use permissions](https://learn.chatgpt.com/docs/computer-use).

## Phone and tablet controls

Ask “Show the Daybreak Voice Remote” in a connected task. Hosts that render MCP Apps can show the touch panel. Pick a shortcut or use keyboard dictation. Review the words, then tap **Send to PC**. **Host linked** means the panel has connected to its MCP host. Use **Status** to check the Windows bridge and whether it is enabled.

If the host does not display the panel, use voice or keyboard dictation in the paired Codex task. You can also open the ZIP’s self-contained **Voice-Remote.html** on your device and use **Copy prompt**. The standalone file is a composer with no network access. Paste the prompt into the connected task yourself. It cannot send commands or pause the PC directly.

## Talking to the Harts

Choose **Agents → Load names** on the PC. Select an indexed Codex conversation, give it a unique name such as **Hart 21** or **Studio**, then choose **Share**. Sharing is in memory until pause or exit. Daybreak Private display disables this integration. Index and session discovery use your local `CODEX_HOME`. No message is sent to a Hart during setup.

Try “list agents”, “status of Hart 21”, “read Hart 21” and “open agent Hart 21”. The reader checks the exact thread identity and looks for public updates in the last 384 KiB. A turn marker is not proof that a task is currently running. By default only status is returned. Excerpts need separate consent and may include private information even with filtering.

“Ask Hart 21 what needs review?” prepares a two-minute draft. Review it in **Agents**. **Open chat and copy draft** opens the conversation and replaces the clipboard. Check the destination and send it yourself in Codex. The remote cannot press this button through the bridge.

## Stop and remove

Use **Pause all** or **Ctrl+Alt+F12** if the shortcut is shown. Closing the window ends the local bridge. Locking Windows, switching sessions or suspending the PC pauses the app. The bridge cannot enable itself.

To stop remote access, separately disconnect the device in **Settings → Connections**, end the Codex task and review Computer Use permissions. Pausing Daybreak does not revoke those separate capabilities.

Remove the local plugin and its dedicated marketplace before deleting the extracted folder.

```powershell
codex plugin remove daybreak-voice@harten-daybreak
codex plugin marketplace remove harten-daybreak
```

For an update, remove the old plugin and marketplace, exit the old app, extract the new ZIP, and repeat setup. Both executable copies must be the same build.
