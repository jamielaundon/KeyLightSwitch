"""Runs the built app against a mock Key Light.

Usage: python smoke_test.py path/to/KeyLightSwitch[.exe]
"""
import json
import os
import shutil
import subprocess
import sys
import tempfile
import threading
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

lights = []
puts = []


class MockLight(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def reply(self, body):
        self.send_response(200)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def do_GET(self):
        self.reply(json.dumps({"numberOfLights": len(lights), "lights": lights}).encode())

    def do_PUT(self):
        body = self.rfile.read(int(self.headers["Content-Length"]))
        puts.append(json.loads(body)["lights"])
        self.reply(body)


server = ThreadingHTTPServer(("127.0.0.1", 0), MockLight)
threading.Thread(target=server.serve_forever, daemon=True).start()
address = f"127.0.0.1:{server.server_port}"

# Work on a copy with its own settings file next to it, so that running this never touches
# your real settings. The values differ from the built-in defaults.
source = Path(sys.argv[1]).resolve()
folder = Path(tempfile.mkdtemp())
shutil.copytree(source.parent, folder / "app")
app = folder / "app" / source.name
config = app.parent / "settings.json"


def write_settings(settings):
    config.write_text(json.dumps(settings), encoding="utf-8")


write_settings({"ip": address, "presets": {"default": {"brightness": 33, "temperature": 4500}}})

failures = 0


def light(on, brightness=40, temperature=200):
    return {"on": on, "brightness": brightness, "temperature": temperature}


def check(args, start, code, expected, output=""):
    """expected is the lights that should be sent, or None if nothing should be"""
    global failures
    lights[:] = start
    puts.clear()
    result = subprocess.run([str(app), *args.split()], capture_output=True, text=True, timeout=30)
    ok = result.returncode == code and puts == ([] if expected is None else [expected])
    ok = ok and output in result.stdout
    failures += not ok
    print("ok  " if ok else "FAIL", repr(args), "exit", result.returncode)
    if not ok:
        print("  sent:", puts, "\n  output:", result.stdout, result.stderr)


ON, OFF = [light(1)], [light(0)]
PREFERRED = [light(1, 33, 222)]

check("", ON, 0, OFF)
check("", OFF, 0, PREFERRED)
check("toggle", ON, 0, OFF)
check("on", OFF, 0, PREFERRED)
check("on", ON, 0, PREFERRED)
check("off", ON, 0, OFF)
check("OFF", OFF, 0, OFF)
check("", [light(0), light(1)], 0, OFF * 2)
check("on", [light(0), light(1)], 0, PREFERRED * 2)
check("on --brightness 60 --temperature=3300", OFF, 0, [light(1, 60, 303)])
check("on --temperature 4000K", OFF, 0, [light(1, 33, 250)])
check("on --temperature 7000", OFF, 0, [light(1, 33, 143)])
check("on --temperature 2900k", OFF, 0, [light(1, 33, 344)])
check("toggle --brightness 60", ON, 0, OFF)

# Without an action, these change the light instead of toggling it
check("--brightness 60", ON, 0, [light(1, 60)])
check("--brightness 60", OFF, 0, [light(1, 60, 222)])
check("--brightness 1", ON, 0, [light(1, 1)])
check("--brightness 0", ON, 0, OFF)
check("--temperature 4000", ON, 0, [light(1, 40, 250)])
check("--temperature 4000", OFF, 0, [light(1, 33, 250)])
check("--brightness 60", [light(0, 20), light(1)], 0, [light(0, 20), light(1, 60)])

# Brightness steps. The light turns off at 0, and stepping up turns it back on.
check("--brightness +10", ON, 0, [light(1, 50)])
check("--brightness -10", ON, 0, [light(1, 30)])
check("--brightness=+10", ON, 0, [light(1, 50)])
check("--brightness +90", ON, 0, [light(1, 100)])
check("--brightness -10", [light(1, 11)], 0, [light(1, 1)])
check("--brightness -10", [light(1, 10)], 0, [light(0, 10)])
check("--brightness -10", [light(1, 3)], 0, [light(0, 3)])
check("--brightness -10", OFF, 0, None)
check("--brightness +10", OFF, 0, [light(1, 10)])
check("--brightness +10", [light(0, 20), light(1, 60)], 0, [light(0, 20), light(1, 70)])
check("--brightness +10 --temperature 3300", ON, 0, [light(1, 50, 303)])

# Temperature steps, from the mock light's 5000K. Up is cooler.
check("--temperature +200", ON, 0, [light(1, 40, 192)])
check("--temperature -200K", ON, 0, [light(1, 40, 208)])
check("--temperature +4100", ON, 0, [light(1, 40, 143)])
check("--temperature -4100", ON, 0, [light(1, 40, 344)])
check("--temperature +1", [light(1, 40, 150)], 0, [light(1, 40, 149)])
check("--temperature +200", [light(1, 40, 143)], 0, [light(1, 40, 143)])
check("--temperature +200", OFF, 0, None)
check("--brightness +10 --temperature -200", ON, 0, [light(1, 50, 208)])
check("--brightness 70 --temperature +200", ON, 0, [light(1, 70, 192)])
check("status", ON, 0, None, "On, brightness 40%, temperature 5000K")
check("status", OFF, 0, None, "Off, brightness 40%")
check("status", [light(0), light(1, 60)], 0, None, "Light 2: On, brightness 60%")
check("status", [], 1, None)
check(f"on --ip http://{address}/", OFF, 0, PREFERRED)
check("on --ip 127.0.0.1:9", OFF, 1, None)
check("on", [], 1, None)
check("--help", OFF, 0, None)
for bad in ("save on", "save --brightness 5", "status --preset call", "on --preset", "on --preset a/b",
            "on --preset missing", "--preset call --brightness +10", "status on", "status --brightness 5", "status --temperature +200", "on off", "dim", "--colour 5", "--brightness", "--brightness --ip x", "--brightness 101",
            "--brightness abc", "--brightness +0", "--brightness +101", "--brightness -101", "--brightness +",
            "on --brightness +10", "--brightness -10 off", "--temperature 250", "--temperature 2899", "--temperature 7001K",
            "--temperature K", "--temperature +0", "--temperature +4101", "on --temperature +200", "--ip="):
    check(bad, OFF, 2, None)

check("--help", OFF, 0, None, str(config))

# The first line shows the light's address, without the port if it's the usual one
check("status", ON, 0, None, f"Key Light Switch - {address}\n")
check("status --ip 127.0.0.1", ON, 1, None, "Key Light Switch - 127.0.0.1\n")
check("status --ip http://127.0.0.1:9123/", ON, 1, None, "Key Light Switch - 127.0.0.1\n")
check("dim", ON, 2, None, "Key Light Switch\n")

# Saving. These change the settings file, so they come last and build on each other.
before = config.read_text()
check("save", OFF, 1, None)
check("save --preset call", OFF, 1, None)
check("save --ip 127.0.0.1:9", ON, 1, None)
assert config.read_text() == before, "a failed save changed the settings file"
check("save --preset call", [light(1, 60, 303)], 0, None, 'temperature 3300K as the preset "call"')
check("save --preset video", [light(0, 1, 150), light(1, 80, 180)], 0, None)
check("on", OFF, 0, PREFERRED)
check("on --preset call", OFF, 0, [light(1, 60, 303)])
check("on --preset CALL", ON, 0, [light(1, 60, 303)])
check("--preset video", OFF, 0, [light(1, 80, 180)])
check("--preset video", ON, 0, [light(1, 80, 180)])
check("toggle --preset video", ON, 0, OFF)
check("on --preset call --brightness 5", OFF, 0, [light(1, 5, 303)])
check("save --preset Call", [light(1, 61, 313)], 0, None)
check("on --preset call", OFF, 0, [light(1, 61, 312)])  # 3195K is saved as 3200K
check("save", [light(1, 44, 244)], 0, None, 'the preset "default"')
check("on", OFF, 0, [light(1, 44, 244)])
check("--preset default", OFF, 0, [light(1, 44, 244)])
check(f"save --ip http://{address}", OFF, 0, None, "your light's address")
saved = json.loads(config.read_text())
assert saved == {"ip": f"http://{address}", "presets": {
    "default": {"brightness": 44, "temperature": 4100},
    "call": {"brightness": 61, "temperature": 3200},
    "video": {"brightness": 80, "temperature": 5550}}}, saved
assert not list(app.parent.glob("*.new")), "temporary file left behind"

# Files edited by hand
write_settings({"ip": address})
check("on", OFF, 0, [light(1, 43, 250)])  # the built-in default
write_settings({"IP": address, "presets": {"Default": {"brightness": 800, "temperature": 4000}}})
check("on", OFF, 1, None)
check("off", ON, 0, OFF)
write_settings({"ip": address, "presets": {"default": {"brightness": 40, "temperature": 250}}})
check("on", OFF, 1, None)
config.write_text('{ "ip": "' + address + '", // my light\n "presets": {}, }')
check("on", OFF, 0, [light(1, 43, 250)])
config.write_text('{ "ip": \n oops }')
check("on", OFF, 1, None)
write_settings({})
check("on", OFF, 1, None)
check(f"on --ip {address}", OFF, 0, [light(1, 43, 250)])
if sys.platform == "win32":
    config.chmod(0o444)
    check(f"save --ip {address}", ON, 1, None)
    config.chmod(0o666)
config.unlink()

# The settings file in the user's profile. Linux can be pointed
# at a temporary profile but Windows can't, so there this only runs on GitHub's machines.
if sys.platform != "win32" or os.environ.get("GITHUB_ACTIONS"):
    if sys.platform != "win32":
        os.environ["XDG_CONFIG_HOME"] = str(folder / "profile")
    profile = Path(os.environ["APPDATA"] if sys.platform == "win32" else os.environ["XDG_CONFIG_HOME"])
    config = profile / "KeyLightSwitch" / "settings.json"
    assert not config.exists()

    check("on", OFF, 1, None)
    assert not config.exists(), "nothing to save yet"
    check(f"save --ip {address}", OFF, 0, None)
    check("on", OFF, 0, [light(1, 43, 250)])

    shutil.rmtree(config.parent)

shutil.rmtree(folder, ignore_errors=True)
print(f"{failures} failed")
sys.exit(1 if failures else 0)
