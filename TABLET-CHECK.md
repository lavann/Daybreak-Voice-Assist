# VA · Android tablet check

This check uses a harmless test in **probe mode**. No Windows actions are needed. Start the Windows host and add the private plugin on ChatGPT web as described in SETUP.md. The host must be unlocked. Keep control mode off throughout the check.

Try each of these separately. Start a **fresh chat per row**, using the same private workspace and plugin. If Voice starts its own conversation, do the entire row there. Do not paste a review ticket, key or screenshot into the chat.

| Client | Plugin listed | Status answered | Decline received | Allow test received |
| --- | --- | --- | --- | --- |
| ChatGPT web on a desktop | | | | |
| ChatGPT web on the tablet | | | | |
| Android ChatGPT app in text mode | | | | |
| Android ChatGPT app in Voice | | | | |

1. Ask **“Use Daybreak Study to check the PC. Give me the host, mode, session availability and next step.”** Replace Study with your label. Verify the correct host, `mode=probe`, `sessionAvailable=true` and `reviewTestPassed=false`. Stop if a new chat has a previous result.
2. Ask **“Run Daybreak’s harmless approval check.”** Tap **Decline** within 90 seconds. Ask for `daybreak_status`. Expect `testDeclineSeen=true` and `reviewTestPassed=false`.
3. Ask for a second harmless check. Tap **Allow test** and ask for status again. Both values should now be true. Ask for `daybreak_result` to confirm that nothing ran. Three minutes of inactivity clears the test.
4. Start another chat. Both flags should be false. Record the client and which step succeeded. Never assume one client works because another passed.

## If a step fails

- **No plugin** — check the account, workspace, plugin selection and whether this client supports custom MCP. Try ChatGPT web with keyboard dictation. Web setup does not guarantee Android app availability.
- **No answer** — on Windows use `./Start-Daybreak.ps1 -Status`. A ready tunnel alone cannot prove ChatGPT has access.
- **No session or no card** — return to the web client. A spoken yes cannot replace a tap. Let the request expire.
- **Card visible but no result** — check `waitingForTap`. If it stays true, that client did not deliver a decision. Stay in probe mode.
- **Locked, restarted or disconnected** — reconnect and start the check again. Never repeat a real action to test a lost reply.

Use control only from a client that completes the check. OpenAI documents [custom connections](https://help.openai.com/en/articles/12584461-connecting-custom-mcp-servers-in-chatgpt) on web and [Voice approvals](https://help.openai.com/en/articles/20001274-chatgpt-voice) on screen.


## Optional input check after probe and vision pass

This separate check requires [input control](SETUP.md#7-optional-mouse-and-keyboard-control) on the target PC. Use a disposable blank drawing in Paint. Confirm the active app and approve a single picture. If there is no interactive Daybreak preview, record that limitation. Never use a sensitive window for this test.

- Pick **Click**, tap inside the drawing area and check that only a marker appears. Choose **Review click** and **Decline**. The drawing should be unchanged.
- Get a fresh image and repeat. Tap **Allow once** and verify that the mark appears at the chosen point in the next screenshot.
- On a new screenshot choose **Drag** and select two points. Check both markers before approving. Verify the line in a new image.
- For a negative test, move the window on the PC between review and approval. VA should refuse the stale request. Confirm there was no extra mark.
- Optionally focus an empty, accessible test field and use **Fill empty field** with a harmless word. Confirm it appears without submitting. If the app cannot expose reliable focus, record the failure and stop.
