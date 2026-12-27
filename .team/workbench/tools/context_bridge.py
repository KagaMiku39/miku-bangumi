"""REQ-037. One serialized event dispatcher per lane, separate from the RPC reader."""
import json
import os
import re
import time
import threading
import uuid
from dataclasses import asdict, dataclass, replace
from pathlib import Path
from typing import Protocol


@dataclass(frozen=True)
class Session:
    project: str
    lane: str
    thread: str
    model: str
    req: str
    baseline: str
    allowed: str
    cycle: int
    sequence: int
    sandbox: dict
    approval: str
    effort: str


@dataclass(frozen=True)
class Facts:
    task: str
    done: str
    pending: str
    diff_owner: str
    tests_time_evidence: str
    limits: str
    next_steps: str


class Host(Protocol):
    def request(self, method: str, params: dict, timeout: int) -> dict: ...
    def freeze_and_verify(self, thread: str) -> bool: ...
    def focus_and_verify(self, thread: str) -> bool: ...
    def quota_ok(self, cycle: int) -> bool: ...
    def completed_reply(self, thread: str, turn: str, timeout: int) -> str: ...
    def names(self) -> set[str]: ...


def save(path, data):
    tmp = path.with_suffix(path.suffix + ".tmp")
    with tmp.open("w", encoding="utf8") as stream:
        stream.write(data)
        stream.flush()
        os.fsync(stream.fileno())
    os.replace(tmp, path)


def lock_lane(file):
    if os.name == "nt":
        import msvcrt
        msvcrt.locking(file.fileno(), msvcrt.LK_NBLCK, 1)
    else:
        import fcntl
        fcntl.flock(file, fcntl.LOCK_EX | fcntl.LOCK_NB)


