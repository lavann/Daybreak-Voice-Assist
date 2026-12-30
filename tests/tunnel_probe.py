"""From an extracted bundle with the verified client, run py -3 path/to/tunnel_probe.py.
Exercises only probe mode and a loopback control plane. No live account required.
"""

import datetime
import hashlib
import json
import os
import pathlib
import queue
import shutil
import subprocess
import sys
import tempfile
import threading
import time
import uuid
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

here = pathlib.Path.cwd()
tunnel = "tunnel_" + uuid.uuid4().hex
jobs = queue.Queue()
answers = queue.Queue()
paths = set()
polled = threading.Event()
interrupt = threading.Event()
interrupted = threading.Event()


class LocalMock(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def send(self, status, body=None):
        self.send_response(status)
        self.send_header("Content-Type", "application/json")
        try:
            self.end_headers()
            if body:
                self.wfile.write(json.dumps(body).encode())
        except (ConnectionResetError, BrokenPipeError):
            pass

    def do_GET(self):
        path = self.path.split("?")[0]
        paths.add(path)
        if path.endswith("/poll"):
            if interrupt.is_set():
                interrupt.clear()
                interrupted.set()
                self.send(503, {"error": "simulated temporary outage"})
                return
            polled.set()
            try:
                job = jobs.get(timeout=0.3)
            except queue.Empty:
                self.send(204)
                return
            self.send(200, {"commands": [job]})
        elif path.endswith("/" + tunnel):
            self.send(
                200,
                {
                    "id": tunnel,
                    "tunnel_id": tunnel,
                    "name": "Fixture",
                    "status": "active",
                    "type": "mcp",
                },
            )
        else:
            self.send(404, {"error": "not found"})

    def do_POST(self):
        path = self.path.split("?")[0]
        paths.add(path)
        raw = self.rfile.read(int(self.headers.get("Content-Length", "0")))
        if path.endswith("/response"):
            answers.put(json.loads(raw))
            self.send(200, {"ok": True})
        else:
            self.send(404, {"error": "not found"})


s = ThreadingHTTPServer(("127.0.0.1", 0), LocalMock)
threading.Thread(target=s.serve_forever, daemon=True).start()
seq = 0


def rpc(method, params, notify=False):
    global seq
    seq += 1
    command = {"jsonrpc": "2.0", "method": method, "params": params}
    if not notify:
        command["id"] = seq
    jobs.put(
        {
            "request_id": "req_" + str(seq),
            "shard_token": "fixture",
            "command_type": "jsonrpc",
            "channel": "main",
            "created_at": datetime.datetime.now(datetime.timezone.utc)
            .isoformat()
            .replace("+00:00", "Z"),
            "response_timeout": "10s",
            "headers": {"MCP-Protocol-Version": ["2025-11-25"]},
            "jsonrpc": command,
        }
    )
    try:
        r = answers.get(timeout=12)
    except queue.Empty:
        raise RuntimeError(f"timeout {method} {seq}")
    assert r["request_id"] == "req_" + str(seq), r.keys()
    if notify:
        return
    res = r.get("resp_json", {})
    if "result" not in res:
        print("Non-result", str(r)[:720])
        raise RuntimeError("no result")
    return res["result"]


def call(name, args=None, session="fixture-a"):
    if args is None:
        args = {}
    return rpc(
        "tools/call",
        {"name": name, "arguments": args, "_meta": {"openai/session": session}},
    )


client = here / "tunnel-client.exe"
if not __debug__:
    raise RuntimeError("Assertions required")
if (
    hashlib.sha256(client.read_bytes()).hexdigest()
    != "c1a06b0ee0f6f5c50eef66069d97a1936188420717f20f9461e39d5f127932a4"
):
    raise RuntimeError("Expected official Windows tunnel-client v0.0.23")
env = {
    k: v
    for k, v in os.environ.items()
    if k.upper()
    in (
        "SYSTEMROOT",
        "TEMP",
        "TMP",
        "LOCALAPPDATA",
        "PROGRAMFILES",
        "PROGRAMFILES(X86)",
        "USERPROFILE",
        "PATH",
        "PATHEXT",
        "APPDATA",
        "WINDIR",
        "PROGRAMDATA",
        "COMSPEC",
    )
}
# Exercise the launcher with isolated paths and a simulated key. Restrict
# all control plane traffic to the fixture, including after a restart.
context = tempfile.TemporaryDirectory(prefix="VA probe ", dir=here)
folder = pathlib.Path(context.name)
for name in ("Daybreak.Mcp.exe", "tunnel-client.exe"):
    shutil.copyfile(here / name, folder / name)
script = (here / "Start-Daybreak.ps1").read_text(encoding="utf-8")
for special in ("Startup", "LocalApplicationData"):
    token = f"([Environment]::GetFolderPath('{special}'))"
    assert script.count(token) == 1
    script = script.replace(token, "$PSScriptRoot")
assert script.count("https://api.openai.com") == 1
script = script.replace("https://api.openai.com", f"http://127.0.0.1:{s.server_port}")
script = script.replace(
    "while(!$process.WaitForExit(400))",
    "while(!(Test-Path -LiteralPath ./stop.fixture) -and !$process.WaitForExit(400))",
)
assert "https://" not in script.split("foreach($arg in 'run'")[1]
assert "stop.fixture" in script
(folder / "Fixture.ps1").write_text(script, encoding="utf-8")
pwsh = [shutil.which("pwsh"), "-NoProfile", "-NonInteractive", "-Command"]
env["NO_PROXY"] = "127.0.0.1,localhost"


def launcher(command):
    return subprocess.run(
        [*pwsh, "$ErrorActionPreference='Stop';" + command],
        cwd=folder,
        env=env,
        capture_output=True,
        text=True,
        check=True,
        timeout=15,
    ).stdout


key = "fixture-only"
start = f"function Read-Host {{ConvertTo-SecureString '{key}' -AsPlainText -Force}}; ./Fixture.ps1 -TunnelId {tunnel} -Label Study -SaveProfile"
process = subprocess.Popen(
    [*pwsh, start],
    cwd=folder,
    stdin=subprocess.DEVNULL,
    stdout=subprocess.PIPE,
    stderr=subprocess.STDOUT,
    encoding="utf8",
    errors="replace",
    env=env,
    creationflags=subprocess.CREATE_NO_WINDOW,
)
logs = []


def read():
    for line in process.stdout:
        if (
            "error" in line.lower()
            or "failed" in line.lower()
            or "fatal" in line.lower()
            or "invalid" in line.lower()
        ):
            logs.append(line[:700])


threading.Thread(target=read, daemon=True).start()
try:
    for _ in range(50):
        time.sleep(0.08)
        if process.poll() is not None:
            break
        if polled.is_set():
            break
    if process.poll() is not None:
        raise RuntimeError("client exited early")

    def init():
        return rpc(
            "initialize",
            {
                "clientInfo": {"name": "daybreak-test", "version": "2.3.0"},
                "protocolVersion": "2025-11-25",
                "capabilities": {},
            },
        )

    print("Init", init()["serverInfo"])
    listing = rpc("tools/list", {})
    tools = [x["name"] for x in listing["tools"]]
    print("tools", tools)
    assert "daybreak_open_app" not in tools and "daybreak_open_browser" not in tools

    def status(session):
        return json.loads(
            call("daybreak_status", session=session)["content"][0]["text"]
        )

    assert (
        status("fixture-a")["host"] == "Study"
        and status("fixture-a")["mode"] == "probe"
    )
    resource = rpc("resources/read", {"uri": "ui://daybreak/confirm-2-3.html"})
    assert "daybreak_review" in resource["contents"][0]["text"]

    def review(choice):
        pending = call("daybreak_check_approval")
        token = pending["_meta"]["daybreakReview"]["ticket"]
        assert token not in str(pending["content"])
        other = call(
            "daybreak_review", {"ticket": token, "choice": "allow"}, "fixture-b"
        )
        assert other["isError"]
        decision = call("daybreak_review", {"ticket": token, "choice": choice})
        assert not decision["isError"]
        assert call("daybreak_review", {"ticket": token, "choice": choice})["isError"]
        print(choice, call("daybreak_result")["content"][0]["text"])

    review("deny")
    assert status("fixture-a")["testDeclineSeen"]
    interrupt.set()
    assert interrupted.wait(5)
    review("allow")
    assert status("fixture-a")["reviewTestPassed"]
    print("PASS recovered from a simulated 503 without manual reconnect")
    profile = folder / "Harten" / "VoiceAssist" / "host.json"
    assert key not in profile.read_text()
    diagnostics = json.loads(launcher("./Fixture.ps1 -Status | ConvertTo-Json"))
    assert (
        diagnostics["HostLabel"] == "Study" and diagnostics["Mode"] == "--chatgpt-probe"
    ), diagnostics
    assert "Client ready" in diagnostics["Connection"], diagnostics
    print("PASS protected profile and local readiness")
    init()
    assert (
        status("fixture-a")["reviewTestPassed"]
        and not status("fixture-new")["reviewTestPassed"]
    )
    print("PASS tunnel-client with local mock, no live endpoint or key")
    stop = folder / "stop.fixture"
    stop.touch()
    assert process.wait(10) == 0
    stop.unlink()
    polled.clear()
    process = subprocess.Popen(
        [*pwsh, "./Fixture.ps1 -Resume"],
        cwd=folder,
        stdin=subprocess.DEVNULL,
        stdout=subprocess.PIPE,
        stderr=subprocess.STDOUT,
        encoding="utf8",
        errors="replace",
        env=env,
        creationflags=subprocess.CREATE_NO_WINDOW,
    )
    threading.Thread(target=read, daemon=True).start()
    assert polled.wait(8)
    init()
    restored = status("fixture-a")
    assert restored["mode"] == "probe" and not restored["reviewTestPassed"]
    print("PASS saved profile reconnects without restoring approvals")
except (AssertionError, RuntimeError, KeyError) as ex:
    print("error", type(ex).__name__, str(ex)[:250], sorted(paths)[:6])
    print("logs", "".join(logs[-3:])[:1500])
    sys.exit(1)
finally:
    (folder / "stop.fixture").touch()
    process.wait(10)
    s.shutdown()
    s.server_close()

# This is a disposable directory, never the Windows Startup folder.
try:
    out = launcher(
        "./Fixture.ps1 -EnableStartup; ./Fixture.ps1 -Status | ConvertTo-Json"
    )
    links = list(folder.glob("*.lnk"))
    assert len(links) == 1 and "ProbeAtSignIn" in out
    args = launcher(
        "$s=New-Object -ComObject WScript.Shell; $s.CreateShortcut((Get-ChildItem *.lnk).FullName).Arguments"
    )
    assert "-Resume" in args and "-Actions" not in args and key not in args
    launcher("./Fixture.ps1 -DisableStartup")
    assert not links[0].exists()
    # Check that the saved secret can be decrypted by this user without
    # printing it. Exit before any second loopback poll.
    test = launcher(
        "$data=Get-Content -Raw ./Harten/VoiceAssist/host.json | ConvertFrom-Json; (ConvertTo-SecureString $data.protectedKey).Length"
    )
    assert int(test) == len(key)
    launcher("./Fixture.ps1 -Forget")
    assert not profile.exists()
    print("PASS probe-only startup shortcut and removal in temporary folder")
finally:
    context.cleanup()
