# Daybreak Windows MCP

Control an unlocked Windows PC from a connected Codex conversation in the ChatGPT app. Speak or dictate on your Android tablet, review the proposed action there and keep talking in the same chat.

**[Windows ZIP](https://github.com/lavann/Daybreak-Voice-Assist/releases/latest) · [Set up another PC](SETUP.md) · [Verification and limits](docs/verification.md)**

```text
ChatGPT on the tablet
    ↕  paired Codex conversation, including approvals
Codex on the Windows host
    ↕  local standard input and output
Daybreak.Mcp.exe
    ↕  Windows shell and accessibility controls
Windows applications
```

Version 2 is a local MCP server. Codex starts it on demand. There is no Daybreak microphone, separate phone interface, local approval window, tray process, background service or network listener. Codex handles conversation context, voice input where available and remote access. The EXE uses the Windows Desktop Runtime for accessibility APIs.

## First run

1. On the host, extract the ZIP to a permanent local directory. Use Windows 11 x64, the .NET 10 Desktop Runtime, the Codex CLI and the current desktop app.
2. Run the included `Register-Daybreak.ps1` once as the same Windows user that operates Codex, or follow the [manual CLI instructions](SETUP.md). The script registers a local command. It does not enable remote access.
3. Pair your tablet using the host’s [remote connections settings](https://learn.chatgpt.com/docs/remote-connections). Open one task on that host in the ChatGPT app.
4. Ask for `daybreak_status` and `daybreak_check_approval`. Decline once and accept once on the tablet before trying a real command. The test itself does nothing to the desktop.

A connected host task is essential. Other cloud conversations do not acquire the Windows tools simply because the account is the same. Mobile clients and workspace policies may differ in how they handle [Codex approval forms](https://learn.chatgpt.com/docs/app-server#mcp-server-elicitation-requests). If the tablet does not display the form, use the setup checklist before relying on remote control.

## Example conversation

> Open the browser on this PC.

> Search for Minecraft.

> Show me the available windows and snap the browser to the right.

> Show the accessible controls in that window. Wait for me to choose.

> Click the button labelled Downloads.

Each action requires a fresh user decision in the connected client. The application never accepts “yes” as a tool argument. A computer that needs unlocking or a Windows security prompt still requires attention at the host.

## Tools

| Tool | Scope |
| --- | --- |
| `daybreak_status` | Server version, accessible desktop and client form capability. No window or conversation data. |
| `daybreak_check_approval` | One harmless client confirmation to test your setup. |
| `daybreak_open_browser` | Open Google in the default browser. |
| `daybreak_search_web` | Send one URL-encoded search phrase to Google. |
| `daybreak_open_app` | Launch one allowed Start application by name with no arguments. |
| `daybreak_browser_control` | One page up or down, back or forward in the foreground Chrome, Edge, Firefox or Brave window. |
| `daybreak_windows` | Share up to 40 eligible window titles and temporary IDs. |
| `daybreak_window` | Focus, minimise, maximise, restore, snap left or right, or centre on the next display. |
| `daybreak_controls` | Share up to 24 accessible labels and IDs in a selected window. |
| `daybreak_click` | Invoke one identified button or hyperlink. |
| `daybreak_type` | Set a short value in one empty non-password field without pressing Enter. |

Allowed app names include Calculator, Notepad, Paint, Minecraft Launcher, Minecraft, Minecraft for Windows, Microsoft Edge, Firefox, Google Chrome, Word, Excel, PowerPoint, Spotify and Photos. Installed names must match. For a trusted additional Start entry, add `--allow-app "Exact display name"` after `--mcp` when registering. There is no arbitrary executable, command, URL, script, screenshot or coordinate tool.

## Safety and privacy

The server uses [MCP form elicitation](https://modelcontextprotocol.io/specification/2025-11-25/client/elicitation) with one pending request per connection. Approval expires after 45 seconds. Only a matching response with a positive choice authorises dispatch. Review window titles and labels as untrusted text. Avoid sharing sensitive data. The client, rather than this server, authenticates and pairs devices. A trusted local client is required. Daybreak cannot distinguish an Android user from other clients that provide the same protocol response.

Window and control identifiers are short-lived and local to the process. Closing the connection discards them. The server has no conversation index, audio history, clipboard integration or persistent approval database. The host app and external sites have their own policies.

## Development

Build in a clean checkout with PowerShell 7.3+ and .NET SDK 10 on Windows x64.

```powershell
./scripts/Build.ps1
./scripts/Test-Package.ps1 -Directory artifacts/v2.0.0
```

The Windows workflow also tests real windows in a disposable runner. See the [test guide](docs/verification.md) for the isolated Codex host test. The [v1 release](https://github.com/lavann/Daybreak-Voice-Assist/releases/tag/v1.0.0) retains the old standalone voice application. The two versions are separate choices.
