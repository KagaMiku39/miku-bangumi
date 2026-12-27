#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Night GPT/Codex auto-continuation supervisor for miku-bangumi.

Uses the official Codex App Server over stdio. It never edits Codex databases or
restarts the desktop app, and never stores credentials. Local state/logs live
under the canonical repo's ignored `.team/night-gpt/` directory.

At every quota window (5h primary window), shortly after reset it creates fresh
same-role successor sessions and starts the night prompt. It then waits for the
quota to be exhausted and repeats at the next reset until a STOP file exists or
the scheduled task is stopped/unregistered by the user.
"""
from __future__ import annotations

import argparse
import atexit
import datetime as _dt
import json
import logging
import logging.handlers
import os
import queue
import shutil
import sqlite3
import subprocess
import sys
import threading
import time
import traceback
from pathlib import Path

TZ = _dt.timezone(_dt.timedelta(hours=8))
ROLES = [
    {"role": "需求", "base": "米库追番｜需求", "effort": "medium"},
    {"role": "开发（中）", "base": "米库追番｜开发（中）", "effort": "medium"},
    {"role": "开发（高）", "base": "米库追番｜开发（高）", "effort": "high"},
]
MODEL = os.environ.get("MIKU_NIGHT_MODEL", "gpt-6.3-astra")
SCRIPT_REPO = Path(__file__).resolve().parents[3]


def _git_output(args: list[str]) -> str:
    return subprocess.check_output(
        ["git", "-c", "safe.directory=*", *args],
        text=True,
        encoding="utf-8",
        errors="replace",
        timeout=20,
    ).strip()


def resolve_canonical_repo() -> Path:
    try:
        common = Path(_git_output(["-C", str(SCRIPT_REPO), "rev-parse", "--path-format=absolute", "--git-common-dir"]))
        if common.name == ".git":
            return common.parent
    except Exception:
        pass
    return SCRIPT_REPO


REPO = resolve_canonical_repo()
STATE_DIR = REPO / ".team" / "night-gpt"
STATE_FILE = STATE_DIR / "state.json"
LOCK_FILE = STATE_DIR / "supervisor.lock"
PID_FILE = STATE_DIR / "supervisor.pid"
STOP_FILE = STATE_DIR / "STOP"
LOG_FILE = STATE_DIR / "supervisor.log"
PROMPT_FILE = SCRIPT_REPO / ".team" / "workbench" / "prompts" / "06-night-gpt-role.md"
LOG = logging.getLogger("night-gpt")


def now_iso() -> str:
    return _dt.datetime.now(TZ).isoformat(timespec="seconds")


def local_epoch(epoch: int | float) -> str:
    return _dt.datetime.fromtimestamp(int(epoch), TZ).strftime("%Y-%m-%d %H:%M:%S")


def say(text: str) -> None:
    try:
        if sys.stdout is not None:
            print(text, flush=True)
    except Exception:
        pass


def setup_logging() -> None:
    STATE_DIR.mkdir(parents=True, exist_ok=True)
    LOG.setLevel(logging.INFO)
    fmt = logging.Formatter("%(asctime)s %(levelname)s %(message)s")
    fh = logging.handlers.RotatingFileHandler(LOG_FILE, maxBytes=3_000_000, backupCount=4, encoding="utf-8")
    fh.setFormatter(fmt)
    LOG.addHandler(fh)
    if sys.stdout is not None and sys.stderr is not None:
        sh = logging.StreamHandler(sys.stdout)
        sh.setFormatter(fmt)
        LOG.addHandler(sh)


def find_codex_exe() -> Path:
    env = os.environ.get("CODEX_EXE")
    candidates: list[Path] = []
    if env:
        candidates.append(Path(env))
    which = shutil.which("codex.exe")
    if which:
        candidates.append(Path(which))
    roots = [
        Path(os.environ.get("ProgramFiles", r"C:\Program Files")) / "WindowsApps",
        Path(os.environ.get("LOCALAPPDATA", "")) / "Microsoft" / "WindowsApps",
    ]
    for root in roots:
        try:
            candidates.extend(root.glob("OpenAI.Codex_*/app/resources/codex.exe"))
        except Exception:
            pass
    for c in candidates:
        if c.exists():
            return c
    raise FileNotFoundError("codex.exe not found; set CODEX_EXE")


def normalize_path(p: str) -> str:
    p = str(p or "").strip().strip('"')
    if p.startswith("\\\\?\\"):
        p = p[4:]
    return p.rstrip("\\/").lower()


def find_project_id() -> str | None:
    db = Path.home() / ".codex" / "state_5.sqlite"
    if not db.exists():
        return None
    try:
        con = sqlite3.connect("file:" + db.as_posix() + "?mode=ro", uri=True, timeout=5)
        projects = {r[0]: r[1] for r in con.execute("select id,name from projects")}
        roots = con.execute("select project_id,position,path from project_roots order by project_id,position").fetchall()
        con.close()
        want = normalize_path(str(REPO))
        matched = [pid for pid, _pos, path in roots if normalize_path(path) == want]
        if not matched:
            return None
        named = [pid for pid in matched if projects.get(pid) == "米库追番"]
        return (named or matched)[0]
    except Exception as exc:
        LOG.warning("cannot lookup project id: %s", exc)
        return None


class RpcError(RuntimeError):
    pass


class AppServer:
    def __init__(self) -> None:
        exe = find_codex_exe()
        kwargs: dict = dict(
            stdin=subprocess.PIPE,
            stdout=subprocess.PIPE,
            stderr=subprocess.PIPE,
            text=True,
            encoding="utf-8",
            errors="replace",
            bufsize=1,
        )
        if os.name == "nt":
            kwargs["creationflags"] = getattr(subprocess, "CREATE_NO_WINDOW", 0)
        self.proc = subprocess.Popen([str(exe), "app-server"], **kwargs)
        self.pending: dict[int, dict] = {}
        self.cv = threading.Condition()
        self.lock = threading.Lock()
        self.next_id = 0
        self.alive = True
        threading.Thread(target=self._read_stdout, daemon=True).start()
        threading.Thread(target=self._read_stderr, daemon=True).start()
        atexit.register(self.close)
        self.request(
            "initialize",
            {
                "clientInfo": {"name": "miku-night-gpt", "version": "1.0.0"},
                "capabilities": {"experimentalApi": True},
            },
            timeout=30,
        )

    def _read_stdout(self) -> None:
        try:
            for line in self.proc.stdout:  # type: ignore[union-attr]
                line = line.strip()
                if not line:
                    continue
                try:
                    obj = json.loads(line)
                except Exception:
                    LOG.debug("non-json app-server stdout: %s", line[:300])
                    continue
                if isinstance(obj, dict) and "id" in obj and ("result" in obj or "error" in obj):
                    with self.cv:
                        self.pending[obj["id"]] = obj
                        self.cv.notify_all()
        except Exception:
            LOG.exception("app-server stdout reader failed")
        finally:
            with self.cv:
                self.alive = False
                self.cv.notify_all()

    def _read_stderr(self) -> None:
        try:
            for line in self.proc.stderr:  # type: ignore[union-attr]
                line = line.strip()
                if line:
                    LOG.info("codex-app-server stderr: %s", line[:800])
        except Exception:
            pass

    def request(self, method: str, params: dict | None = None, timeout: float = 90) -> dict:
        with self.lock:
            self.next_id += 1
            rid = self.next_id
            msg: dict = {"jsonrpc": "2.0", "id": rid, "method": method}
            if params is not None:
                msg["params"] = params
            if self.proc.poll() is not None:
                raise RpcError(f"app-server exited with code {self.proc.returncode}")
            self.proc.stdin.write(json.dumps(msg, ensure_ascii=False) + "\n")  # type: ignore[union-attr]
            self.proc.stdin.flush()  # type: ignore[union-attr]
        deadline = time.time() + timeout
        with self.cv:
            while rid not in self.pending:
                remaining = deadline - time.time()
                if remaining <= 0:
                    raise RpcError(f"timeout waiting for {method}")
                if not self.alive and self.proc.poll() is not None:
                    raise RpcError(f"app-server closed while waiting for {method}")
                self.cv.wait(min(remaining, 1.0))
            resp = self.pending.pop(rid)
        if "error" in resp:
            raise RpcError(f"{method} failed: {json.dumps(resp['error'], ensure_ascii=False)[:1000]}")
        return resp.get("result") or {}

    def close(self) -> None:
        proc = getattr(self, "proc", None)
        if not proc:
            return
        try:
            if proc.poll() is None:
                proc.terminate()
                try:
                    proc.wait(timeout=5)
                except Exception:
                    proc.kill()
        except Exception:
            pass


def load_state() -> dict:
    if STATE_FILE.exists():
        try:
            obj = json.loads(STATE_FILE.read_text(encoding="utf-8"))
            if isinstance(obj, dict):
                obj.setdefault("windows", {})
                return obj
        except Exception:
            LOG.exception("state file unreadable; starting fresh")
    return {"version": 1, "windows": {}, "createdAt": now_iso()}


def save_state(state: dict) -> None:
    STATE_DIR.mkdir(parents=True, exist_ok=True)
    state["updatedAt"] = now_iso()
    tmp = STATE_FILE.with_suffix(".tmp")
    tmp.write_text(json.dumps(state, ensure_ascii=False, indent=2), encoding="utf-8")
    os.replace(tmp, STATE_FILE)


def list_thread_names(client: AppServer) -> set[str]:
    # Empty threads are not returned by the default thread/list filter, so read
    # names from the local read-only Codex state index to avoid duplicate names.
    db = Path.home() / ".codex" / "state_5.sqlite"
    if db.exists():
        try:
            con = sqlite3.connect("file:" + db.as_posix() + "?mode=ro", uri=True, timeout=5)
            names = {str(r[0]) for r in con.execute("select name from threads where name is not null and name <> ''")}
            con.close()
            if names:
                return names
        except Exception as exc:
            LOG.warning("cannot read thread names from state index: %s", exc)
    names: set[str] = set()
    cursor = None
    for _ in range(20):
        params: dict = {"limit": 100, "useStateDbOnly": True, "archived": False}
        if cursor:
            params["cursor"] = cursor
        res = client.request("thread/list", params, timeout=60)
        for item in res.get("data", []) or []:
            name = item.get("name")
            if isinstance(name, str) and name:
                names.add(name)
        cursor = res.get("nextCursor")
        if not cursor:
            break
    return names


def next_thread_name(base: str, existing: set[str]) -> str:
    if base not in existing:
        return base
    n = 1
    while f"{base}（续{n}）" in existing:
        n += 1
    return f"{base}（续{n}）"


def extract_thread_id(res: dict) -> str | None:
    thread = res.get("thread")
    if isinstance(thread, dict) and thread.get("id"):
        return str(thread["id"])
    for key in ("threadId", "id"):
        if res.get(key):
            return str(res[key])
    return None


def ensure_threads(client: AppServer, state: dict, cycle: int) -> dict:
    key = str(cycle)
    win = state["windows"].setdefault(key, {"cycleStart": cycle, "cycleStartText": local_epoch(cycle), "threads": {}, "status": "prepared"})
    threads = win.setdefault("threads", {})
    existing = list_thread_names(client)
    project_id = find_project_id()
    for role in ROLES:
        role_name = role["role"]
        if role_name in threads and threads[role_name].get("id"):
            existing.add(threads[role_name]["name"])
            continue
        name = next_thread_name(role["base"], existing)
        params: dict = {
            "cwd": str(REPO),
            "model": MODEL,
            "runtimeWorkspaceRoots": [str(REPO), str(REPO.parents[1])],
            "sandbox": "danger-full-access",
            "approvalPolicy": "never",
            "serviceTier": "default",
            "ephemeral": False,
            "sessionStartSource": "startup",
        }
        if project_id:
            params["projectId"] = project_id
        LOG.info("creating %s session %r (project=%s)", role_name, name, project_id)
        res = client.request("thread/start", params, timeout=90)
        tid = extract_thread_id(res)
        if not tid:
            raise RpcError("thread/start returned no thread id: " + json.dumps(res, ensure_ascii=False)[:1000])
        client.request("thread/name/set", {"threadId": tid, "name": name}, timeout=30)
        threads[role_name] = {"id": tid, "name": name, "effort": role["effort"], "started": False, "createdAt": now_iso()}
        existing.add(name)
        save_state(state)
        LOG.info("created %s -> %s (%s)", name, tid, role["effort"])
    if win.get("status") == "missing":
        win["status"] = "prepared"
    save_state(state)
    return win


def build_prompt(role: str, cycle: int) -> str:
    template = PROMPT_FILE.read_text(encoding="utf-8")
    text = template.replace("{{ROLE}}", role).replace("{{WINDOW_START}}", local_epoch(cycle))
    return text


def start_window(client: AppServer, state: dict, cycle: int) -> None:
    win = ensure_threads(client, state, cycle)
    started_any = False
    for role in ROLES:
        role_name = role["role"]
        info = win["threads"].get(role_name)
        if not info or info.get("started"):
            continue
        attempts = int(info.get("attempts", 0))
        if attempts >= 2:
            continue
        info["attempts"] = attempts + 1
        prompt = build_prompt(role_name, cycle)
        params = {
            "threadId": info["id"],
            "input": [{"type": "text", "text": prompt}],
            "cwd": str(REPO),
            "model": MODEL,
            "effort": role["effort"],
        }
        try:
            LOG.info("starting %s thread %s (%s)", role_name, info["id"], info["name"])
            res = client.request("turn/start", params, timeout=120)
            turn = res.get("turn") if isinstance(res.get("turn"), dict) else {}
            info["started"] = True
            info["startedAt"] = now_iso()
            info["turnId"] = turn.get("id") or res.get("turnId")
            win["status"] = "started"
            win["startedAt"] = win.get("startedAt") or now_iso()
            started_any = True
            save_state(state)
            LOG.info("started %s turn=%s", role_name, info.get("turnId"))
        except Exception as exc:
            info["lastError"] = str(exc)[:1000]
            info["lastAttemptAt"] = now_iso()
            win["status"] = "retry" if attempts + 1 < 2 else "partial"
            save_state(state)
            LOG.exception("turn/start failed for %s (attempt %s): %s", role_name, attempts + 1, exc)
    if all(win["threads"].get(r["role"], {}).get("started") for r in ROLES):
        win["status"] = "started"
    save_state(state)


def read_rate(client: AppServer) -> dict:
    res = client.request("account/rateLimits/read", {"excludeResetCreditDetails": True}, timeout=60)
    rl = res.get("rateLimits") or {}
    primary = rl.get("primary") or {}
    used = float(primary.get("usedPercent") or 0)
    wm = int(primary.get("windowDurationMins") or 300)
    reset = int(primary.get("resetsAt") or 0)
    allowed = bool(res.get("ordinaryUsageAllowed")) and used < 100.0
    return {
        "usedPercent": used,
        "windowMinutes": wm,
        "resetsAt": reset,
        "allowed": allowed,
        "reachedType": rl.get("rateLimitReachedType"),
        "secondaryUsedPercent": (rl.get("secondary") or {}).get("usedPercent"),
        "ordinaryUsageAllowed": bool(res.get("ordinaryUsageAllowed")),
    }


def normalize_cycle(epoch: int) -> int:
    # resetsAt can jitter by a second between reads; bucket to a stable minute.
    return int(round(epoch / 60.0) * 60)


def cycle_from_rate(rate: dict) -> int:
    reset = int(rate.get("resetsAt") or 0)
    wm = int(rate.get("windowMinutes") or 300)
    if rate.get("allowed"):
        raw = reset - wm * 60 if reset else int(time.time() // (wm * 60) * wm * 60)
    else:
        raw = reset or int(time.time() // (wm * 60) * wm * 60)
    return normalize_cycle(raw)


def print_state(state: dict) -> None:
    say(json.dumps({"stateFile": str(STATE_FILE), "windows": state.get("windows", {})}, ensure_ascii=False, indent=2))


def single_shot_prepare(client: AppServer, state: dict) -> int:
    rate = read_rate(client)
    cycle = cycle_from_rate(rate)
    LOG.info("rate=%s cycle=%s (%s)", rate, cycle, local_epoch(cycle))
    win = ensure_threads(client, state, cycle)
    if win.get("status") == "missing":
        win["status"] = "prepared"
    state["lastRate"] = rate
    state["lastPollAt"] = now_iso()
    save_state(state)
    say(json.dumps({"rate": rate, "cycle": cycle, "cycleText": local_epoch(cycle), "window": win}, ensure_ascii=False, indent=2))
    return 0


def acquire_lock():
    STATE_DIR.mkdir(parents=True, exist_ok=True)
    fh = open(LOCK_FILE, "a+b")
    try:
        import msvcrt
        fh.seek(0)
        if fh.tell() == 0:
            fh.write(b"0")
            fh.flush()
        fh.seek(0)
        msvcrt.locking(fh.fileno(), msvcrt.LK_NBLCK, 1)
        return fh
    except Exception as exc:
        fh.close()
        LOG.error("another supervisor appears to be running (lock failed: %s)", exc)
        return None


def run_loop() -> int:
    lock = acquire_lock()
    if lock is None:
        return 0
    PID_FILE.write_text(str(os.getpid()), encoding="utf-8")
    state = load_state()
    client: AppServer | None = None
    last_log = 0.0
    log_interval = 240.0
    LOG.info("supervisor started pid=%s repo=%s", os.getpid(), REPO)
    try:
        while True:
            if STOP_FILE.exists():
                LOG.info("STOP file present; supervisor exiting")
                break
            try:
                if client is None or client.proc.poll() is not None:
                    if client is not None:
                        client.close()
                    client = AppServer()
                    LOG.info("connected to Codex App Server")
                rate = read_rate(client)
                cycle = cycle_from_rate(rate)
                now = time.time()
                state["lastRate"] = rate
                state["lastPollAt"] = now_iso()
                if rate["allowed"]:
                    key = str(cycle)
                    win = state["windows"].get(key)
                    if not win:
                        LOG.info("new quota window starts %s; preparing sessions", local_epoch(cycle))
                        win = ensure_threads(client, state, cycle)
                    if win.get("status") in ("prepared", "preparing", "missing", "retry", "partial"):
                        start_window(client, state, cycle)
                    elif win.get("status") == "started" and now - last_log >= log_interval:
                        LOG.info("window %s running; quota used=%.0f%%", local_epoch(cycle), rate["usedPercent"])
                        last_log = now
                    save_state(state)
                    time.sleep(25)
                else:
                    # mark the window that just ended as exhausted
                    finished_cycle = normalize_cycle((rate["resetsAt"] or 0) - (rate["windowMinutes"] or 300) * 60)
                    win = state["windows"].get(str(finished_cycle))
                    if win and win.get("status") not in ("exhausted",):
                        win["status"] = "exhausted"
                        win["exhaustedAt"] = now_iso()
                        save_state(state)
                        LOG.info("window %s exhausted; next reset %s", local_epoch(finished_cycle), local_epoch(rate["resetsAt"]))
                    elif now - last_log >= log_interval:
                        LOG.info("quota exhausted (used=%.0f%%); waiting for reset %s", rate["usedPercent"], local_epoch(rate["resetsAt"]))
                        last_log = now
                    reset = rate["resetsAt"] or 0
                    if reset and reset > now:
                        # sleep until just after reset, but poll periodically when it is far away
                        sleep_for = min(300.0, max(2.0, reset - now + 2.0))
                    else:
                        sleep_for = 15.0
                    time.sleep(sleep_for)
            except Exception as exc:
                LOG.exception("supervisor loop error: %s", exc)
                if client is not None:
                    client.close()
                    client = None
                time.sleep(30)
    finally:
        if client is not None:
            client.close()
        try:
            if PID_FILE.exists() and PID_FILE.read_text(encoding="utf-8").strip() == str(os.getpid()):
                PID_FILE.unlink()
        except Exception:
            pass
        try:
            lock.close()
        except Exception:
            pass
        LOG.info("supervisor stopped")
    return 0


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("mode", nargs="?", default="run", choices=["run", "prepare", "status"])
    args = parser.parse_args()
    setup_logging()
    if args.mode == "status":
        print_state(load_state())
        return 0
    if args.mode == "prepare":
        client: AppServer | None = None
        try:
            client = AppServer()
            return single_shot_prepare(client, load_state())
        finally:
            if client is not None:
                client.close()
    if STOP_FILE.exists():
        say("STOP file exists; remove it or re-run install script to resume.")
        return 0
    return run_loop()


if __name__ == "__main__":
    try:
        sys.exit(main())
    except SystemExit:
        raise
    except Exception:
        try:
            setup_logging()
            LOG.exception("fatal supervisor error")
        except Exception:
            pass
        sys.exit(1)
