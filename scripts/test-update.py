#!/usr/bin/env python3
"""Proves that an installed copy can replace itself: serves a package as if GitHub had published it, and lets the app update from it.

Usage: test-update.py <Hexify-…-Windows.zip or Hexify-…-Mac-….dmg>     (run it on the system the package is for)
Everything happens in a temporary folder.
"""
import hashlib, http.server, json, os, shutil, subprocess, sys, tempfile, threading, time, zipfile
from pathlib import Path

package = Path(sys.argv[1]).resolve()
mac = sys.platform == "darwin"
tmp = Path(tempfile.mkdtemp(prefix="hexify-update-"))
sha = hashlib.sha256(package.read_bytes()).hexdigest()

def install(into):
    into.mkdir()
    if not mac:
        with zipfile.ZipFile(package) as z: z.extractall(into)
        return into / "Hexify"
    mount = tmp / "mount"; mount.mkdir()
    subprocess.run(["hdiutil", "attach", "-quiet", "-nobrowse", "-readonly", "-mountpoint", mount, package], check=True)
    try: subprocess.run(["ditto", mount / "Hexify.app", into / "Hexify.app"], check=True)
    finally: subprocess.run(["hdiutil", "detach", "-quiet", "-force", mount], check=True)
    return into / "Hexify.app"

class Feed(http.server.BaseHTTPRequestHandler):
    digest = sha
    def do_GET(self):
        if self.path == "/latest":
            body = json.dumps({"tag_name": "v99.0.0", "assets": [{"name": package.name, "digest": f"sha256:{Feed.digest}", "browser_download_url": f"http://127.0.0.1:{port}/package"}]}).encode()
        else:
            body = package.read_bytes()
        self.send_response(200); self.send_header("Content-Length", str(len(body))); self.end_headers()
        try: self.wfile.write(body)
        except ConnectionError: pass
    def log_message(self, *a): pass

server = http.server.ThreadingHTTPServer(("127.0.0.1", 0), Feed)
port = server.server_address[1]
threading.Thread(target=server.serve_forever, daemon=True).start()

def check(ok, text):
    print(("ok    " if ok else "FAIL  ") + text, flush=True)
    if not ok:
        failed = home / "updates" / "failed.txt"
        if failed.exists(): print(failed.read_text())
        sys.exit(1)

try:
    home = tmp / "home"
    env = {**os.environ, "HEXIFY_HOME": str(home), "HEXIFY_UPDATE_FEED": f"http://127.0.0.1:{port}/latest"}
    app = install(tmp / "installed")
    exe = app / ("Contents/MacOS/Hexify" if mac else "Hexify.exe")
    old = app / ("Contents/Resources/LICENSE" if mac else "LICENSE")
    license = old.read_bytes()
    program = hashlib.sha256(exe.read_bytes()).hexdigest()
    old.write_bytes(b"outdated")
    if not mac: exe.write_bytes(exe.read_bytes() + b"outdated")  # still runs, and shows that the running file itself is replaced
    mine = (app.parent if mac else app) / "my save.sav"
    mine.write_bytes(b"precious")
    update = lambda: subprocess.run([exe, "--update-now"], env=env, timeout=240).returncode

    Feed.digest = "0" * 64
    check(update() == 1 and old.read_bytes() == b"outdated", "a package with the wrong checksum is refused")
    Feed.digest = sha
    check(update() == 0, "the update is downloaded, checked and started")
    end = time.time() + 90
    done = lambda: exe.exists() and old.exists() and old.read_bytes() == license and hashlib.sha256(exe.read_bytes()).hexdigest() == program \
        and not (app / ".update-backup").exists() and not (app.parent / ".Hexify-old.app").exists()
    while time.time() < end:
        try:
            if done(): break
        except OSError: pass
        time.sleep(0.5)
    check(done(), "the old version was replaced")
    check(mine.read_bytes() == b"precious", "other files next to the app are untouched")
    if mac: check(subprocess.run(["codesign", "--verify", "--deep", "--strict", app]).returncode == 0, "the new app's signature is intact")

    env.pop("HEXIFY_UPDATE_FEED")
    env["HEXIFY_UPDATE_FEED"] = f"http://127.0.0.1:1/"  # offline
    p = subprocess.Popen([exe], env=env)
    time.sleep(12)
    running = p.poll() is None
    check(running, "the updated app starts and stays open without a connection")
    p.kill(); p.wait()
finally:
    server.shutdown()
    time.sleep(1)
    shutil.rmtree(tmp, ignore_errors=True)
