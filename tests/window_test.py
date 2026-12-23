"""Checks that running the app from a shortcut opens no console window, and
that errors and status appear in a pop-up. Needs Windows 11 24H2 / Server 2025 or later.

Usage: python window_test.py path\\to\\KeyLightSwitch.exe
"""
import ctypes
import subprocess
import sys
import tempfile
import threading
import time
from ctypes import wintypes
from http.server import BaseHTTPRequestHandler, HTTPServer
from pathlib import Path

app = str(Path(sys.argv[1]).resolve())
user32 = ctypes.WinDLL("user32", use_last_error=True)
kernel32 = ctypes.WinDLL("kernel32", use_last_error=True)
shell32 = ctypes.WinDLL("shell32", use_last_error=True)
user32.FindWindowW.restype = wintypes.HWND
user32.FindWindowW.argtypes = [wintypes.LPCWSTR, wintypes.LPCWSTR]
user32.PostMessageW.argtypes = [wintypes.HWND, wintypes.UINT, wintypes.WPARAM, wintypes.LPARAM]
kernel32.OpenProcess.restype = wintypes.HANDLE
kernel32.TerminateProcess.argtypes = [wintypes.HANDLE, wintypes.UINT]
kernel32.WaitForSingleObject.argtypes = [wintypes.HANDLE, wintypes.DWORD]
kernel32.GetExitCodeProcess.argtypes = [wintypes.HANDLE, ctypes.POINTER(wintypes.DWORD)]
shell32.ShellExecuteW.restype = ctypes.c_void_p
shell32.ShellExecuteW.argtypes = [wintypes.HWND] + [wintypes.LPCWSTR] * 4 + [ctypes.c_int]

WM_CLOSE, ERROR_INVALID_HANDLE = 0x10, 6
BAD_ARGS = "on --ip 127.0.0.1:9"  # nothing listens here, so the app must fail


class MockLight(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def do_GET(self):
        body = b'{"numberOfLights":1,"lights":[{"on":1,"brightness":40,"temperature":200}]}'
        self.send_response(200)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)


server = HTTPServer(("127.0.0.1", 0), MockLight)
threading.Thread(target=server.serve_forever, daemon=True).start()
STATUS_ARGS = f"status --ip 127.0.0.1:{server.server_port}"


def check(name, launch, expected_code):
    launch()
    window = None
    deadline = time.time() + 20
    while not window and time.time() < deadline:
        window = user32.FindWindowW("#32770", "Key Light Switch")
        time.sleep(0.1)
    assert window, f"{name}: no pop-up appeared"

    pid = wintypes.DWORD()
    user32.GetWindowThreadProcessId(window, ctypes.byref(pid))
    process = kernel32.OpenProcess(0x100000 | 0x1000 | 0x1, False, pid.value)

    # Joining the app's console only fails this way if it doesn't have one
    kernel32.FreeConsole()
    attached = kernel32.AttachConsole(pid.value)
    error = ctypes.get_last_error()
    if attached:
        kernel32.FreeConsole()

    user32.PostMessageW(window, WM_CLOSE, 0, 0)
    exited = kernel32.WaitForSingleObject(process, 10000) == 0
    code = wintypes.DWORD()
    kernel32.GetExitCodeProcess(process, ctypes.byref(code))
    if not exited:
        kernel32.TerminateProcess(process, 99)  # don't leave it for the next check to find

    assert not attached and error == ERROR_INVALID_HANDLE, f"{name}: a console window opened (error {error})"
    assert exited, f"{name}: no console window, but it did not exit"
    assert code.value == expected_code, f"{name}: exit code {code.value}"
    print("ok  ", name, flush=True)


def open_with_shell(target, args=None):
    result = shell32.ShellExecuteW(None, "open", target, args, None, 1)
    assert (result or 0) > 32, f"could not open {target}: {result}"


original_name = subprocess.run(["powershell", "-NoProfile", "-Command", f"(Get-Item '{app}').VersionInfo.OriginalFilename"],
                               capture_output=True, text=True, check=True).stdout.strip()
assert original_name == "KeyLightSwitch.exe", f"original filename is {original_name}"
print("Windows", sys.getwindowsversion().build, flush=True)
lnk = str(Path(tempfile.mkdtemp()) / "light.lnk")
subprocess.run(["powershell", "-NoProfile", "-Command",
                f"$s=(New-Object -ComObject WScript.Shell).CreateShortcut('{lnk}');"
                f"$s.TargetPath='{app}';$s.Arguments='{BAD_ARGS}';$s.Save()"], check=True)

# Leave our own console first, as Explorer and Stream Deck don't have one to share
# and don't pass on any output handles. Python's own printing isn't affected.
kernel32.FreeConsole()
kernel32.SetStdHandle.argtypes = [wintypes.DWORD, wintypes.HANDLE]
for std_handle in (-10, -11, -12):
    kernel32.SetStdHandle(std_handle & 0xFFFFFFFF, None)

failures = 0
for name, (launch, expected_code) in {
    "run directly": (lambda: subprocess.Popen(f'"{app}" {BAD_ARGS}'), 1),
    "run by the Windows shell": (lambda: open_with_shell(app, BAD_ARGS), 1),
    "run from a shortcut": (lambda: open_with_shell(lnk), 1),
    "status by the Windows shell": (lambda: open_with_shell(app, STATUS_ARGS), 0),
}.items():
    try:
        check(name, launch, expected_code)
    except AssertionError as error:
        failures += 1
        print("FAIL", error, flush=True)
sys.exit(1 if failures else 0)
