"""From an extracted bundle with the verified client, run py -3 path/to/tunnel_probe.py.
Exercises only probe mode and a loopback control plane. No live account required.
"""

import datetime
import hashlib
import json
import os
import pathlib
import queue
import subprocess
import sys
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
        "APPDATA",
        "WINDIR",
        "PROGRAMDATA",
        "COMSPEC",
    )
}
env.update(
    CONTROL_PLANE_API_KEY="fixture-only",
    CONTROL_PLANE_TUNNEL_ID=tunnel,
    NO_PROXY="127.0.0.1,localhost",
)
process = subprocess.Popen(
    [
        str(client),
        "run",
        "--control-plane.base-url",
        f"http://127.0.0.1:{s.server_port}",
        "--health.listen-addr",
        "127.0.0.1:0",
        "--mcp.command",
        "./Daybreak.Mcp.exe --chatgpt-probe --label Study",
        "--mcp.stdio-send-initialized-notification",
        "--mcp.stdio-failure-policy=exit",
        "--admin-ui.enabled=false",
    ],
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
                "clientInfo": {"name": "daybreak-test", "version": "2.1.0"},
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
    resource = rpc("resources/read", {"uri": "ui://daybreak/confirm-2-1.html"})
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
    review("allow")
    init()
    assert (
        status("fixture-a")["reviewTestPassed"]
        and not status("fixture-new")["reviewTestPassed"]
    )
    print("PASS tunnel-client with local mock, no live endpoint or key")
except (AssertionError, RuntimeError, KeyError) as ex:
    print("error", type(ex).__name__, str(ex)[:250], sorted(paths)[:6])
    print("logs", "".join(logs[-3:])[:1500])
    sys.exit(1)
finally:
    if process.poll() is None:
        process.terminate()
    process.wait(5)
    s.shutdown()
    s.server_close()
