"""Run the three independent REQ-026 console suites from a clean worktree."""
import json
import os
from pathlib import Path
import re
import subprocess
import tempfile
from datetime import datetime, timezone

ROOT = Path(__file__).resolve().parents[3]
MARKERS = {
    "Feed": r"All ([1-9]\d*) tests passed\.",
    "Recycling": r"Recycling path validation passed: ([1-9]\d*)\. No shell operations\.",
    "Desktop": r"Desktop tests passed ([1-9]\d*)",
}


def classify(suite, code, output):
    match = re.search("^" + MARKERS[suite] + "$", output, re.MULTILINE)
    if code or not match:
        return "FAIL", None
    if "symlink test skipped" in output:
        return "INCOMPLETE", int(match[1])
    return "PASS", int(match[1])


def run_suite(name, folder):
    temp = folder / name
    temp.mkdir()
    env = {k: v for k, v in os.environ.items() if not k.upper().startswith("MIKU_")}
    env.update(TEMP=str(temp), TMP=str(temp), TMPDIR=str(temp))
    project = f"Tests/{name}/{name}Tests.csproj"
    command = ["dotnet", "run", "--project", project, "-c", "Release"]
    log = folder / f"{name}.log"
    with log.open("wb") as stream:
        code = subprocess.run(command, cwd=ROOT, env=env, stdout=stream,
                              stderr=subprocess.STDOUT).returncode
    status, count = classify(name, code, log.read_text("utf-8", errors="replace"))
    return dict(suite=name, command=command, exit_code=code, status=status,
                passed=count, log=log.name)


def main():
    parent = Path(r"D:\agent\ai\REQ-026")
    parent.mkdir(parents=True, exist_ok=True)
    folder = Path(tempfile.mkdtemp(prefix="bm-", dir=parent))
    print(folder, flush=True)
    report = dict(started=datetime.now(timezone.utc).isoformat(),
                  revision=subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT,
                                                   text=True).strip(),
                  dirty=bool(subprocess.check_output(["git", "status", "--porcelain"], cwd=ROOT)),
                  sdk=subprocess.check_output(["dotnet", "--version"], cwd=ROOT, text=True).strip(),
                  isolation="local fixtures", suites=[])
    for name in MARKERS:
        result = run_suite(name, folder)
        report["suites"].append(result)
        print(name, result["status"], result["passed"], flush=True)
        (folder / "report.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    return int(any(s["status"] != "PASS" for s in report["suites"]))


if __name__ == "__main__":
    raise SystemExit(main())
