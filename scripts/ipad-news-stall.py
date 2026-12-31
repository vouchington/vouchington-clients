#!/usr/bin/env python3
"""Collect one main-thread call tree after XCTest reports a busy iPad app (#984)."""

import re
import signal
import subprocess
import sys
from datetime import datetime
from pathlib import Path

# In run 51111003602 this event preceded process exit by 7.8 s. The nine healthy
# queries also logged a responsiveness timeout budget, but never this outcome.
STALL = "XCTPerformOnMainRunLoop[not MT]: MT did not respond in time"
EVENT = re.compile(r" Voucha\[(\d+):[0-9a-fA-F]+\] \[com\.apple\.dt\.xctest:Default\] " + re.escape(STALL))
# The first sample of a new app takes about 22 s, most of it loading symbols. A starved CI Mac is slower.
SAMPLE_SECONDS = 150
# A busy launch produced 4,700 lines.
MAX_FRAMES = 5000


# `sample` names the thread instead of its queue when it ran work from several queues.
MAIN_THREAD = re.compile(
    r"^ +\d+ Thread_\d+(?:: Main Thread\b| +DispatchQueue_\d+: com\.apple\.main-thread\b)"
)


def note(destination: Path, text: str) -> None:
    """Record why a capture has, or has not, a stack. Names and times only: the artifact is public."""
    destination.mkdir(exist_ok=True)
    with (destination / "stall-observer.log").open("a", encoding="utf-8") as log:
        log.write(f"{datetime.now():%H:%M:%S} {text}\n")


def main_frames(report: str, pid: str) -> str:
    """Keep main-thread symbols. Drop headers, paths, addresses, other threads and the binary image list."""
    if not re.search(rf"^Process:\s+Voucha \[{pid}\]$", report, re.MULTILINE):
        return ""
    frames = []
    main = False
    for line in report.splitlines():
        if not main:
            main = bool(MAIN_THREAD.match(line))
            continue
        if not line.strip() or re.match(r"^ +\d+ Thread_", line):
            break
        frame = re.match(r"^([ +!:|]+\d+ [^/\\]{1,500}?  \(in [\w.-]+\))", line)
        if frame:
            frames.append(frame[1])
            if len(frames) == MAX_FRAMES:
                break
    return "\n".join(frames)


def note_busiest_processes(pid: str, destination: Path) -> None:
    """Tell a blocked main thread from one that a busy machine is not running."""
    try:
        listing = subprocess.check_output(
            ["/bin/ps", "-Arc", "-o", "pid=,pcpu=,state=,comm="], timeout=10, text=True
        )
    except (subprocess.SubprocessError, OSError) as error:
        # The stack matters more, so carry on without the list.
        note(destination, f"process list unavailable: {type(error).__name__}")
        return
    rows = [line.split(None, 1) for line in listing.splitlines()]
    kept = [f"  {row}" for rank, (process, row) in enumerate(rows) if rank < 15 or process == pid]
    note(destination, "\n".join(["busiest processes and the app (CPU %, state, name):", *kept]))


def capture(pid: str, device: str, destination: Path) -> bool:
    # Simulator processes share the Mac PID namespace. Do not sample a recycled
    # PID, a different Simulator's installation, or a name-only process match.
    executable = subprocess.check_output(
        ["/bin/ps", "-ww", "-p", pid, "-o", "comm="], timeout=10, text=True
    ).strip()
    suffix = rf"/CoreSimulator/Devices/{re.escape(device)}/data/Containers/Bundle/Application/[A-Fa-f0-9-]+/Voucha\.app/Voucha$"
    if not re.search(suffix, executable):
        note(destination, "skipped: the process is not this Simulator's app")
        return False
    note_busiest_processes(pid, destination)
    # Without -mayDie, sample records the stacks before it spends time on symbols.
    report = subprocess.check_output(
        ["/usr/bin/sample", pid, "1", "10", "-file", "/dev/stdout"],
        stderr=subprocess.DEVNULL, timeout=SAMPLE_SECONDS, text=True,
    )
    frames = main_frames(report, pid)
    if not frames:
        note(destination, "failed: the sample has no main-thread frames for the app")
        return False
    (destination / "main-thread.txt").write_text(frames + "\n", encoding="utf-8")
    note(destination, "saved main-thread.txt")
    return True


def try_capture(event: str, pid: str, device: str, destination: Path) -> bool:
    # An event can wait here while an earlier capture runs, so record when it happened.
    note(destination, f"stall reported at {' '.join(event.split()[:2])}")
    try:
        return capture(pid, device, destination)
    except subprocess.TimeoutExpired as error:
        note(destination, f"failed: {Path(error.cmd[0]).name} took over {error.timeout} s")
    except subprocess.CalledProcessError as error:
        note(destination, f"failed: {Path(error.cmd[0]).name} exited with {error.returncode}")
    except OSError as error:
        note(destination, f"failed: {type(error).__name__}")
    except SystemExit:
        note(destination, "stopped before the capture finished")
        raise
    return False


def watch(device: str, destination: Path) -> None:
    predicate = f'process == "Voucha" AND subsystem == "com.apple.dt.xctest" AND eventMessage BEGINSWITH "{STALL}"'
    with subprocess.Popen(
        ["xcrun", "simctl", "spawn", device, "log", "stream", "--style", "compact", "--predicate", predicate],
        stdout=subprocess.PIPE, text=True,
    ) as stream:
        try:
            for line in stream.stdout:
                match = EVENT.search(line)
                if match and try_capture(line, match[1], device, destination):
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
