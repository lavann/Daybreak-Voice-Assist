# Daybreak Voice Assist · Windows MCP

Ask ChatGPT to open Minecraft, search in your default browser or move a window on your Windows PC. Check the exact request on a Daybreak card and tap **Allow once** or **Decline**.

**[Get the Windows ZIP](https://github.com/lavann/Daybreak-Voice-Assist/releases/tag/v2.4.0) · [Set up another PC](SETUP.md) · [Tests and limits](docs/verification.md)**

## New in 2.4 · Tap the screenshot

[Enable input control](SETUP.md#7-optional-mouse-and-keyboard-control) on the PC you want to operate. Request a fresh window image in a compatible chat. Tap a target in the Daybreak preview, choose **Review click**, check the marker and tap **Allow once**. You can also ask by voice, for example **“Use the screenshot to propose clicking the blue Play button.”** Check the proposed position before approving.

- Move the pointer, click, double-click, right-click, scroll one notch or pick a start and end for a drag.
- Press one supported key or shortcut, or fill a focused empty text field. All require individual review.
- Each image can target one proposal within 60 seconds. A new proposal consumes the target even if declined. VA checks the window, location, focus and pixels again before acting. A changed screen needs a new image.
- Input stays off unless explicitly enabled. It moves the real pointer and can activate consequential actions. Use it only on a private host with nobody else operating the PC. Native Android app support remains unverified.

## Ask about one window

[Enable vision](SETUP.md#6-optional-window-inspection) explicitly with `-Actions -Vision`. Ask **“Which window is in front?”** to review the app and title. Then ask **“Show me that window and tell me what you see.”** A second approval shares a single image of that app's client area. Ask for the Daybreak result within one minute. Your chat client interprets the image if it supports vision. VA runs no local AI service.

Vision is off by default. It never starts with Windows, uses no continuous stream and never falls back to the whole desktop. Treat every image as sensitive. Visible secrets inside an app can be shared. A protected, busy, blank or unsupported window can refuse capture.

## Connection diagnostics

**[Tablet check](TABLET-CHECK.md)** walks through four clients separately. `daybreak_status` reports whether a session exists, a card is waiting, a test was declined or a test approval arrived. On Windows, `./Start-Daybreak.ps1 -Status` checks local readiness without printing the key. The [setup guide](SETUP.md) covers optional protected credentials, sign-in in probe mode and manual control.

## Private ChatGPT connection

The new private connection uses an [OpenAI Secure MCP Tunnel](https://developers.openai.com/api/docs/guides/secure-mcp-tunnels). The Windows PC connects outbound. A private ChatGPT plugin can reach Daybreak in a new conversation without pairing devices or installing Codex on the PC. You need access to both Platform Tunnels and custom ChatGPT plugins. Signing in alone does not make the PC available.

**Android Voice is a compatibility check.** [Voice](https://help.openai.com/en/articles/20001274-chatgpt-voice) can use available plugins and requires on-screen approvals. [OpenAI's custom MCP help](https://help.openai.com/en/articles/12584461-connecting-custom-mcp-servers-in-chatgpt) lists custom connections as web-only. Configure on web and verify the test card on your intended client. Try ChatGPT web with dictation if the Android app lacks the plugin. No live Android session has been verified.

1. On the target PC, extract the ZIP and run `./Start-Daybreak.ps1 -Check` in PowerShell 7.3+. Follow the [setup guide](SETUP.md) to prepare the verified OpenAI client and create a private, single-user tunnel.
2. Run `./Start-Daybreak.ps1 -TunnelId 'tunnel_REPLACE_ME' -Label Study`. Connect the tunnel as a private plugin in ChatGPT web. The default mode exposes status and a harmless approval check.
3. In a fresh chat, ask **“Use Daybreak Study to check the PC and show the approval test.”** Check the host, decline once and allow a second test. Neither changes Windows.
4. Once your client passes, restart the launcher with `-Actions` and refresh the plugin's tools. Test the new chat, then ask **“Open Calculator.”** Every action needs its own tap. Ask for the Daybreak result to confirm dispatch.

Keep only one client running per tunnel. Stop it with **Ctrl+C**. Daybreak runs in the current Windows user session with no inbound desktop endpoint, background Windows service or separate microphone. The optional local Codex registration from 2.0 remains available.

## Tools

| Tool | Scope |
| --- | --- |
| `daybreak_status` | Check availability, desktop lock state and connection mode. |
| `daybreak_check_approval` | Test approval without acting on Windows. |
| `daybreak_open_browser` | Open Google in the default browser. |
| `daybreak_search_web` | Send one URL-encoded search phrase to Google. |
| `daybreak_open_app` | Launch one allowed Start application by name with no arguments. |
| `daybreak_browser_control` | One page up or down, back or forward in the foreground Chrome, Edge, Firefox or Brave window. |
| `daybreak_windows` | Share up to 40 eligible window titles and temporary IDs. |
| `daybreak_window` | Focus, minimise, maximise, restore, snap left or right, or centre on the next display. |
| `daybreak_controls` | Share up to 24 accessible labels and IDs in a selected window. |
| `daybreak_active_window` | With vision enabled, share the foreground app, its title and a temporary ID after approval. |
| `daybreak_screenshot` | With vision enabled, share one approved foreground window image. |
| `daybreak_pointer` | One reviewed point in a fresh snapshot. Supports click, double-click, right-click, move and vertical scroll. |
| `daybreak_drag` | One straight left-button drag between two points in the same window. |
| `daybreak_key` | One supported navigation key or shortcut on the same focused control. |
| `daybreak_write` | Fill a focused, empty accessible field without sending Enter. |
| `daybreak_click` | Invoke one identified button or hyperlink. |
| `daybreak_type` | Set a short value in one empty non-password field without pressing Enter. |

Allowed app names include Calculator, Notepad, Paint, Minecraft Launcher, Minecraft, Minecraft for Windows, Microsoft Edge, Firefox, Google Chrome, Word, Excel, PowerPoint, Spotify and Photos. Installed names must match. In local Codex mode only, for a trusted additional Start entry, add `--allow-app "Exact display name"` after `--mcp` when registering. Coordinates are limited to the approved image. Arbitrary executables, scripts, raw key sequences and desktop coordinates are unsupported.

## Privacy and trust

Use the private plugin only with a dedicated single-user tunnel. Anyone with raw access to the tunnel could submit a decision. Do not share the connection. Review titles and labels as untrusted data, keep secrets out of prompts and check the selected window. Approved results pass through OpenAI. External searches go to Google.

In tunnel mode, `daybreak_result` returns the latest outcome in the same conversation. Only the card receives the one-use ticket in a compatible host. The card calls `daybreak_review`, an app-only tool. Reviews expire after at most 90 seconds. Input reviews also expire with their snapshot. Three minutes of inactivity clears chat state. Missing session metadata leaves only status available. Local Codex uses a separate 45-second approval form.

## Development

Use Windows x64, PowerShell 7.3+ and .NET SDK 10. The [verification guide](docs/verification.md) covers the Windows runner, touch tests, tunnel simulation and local Codex checks.

```powershell
./scripts/Build.ps1
./scripts/Test-Package.ps1 -Directory artifacts/v2.4.0
```

The [v1 release](https://github.com/lavann/Daybreak-Voice-Assist/releases/tag/v1.0.0) retains the original standalone voice application.
