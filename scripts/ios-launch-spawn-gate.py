#!/usr/bin/env python3
"""Clean-install and spawn the iOS launch-smoke app, then stop it within bounded deadlines."""

import os
import subprocess
import sys
import time
from pathlib import Path
from typing import Optional, Union

# Both uninstalls, install, and launch share one budget. Install and launch had p95 of 52 s and
# 78 s. An unfinished uninstall blocks xcodebuild because it may still remove the app.
BUDGET_SECONDS = 150
# `simctl terminate` has its own budget. Measured over 140 passing gates it takes p50 4 s,
# p95 37 s, max 104 s; when it hangs it does not return, so 60 s separates the two.
TERMINATE_SECONDS = 60
# Cap each recovery command at 120 s so a failed terminate can leave time to reinstall.
# Runs 45060434211 (iPhone sign-in) and 45082704348 (iPad sign-in, ejected a queued PR) stalled the
# Simulator for about 2 minutes and then recovered, so 60 s failed both; 120 s covers that stall.
RECOVERY_SECONDS = 120
# The 330 s gate cap leaves 90 s of the 420 s iPhone step cap and 210 s of the 540 s iPad
# step cap for xcodebuild. Run 46835881389 spent 112 s uninstalling and had only 8 s left
# for reinstall under a shared recovery deadline. Reuse spare preflight time within this cap.
GATE_SECONDS = BUDGET_SECONDS + TERMINATE_SECONDS + RECOVERY_SECONDS
BUNDLE_ID = "ai.voucha.ios"
RUNNER_ID = f"{BUNDLE_ID}.launch-smoke-tests.xctrunner"


def log(message: str) -> None:
    stamp = time.strftime("%H:%M:%S", time.gmtime())
    print(f"spawn-gate {message} {stamp}", flush=True)


def run(args: list[str], deadline: float, *, check: bool) -> subprocess.CompletedProcess[str]:
    remaining = deadline - time.monotonic()
    if remaining <= 0:
        raise subprocess.TimeoutExpired(args, BUDGET_SECONDS)
    return subprocess.run(
        args,
        check=check,
        capture_output=True,
        text=True,
        timeout=remaining,
    )


def stderr_detail(stderr: Optional[Union[str, bytes]]) -> str:
    # TimeoutExpired carries bytes even with text=True.
    if isinstance(stderr, bytes):
        stderr = stderr.decode(errors="replace")
    return (stderr or "").strip() or "no stderr"


def app_alive(pid: int) -> bool:
    """Whether the host process behind `simctl launch` still exists; any doubt counts as alive."""
    if pid <= 1:
        return True
    try:
        os.kill(pid, 0)
    except ProcessLookupError:
        return False
    except OSError:
        # PermissionError means the process exists; anything else is unknown, so fail closed.
        return True
    return True


def reset_app(simulator_id: str, app: str, gate_deadline: float) -> bool:
    """Kill a pre-launched app that ignored terminate by removing and reinstalling it."""
    log("reset")
    for step, args in (
        ("uninstall", ["xcrun", "simctl", "uninstall", simulator_id, BUNDLE_ID]),
        ("install", ["xcrun", "simctl", "install", simulator_id, app]),
    ):
        started = time.monotonic()
        deadline = min(started + RECOVERY_SECONDS, gate_deadline)
        try:
            run(args, deadline, check=True)
        except subprocess.TimeoutExpired as error:
            elapsed = time.monotonic() - started
            budget = max(0, deadline - started)
            print(
                f"::warning::spawn-gate reset {step} timed out after {elapsed:.0f}s "
                f"of the {budget:.0f}s budget: {stderr_detail(error.stderr)}",
                flush=True,
            )
            return False
        except subprocess.CalledProcessError as error:
            elapsed = time.monotonic() - started
            print(
                f"::warning::spawn-gate reset {step} failed exit={error.returncode} "
                f"after {elapsed:.0f}s: {stderr_detail(error.stderr)}",
                flush=True,
            )
            return False
        log(f"reset-{step} {time.monotonic() - started:.0f}s")
    return True


def main() -> int:
    if len(sys.argv) != 3:
        print("usage: ios-launch-spawn-gate.py SIMULATOR_ID APP", file=sys.stderr)
        return 2
    simulator_id, app = sys.argv[1], sys.argv[2]
    started = time.monotonic()
    deadline = started + BUDGET_SECONDS
    gate_deadline = started + GATE_SECONDS
    step = "bundle ID check"
    try:
        bundle_id = run(
            [
                "/usr/libexec/PlistBuddy",
                "-c",
                "Print :CFBundleIdentifier",
                str(Path(app) / "Info.plist"),
            ],
            deadline,
            check=True,
        ).stdout.strip()
        if bundle_id != BUNDLE_ID:
            print(
                f"::error::Refusing to launch an unexpected bundle id: {bundle_id}",
                file=sys.stderr,
            )
            return 1
        # Xcode installs the UI test runner separately. SpringBoard refused its launch
        # during replacement of the preceding shard's runner in main run 52462845731.
        step = "uninstall-runner"
        log(step)
        run(["xcrun", "simctl", "uninstall", simulator_id, RUNNER_ID], deadline, check=True)
        step = "uninstall"
        log(step)
        run(["xcrun", "simctl", "uninstall", simulator_id, bundle_id], deadline, check=True)
        step = "install"
        log(step)
        run(["xcrun", "simctl", "install", simulator_id, app], deadline, check=True)
        step = "launch"
        log(step)
        launched = run(
            ["xcrun", "simctl", "launch", simulator_id, bundle_id],
            deadline,
            check=True,
        )
        fields = launched.stdout.split()
        pid = fields[-1] if fields else ""
        if not pid.isdigit():
            detail = launched.stdout.strip() or "no process id"
            print(f"::error::Installed app did not start a process: {detail}", file=sys.stderr)
            return 1
        log(f"pid={pid}")
        try:
            run(
                ["xcrun", "simctl", "terminate", simulator_id, bundle_id],
                time.monotonic() + TERMINATE_SECONDS,
                check=False,
            )
        except subprocess.TimeoutExpired:
            log("terminate-budget-exhausted")
            if not app_alive(int(pid)):
                log("stopped-late")
                return 0
            log(f"alive pid={pid}")
            if not reset_app(simulator_id, app, gate_deadline):
                # Erasing the device would shut it down, and xcodebuild would then cold boot it
                # and repeat the data migration inside the same step cap. Fail closed instead.
                print(
                    "::error::Could not stop the pre-launched app; refusing to start the UI tests "
                    "against a leftover process",
                    file=sys.stderr,
                )
                return 1
        log("stopped")
    except subprocess.TimeoutExpired as error:
        detail = stderr_detail(error.stderr)
        if step in ("install", "launch"):
            print(
                f"::warning::Spawn gate exceeded {BUDGET_SECONDS}s; continuing to xcodebuild "
                f"after {step} timed out: {detail}",
                file=sys.stderr,
            )
            return 0
        print(f"::error::spawn-gate {step} exhausted the {BUDGET_SECONDS}s budget: {detail}", file=sys.stderr)
        return 1
    except subprocess.CalledProcessError as error:
        if error.stdout:
            print(error.stdout, end="")
        if error.stderr:
            print(error.stderr, file=sys.stderr, end="")
        return error.returncode or 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
