"""Runs the built app against a mock Key Light.

Usage: python smoke_test.py path/to/KeyLightSwitch[.exe]
"""
import json
import re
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

# Work on a copy whose settings file points at the mock light. The values differ
# from the built-in defaults, so this also proves the settings file is read.
source = Path(sys.argv[1]).resolve()
folder = Path(tempfile.mkdtemp())
shutil.copytree(source.parent, folder / "app")
app = folder / "app" / source.name
config = app.parent / "KeyLightSwitch.dll.config"
text = config.read_text(encoding="utf-8-sig")
for name, value in {"ip": address, "brightness": "33", "temperature": "222"}.items():
    text, count = re.subn(rf'(name="{name}".*?<value>).*?(</value>)', rf"\g<1>{value}\g<2>", text, flags=re.S)
    assert count == 1, f"setting {name} not found"
config.write_text(text, encoding="utf-8")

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
check("on --brightness 60 --temperature=300", OFF, 0, [light(1, 60, 300)])
check("--brightness 0", OFF, 0, [light(1, 0, 222)])
check("--brightness +10", ON, 0, [light(1, 50)])
check("--brightness -10", ON, 0, [light(1, 30)])
check("--brightness=+10", ON, 0, [light(1, 50)])
check("--brightness +10 --temperature 300", ON, 0, [light(1, 50, 300)])
check("--brightness +90", ON, 0, [light(1, 100)])
check("--brightness -90", ON, 0, [light(1, 3)])
check("--brightness +10", OFF, 0, None)
check("--brightness +10", [light(0, 20), light(1, 60)], 0, [light(0, 20), light(1, 70)])
check("--temperature +10", ON, 0, [light(1, 40, 210)])
check("--temperature -10", ON, 0, [light(1, 40, 190)])
check("--temperature +100", [light(1, 40, 300)], 0, [light(1, 40, 344)])
check("--temperature -100", ON, 0, [light(1, 40, 143)])
check("--temperature +10", OFF, 0, None)
check("--brightness +10 --temperature -10", ON, 0, [light(1, 50, 190)])
check("--brightness 70 --temperature +10", ON, 0, [light(1, 70, 210)])
check("on --temperature 4000K", OFF, 0, [light(1, 33, 250)])
check("on --temperature 7000k", OFF, 0, [light(1, 33, 143)])
check("on --temperature 2900K", OFF, 0, [light(1, 33, 344)])
check("status", ON, 0, None, "On, brightness 40%, temperature 200 (about 5000K)")
check("status", OFF, 0, None, "Off, brightness 40%")
check("status", [light(0), light(1, 60)], 0, None, "Light 2: On, brightness 60%")
check("status", [], 1, None)
check(f"on --ip http://{address}/", OFF, 0, PREFERRED)
check("on --ip 127.0.0.1:9", OFF, 1, None)
check("on", [], 1, None)
check("--help", OFF, 0, None)
for bad in ("save on", "save --brightness 5", "status --preset call", "on --preset", "on --preset a/b",
            "on --preset missing", "--preset call --brightness +10", "status on", "status --brightness 5", "status --temperature +10", "on off", "dim", "--colour 5", "--brightness", "--brightness --ip x", "--brightness 101",
            "--brightness abc", "--brightness +0", "--brightness +101", "--brightness -101", "--brightness +",
            "on --brightness +10", "--brightness -10 off", "--temperature 142", "--temperature 345", "--temperature 2899K", "--temperature 7001K",
            "--temperature K", "--temperature +0", "--temperature +200K", "on --temperature +10", "--ip="):
    check(bad, OFF, 2, None)

# Saving. These change the settings file, so they come last and build on each other.
before = config.read_text(encoding="utf-8-sig")
check("save", OFF, 1, None)
check("save --preset call", OFF, 1, None)
assert config.read_text(encoding="utf-8-sig") == before, "a failed save changed the settings file"
check("save --preset call", [light(1, 60, 300)], 0, None, 'the preset "call"')
check("save --preset video", [light(0, 1, 150), light(1, 80, 180)], 0, None)
check("on", OFF, 0, PREFERRED)
check("on --preset call", OFF, 0, [light(1, 60, 300)])
check("on --preset CALL", ON, 0, [light(1, 60, 300)])
check("--preset video", OFF, 0, [light(1, 80, 180)])
check("--preset video", ON, 0, OFF)
check("on --preset call --brightness 5", OFF, 0, [light(1, 5, 300)])
check("save --preset Call", [light(1, 61, 301)], 0, None)
check("on --preset call", OFF, 0, [light(1, 61, 301)])
check("save", [light(1, 44, 244)], 0, None, "your defaults")
check("on", OFF, 0, [light(1, 44, 244)])
check("on --preset video", OFF, 0, [light(1, 80, 180)])
text = config.read_text(encoding="utf-8-sig")
assert text.lower().count("preset.call") == 1, "saving a preset again should replace it"
assert not list(app.parent.glob("*.new")), "temporary file left behind"

config.write_text(text.replace("brightness=80; temperature=180", "brightness=80; temperature=4000K"), encoding="utf-8")
check("on --preset video", OFF, 0, [light(1, 80, 250)])
config.write_text(text.replace("brightness=80; temperature=180", "brightness=800; temperature=180"), encoding="utf-8")
check("on --preset video", OFF, 1, None)
check("on", OFF, 0, [light(1, 44, 244)])
if sys.platform == "win32":
    config.chmod(0o444)
    check("save", ON, 1, None)
    config.chmod(0o666)
config.unlink()
check(f"save --ip {address}", ON, 1, None)

shutil.rmtree(folder, ignore_errors=True)
print(f"{failures} failed")
sys.exit(1 if failures else 0)