class Bridge:
    def __init__(self, root: Path, session: Session, facts: Facts,
                 prepare=50, trigger=60, ttl=90, clock=time.time):
        if not 0 < prepare < trigger <= 100 or not 0 < ttl < float("inf"):
            raise ValueError("thresholds / TTL")
        if not re.fullmatch("pc-[ab]-codex-(mid|hi|req)", session.lane):
            raise ValueError("lane")
        if not re.fullmatch(r"REQ-\d{3}(?:–(?:REQ-)?\d{3})?", session.req):
            raise ValueError("REQ")
        if session.sequence < 0 or any(
                not v for k, v in asdict(session).items() if k != "sequence"):
            raise ValueError("session")
        self.root = root.resolve()
        self.s = session
        self.prepare, self.trigger, self.ttl, self.clock = prepare, trigger, ttl, clock
        self.folder = self.root / ".team" / "handoff"
        self.folder.mkdir(parents=True, exist_ok=True)
        self.cwd = self.root / ".agents" / "worktrees" / session.lane
        self.path = self.folder / (session.lane + ".json")
        self.lock = self.path.with_suffix(".lock").open("a+b")
        self.turn = None
        self.sample = None
        try:
            lock_lane(self.lock)
            if self.path.exists():
                self.data = json.loads(self.path.read_text(encoding="utf8"))
                if self.data["session"] != asdict(session):
                    raise RuntimeError("lane occupied; reconcile previous receipt")
                if self.state in ("creating", "awaiting_ack", "starting"):
                    self.block("interrupted; verify remote state manually")
            else:
                self.data = dict(session=asdict(session), facts=asdict(facts),
                                 key=uuid.uuid4().hex, state="normal", triggered=False)
                self.persist()
        except BaseException:
            self.lock.close()
            raise

    @property
    def state(self):
        return self.data["state"]

    @property
    def summary(self):
        return self.folder / f"{self.s.req}-{self.s.lane}-{self.data['key']}.md"

    def persist(self, **changes):
        if self.lock.closed:
            raise RuntimeError('closed')
        updated = self.data | changes
        try:
            save(self.path, json.dumps(updated, ensure_ascii=False, indent=2))
        except OSError:
            self.lock.close()
            raise
        self.data = updated
        if self.data.get("prepared"):
            d, s = self.data, self.s
            labels = ("任务", "已完成", "未完成", "差异与归属", "测试、时间与证据", "限制与未决", "优先下一步")
            lines = [
                f"# 米库追番 {s.req} {s.lane} {d['key']}",
                f"原线程 {s.thread}（续{s.sequence}），基线 {s.baseline}",
                f"工作树 {self.cwd}，允许范围 {s.allowed}",
                f"状态 {self.state}，执行层冻结已确认 {d.get('frozen', False)}，接手确认 {d.get('ack', False)}",
                f"接续 {d.get('title', '待定')} {d.get('new', '未核实')}，{d.get('reason', '')}",
                "RAG 待回查。仅按原授权，禁止改主控、扩大权限或部署。",
            ]
            lines.extend(f"- {k}：{v}" for k, v in zip(labels, d["facts"].values(), strict=True))
            save(self.summary, "\n\n".join(lines) + "\n")

    def begin_turn(self, turn, model):
        self.turn = turn if model == self.s.model and turn else None
        self.sample = None

    def reading(self):
        if self.sample and 0 <= self.clock() - self.sample["at"] <= self.ttl:
            return self.sample.copy()
        return None

    def notify(self, event, at, *, estimated=False):
        p = event.get("params") or {}
        if not self.turn or (p.get("threadId"), p.get("turnId")) != (self.s.thread, self.turn):
            return
        if event.get('method') == 'thread/compacted' or (
                event.get('method') == 'item/completed'
                and (p.get('item') or {}).get('type') == 'contextCompaction'):
            self.sample = None
            return
        if event.get("method") != "thread/tokenUsage/updated":
            return
        self.sample = None
        usage = p.get("tokenUsage")
        if not isinstance(usage, dict) or not isinstance(usage.get("last"), dict):
            return
        used = usage["last"].get("totalTokens")
        window = usage.get("modelContextWindow")
        if (type(used) is not int or type(window) is not int or used < 0 or window <= 0
                or type(at) not in (float, int) or not 0 <= self.clock() - at <= self.ttl):
            return
        self.sample = dict(at=at, used=used, window=window, percent=100 * used / window,
                           model=self.s.model, estimated=estimated, source=event["method"])
        if estimated is not False or self.state not in ("normal", "preparing"):
            return
        if self.data.get("fresh"):
            if used * 100 >= window * self.trigger:
                self.persist(state="draining", prepared=True, triggered=True,
                             evidence=self.sample, startup_high=True)
                return
            self.persist(fresh=False)
        if used * 100 >= window * self.trigger:
            self.persist(state="draining", prepared=True, triggered=True, evidence=self.sample)
        elif self.state == "normal" and used * 100 >= window * self.prepare:
            self.persist(state="preparing", prepared=True)
        elif self.state == "preparing" and used * 100 < window * self.prepare:
            self.persist(state="normal")

    def authorize(self, thread):
        if self.lock.closed or not (
            (self.state in ("normal", "preparing") and thread == self.s.thread)
            or (self.state in ("starting", "handed_off") and thread == self.data["new"])
        ):
            raise PermissionError("lane fenced")

    def block(self, reason):
        self.persist(state="blocked", reason=reason)


    def checkpoint(self, host: Host, facts: Facts, *, progressed: bool):
        """Called after all admitted operations finish. Never replay ambiguous RPCs."""
        if self.lock.closed:
            raise RuntimeError("closed")
        if self.state in ("normal", "preparing"):
            self.persist(facts=asdict(facts))
            return
        if self.state not in ("draining", "frozen"):
            return
        s = self.s
        stage = "freeze"
        try:
            self.persist(facts=asdict(facts))
            if host.freeze_and_verify(s.thread) is not True:
                return self.block(stage)
            self.persist(state="frozen", frozen=True)
            if not progressed or self.data.get('startup_high'):
                return self.block("no progress")
            stage = "quota"
            if host.quota_ok(s.cycle) is not True:
                return self.block(stage)
            stage = "name lookup"
            role = {"mid": "开发（中）", "hi": "开发（高）", "req": "需求"}[s.lane.split("-")[-1]]
            prefix = f"米库追番｜{role}（{s.req}）"
            seq = s.sequence + 1
            names = host.names()
            while f"{prefix}（续{seq}）" in names:
                seq += 1
            title = f"{prefix}（续{seq}）"
            stage = "thread/start"
            self.persist(state="creating", title=title, sequence=seq)
            res = host.request(stage, dict(projectId=s.project, cwd=str(self.cwd),
                                          model=s.model, sandbox="read-only",
                                          approvalPolicy="never", ephemeral=False,
                                          runtimeWorkspaceRoots=[str(self.root), str(self.root.parents[1])]), 60)
            thread = res["thread"]
            new = thread["id"]
            if not new or new == s.thread:
                return self.block(stage)
            self.persist(new=new)
            if (thread["projectId"] != s.project or res["model"] != s.model
                    or Path(res["cwd"]).resolve() != self.cwd
                    or res["sandbox"]["type"] != "readOnly" or res["approvalPolicy"] != "never"):
                return self.block("session mismatch")
            stage = "thread/name/set"
            host.request(stage, dict(threadId=new, name=title), 30)
            stage = "focus"
            if host.focus_and_verify(new) is not True:
                return self.block(stage)
            self.persist(state="awaiting_ack")
            ack = "ACK " + self.data["key"]
            brief = f"{title}，只读复核 {self.summary}、需求台账、Git 状态、基线、允许文件和主控代次。"
            brief += f"完全一致并认领时只回复 {ack}，否则回复 BLOCKED。不得写入或派单。"
            common = dict(threadId=new, cwd=str(self.cwd), model=s.model, effort=s.effort)

            def start(text, policy, approval):
                if host.quota_ok(s.cycle) is not True:
                    raise RuntimeError("quota")
                result = host.request("turn/start", dict(
                    **common, input=[dict(type="text", text=text)],
                    sandboxPolicy=policy, approvalPolicy=approval), 60)
                turn = result["turn"]
                if not turn["id"] or turn["status"] != "inProgress":
                    raise RuntimeError("turn not started")
                return turn["id"]

            stage = "confirmation"
            review = start(brief, dict(type="readOnly", networkAccess=False), "never")
            if host.completed_reply(new, review, 180) != ack:
                return self.block(stage)
            if host.focus_and_verify(new) is not True:
                return self.block("focus lost")
            stage = "continuation"
            self.persist(state="starting", ack=True)
            prompt = f"已认领 {self.summary}。继续 {s.req}，仅限原任务授权 {s.allowed}。遵守夜间队列和交接规则。"
            turn = start(prompt, s.sandbox, s.approval)
            self.persist(state="handed_off", turn=turn)
            return self.adopt()
        except Exception as exc:
            if self.lock.closed:
                raise
            self.block(f"{stage} ({type(exc).__name__})")

    def adopt(self):
        """Resume monitoring after a confirmed start, preserving the previous Markdown."""
        if self.state != "handed_off" or self.lock.closed:
            raise RuntimeError("no confirmed successor")
        old = self.data
        self.s = replace(self.s, thread=old["new"], sequence=old["sequence"])
        self.data = dict(session=asdict(self.s), facts=old["facts"], previous=old["key"],
                         key=uuid.uuid4().hex, state="normal", triggered=False, fresh=True)
        self.persist()
        self.begin_turn(old["turn"], self.s.model)
        return self.s


