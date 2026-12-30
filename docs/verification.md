# Verification and trust boundary

The release is built on a Windows runner using .NET 10. The server is unsigned. SHA256SUMS.txt checks the downloaded bytes against the release. A digest alone does not establish publisher identity.

## Reproducible checks

- `scripts/Build.ps1` runs the protocol suite with a simulated desktop. It checks unsupported clients, refusal, cancellation, expiry, replay, app replacement, stale targets and input validation. The suite never changes the local desktop.
- `scripts/Test-Package.ps1 -Directory artifacts/v2.0.0` checks the standalone executable against the ZIP, checksums, MCP handshake, status and process exit when the client disconnects.
- The hosted Windows workflow uses a purpose-built test app. It verifies that the password field is excluded and a rejected entry has no effect. A simulated client then approves a field and button. The receiving app checks the exact outcome. This is an isolated protocol test, not a live device approval.
- With the Codex CLI installed, run `scripts/Test-Codex.ps1 -Bundle <extracted-folder>` to test registration and the no-op in a disposable Codex profile. It checks the expected server and ephemeral thread before replying to the test form. It performs no model task and does not change the live Codex registration.

## Limits

Daybreak trusts the host client to show the form and obtain a human answer. The server cannot prove which screen supplied a response or force a particular client to render a form. Tablet use requires a successful [device check](../SETUP.md). Test again after changing clients, hosts or permissions.

The browser and application tools report dispatch, not completion of a page load, app workflow or download. Titles, foreground windows, accessibility providers and controls can change independently. Refresh a stale selection. Do not issue a duplicate request until you have checked the earlier result.

The window scanner skips a selection of protected or administrative processes and considers only visible, enabled controls the target exposes. These checks cannot classify every sensitive app or every consequence of a button. Labels and text may be visible to the client. Do not put secrets, credentials, private records or payment information in the conversation or forms.
