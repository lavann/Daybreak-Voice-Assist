# Verification and limits

The release is built from a tagged Windows commit. The EXE, the host inside the ZIP and the plugin adapter must have the same SHA-256 digest. The release includes a checksum file. Checksums help detect damaged downloads. They do not establish a trusted publisher. The binary is unsigned.

| Check | Coverage | Limit |
| --- | --- | --- |
| Commands | Fake desktop, parsed phrases, session limits, lost input focus, closed targets, duplicate names and failed actions | A launch request cannot establish that an installed application finished loading. |
| English speech | Synthetic speech in a memory stream with an installed Windows English recogniser, including a wake phrase, window commands and a numbered alias | Recognition varies with voice, language pack, noise and microphone. Speak the displayed command again or edit what Windows heard if confidence is low. |
| Windows UI | A separate test app with a named button, password field and empty editor. The hosted runner checks action review, changed targets, input and placement. | Applications choose which accessibility patterns to expose. Voice Assist scans up to 24 controls per selection. Some applications will require authorised Computer Use. |
| Mobile | Headless Chromium tests at 320, 390 and 768 pixels, using an isolated frame with simulated host responses. The package test checks the embedded resource and offline file separately. | This is not a physical phone pairing test. Support for an interactive panel depends on the connected client. |
| Codex | Local CLI plugin discovery in an isolated profile plus a separate packaged adapter on Windows | No inference requests or changes to a live Codex profile are required. |
| Harts | Fictional local sessions with different roles, credentials-like text, expired drafts, changed IDs and Private display | Only named sessions in the local Codex index are eligible. A 384 KiB tail can miss earlier activity. Excerpts are filtered conservatively, not guaranteed to be free of sensitive text. |

## Reproduce

Run the [build and test commands](../README.md#build-and-test) on Windows. The additional speech test requires English recognition and an English synthesis voice. The desktop acceptance tests run in a disposable GitHub-hosted VM with purpose-built data. Use the Windows checks run linked from each release to review its output.

The optional browser test uses Node.js and Playwright. From the repository root, install Playwright in a development environment, run `npx playwright install chromium`, then run `node tests/remote.cjs`. It intercepts the test page locally and asserts no external requests.

## Operating boundaries

The PC user explicitly shares allowed apps, windows and conversations. Up to eight shared windows may be arranged without a separate prompt. Only the selected window exposes accessible labels. Control requests expire after 30 seconds. A changed caption or target may require resharing. Do not share a window or conversation if its contents must stay private. Pause before changing users, accepting callers or stepping away from an unlocked PC.

The microphone recognises commands, not the identity of the speaker. Nearby speakers and recordings can trigger hands-free mode once you start it. Use the one-shot mode in shared spaces. The pause button stops Daybreak actions. Use the host's account and device settings to revoke remote access.
