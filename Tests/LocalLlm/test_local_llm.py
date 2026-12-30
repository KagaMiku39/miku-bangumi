"""Loopback-only integration tests. Run with Python 3.10+ and pwsh 7.4+."""
import json
import os
from pathlib import Path
import subprocess
import threading
import time
import unittest
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

SCRIPT = Path(__file__).resolve().parents[2] / ".agents/skills/local-llm-api/scripts/invoke.ps1"
KEY = "fixture-only-private"
SAMPLE = "只列失败项编号和原文。\nA01 正常\nB02 超时失败\nC03 恢复"
ANSWER = "B02 超时失败"


class Stub(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def reply(self, payload, status=200, mime="application/json", delay=False):
        data = (payload if isinstance(payload, str) else json.dumps(payload)).encode()
        self.send_response(status)
        self.send_header("Content-Type", mime)
        self.send_header("Content-Length", str(len(data)))
        if status == 307:
            self.send_header("Location", "/forbidden")
        self.end_headers()
        if delay:
            time.sleep(2)
        try:
            self.wfile.write(data)
        except (ConnectionResetError, BrokenPipeError, ConnectionAbortedError):
            pass

    def do_GET(self):
        self.server.paths.append(self.path)
        if self.path != "/v1/models":
            return self.reply({}, 404)
        if self.server.case == "redirect":
            return self.reply({}, 307)
        expected = {"field": "model", "numeric": "1234"}.get(self.server.case, KEY)
        if self.headers.get("Authorization") != "Bearer " + expected:
            return self.reply(dict(error=KEY), 401)
        if self.server.case == "upper":
            return self.reply(dict(data=[dict(id="Qwen/Qwen2.5-7B-Instruct")]))
        if self.server.case == "id_echo":
            return self.reply(dict(data=[dict(id=KEY)]))
        self.reply(dict(data=[dict(id="fixture"), dict(id="test:cloud")]))

    def do_POST(self):
        self.server.paths.append(self.path)
        data = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
        self.server.body = data
        case = self.server.case
        if case == "limit":
            return self.reply(dict(error="context length exceeded"), 400)
        if case == "oversize":
            return self.reply("x" * 1048577)
        if case == "bad":
            return self.reply(KEY + " malformed")
        text = {"echo": KEY, "probe": "OK", "date": "2024-01-01T00:00:00Z"}.get(case, ANSWER)
        if data.get("stream"):
            def event(delta, reason=None):
                return "data: " + json.dumps(dict(choices=[dict(delta=delta, finish_reason=reason)])) + "\r\n\r\n"
            parts = ": heartbeat\n\n" + event(dict(role="assistant"))
            parts += event(dict(content=text[:3])) + event(dict(content=text[3:]))
            parts += event({}, "stop")
            if case != "partial":
                parts += "data: [DONE]\r\n\r\n"
            if case == "cr":
                parts = parts.replace("\r\n", "\n").replace("\n", "\r")
            if case in ("keep", "cr"):
                self.send_response(200)
                self.send_header("Content-Type", "text/event-stream")
                self.end_headers()
                self.wfile.write(parts[:-6].encode())
                time.sleep(0.05)
                self.wfile.write(parts[-6:].encode())
                time.sleep(3)
                return
            return self.reply(parts, mime="text/event-stream")
        msg = dict(content=text)
        if case == "role":
            msg["role"] = "user"
        if case == "tools":
            msg["tool_calls"] = [dict(id="fake")]
        finish = "length" if case == "length" else "stop"
        self.reply(dict(model="fixture", choices=[dict(message=msg, finish_reason=finish)],
                        usage=dict(total_tokens=1234 if case == "numeric" else 31)), delay=case == "slow")


class Tests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.http = ThreadingHTTPServer(("127.0.0.1", 0), Stub)
        threading.Thread(target=cls.http.serve_forever, daemon=True).start()
        cls.url = f"http://127.0.0.1:{cls.http.server_port}/v1"

    @classmethod
    def tearDownClass(cls):
        cls.http.shutdown()
        cls.http.server_close()

    def run_case(self, case="", mode="Ask", error=None, prompt=SAMPLE, stream=False, **overrides):
        self.http.case, self.http.paths, self.http.body = case, [], None
        env = {k: v for k, v in os.environ.items() if not k.upper().startswith("MIKU_LOCAL_")}
        config = dict(URL=self.url, KEY=KEY, MODEL="fixture", CONTEXT="4096", TOOLS="no", ONLY="1")
        config.update(overrides)
        env.update({"MIKU_LOCAL_" + k: v for k, v in config.items()})
        cmd = ["pwsh", "-NoProfile", "-NonInteractive", "-File", str(SCRIPT), "-Mode", mode]
        if stream:
            cmd.append("-Stream")
        if case in ("slow", "keep", "cr"):
            cmd.extend(["-TimeoutSeconds", "1"])
        proc = subprocess.run(cmd, input=prompt.encode(), capture_output=True, env=env, timeout=12)
        self.assertNotIn(KEY.encode(), proc.stdout + proc.stderr)
        self.assertNotIn("/forbidden", self.http.paths)
        if error:
            self.assertNotEqual(proc.returncode, 0)
            self.assertEqual(proc.stdout, b"")
            self.assertIn(("local-llm: " + error).encode(), proc.stderr)
            return
        self.assertEqual(proc.returncode, 0, proc.stderr)
        return json.loads(proc.stdout)

    def test_discovery(self):
        self.assertEqual(self.run_case(mode="Models")["models"], ["fixture", "test:cloud"])
        self.assertEqual(self.http.paths, ["/v1/models"])

    def test_probe(self):
        self.assertEqual(self.run_case("probe", "Probe")["draft"], "OK")
        self.assertEqual(self.http.body["max_tokens"], 32)

    def test_plain(self):
        result = self.run_case()
        self.assertEqual(result["draft"], ANSWER)
        self.assertEqual(result["total_tokens"], 31)
        self.assertTrue(result["text_only"])
        self.assertEqual((result["tools"], result["json"]), ("no", "unknown"))
        self.assertEqual(self.http.paths, ["/v1/models", "/v1/chat/completions"])
        self.assertEqual(self.http.body["messages"], [dict(role="user", content=SAMPLE)])
        self.assertNotIn("tools", self.http.body)

    def test_unavailable(self):
        with ThreadingHTTPServer(("127.0.0.1", 0), Stub, bind_and_activate=False) as unused:
            unused.server_bind()
            self.run_case(URL=f"http://127.0.0.1:{unused.server_port}/v1", error="unavailable")

    def test_stream(self):
        self.assertEqual(self.run_case(stream=True)["draft"], ANSWER)
        self.assertTrue(self.http.body["stream"])

    def test_stream_end_without_eof(self):
        self.assertEqual(self.run_case("keep", stream=True)["draft"], ANSWER)

    def test_cr_stream(self):
        self.assertEqual(self.run_case("cr", stream=True)["draft"], ANSWER)

    def test_numeric_echo(self):
        self.run_case("numeric", KEY="1234", error="secret_in_output")

    def test_uppercase(self):
        self.assertEqual(self.run_case("upper", mode="Models")["models"], ["Qwen/Qwen2.5-7B-Instruct"])

    def test_iso_text(self):
        self.assertEqual(self.run_case("date")["draft"], "2024-01-01T00:00:00Z")

    def test_secret_fields(self):
        self.run_case("id_echo", mode="Models", error="secret_in_output")
        self.assertEqual(self.run_case("field", KEY="model")["draft"], ANSWER)

    def test_local_policy(self):
        for url in ["", "https://example.org/v1", self.url + "?bad", "http://127.0.0.1@localhost:80/v1"]:
            with self.subTest(url=url):
                self.run_case(URL=url, error="local_url_required")
                self.assertEqual(self.http.paths, [])
        self.run_case(ONLY="", error="local_only_unconfirmed")
        self.assertEqual(self.http.paths, [])

    def test_no_post(self):
        for error, cfg in [("context_required", dict(CONTEXT="")), ("context_limit", dict(CONTEXT="768")),
                           ("secret_in_input", dict(prompt=KEY)), ("remote_model", dict(MODEL="test:cloud")),
                           ("model_missing", dict(MODEL="other")), ("auth", dict(KEY="wrong"))]:
            with self.subTest(error=error):
                self.run_case(error=error, **cfg)
                self.assertNotIn("/v1/chat/completions", self.http.paths)

    def test_failure(self):
        for case, error in [("role", "protocol"), ("tools", "tools_forbidden"), ("redirect", "redirect"), ("bad", "protocol"),
                            ("echo", "secret_in_output"), ("limit", "context_limit"), ("length", "incomplete"),
                            ("slow", "timeout"), ("oversize", "response_limit"), ("partial", "incomplete")]:
            with self.subTest(case=case):
                self.run_case(case, error=error, stream=case == "partial")
                self.assertLessEqual(self.http.paths.count("/v1/chat/completions"), 1)


if __name__ == "__main__":
    unittest.main(verbosity=2)