class NightHost:
    """Reuse the supervisor's RPC client and rate-window semantics. One instance per lane."""

    def __init__(self, supervisor, client, *, freeze_and_verify, focus_and_verify):
        self.supervisor = supervisor
        self.client = client
        self.freeze_and_verify = freeze_and_verify
        self.focus_and_verify = focus_and_verify
        self.cv = threading.Condition()
        self.review_thread = None
        self.results = {}

    def request(self, method, params, timeout):
        if method == "turn/start" and params["sandboxPolicy"]["type"] == "readOnly":
            with self.cv:
                self.review_thread = params["threadId"]
                self.results.clear()
        return self.client.request(method, params, timeout=timeout)

    def names(self):
        return self.supervisor.list_thread_names(self.client)

    def quota_ok(self, cycle):
        rate = self.supervisor.read_rate(self.client)
        return (rate["allowed"] is True and rate["resetsAt"] > time.time()
                and self.supervisor.cycle_from_rate(rate) == cycle)

    def receive(self, event):
        """RPC reader callback. Keep only a possible ACK, even if it races turn/start."""
        p = event.get("params") or {}
        with self.cv:
            if not self.review_thread or p.get("threadId") != self.review_thread:
                return
            if event.get("method") == "item/completed":
                item = p.get("item") or {}
                if item.get("type") == "agentMessage":
                    text = item.get("text") or ""
                    if isinstance(text, str) and re.fullmatch("ACK [a-f0-9]{32}", text):
                        self.results[p["turnId"]] = text
                    else:
                        self.results.pop(p["turnId"], None)
            elif event.get("method") == "turn/completed":
                turn = p["turn"]
                self.results[(turn["id"], "done")] = turn["status"] == "completed"
                self.cv.notify_all()

    def completed_reply(self, thread, turn, timeout):
        with self.cv:
            if thread != self.review_thread:
                raise ValueError("unexpected reviewer")
            key = (turn, "done")
            try:
                if not self.cv.wait_for(lambda: key in self.results, timeout):
                    raise TimeoutError()
                return self.results.get(turn, "") if self.results[key] else ""
            finally:
                self.review_thread = None
                self.results.clear()
