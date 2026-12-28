
import subprocess, time, itertools
from pathlib import Path

W = Path(__file__).resolve().parents[1]
P = W
CMD = W / "cmd"
UNITY = r"C:\Program Files\Unity\Hub\Editor\6000.7.0f1\Editor\Unity.exe"
_count = itertools.count(int(time.time()))

def start():
    """Start the batch-mode editor that serves commands."""
    (CMD / "ready.txt").unlink(missing_ok=True)
    args = [UNITY, "-batchmode", "-projectPath", str(P), "-logFile", str(W / "logs/editor.log"), "-aralikServer", str(CMD), "-desiredWorkerCount", "1"]
    flags = subprocess.BELOW_NORMAL_PRIORITY_CLASS | subprocess.DETACHED_PROCESS
    return subprocess.Popen(args, creationflags=flags).pid

def wait_ready(timeout=500):
    end = time.time() + timeout
    while time.time() < end:
        if (CMD / "ready.txt").exists():
            return True
        time.sleep(0.5)
    return False

def u(*lines, timeout=560):
    """Run command lines ('Type.Method | arg | arg') in the editor and return its log."""
    name = f"{next(_count)}"
    out = CMD / f"{name}.out"
    tmp = CMD / f"{name}.part"
    tmp.write_text("\n".join(lines), encoding="utf8")
    tmp.rename(CMD / f"{name}.cmd")
    end = time.time() + timeout
    while time.time() < end:
        if out.exists():
            try:
                text = out.read_text(encoding="utf8", errors="replace")
                out.unlink()
                return text
            except PermissionError:
                pass        # the editor (or a virus scanner) still holds the file
        time.sleep(0.15)
    return "TIMEOUT"

def compile(timeout=560):
    """Refresh assets, wait for script compilation and domain reload, return errors."""
    (CMD / "compile.txt").unlink(missing_ok=True)
    (CMD / "ready.txt").unlink(missing_ok=True)
    result = u("refresh", timeout=timeout)
    end = time.time() + timeout
    if "COMPILING" not in result:
        time.sleep(1.0)
        if not (CMD / "compile.txt").exists():
            return "no recompile: " + result.strip()[-400:]
    while time.time() < end:
        report = CMD / "compile.txt"
        if report.exists():
            try:
                errors = report.read_text(encoding="utf8", errors="replace").strip()
            except PermissionError:
                time.sleep(0.2)
                continue
            if errors:
                return "ERRORS\n" + errors
            if (CMD / "ready.txt").exists():
                return "compiled"
        time.sleep(0.3)
    return "TIMEOUT"
