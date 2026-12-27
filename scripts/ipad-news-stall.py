#!/usr/bin/env python3
"""Collect one main-thread call tree after XCTest reports a busy iPad app (#984)."""

import re
import signal
import subprocess
import sys
from pathlib import Path

# In run 51111003602 this event preceded process exit by 7.8 s. The nine healthy
# queries also logged a responsiveness timeout budget, but never this outcome.
STALL = "XCTPerformOnMainRunLoop[not MT]: MT did not respond in time"
EVENT = re.compile(r" Voucha\[(\d+):[0-9a-fA-F]+\] \[com\.apple\.dt\.xctest:Default\] " + re.escape(STALL))


def main_frames(report: str, pid: str) -> str:
    """Drop headers, paths, addresses, other threads and the binary image list."""
    if not re.search(rf"^Process:\s+Voucha \[{pid}\]$", report, re.MULTILINE):
        return ""
    frames = []
    main = False
    for line in report.splitlines():
        if not main:
            main = bool(re.match(r"^ +\d+ Thread_\d+ +DispatchQueue_\d+: com\.apple\.main-thread\b", line))
            continue
        if not line.strip() or re.match(r"^ +\d+ Thread_", line):
            break
        frame = re.match(r"^([ +!:|]+\d+ [^/\\\[\]]{1,500}?  \(in [\w.-]+\))", line)
        if frame:
            frames.append(frame[1])
            if len(frames) == 128:
                break
    return "\n".join(frames)


def capture(pid: str, device: str, destination: Path) -> None:
    # Simulator processes share the Mac PID namespace. Do not sample a recycled
    # PID, a different Simulator's installation, or a name-only process match.
    executable = subprocess.check_output(
        ["/bin/ps", "-ww", "-p", pid, "-o", "comm="], timeout=1, text=True
    ).strip()
    suffix = rf"/CoreSimulator/Devices/{re.escape(device)}/data/Containers/Bundle/Application/[A-Fa-f0-9-]+/Voucha\.app/Voucha$"
    if not re.search(suffix, executable):
        return
    report = subprocess.check_output(
        ["/usr/bin/sample", pid, "1", "10", "-mayDie", "-file", "/dev/stdout"],
        timeout=5, text=True,
    )
    frames = main_frames(report, pid)
    if frames:
        destination.mkdir(exist_ok=True)
        (destination / "main-thread.txt").write_text(frames + "\n", encoding="utf-8")


def watch(device: str, destination: Path) -> None:
    predicate = f'process == "Voucha" AND subsystem == "com.apple.dt.xctest" AND eventMessage BEGINSWITH "{STALL}"'
    with subprocess.Popen(
        ["xcrun", "simctl", "spawn", device, "log", "stream", "--style", "compact", "--predicate", predicate],
        stdout=subprocess.PIPE, text=True,
    ) as stream:
        try:
            for line in stream.stdout:
                match = EVENT.search(line)
                if match:
                    capture(match[1], device, destination)
                    return
        finally:
            stream.kill()


if __name__ == "__main__":
    def stop(*_):
        raise SystemExit

    signal.signal(signal.SIGTERM, stop)
    signal.signal(signal.SIGALRM, stop)
    signal.alarm(540)
    watch(sys.argv[1], Path(sys.argv[2]))
