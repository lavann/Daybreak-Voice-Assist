# Verification and trust boundary

The release is built on a Windows runner using .NET 10. The server is unsigned. SHA256SUMS.txt checks the downloaded bytes against the release. A digest alone does not establish publisher identity.

## Reproducible checks

- `scripts/Build.ps1` runs the protocol suite with a simulated desktop. It checks unsupported clients, refusal, cancellation, expiry, replay, app replacement, stale targets and input validation. The suite never changes the local desktop.
- `scripts/Test-Package.ps1 -Directory artifacts/v2.4.0` checks the standalone executable against the ZIP, checksums, MCP handshake, status and process exit when the client disconnects.
- The hosted Windows workflow uses a purpose-built test app. It verifies that the password field is excluded and a rejected entry has no effect. A simulated client then approves a field and button. The receiving app checks the exact outcome. This is an isolated protocol test, not a live device approval.
- With the Codex CLI installed, run `scripts/Test-Codex.ps1 -Bundle <extracted-folder>` to test registration and the no-op in a disposable Codex profile. It checks the expected server and ephemeral thread before replying to the test form. It performs no model task and does not change the live Codex registration.

## Private ChatGPT connection

- `tests/CloudChecks.cs` runs during the build. The suite includes the restricted probe catalogue, per-chat test gate, result isolation, metadata-only tickets, exact approval arguments, lock, idle eviction, wrong sessions, expiry, double submission and stale IDs.
- The package test launches the actual server in probe mode. On the hosted runner only, it also uses the card protocol to request an approved move of the test app and checks the resulting Windows position.
- With Playwright and Chromium available, run `node tests/review.cjs` from the repository. Set `TEST_CHROMIUM` to a local browser executable if needed. The sandboxed frame fixture tests touch input, light and dark layouts from 320 to 1024 pixels, escaped labels, synthetic click refusal and expiration. It cannot establish availability in ChatGPT.
- To try the official transport without a key, unpack the verified Windows ZIP and run `./Start-Daybreak.ps1 -Prepare` there. From that directory run `py -3 -B C:\path\to\repo\tests\tunnel_probe.py` with Python 3.11+. It drives the pinned [OpenAI Windows client](https://github.com/openai/tunnel-client/releases/tag/v0.0.23) against a temporary loopback simulation using a dummy credential. The fixture substitutes a loopback URL and temporary profile and Startup paths in a copy of the launcher. It exercises a simulated 503, readiness, a protected profile, a probe-only sign-in shortcut, resume without approvals and removal. It launches the probe only. No Platform connection, plugin installation, model or device is involved.

Local Codex uses elicitation. The pinned [tunnel dispatcher](https://github.com/openai/tunnel-client/blob/v0.0.23/pkg/dispatcher/internal/processor.go) cannot forward a server-initiated approval request. The separate ChatGPT mode therefore uses a [review card](https://developers.openai.com/plugins/reference) and a later receipt. The card uses a trusted click, a short-lived one-use ticket in result metadata and an app-only decision tool. The server keeps one immutable request per chat in memory, checks it on receipt and consumes it before dispatch. Only one runtime should serve each tunnel.

## Window inspection

- `tests/VisionChecks.cs` checks both transports with simulated data. It covers the opt-in, review scope, focus change before and during capture, refusal, lock, timeouts and one-use delivery. The touch harness renders an in-memory JPEG under the card's content policy.
- On a disposable Windows runner the package test checks refusal on a password fixture and requests one image of a dedicated foreground test app. It decodes the card and result, checks that the same JPEG reached both and samples the two expected colours. No image is uploaded as a build artifact.
- The Windows helper uses [PrintWindow](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-printwindow) with the client-only flag. It requires successful capture-affinity checks and rejects a detected password control. The operation is limited to one worker. A blocked renderer can occupy the worker until it returns or the process closes. After four seconds the request fails. VA discards late results. The source limit is nine million pixels. JPEG output is at most 1280 pixels on its longest edge and 240 KiB.
- The ChatGPT card gets a preview. The requesting conversation can retrieve the same image once, for up to 60 seconds or until replaced. In local Codex mode the accepted form returns an MCP image directly. VA does not write an image file. The receiving chat's retention and display policies still apply. No Android or live cloud image support is established by these tests.

## Screenshot input

The review card maps a point in the rendered image rectangle to zero-based JPEG pixels. The Windows host maps each pixel centre to the original client area in physical screen coordinates, including negative monitor origins. `tests/GestureChecks.cs` exercises malformed requests, isolation, replay, timeouts, displacement and changed image or keyboard focus. The touch fixture checks scaled taps, two-marker drags, synthetic clicks, review and refusal.

The Windows job uses a dedicated two-colour test app to report a click, a drag between its panels, a key and the exact text received. Input checks run on the disposable hosted desktop. The loopback tunnel test runs in probe mode only.

An input-enabled chat keeps the approved JPEG and its target in memory for up to 60 seconds, even if the chat retrieved the image earlier. A proposal consumes that target and includes a preview only in widget metadata. Window identity, coordinates, DPI, focus and a fingerprint of the full-resolution client pixels are rechecked locally. Pointer paths are hit-tested. A check cannot prevent all races after verification or tell what an application will do. The foreground window can change at dispatch. Treat visible labels and images as untrusted. Windows can [reject injected input](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput). VA does not elevate or retry a failed operation.

## Limits

ChatGPT must keep the ticket out of model input, enforce app-only visibility, render the resource and provide the same `openai/session` metadata to both tool calls. The session value correlates calls but does not authenticate a user. Someone who controls a raw client or the tunnel could simulate approval. Restrict access to a single trusted owner. Missing session data or an unanswered card cannot run an action. A lock observed during review rejects the request. Closing the host discards pending state.

The local Codex path trusts the client to show a form and obtain a human answer. The server cannot prove which screen supplied a response or force a particular client to render a form. Tablet use requires a successful [device check](../SETUP.md). Test again after changing clients, hosts or permissions.

The browser and application tools report dispatch, not completion of a page load, app workflow or download. Titles, foreground windows, accessibility providers and controls can change independently. Refresh a stale selection. Do not issue a duplicate request until you have checked the earlier result.

The window scanner skips a selection of protected or administrative processes and considers only visible, enabled controls the target exposes. These checks cannot classify every sensitive app or every consequence of a button. Labels and text may be visible to the client. Do not put secrets, credentials, private records or payment information in the conversation or forms.
