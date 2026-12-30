# Changelog

## 2.4.0 - 2026-12-30

- Tap a point on an approved Daybreak screenshot or ask for a target by voice. Check the marker and approve the gesture separately. Zoom, click, double-click, right-click, move, scroll and two-point drag are available on compatible cards.
- Press supported keys and shortcuts or fill an accessible empty field. The Windows launcher requires `-Actions -Vision -InputControl`. Sign-in startup stays in probe mode.
- One snapshot supports one proposal for up to 60 seconds. VA checks the selected window, focus, position and pixels again before dispatch.
- Includes the [tablet checklist](https://github.com/lavann/Daybreak-Voice-Assist/blob/v2.4.0/TABLET-CHECK.md). Native Android Voice and card compatibility still require a real device test.

## 2.3.0 - 2026-12-30

- Enable optional window inspection with `-Actions -Vision` or use `--mcp --vision` in a trusted local client. Probe mode and sign-in startup keep it off.
- Ask which window is active, then approve a separate snapshot of the reviewed foreground window. The card supports a preview. Retrieve the image once in the same conversation within 60 seconds.
- VA checks the target, lock state, detected password fields and window protection. Unsupported images fail without a full-screen fallback. Visible data can still be sensitive. Use a private connection and review each request.
- Includes the [tablet check](https://github.com/lavann/Daybreak-Voice-Assist/blob/v2.3.0/TABLET-CHECK.md). Live Android Voice and image support remain unverified.

## 2.2.0 - 2026-12-30

- Check the Windows host with `-Status` and see the next step in ChatGPT with `daybreak_status`. The included [tablet check](https://github.com/lavann/Daybreak-Voice-Assist/blob/v2.2.0/TABLET-CHECK.md) tests web, Android text and Voice separately. Android Voice availability is still unverified.
- Optionally protect a saved connection with Windows user encryption. Resume it manually or start a visible probe at sign-in. Control always requires a separate choice.
- Recover from temporary network interruptions and restart a lost MCP process. A replacement process starts without previous approvals. Remove saved access and the startup shortcut with `-Forget` and revoke the runtime key separately.

## 2.1.0 - 2026-12-30

Daybreak can now connect one Windows PC to a private ChatGPT plugin through OpenAI Secure MCP Tunnel. You can start a fresh supported conversation without pairing the tablet to Codex.

- The Windows ZIP includes a launcher, a verified client download and step-by-step setup for another PC. Start in test mode with no desktop commands.
- Control mode requires a harmless test in each chat and a fresh, single-use review card for each request. A separate result tool reports what happened.
- Local Codex registration and approval forms remain available.

Use only with a private, single-user tunnel. Configure the plugin on ChatGPT web. Android Voice availability depends on the client and account and has not been verified live. Approvals require an on-screen tap.

## 2.0.0 - 2026-12-30

Daybreak is now a Windows MCP server that Codex starts on the host PC. Use a single connected conversation in the ChatGPT app to request and review actions.

- One local executable, eleven tools and a one-time registration script. No second app, microphone, public endpoint or Windows approval window.
- Review individual actions through a client form. Missing, declined, expired or unmatched approvals cannot execute the action. Start with the harmless approval check on your tablet.
- The ZIP includes a Windows host setup guide, pairing steps and removal instructions. Requires the .NET 10 Desktop Runtime on Windows x64.

This is a breaking change. The standalone speech application, mobile HTML panel, agent reader and local plugin marketplace remain in v1. Close and unregister the previous plugin before registering v2. Android form availability must be checked on your device.

## 1.0.0 - 2026-12-30

Voice Assist 1.0 combines local Windows voice control, the Codex plugin, Voice Remote and named agents.

- Use one-shot or hands-free speech with contextual follow-ups, an optional spoken response and automatic microphone suspension during playback.
- Open allowed apps, search the web, arrange shared windows and request clicks or text entry with local approval.
- Check the outcome of a review on the requesting connection. Status receipts expire after two minutes.
- Use the touch panel in compatible MCP Apps hosts or prepare prompts offline for a paired Codex task.
- Read explicitly shared agent status and prepare drafts for review. Sending remains manual.

## 0.6.0 - 2026-12-30

- Choose individually shared local Codex conversations, use spoken names, check status or opt into brief visible reply excerpts.
- Prepare a draft for a Hart with a two-minute review window. The user opens the thread and sends the message. No queue writes or automatic sends.

## 0.5.0 - 2026-12-30

- Open Voice Remote in a compatible MCP Apps host. Use big touch targets and keyboard dictation, then review and send a single command.
- Use the included offline HTML composer to prepare prompts for clients without MCP Apps. It cannot operate a PC on its own.

## 0.4.0 - 2026-12-30

- Share up to eight windows locally. List or switch them by number and manage the selected layout from voice or Codex.
- Snap within the monitor work area, centre on the next display, or request focus, minimise, maximise and restore. No close or terminate action.

## 0.3.0 - 2026-12-30

- Share a single window and use numbered, accessible targets to propose clicks and text entry in empty fields.
- Review the window and action locally. Recheck the target before acting. Pause, target changes and timeout invalidate pending actions.

## 0.2.0 - 2026-12-30

- Refine searches, repeat supported actions, open the last subject as an allowed app or clear the five-minute context.
- Use optional Windows speech feedback and the new Codex `daybreak_command` tool. Local commands and separate adapter processes have separate context.

## 0.1.0 - 2026-12-30

First public preview of Daybreak Voice Assist for Windows x64.

- Local English speech commands, optional wake phrase and typed input.
- Open allowed Start apps, launch the default browser, search Google and navigate a foreground browser.
- Desktop Codex plugin with six local MCP tools and a skill for follow-up requests through authorised Computer Use.
- Timed opt-in control, a local pause shortcut and automatic pause on lock or suspend.

Download the **ZIP** for the app and plugin. Extract it and follow **SETUP.md** on the host PC. The separate EXE runs local commands. Requires the .NET 10 Desktop Runtime. For remote voice, pair a supported device with your Codex host. No public MCP endpoint is required.
