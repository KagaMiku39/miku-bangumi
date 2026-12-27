import tempfile
import unittest
from pathlib import Path

from context_bridge import Bridge, Facts, Session


class Fixture(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory(dir=Path.cwd())
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.s = Session("project", "pc-b-codex-mid", "old", "model", "REQ-037",
                         "65ce034", "tools", 42, 1, {"type": "workspaceWrite"}, "on-request", "medium")
        self.facts = Facts("测试", "完成", "接线", "B-M", "04:00 unittest PASS", "不部署", "审阅")
        self.calls = []
        self.fail = ""
        self.open_bridge()

    def open_bridge(self, **kwargs):
        self.b = Bridge(self.root, self.s, self.facts, clock=lambda: 100, **kwargs)
        self.addCleanup(self.b.lock.close)
        self.b.begin_turn("run", "model")

    def send(self, value, window=1000, at=100, estimated=False, thread="old", turn="run"):
        usage = dict(last=dict(totalTokens=value), total=dict(totalTokens=999999), modelContextWindow=window)
        self.b.notify(dict(method="thread/tokenUsage/updated",
                           params=dict(threadId=thread, turnId=turn, tokenUsage=usage)), at, estimated=estimated)

    def freeze_and_verify(self, thread):
        self.assertEqual(thread, self.b.s.thread)
        return self.fail != "freeze"

    def quota_ok(self, cycle):
        return cycle == 42 and self.fail != "quota"

    def names(self):
        return {"米库追番｜开发（中）（REQ-037）（续2）"}

    def focus_and_verify(self, thread):
        return thread == "new" and self.fail != "focus"

    def request(self, method, params, timeout):
        self.calls.append((method, params))
        if method == self.fail:
            raise TimeoutError("PRIVATE LOG")
        if method == "thread/start":
            if self.fail == "ambiguous":
                return {}
            return dict(thread=dict(id="new", projectId="wrong" if self.fail == "project" else "project"),
                        cwd=params["cwd"], sandbox=dict(type="readOnly"), model="model", approvalPolicy="never")
        if method == "turn/start":
            review = self.b.state == "awaiting_ack"
            if not review:
                self.b.authorize("new")
                if self.fail == "continue":
                    raise TimeoutError()
            return dict(turn=dict(id="review" if review else "work", status="inProgress"))
        return {}

    def completed_reply(self, thread, turn, timeout):
        self.assertEqual((thread, turn), ("new", "review"))
        for who in ["old", "new"]:
            self.assertRaises(PermissionError, self.b.authorize, who)
        if self.fail == "timeout":
            raise TimeoutError()
        return "ACK " + ("invalid" if self.fail == "ack" else self.b.data["key"])

    def test_boundaries_and_rearm(self):
        for n, state in [(499,"normal"), (500,"preparing"), (599,"preparing"),
                         (450,"normal"), (500,"preparing"), (600,"draining"), (100,"draining")]:
            self.send(n)
            self.assertEqual(self.b.state, state)
        self.assertEqual(self.b.data["evidence"]["used"], 600)
        self.assertEqual(self.b.reading()["percent"], 10)
        self.assertTrue(self.b.summary.exists())

    def test_untrusted_samples(self):
        for args in [(None,), (700, None), (700, 0), (700, 1000, 9), (700, 1000, 101)]:
            self.send(*args)
            self.assertIsNone(self.b.reading())
        self.send(700, estimated=True)
        self.assertTrue(self.b.reading()["estimated"])
        self.send(700, thread="other")
        self.send(700, turn="other")
        self.b.begin_turn("run", "other")
        self.send(700)
        self.assertIsNone(self.b.reading())
        self.assertEqual(self.b.state, "normal")

    def test_custom_threshold_and_window(self):
        self.b.lock.close()
        self.open_bridge(prepare=40, trigger=55)
        self.send(400)
        self.assertEqual(self.b.state, "preparing")
        self.send(400, 700)
        self.assertEqual(self.b.state, "draining")

    def test_restart_and_single_writer(self):
        self.b.authorize("old")
        self.send(1001)
        self.assertFalse(self.calls)
        self.assertRaises(PermissionError, self.b.authorize, "old")
        self.assertRaises(OSError, self.open_bridge)
        self.b.lock.close()
        self.open_bridge()
        self.send(10)
        summary = self.b.summary
        successor = self.b.checkpoint(self, self.facts, progressed=True)
        self.assertEqual((successor.sequence, successor.thread), (3, "new"))
        self.assertIn("handed_off", summary.read_text(encoding="utf8"))
        self.assertRaises(PermissionError, self.b.authorize, "old")
        self.b.authorize("new")
        self.assertEqual([k for k,v in self.calls], ["thread/start", "thread/name/set", "turn/start", "turn/start"])
        create, name, review, work = [v for k,v in self.calls]
        self.assertEqual(create["projectId"], self.s.project)
        self.assertEqual(Path(create["cwd"]), self.b.cwd)
        self.assertTrue(name["name"].endswith("（续3）"))
        self.assertEqual(review["sandboxPolicy"]["type"], "readOnly")
        self.assertEqual(work["sandboxPolicy"], self.s.sandbox)
        self.assertIn(str(summary), work["input"][0]["text"])
        self.send(600, thread="new", turn="work")
        self.b.checkpoint(self, self.facts, progressed=True)
        self.assertEqual(self.b.state, "blocked")
        self.assertEqual(len(self.calls), 4)
        self.assertIn("handed_off", summary.read_text(encoding="utf8"))

    def test_in_flight_restart(self):
        self.send(600)
        self.b.persist(state="creating")
        self.b.lock.close()
        self.open_bridge()
        self.b.checkpoint(self, self.facts, progressed=True)
        self.assertFalse(self.calls)
        self.assertEqual(self.b.state, "blocked")


def failure(stage):
    def test(self):
        self.fail = stage
        self.send(600)
        for _ in range(2):
            self.b.checkpoint(self, self.facts, progressed=stage != "progress")
            self.send(700)
        self.assertEqual(self.b.state, "blocked")
        self.assertLessEqual(sum(k == "thread/start" for k,v in self.calls), 1)
        if stage in ("progress", "quota", "freeze"):
            self.assertFalse(self.calls)
        for who in ["old", "new"]:
            self.assertRaises(PermissionError, self.b.authorize, who)
        text = self.b.summary.read_text(encoding="utf8")
        self.assertIn("blocked", text)
        self.assertNotIn("PRIVATE", text)
    return test


for stage in ("progress", "freeze", "quota", "thread/start", "ambiguous", "project",
              "thread/name/set", "focus", "ack", "timeout", "turn/start", "continue"):
    setattr(Fixture, "test_" + stage.replace("/", "_"), failure(stage))


class NotificationTests(unittest.TestCase):
    def setUp(self):
        from context_bridge import NightHost
        self.host = NightHost(None, self, freeze_and_verify=None, focus_and_verify=None)
        self.host.request("turn/start", dict(threadId="new", sandboxPolicy=dict(type="readOnly")), 10)

    def request(self, method, params, timeout):
        return {}

    def reply(self, thread, turn, status="completed"):
        self.host.receive(dict(method="item/completed", params=dict(
            threadId=thread, turnId=turn, item=dict(type="agentMessage", text="ACK " + "a"*32))))
        self.host.receive(dict(method="turn/completed", params=dict(
            threadId=thread, turn=dict(id=turn, status=status))))

    def test_early_reply(self):
        self.reply("new", "review")
        self.assertEqual(self.host.completed_reply("new", "review", 0), "ACK " + "a"*32)
        self.assertFalse(self.host.results)

    def test_wrong_thread_or_turn(self):
        self.reply("old", "review")
        self.reply("new", "other")
        self.assertRaises(TimeoutError, self.host.completed_reply, "new", "review", 0)

    def test_failed_review(self):
        self.reply("new", "review", "failed")
        self.assertEqual(self.host.completed_reply("new", "review", 0), "")
