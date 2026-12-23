import ctypes
import io
import re
import secrets
import shlex
import shutil
import subprocess
import tempfile
import threading
import time
import uuid
from collections import Counter
from ctypes import wintypes
from datetime import datetime
from pathlib import Path

from PIL import Image as PILImage
from PIL import ImageGrab
from mcp.server.fastmcp import FastMCP, Image
from mcp.server.transport_security import TransportSecuritySettings
from mcp.types import ToolAnnotations

# ---------------- CONFIG ----------------
UNITY_EXE = r"C:\Program Files\Unity 2022.3.62f3\Editor\Unity.exe"
PROJECT = Path(r"C:\Users\elpri\Downloads\BB_PC\unity\BB_PC")
FINAL_BUILD = PROJECT / "Builds" / "flan"
EXE_NAME = "BB_PC.exe"
BUILD_TIMEOUT = 60 * 30
PORT = 8000
PUBLIC_URL = __import__("os").environ.get("BBPC_PUBLIC_URL", "http://127.0.0.1")   # dominio fijo de ngrok (para las subidas)
READ_ROOTS = ("Assets", "Packages", "ProjectSettings", "_mcp_data")
WRITE_ROOTS = ("Assets",)
WIN_W, WIN_H = 1280, 720      # tamaño de ventana del juego en las pruebas
DEBUG_HTTP = False            # True = imprime cada petición MCP en la terminal
# ----------------------------------------

WORK = Path(tempfile.gettempdir()) / "bbpc_mcp"   # carpeta fija (Firewall: una sola regla)
BACKUPS = PROJECT / "_mcp_backups"
QUAR = PROJECT / "_mcp_quarantine"
DATA = PROJECT / "_mcp_data"
NOTES = DATA / "PORTING_NOTES.md"
LAST_LOG = DATA / "last_build.log"

TOKEN_FILE = Path(__file__).with_name("token.txt")
if TOKEN_FILE.exists():
    SECRET = TOKEN_FILE.read_text().strip()
else:
    SECRET = secrets.token_urlsafe(32)
    TOKEN_FILE.write_text(SECRET)

ERR_RE = re.compile(
    r"error CS\d+|exception|NullReference|\berror\b|failed|Build Finished, Result|"
    r"Scripts have compiler errors|Another Unity instance|\[BBPC\.Net\]",
    re.IGNORECASE,
)
NAME_RE = re.compile(r"dummy|test|old|backup|copy|temp|unused|deprecated|\(\d+\)", re.IGNORECASE)
YAML_EXT = {".unity", ".prefab", ".asset", ".mat", ".controller", ".anim",
            ".overrideController", ".playable", ".asmdef", ".asmref"}
GUID_RE = re.compile(r"guid:\s*([0-9a-f]{32})", re.IGNORECASE)

# Anotaciones: lectura vs. escritura reversible (con respaldo/cuarentena/git)
RO = ToolAnnotations(readOnlyHint=True)
RW = ToolAnnotations(readOnlyHint=False, destructiveHint=False)

user32 = ctypes.windll.user32
try:
    user32.SetProcessDPIAware()
except Exception:
    pass

mcp = FastMCP(
    "unity-bb-pc",
    host="127.0.0.1",
    port=PORT,
    streamable_http_path=f"/{SECRET}/mcp",
    stateless_http=True,
    json_response=True,
    transport_security=TransportSecuritySettings(enable_dns_rebinding_protection=False),
)

BUILD_LOCK = threading.Lock()
JOBS: dict = {}


# ---------------- utilidades ----------------
def safe(rel: str, roots=WRITE_ROOTS) -> Path:
    p = (PROJECT / rel).resolve()
    for r in roots:
        base = (PROJECT / r).resolve()
        if p == base or base in p.parents:
            return p
    raise ValueError(f"Ruta fuera de {roots}: {rel}")


def rel_of(p: Path) -> str:
    return p.relative_to(PROJECT).as_posix()


def read_text(p: Path) -> str:
    return p.read_text(encoding="utf-8-sig", errors="ignore")


def filter_log(path: Path, limit: int = 35) -> list[str]:
    if not path.exists():
        return [f"(no existe {path.name})"]
    seen, out = set(), []
    for line in read_text(path).splitlines():
        line = line.strip()
        if line and ERR_RE.search(line) and line not in seen:
            seen.add(line)
            out.append(line[:300])
    return out[-limit:]


def tail_log(path: Path, n: int = 8) -> list[str]:
    if not path.exists():
        return [f"(no existe {path.name})"]
    return [l.strip()[:200] for l in read_text(path).splitlines() if l.strip()][-n:]


def player_log_report(path: Path) -> list[str]:
    out = []
    if path.exists():
        seen = set()
        for line in read_text(path).splitlines():
            line = line.strip()
            if re.search(r"\[BBPC\.(Online|Shop)\]", line) and line not in seen:
                seen.add(line)
                out.append(line[:500])      # el resumen [BBPC.Online] es largo a propósito
        out = out[-12:]
    errs = filter_log(path, 20)
    if errs:
        return out + errs
    if out:
        return out
    noise = ("UnityEngine.", "(Filename:", "BBPC.UnityRuntime.", "System.")
    tail = [l for l in tail_log(path, 40) if not l.startswith(noise)][-8:]
    return ["(sin errores ni líneas [BBPC.*]; últimas líneas:)"] + tail


def save_last_log(editor_log: Path, player_log: Path):
    try:
        DATA.mkdir(parents=True, exist_ok=True)
        parts = []
        for name, f in (("Editor.log", editor_log), ("Player.log", player_log)):
            if f.exists():
                parts.append(f"=== {name} ===\n" + read_text(f))
        LAST_LOG.write_text("\n".join(parts), encoding="utf-8")
    except Exception:
        pass


def run_build(out_dir: Path, is_temp: bool, log: Path) -> int:
    cmd = [
        UNITY_EXE, "-batchmode",
        "-projectPath", str(PROJECT),
        "-executeMethod", "AutoBuilderAndTester.Build",
        "-buildOutput", str(out_dir),
        "-isTemp", "true" if is_temp else "false",
        "-logFile", str(log),
    ]
    return subprocess.run(cmd, timeout=BUILD_TIMEOUT).returncode


# ---------------- ventana, captura y entradas (Windows) ----------------
KEYEVENTF_EXTENDEDKEY, KEYEVENTF_KEYUP, KEYEVENTF_UNICODE, KEYEVENTF_SCANCODE = 0x1, 0x2, 0x4, 0x8


class KEYBDINPUT(ctypes.Structure):
    _fields_ = [("wVk", wintypes.WORD), ("wScan", wintypes.WORD),
                ("dwFlags", wintypes.DWORD), ("time", wintypes.DWORD),
                ("dwExtraInfo", ctypes.c_size_t)]


class MOUSEINPUT(ctypes.Structure):
    _fields_ = [("dx", wintypes.LONG), ("dy", wintypes.LONG), ("mouseData", wintypes.DWORD),
                ("dwFlags", wintypes.DWORD), ("time", wintypes.DWORD),
                ("dwExtraInfo", ctypes.c_size_t)]


class _INPUTUNION(ctypes.Union):
    _fields_ = [("ki", KEYBDINPUT), ("mi", MOUSEINPUT)]


class INPUT(ctypes.Structure):
    _fields_ = [("type", wintypes.DWORD), ("u", _INPUTUNION)]


VK = {"enter": 0x0D, "return": 0x0D, "esc": 0x1B, "escape": 0x1B, "space": 0x20, "tab": 0x09,
      "backspace": 0x08, "delete": 0x2E, "up": 0x26, "down": 0x28, "left": 0x25, "right": 0x27,
      "home": 0x24, "end": 0x23, "pageup": 0x21, "pagedown": 0x22,
      "shift": 0x10, "ctrl": 0x11, "alt": 0x12}
for _i in range(1, 13):
    VK[f"f{_i}"] = 0x6F + _i
for _c in "abcdefghijklmnopqrstuvwxyz":
    VK[_c] = ord(_c.upper())
for _d in "0123456789":
    VK[_d] = ord(_d)
EXTENDED = {0x26, 0x28, 0x25, 0x27, 0x2E, 0x24, 0x23, 0x21, 0x22}


def _send(ki: KEYBDINPUT):
    inp = INPUT(type=1, u=_INPUTUNION(ki=ki))
    user32.SendInput(1, ctypes.byref(inp), ctypes.sizeof(INPUT))


def key_event(vk: int, down: bool):
    scan = user32.MapVirtualKeyW(vk, 0)
    flags = KEYEVENTF_SCANCODE | (0 if down else KEYEVENTF_KEYUP)
    if vk in EXTENDED:
        flags |= KEYEVENTF_EXTENDEDKEY
    _send(KEYBDINPUT(0, scan, flags, 0, 0))


def press(combo: str, hold_ms: int = 80):
    names = [k.strip().lower() for k in combo.split("+")]
    codes = []
    for n in names:
        if n not in VK:
            raise ValueError(f"tecla desconocida: {n}")
        codes.append(VK[n])
    for c in codes:
        key_event(c, True)
    time.sleep(max(hold_ms, 20) / 1000)
    for c in reversed(codes):
        key_event(c, False)
    time.sleep(0.08)


def type_text(s: str):
    for ch in s:
        for up in (False, True):
            flags = KEYEVENTF_UNICODE | (KEYEVENTF_KEYUP if up else 0)
            _send(KEYBDINPUT(0, ord(ch), flags, 0, 0))
        time.sleep(0.03)


def find_window(pid: int):
    found = []

    @ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)
    def cb(hwnd, _):
        p = wintypes.DWORD()
        user32.GetWindowThreadProcessId(hwnd, ctypes.byref(p))
        if p.value == pid and user32.IsWindowVisible(hwnd):
            r = wintypes.RECT()
            user32.GetClientRect(hwnd, ctypes.byref(r))
            if r.right * r.bottom > 0:
                found.append((r.right * r.bottom, hwnd))
        return True

    user32.EnumWindows(cb, 0)
    return max(found)[1] if found else None


def focus(hwnd):
    user32.ShowWindow(hwnd, 9)
    user32.keybd_event(0x12, 0, 0, 0)       # truco ALT para poder tomar el foco
    user32.keybd_event(0x12, 0, 2, 0)
    user32.SetForegroundWindow(hwnd)
    time.sleep(0.5)


def client_rect(hwnd):
    pt = wintypes.POINT(0, 0)
    user32.ClientToScreen(hwnd, ctypes.byref(pt))
    rc = wintypes.RECT()
    user32.GetClientRect(hwnd, ctypes.byref(rc))
    return pt.x, pt.y, rc.right, rc.bottom


def to_screen(hwnd, x: float, y: float):
    ox, oy, cw, ch = client_rect(hwnd)
    return int(ox + x * cw / WIN_W), int(oy + y * ch / WIN_H)


def mouse_move(hwnd, x: float, y: float):
    sx, sy = to_screen(hwnd, x, y)
    user32.SetCursorPos(sx, sy)
    time.sleep(0.1)


def mouse_click(hwnd, x: float, y: float, right: bool = False):
    mouse_move(hwnd, x, y)
    down, up = (0x0008, 0x0010) if right else (0x0002, 0x0004)
    user32.mouse_event(down, 0, 0, 0, 0)
    time.sleep(0.08)
    user32.mouse_event(up, 0, 0, 0, 0)
    time.sleep(0.15)


def mouse_drag(hwnd, x1, y1, x2, y2):
    mouse_move(hwnd, x1, y1)
    user32.mouse_event(0x0002, 0, 0, 0, 0)
    for i in range(1, 11):
        mouse_move(hwnd, x1 + (x2 - x1) * i / 10, y1 + (y2 - y1) * i / 10)
    user32.mouse_event(0x0004, 0, 0, 0, 0)
    time.sleep(0.15)


def _shot_resize(img):
    """BBPC_SHOT_ASPECT=1: conserva la proporcion real (vertical) con alto 960; si no, 854x480 como siempre."""
    if os.environ.get("BBPC_SHOT_ASPECT") == "1":
        w, h = img.size
        return img.resize((max(1, round(w * 960 / h)), 960)) if h else img
    return img.resize((854, 480))



def grab_client(hwnd) -> bytes:
    ox, oy, cw, ch = client_rect(hwnd)
    img = ImageGrab.grab(bbox=(ox, oy, ox + cw, oy + ch), all_screens=True)
    img = _shot_resize(img.convert("RGB"))
    buf = io.BytesIO()
    img.save(buf, format="JPEG", quality=80)
    return buf.getvalue()


def launch_game(exe: Path, player_log: Path, extra="", extra_list=None):
    return subprocess.Popen([
        str(exe), "-screen-fullscreen", "0",
        "-screen-width", str(WIN_W), "-screen-height", str(WIN_H),
        "-logFile", str(player_log),
    ] + (extra_list or []) + shlex.split(extra, posix=False))


def stop(proc):
    if proc and proc.poll() is None:
        try:
            hwnd = find_window(proc.pid)
            if hwnd:
                user32.PostMessageW(hwnd, 0x0010, 0, 0)   # WM_CLOSE: cierre normal
                try:
                    proc.wait(timeout=6)
                    return
                except subprocess.TimeoutExpired:
                    pass
        except Exception:
            pass
        proc.terminate()
        try:
            proc.wait(timeout=10)
        except subprocess.TimeoutExpired:
            proc.kill()


# ---------------- build / prueba ----------------
def do_build(is_temp: bool):
    """Devuelve (texto, [jpg])."""
    shutil.rmtree(WORK, ignore_errors=True)
    WORK.mkdir(parents=True, exist_ok=True)
    proc = None
    editor_log = WORK / "Editor.log"
    player_log = WORK / "Player.log"
    try:
        if not is_temp:
            FINAL_BUILD.mkdir(parents=True, exist_ok=True)
            code = run_build(FINAL_BUILD, False, editor_log)
            if code == 0:
                return "build lista y sin errores, siguiente paso. . .", []
            return "Build FALLÓ (exit %d):\n%s" % (code, "\n".join(filter_log(editor_log))), []

        build_dir = WORK / "build"
        code = run_build(build_dir, True, editor_log)
        report = [f"Build exit code: {code}"]
        if code != 0:
            report += filter_log(editor_log)
            return "\n".join(report), []

        # Captura por el driver (dentro del juego): no depende de qué ventana esté encima.
        shots = run_driver(build_dir / EXE_NAME, player_log, "wait 6; shot inicio", "", report)

        report.append("--- Editor.log ---")
        report += filter_log(editor_log, 15)
        report.append("--- Player.log ---")
        report += player_log_report(player_log)
        return "\n".join(report), shots
    finally:
        stop(proc)
        save_last_log(editor_log, player_log)
        shutil.rmtree(WORK, ignore_errors=True)


def parse_steps(text: str):
    steps = []
    for raw in re.split(r"[;\n]", text):
        raw = raw.split("#")[0].strip()
        if not raw:
            continue
        cmd, _, rest = raw.partition(" ")
        steps.append((cmd.lower(), rest.split(), rest))
    return steps


def clip_sheet(folder: Path, label: str, report: list):
    """Hoja de contacto (JPEG) con los cuadros de un 'clip' del driver + GIF en _mcp_data/clips/."""
    frames = sorted(folder.glob("f*.png")) if folder.is_dir() else []
    if not frames:
        report.append(f"clip '{label}': no se generaron cuadros")
        return None
    imgs = [PILImage.open(f).convert("RGB") for f in frames]
    cropped = imgs[0].size != (WIN_W, WIN_H)
    box = (240, 240) if cropped else (320, 180)
    cells = []
    for im in imgs:
        im = im.copy()
        im.thumbnail(box)
        cells.append(im)
    cols = min(6 if cropped else 4, len(cells))
    rows = (len(cells) + cols - 1) // cols
    sheet = PILImage.new("RGB", (cols * box[0], rows * box[1]), (24, 24, 24))
    for i, im in enumerate(cells):
        sheet.paste(im, ((i % cols) * box[0], (i // cols) * box[1]))
    try:
        gif_dir = DATA / "clips"
        gif_dir.mkdir(parents=True, exist_ok=True)
        gif = gif_dir / f"{label}.gif"
        small = [im.copy() for im in imgs]
        for im in small:
            im.thumbnail((480, 480))
        small[0].save(gif, save_all=True, append_images=small[1:], duration=200, loop=0)
        report.append(f"clip '{label}': {len(imgs)} cuadros ({'recortado' if cropped else 'pantalla completa'}); GIF: {rel_of(gif)}")
    except Exception as e:
        report.append(f"clip '{label}': {len(imgs)} cuadros (GIF falló: {e})")
    buf = io.BytesIO()
    sheet.save(buf, format="JPEG", quality=78)
    return buf.getvalue()


def run_driver(exe: Path, player_log: Path, steps_text: str, game_args: str, report: list, max_seconds: int = 0):
    """Corre el guion DENTRO del juego (RecoveredTestDriver, flag -bbpc-driver <carpeta>).
    Los clics/scroll/drag van directo al EventSystem y las capturas salen del back buffer del juego:
    no dependen del foco, de otras ventanas ni del ratón/teclado reales. Devuelve [jpg]."""
    drv = WORK / "drv"
    shutil.rmtree(drv, ignore_errors=True)
    drv.mkdir(parents=True, exist_ok=True)
    steps = parse_steps(steps_text)[:60]
    (drv / "script.txt").write_text("\n".join(f"{c} {r}".strip() for c, _, r in steps), encoding="utf-8")
    total_wait = 0.0
    for c, a, _ in steps:
        if c == "wait" and a:
            try:
                total_wait += min(float(a[0]), 60)
            except ValueError:
                pass
    for c, a, _ in steps:
        if c == "clip" and len(a) > 2:
            try:
                total_wait += min(float(a[2]), 20) + 3
            except ValueError:
                pass
    for c, a, _ in steps:
        kv = {t.split("=", 1)[0].lower(): t.split("=", 1)[1] for t in a if "=" in t}

        def num(key, default):
            try:
                return float(kv.get(key, default))
            except ValueError:
                return float(default)
        if c == "audit":
            try:
                count = int(float(a[1])) if len(a) > 1 and "=" not in a[1] else 1
            except ValueError:
                count = 1
            total_wait += count * (num("pause", 4) + num("timeout", 120))
        elif c in ("play", "waitstate"):
            total_wait += num("timeout", 60) + 10
    # es solo un tope: el guion termina antes en cuanto el driver escribe DONE
    timeout = max_seconds if max_seconds > 0 else min(total_wait + 90 + 4 * len(steps), 3600)
    proc = launch_game(exe, player_log, game_args, ["-bbpc-driver", str(drv)])
    status = drv / "status.txt"
    t0 = time.time()
    try:
        while True:
            if proc.poll() is not None:
                report.append(f"El juego se cerró (exit {proc.returncode}) antes de terminar el guion")
                break
            txt = status.read_text(encoding="utf-8", errors="replace").strip() if status.exists() else ""
            if txt.startswith("DONE") or txt.startswith("ERROR"):
                report.append(f"driver: {txt}")
                break
            if not txt and time.time() - t0 > 90:
                report.append("El driver no arrancó: este build no trae RecoveredTestDriver "
                              "(aplica bbpc-driver-online.patch y usa rebuild=True, o usa legacy_input=True)")
                break
            if time.time() - t0 > timeout:
                report.append(f"Tiempo máximo del guion ({int(timeout)} s) alcanzado")
                break
            time.sleep(0.5)
    finally:
        stop(proc)
    shots = []
    for n, (c, a, r) in enumerate(steps, 1):
        if c == "clip":
            label = re.sub(r"[^A-Za-z0-9_-]", "_", a[0] if a else f"clip{n}")
            if len(shots) >= 8:
                report.append("máximo de 8 imágenes, se omitió un clip")
                continue
            sheet = clip_sheet(drv / label, label, report)
            if sheet:
                shots.append(sheet)
            continue
        if c != "shot":
            continue
        label = a[0] if a else f"shot{n}"
        png = drv / (re.sub(r"[^A-Za-z0-9_-]", "_", label) + ".png")
        if len(shots) >= 8:
            report.append("máximo de 8 capturas, se omitió una")
            continue
        if png.exists():
            img = _shot_resize(PILImage.open(png).convert("RGB"))
            buf = io.BytesIO()
            img.save(buf, format="JPEG", quality=80)
            shots.append(buf.getvalue())
            report.append(f"captura {len(shots)}: {label}")
        else:
            report.append(f"captura '{label}' no generada")
    log = drv / "driver.log"
    if log.exists():
        lines = [l[13:] if len(l) > 13 else l for l in log.read_text(encoding="utf-8", errors="replace").splitlines()]
        report.append("--- driver.log (dónde cayó cada clic) ---")
        report += lines[-40:]
    return shots


def do_run(steps_text: str, rebuild: bool, game_args: str = "", legacy_input: bool = False, max_seconds: int = 0):
    """Compila (opcional), ejecuta el juego y corre el guion. Devuelve (texto, [jpg])."""
    WORK.mkdir(parents=True, exist_ok=True)
    build_dir = WORK / "build"
    exe = build_dir / EXE_NAME
    editor_log = WORK / "Editor.log"
    player_log = WORK / "Player.log"
    report, shots, proc = [], [], None
    try:
        if rebuild or not exe.exists():
            shutil.rmtree(build_dir, ignore_errors=True)
            code = run_build(build_dir, True, editor_log)
            report.append(f"Build exit code: {code}")
            if code != 0:
                return "\n".join(report + filter_log(editor_log)), []
        else:
            report.append("Build anterior reutilizado (sin recompilar)")

        if not legacy_input:
            shots = run_driver(exe, player_log, steps_text, game_args, report, max_seconds)
            report.append("--- Player.log ---")
            report += player_log_report(player_log)
            return "\n".join(report), shots

        proc = launch_game(exe, player_log, game_args)
        hwnd = None
        for _ in range(40):                      # espera hasta 20 s a que salga la ventana
            hwnd = find_window(proc.pid)
            if hwnd or proc.poll() is not None:
                break
            time.sleep(0.5)
        if not hwnd:
            report.append("No apareció la ventana del juego (¿Firewall o crash?)")
            return "\n".join(report + player_log_report(player_log)), []
        time.sleep(3)
        focus(hwnd)

        t0 = time.time()
        for n, (cmd, args, rest) in enumerate(parse_steps(steps_text)[:60], 1):
            if proc.poll() is not None:
                report.append(f"El juego se cerró (exit {proc.returncode}) antes del paso {n}: {cmd}")
                break
            if time.time() - t0 > 240:
                report.append("Tiempo máximo del guion (240 s) alcanzado")
                break
            try:
                if cmd == "wait":
                    time.sleep(min(float(args[0]), 30))
                elif cmd == "key":
                    press(args[0], int(args[1]) if len(args) > 1 else 80)
                elif cmd == "type":
                    type_text(rest)
                elif cmd == "click":
                    mouse_click(hwnd, float(args[0]), float(args[1]), right="right" in args[2:])
                elif cmd == "move":
                    mouse_move(hwnd, float(args[0]), float(args[1]))
                elif cmd == "drag":
                    mouse_drag(hwnd, *[float(a) for a in args[:4]])
                elif cmd == "scroll":
                    user32.mouse_event(0x0800, 0, 0, int(float(args[0]) * 120) & 0xFFFFFFFF, 0)
                    time.sleep(0.15)
                elif cmd == "shot":
                    if len(shots) < 8:
                        shots.append(grab_client(hwnd))
                        report.append(f"captura {len(shots)}: {rest or '(sin etiqueta)'}")
                    else:
                        report.append("máximo de 8 capturas, se omitió una")
                else:
                    report.append(f"paso {n}: comando desconocido '{cmd}'")
            except Exception as e:
                report.append(f"paso {n} '{cmd}' falló: {e!r}")

        if not shots and proc.poll() is None:
            shots.append(grab_client(hwnd))
            report.append("captura 1: final (automática)")
        report.append("--- Player.log ---")
        report += player_log_report(player_log)
        return "\n".join(report), shots
    finally:
        stop(proc)
        save_last_log(editor_log, player_log)


def pack(text, imgs):
    return [text] + [Image(data=j, format="jpeg") for j in imgs] if imgs else text


def spawn(fn, *args) -> str:
    job_id = uuid.uuid4().hex[:8]
    JOBS[job_id] = {"status": "running", "t0": time.time()}

    def work():
        with BUILD_LOCK:
            try:
                text, imgs = fn(*args)
                JOBS[job_id].update(status="done", text=text, imgs=imgs)
            except Exception as e:
                JOBS[job_id].update(status="error", text=f"Error: {e!r}", imgs=[])

    threading.Thread(target=work, daemon=True).start()
    return job_id


# ---------------- herramientas: builds y pruebas ----------------
@mcp.tool(annotations=RW)
def unity_build_and_test(is_temp: bool = True):
    """Build síncrono. is_temp=True: build temporal, ejecuta 6 s, captura, logs y borra todo.
    is_temp=False: build final en Builds/flan. Para algo largo usa start_build."""
    with BUILD_LOCK:
        text, imgs = do_build(is_temp)
    return pack(text, imgs)


@mcp.tool(annotations=RW)
def unity_run_test(steps: str, rebuild: bool = True, game_args: str = "", legacy_input: bool = False, max_seconds: int = 0):
    """Ejecuta el juego en una ventana de 1280x720 y corre un guion de entradas; devuelve capturas y logs.
    Pasos separados por ';' o salto de línea: wait S | key NOMBRE [ms] (ej. key enter, key ctrl+s, key space 500)
    | type TEXTO | click X Y [right] | move X Y | drag X1 Y1 X2 Y2 | scroll N | shot ETIQUETA.
    Coordenadas en píxeles de 1280x720 (las capturas salen a 854x480: multiplica por 1.5).
    rebuild=False reutiliza el último build. Máx. 8 capturas.
    game_args: argumentos extra para el exe (ej. "-bbpc-online").
    Por defecto el guion corre DENTRO del juego (driver): clics/scroll/drag van al EventSystem y las capturas
    salen del juego, sin depender del foco ni de otras ventanas. key/type se ignoran en ese modo.
    Comandos extra: `inspect REGEX [max]` lista objetos activos (path, rect, animación, sprite, texto) en driver.log;
    `clip ETIQUETA SEG FPS [target=REGEX] [pad=PX] [max=N]` guarda cuadros (con target= recorta al objeto y lo sigue;
    sin espacios en REGEX, usa "."), devuelve una hoja de contacto y deja un GIF en _mcp_data/clips/.
    max_seconds: tope de duración del guion (0 = automático: suma los wait, y los audit/play/waitstate según su
    timeout=). Los comandos largos (audit de varias canciones) deben usar start_test + build_status, no esta llamada.
    legacy_input=True usa el modo viejo (ratón/teclado reales + captura de pantalla; exige el juego al frente).
    Ej: 'wait 4; shot inicio; key enter; wait 2; shot menu; click 640 400; wait 1; shot final'"""
    with BUILD_LOCK:
        text, imgs = do_run(steps, rebuild, game_args, legacy_input, max_seconds)
    return pack(text, imgs)


@mcp.tool(annotations=RW)
def start_build(is_temp: bool = True) -> str:
    """Inicia un build en segundo plano y devuelve un job_id. Consulta con build_status."""
    return f"job_id={spawn(do_build, is_temp)} (consulta con build_status)"


@mcp.tool(annotations=RW)
def start_test(steps: str, rebuild: bool = True, game_args: str = "", legacy_input: bool = False, max_seconds: int = 0) -> str:
    """Igual que unity_run_test pero en segundo plano; devuelve un job_id. Consulta con build_status."""
    return f"job_id={spawn(do_run, steps, rebuild, game_args, legacy_input, max_seconds)} (consulta con build_status)"


@mcp.tool(annotations=RO)
def build_status(job_id: str):
    """Estado/resultado de un trabajo iniciado con start_build o start_test."""
    job = JOBS.get(job_id)
    if not job:
        return "job_id desconocido"
    if job["status"] == "running":
        return f"running ({int(time.time() - job['t0'])}s)"
    return pack(job["text"], job.get("imgs", []))


@mcp.tool(annotations=RO)
def read_last_log(contains: str = "error", max_lines: int = 60) -> str:
    """Líneas del último build/prueba (Editor+Player) que contengan 'contains' (vacío = últimas líneas)."""
    if not LAST_LOG.exists():
        return "Aún no hay log de builds."
    lines = read_text(LAST_LOG).splitlines()
    if contains:
        lines = [l for l in lines if contains.lower() in l.lower()]
    return "\n".join(l[:300] for l in lines[-max_lines:]) or "(sin coincidencias)"


# ---------------- herramientas: archivos ----------------
@mcp.tool(annotations=RO)
def project_tree(subdir: str = "Assets", pattern: str = "", max_items: int = 200) -> str:
    """Lista archivos (sin .meta) bajo subdir; 'pattern' filtra por texto en la ruta."""
    base = safe(subdir, READ_ROOTS)
    items = []
    for p in sorted(base.rglob("*")):
        if not p.is_file() or p.suffix == ".meta":
            continue
        r = rel_of(p)
        if pattern and pattern.lower() not in r.lower():
            continue
        items.append(f"{r} ({p.stat().st_size}B)")
    extra = f"\n... y {len(items) - max_items} más" if len(items) > max_items else ""
    return "\n".join(items[:max_items]) + extra if items else "(vacío)"


@mcp.tool(annotations=RO)
def read_file(path: str, start_line: int = 1, end_line: int = 0,
              numbered: bool = False, max_chars: int = 40000) -> str:
    """Lee un archivo de texto (Assets/Packages/ProjectSettings/_mcp_data). Rango de líneas opcional (start_line/end_line)."""
    p = safe(path, READ_ROOTS)
    if not p.is_file():
        return f"No existe: {path}"
    lines = read_text(p).splitlines()
    end = end_line or len(lines)
    seg = lines[max(start_line, 1) - 1:end]
    if numbered:
        seg = [f"{i}| {l}" for i, l in enumerate(seg, start=max(start_line, 1))]
    out = "\n".join(seg)
    if len(out) > max_chars:
        out = out[:max_chars] + f"\n... [truncado, {len(lines)} líneas en total]"
    return out


@mcp.tool(annotations=RW)
def write_file(path: str, content: str) -> str:
    """Reemplaza (o crea) un archivo completo dentro de Assets/. Guarda respaldo del anterior."""
    p = safe(path, WRITE_ROOTS)
    if p.exists():
        stamp = datetime.now().strftime("%Y%m%d_%H%M%S")
        b = BACKUPS / stamp / rel_of(p)
        b.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(p, b)
    p.parent.mkdir(parents=True, exist_ok=True)
    p.write_text(content, encoding="utf-8")
    return f"OK: {rel_of(p)} escrito ({len(content)} chars)"


@mcp.tool(annotations=RW)
def edit_file(path: str, old: str, new: str) -> str:
    """Reemplaza un fragmento exacto (debe aparecer una sola vez) dentro de Assets/. Con respaldo."""
    p = safe(path, WRITE_ROOTS)
    if not p.is_file():
        return f"No existe: {path}"
    text = read_text(p)
    n = text.count(old)
    if n != 1:
        return f"Error: el fragmento aparece {n} veces (debe ser 1)."
    stamp = datetime.now().strftime("%Y%m%d_%H%M%S")
    b = BACKUPS / stamp / rel_of(p)
    b.parent.mkdir(parents=True, exist_ok=True)
    shutil.copy2(p, b)
    p.write_text(text.replace(old, new), encoding="utf-8")
    return f"OK: {rel_of(p)} editado"


# ---------------- herramientas: limpieza segura ----------------
@mcp.tool(annotations=RO)
def find_suspect_files(max_items: int = 80) -> str:
    """Candidatos a archivos .cs inútiles: sin referencias (GUID/nombre de clase) o con nombre sospechoso.
    Son SOLO candidatos (scripts de Editor o cargados por código pueden salir como falsos positivos):
    confirma con el usuario antes de poner en cuarentena."""
    assets = safe("Assets", READ_ROOTS)
    refs, cs_words = set(), {}
    for p in assets.rglob("*"):
        if not p.is_file():
            continue
        if p.suffix in YAML_EXT:
            refs.update(g.lower() for g in GUID_RE.findall(read_text(p)))
        elif p.suffix == ".cs":
            cs_words[p] = set(re.findall(r"\w+", read_text(p)))
    freq = Counter(w for ws in cs_words.values() for w in ws)
    out = []
    for p, words in cs_words.items():
        meta = p.parent / (p.name + ".meta")
        guid = None
        if meta.exists():
            m = GUID_RE.search(read_text(meta))
            guid = m.group(1).lower() if m else None
        used_elsewhere = freq[p.stem] - (1 if p.stem in words else 0) > 0
        tags = []
        if guid and guid not in refs and not used_elsewhere:
            tags.append("SIN_REFERENCIAS")
        if NAME_RE.search(p.stem):
            tags.append("NOMBRE_SOSPECHOSO")
        if tags:
            out.append(f"{rel_of(p)}  [{', '.join(tags)}]")
    extra = f"\n... y {len(out) - max_items} más" if len(out) > max_items else ""
    return "\n".join(out[:max_items]) + extra if out else "Sin candidatos."


@mcp.tool(annotations=RW)
def quarantine_file(path: str) -> str:
    """Mueve un archivo (y su .meta) de Assets/ a _mcp_quarantine/. No borra nada. Pide permiso al usuario antes."""
    p = safe(path, WRITE_ROOTS)
    if not p.is_file():
        return f"No existe: {path}"
    dest = QUAR / rel_of(p)
    dest.parent.mkdir(parents=True, exist_ok=True)
    shutil.move(str(p), str(dest))
    meta = p.parent / (p.name + ".meta")
    if meta.exists():
        shutil.move(str(meta), str(dest.parent / meta.name))
    return f"Movido a cuarentena: {rel_of(p)}"


@mcp.tool(annotations=RW)
def restore_file(path: str) -> str:
    """Restaura desde cuarentena un archivo con su ruta original (ej. Assets/Scripts/X.cs)."""
    src = QUAR / Path(path)
    dest = safe(path, WRITE_ROOTS)
    if not src.is_file():
        return "No está en cuarentena."
    dest.parent.mkdir(parents=True, exist_ok=True)
    shutil.move(str(src), str(dest))
    meta = src.parent / (src.name + ".meta")
    if meta.exists():
        shutil.move(str(meta), str(dest.parent / meta.name))
    return f"Restaurado: {path}"


@mcp.tool(annotations=RO)
def list_quarantine() -> str:
    """Lista los archivos en cuarentena."""
    if not QUAR.exists():
        return "(vacía)"
    items = [p.relative_to(QUAR).as_posix() for p in QUAR.rglob("*") if p.is_file() and p.suffix != ".meta"]
    return "\n".join(sorted(items)) or "(vacía)"


# ---------------- herramientas: git y notas ----------------
@mcp.tool(annotations=RW)
def git_snapshot(message: str = "mcp snapshot") -> str:
    """Hace 'git add -A' y commit local en el proyecto (si es un repo git). No hace push."""
    if not (PROJECT / ".git").exists():
        return "El proyecto no es un repo git."
    a = subprocess.run(["git", "add", "-A"], cwd=PROJECT, capture_output=True, text=True)
    c = subprocess.run(["git", "commit", "-m", message], cwd=PROJECT, capture_output=True, text=True)
    return ((a.stdout + a.stderr + c.stdout + c.stderr).strip() or "ok")[-1500:]


@mcp.tool(annotations=RO)
def read_notes() -> str:
    """Lee las notas de progreso del porteo. Llamar SIEMPRE al empezar o continuar un trabajo."""
    return read_text(NOTES) if NOTES.exists() else "(sin notas todavía)"


@mcp.tool(annotations=RW)
def append_notes(text: str, replace: bool = False) -> str:
    """Añade (o reemplaza con replace=True) notas de progreso: qué se hizo, qué falta, decisiones, problemas."""
    DATA.mkdir(parents=True, exist_ok=True)
    stamp = datetime.now().strftime("%Y-%m-%d %H:%M")
    if replace or not NOTES.exists():
        NOTES.write_text(f"[{stamp}]\n{text}\n", encoding="utf-8")
    else:
        with NOTES.open("a", encoding="utf-8") as f:
            f.write(f"\n[{stamp}]\n{text}\n")
    return "Notas guardadas."


# ---------------- descargas y assets binarios ----------------
# Para traer assets binarios (sprites, audio, bundles del CDN) directo a la PC sin pasar por el chat.
# Destinos permitidos: Assets/ y _mcp_data/ (Unity ignora _mcp_data; ahí van los bundles crudos).
# Si existe allowed_hosts.txt junto a este script, solo se descarga de esos hosts (uno por línea,
# ".dominio.com" vale para subdominios). Sin ese archivo se permite cualquier http/https público.
import base64
import hashlib
import os
import zipfile
from urllib.parse import urlparse

DL_ROOTS = ("Assets", "_mcp_data")
DL_DIR = "_mcp_data/downloads"
MAX_DL_MB = 300
HOSTS_FILE = Path(__file__).with_name("allowed_hosts.txt")
BLOCK_EXT = {".cs", ".dll", ".exe", ".bat", ".cmd", ".ps1", ".vbs", ".js", ".py", ".sh", ".msi", ".lnk"}


def _blocked(p: Path) -> bool:
    return p.suffix.lower() in BLOCK_EXT


def _backup(p: Path) -> None:
    if p.exists():
        b = BACKUPS / datetime.now().strftime("%Y%m%d_%H%M%S") / rel_of(p)
        b.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(p, b)


def _url_error(url: str):
    import ipaddress
    import socket
    u = urlparse(url)
    if u.scheme not in ("http", "https") or not u.hostname:
        return "solo se permiten URLs http o https"
    host = u.hostname.lower()
    if HOSTS_FILE.exists():
        allowed = [l.strip().lower() for l in HOSTS_FILE.read_text(encoding="utf-8").splitlines()
                   if l.strip() and not l.strip().startswith("#")]
        if not any(host == a or (a.startswith(".") and host.endswith(a)) for a in allowed):
            return f"el host '{host}' no está en allowed_hosts.txt"
    try:
        for info in socket.getaddrinfo(host, u.port or 443):
            ip = ipaddress.ip_address(info[4][0])
            if ip.is_private or ip.is_loopback or ip.is_link_local or ip.is_reserved or ip.is_multicast:
                return f"{host} resuelve a una IP privada/local ({ip})"
    except OSError as e:
        return f"no se pudo resolver {host}: {e}"
    return None


@mcp.tool(annotations=RW)
def fetch_url(url: str, dest: str, expect_hash: str = "", headers: str = "") -> str:
    """Descarga un archivo por http/https directo a la PC (útil para bundles/assets del CDN, que entrega URLs http).
    Con http no hay cifrado: usa expect_hash (el md5 que da stage/info) para asegurar que el archivo es el correcto.
    dest: ruta relativa al proyecto, solo dentro de Assets/ o _mcp_data/ (ej. '_mcp_data/downloads/x.bundle').
    expect_hash: md5 (32 hex) o sha256 (64 hex) opcional; si no coincide se descarta la descarga.
    headers: opcional, 'Nombre: valor' separados por ';'. Máx 300 MB. No descarga .cs/.dll/.exe/scripts."""
    import httpx
    try:
        p = safe(dest, DL_ROOTS)
    except ValueError as e:
        return f"Error: {e}"
    if _blocked(p):
        return f"Error: no se descargan archivos {p.suffix}"
    hdr = {}
    for part in headers.split(";"):
        if ":" in part:
            k, v = part.split(":", 1)
            hdr[k.strip()] = v.strip()
    cur = url
    p.parent.mkdir(parents=True, exist_ok=True)
    tmp = p.with_name(p.name + ".part")
    md5, sha = hashlib.md5(), hashlib.sha256()
    total = 0
    try:
        with httpx.Client(follow_redirects=False, timeout=60) as cli:
            for _ in range(6):                      # redirecciones: se revalida cada salto
                err = _url_error(cur)
                if err:
                    return f"Error: {err}"
                with cli.stream("GET", cur, headers=hdr) as r:
                    if r.status_code in (301, 302, 303, 307, 308):
                        cur = str(httpx.URL(cur).join(r.headers.get("location", "")))
                        continue
                    if r.status_code != 200:
                        return f"Error: HTTP {r.status_code} en {urlparse(cur).hostname}"
                    with tmp.open("wb") as f:
                        for chunk in r.iter_bytes(1 << 16):
                            total += len(chunk)
                            if total > MAX_DL_MB * 1024 * 1024:
                                raise ValueError(f"supera {MAX_DL_MB} MB")
                            md5.update(chunk)
                            sha.update(chunk)
                            f.write(chunk)
                break
            else:
                return "Error: demasiadas redirecciones"
    except Exception as e:
        tmp.unlink(missing_ok=True)
        return f"Error descargando: {type(e).__name__}: {e}"
    want = expect_hash.strip().lower()
    if want and want not in (md5.hexdigest(), sha.hexdigest()):
        tmp.unlink(missing_ok=True)
        return f"Error: hash distinto (md5={md5.hexdigest()} sha256={sha.hexdigest()}); descarga descartada"
    _backup(p)
    os.replace(tmp, p)
    return f"OK: {rel_of(p)} ({total} bytes) md5={md5.hexdigest()} sha256={sha.hexdigest()}"


def _extract_zip(src: Path, out: Path, overwrite: bool, include: str, max_mb: int):
    """Núcleo de extracción (zip-slip, tipos bloqueados, tope). include: patrones glob separados por | o coma."""
    import fnmatch
    pats = [x.strip() for x in re.split(r"[|,]", include) if x.strip()]
    done, skipped, total = [], [], 0
    with zipfile.ZipFile(src) as z:
        for info in z.infolist():
            if info.is_dir():
                continue
            if pats and not any(fnmatch.fnmatch(info.filename, pt) for pt in pats):
                continue
            target = (out / info.filename).resolve()
            if out.resolve() not in target.parents:
                skipped.append(f"{info.filename} (ruta insegura)")
                continue
            if _blocked(target):
                skipped.append(f"{info.filename} (tipo bloqueado)")
                continue
            total += info.file_size
            if total > max_mb * 1024 * 1024:
                skipped.append(f"{info.filename} (se superó el tope de {max_mb} MB; el resto no se extrajo)")
                break
            if target.exists() and not overwrite:
                skipped.append(f"{info.filename} (ya existe)")
                continue
            _backup(target)
            target.parent.mkdir(parents=True, exist_ok=True)
            with z.open(info) as sfile, target.open("wb") as dfile:
                shutil.copyfileobj(sfile, dfile)
            done.append(rel_of(target))
    return done, skipped


@mcp.tool(annotations=RW)
def list_zip(zip_path: str, pattern: str = "*", max_items: int = 100) -> str:
    """Lista el contenido de un .zip/.apk/.xapk/.apks (que esté en Assets/ o _mcp_data/) sin extraerlo.
    pattern: glob(s) separados por | (ej. 'assets/bin/Data/*'). Muestra tamaño descomprimido."""
    import fnmatch
    try:
        src = safe(zip_path, DL_ROOTS)
    except ValueError as e:
        return f"Error: {e}"
    if not src.is_file():
        return f"No existe: {zip_path}"
    pats = [x.strip() for x in re.split(r"[|,]", pattern) if x.strip()] or ["*"]
    rows, total = [], 0
    with zipfile.ZipFile(src) as z:
        for info in z.infolist():
            if info.is_dir() or not any(fnmatch.fnmatch(info.filename, pt) for pt in pats):
                continue
            total += info.file_size
            rows.append((info.filename, info.file_size))
    rows.sort(key=lambda r: -r[1])
    lines = [f"{len(rows)} archivos coinciden, {total / 1048576:.1f} MB descomprimidos (los más grandes primero):"]
    lines += [f"{n}  {sz} B" for n, sz in rows[:max(1, min(int(max_items), 300))]]
    return "\n".join(lines)


@mcp.tool(annotations=RW)
def extract_zip(zip_path: str, dest_dir: str, overwrite: bool = False, include: str = "", max_mb: int = 500) -> str:
    """Extrae un .zip/.apk/.xapk (que ya esté en Assets/ o _mcp_data/) dentro de Assets/ o _mcp_data/.
    include: solo extrae lo que coincida con estos glob (separados por |), ej. 'assets/bin/Data/data.unity3d|assets/bin/Data/resources.assets'.
    Úsalo para sacar poco de un APK grande. max_mb: tope de lo descomprimido (por defecto 500).
    No pisa archivos existentes salvo overwrite=True (con respaldo). Omite .cs/.dll/.exe/scripts."""
    try:
        src = safe(zip_path, DL_ROOTS)
        out = safe(dest_dir, DL_ROOTS)
    except ValueError as e:
        return f"Error: {e}"
    if not src.is_file():
        return f"No existe: {zip_path}"
    try:
        done, skipped = _extract_zip(src, out, overwrite, include, max(1, min(int(max_mb), 4000)))
    except zipfile.BadZipFile:
        return "Error: no es un zip válido (¿subida incompleta?)"
    lines = [f"OK: {len(done)} archivos extraídos, {len(skipped)} omitidos"]
    lines += done[:40]
    if len(done) > 40:
        lines.append(f"... y {len(done) - 40} más")
    lines += [f"omitido: {x}" for x in skipped[:20]]
    return "\n".join(lines)


@mcp.tool(annotations=RW)
def copy_file(src: str, dst: str, overwrite: bool = False) -> str:
    """Copia un archivo dentro de Assets/ o _mcp_data/ (ej. de _mcp_data/downloads a Assets/...). Con respaldo si pisa."""
    try:
        a = safe(src, DL_ROOTS)
        b = safe(dst, DL_ROOTS)
    except ValueError as e:
        return f"Error: {e}"
    if not a.is_file():
        return f"No existe: {src}"
    if _blocked(b):
        return f"Error: no se copian archivos {b.suffix}"
    if b.exists() and not overwrite:
        return f"Ya existe {dst} (usa overwrite=True)"
    _backup(b)
    b.parent.mkdir(parents=True, exist_ok=True)
    shutil.copy2(a, b)
    return f"OK: {rel_of(b)} ({b.stat().st_size} bytes)"


@mcp.tool(annotations=RO)
def file_info(path: str) -> str:
    """Tamaño, sha256 y (si es imagen) dimensiones de un archivo en Assets/ o _mcp_data/. Para comprobar que una subida llegó completa."""
    try:
        p = safe(path, DL_ROOTS)
    except ValueError as e:
        return f"Error: {e}"
    if not p.is_file():
        return f"No existe: {path}"
    h = hashlib.sha256()
    with p.open("rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    extra = ""
    try:
        with PILImage.open(p) as im:
            extra = f" imagen={im.size[0]}x{im.size[1]} modo={im.mode}"
    except Exception:
        pass
    return f"{rel_of(p)} {p.stat().st_size} bytes sha256={h.hexdigest()}{extra}"


@mcp.tool(annotations=RO)
def view_image(path: str, max_px: int = 512):
    """Muestra una imagen (PNG/JPG...) de Assets/ o _mcp_data/ para comprobar que quedó bien. Se reduce a max_px."""
    try:
        p = safe(path, DL_ROOTS)
        im = PILImage.open(p).convert("RGBA")
    except Exception as e:
        return f"Error: {e}"
    im.thumbnail((max(64, min(int(max_px), 1024)),) * 2)
    bg = PILImage.new("RGB", im.size, (128, 128, 128))
    bg.paste(im, mask=im.split()[3])
    buf = io.BytesIO()
    bg.save(buf, format="JPEG", quality=85)
    return pack(f"{rel_of(p)} {im.size[0]}x{im.size[1]} (reducida; fondo gris = transparencia)", [buf.getvalue()])


@mcp.tool(annotations=RW)
def write_binary_b64(path: str, b64: str, append: bool = False) -> str:
    """Escribe un archivo binario pequeño desde base64 (PNG, wav...). Máx 3 MB por llamada; para archivos
    mayores usa append=True en trozos. Solo dentro de Assets/ o _mcp_data/. Cuesta muchos tokens: para
    archivos grandes o del CDN usa fetch_url."""
    try:
        p = safe(path, DL_ROOTS)
        data = base64.b64decode(b64, validate=False)
    except Exception as e:
        return f"Error: {e}"
    if _blocked(p):
        return f"Error: no se escriben archivos {p.suffix}"
    if len(data) > 3 * 1024 * 1024:
        return "Error: más de 3 MB en una llamada; divide en trozos con append=True"
    if p.exists() and p.stat().st_size + len(data) > MAX_DL_MB * 1024 * 1024:
        return "Error: el archivo superaría el máximo"
    p.parent.mkdir(parents=True, exist_ok=True)
    if not append:
        _backup(p)
    with p.open("ab" if append else "wb") as f:
        f.write(data)
    return f"OK: {rel_of(p)} ({p.stat().st_size} bytes)"


@mcp.tool(annotations=RW)
def unity_export_bundle(bundle: str, out_dir: str, types: str = "Texture2D,Sprite,AudioClip,TextAsset",
                        name_filter: str = "") -> str:
    """Convierte un AssetBundle de Unity (ya descargado) a archivos normales: Texture2D/Sprite -> PNG,
    AudioClip -> wav/ogg, TextAsset -> .txt. bundle: ruta en _mcp_data/ o Assets/. out_dir: dentro de Assets/
    o _mcp_data/. name_filter: regex opcional sobre el nombre. Requiere `pip install UnityPy`."""
    try:
        import UnityPy
    except ImportError:
        return "Falta UnityPy: en la terminal de Windows ejecuta `pip install UnityPy` y reinicia este script."
    try:
        src = safe(bundle, DL_ROOTS)
        out = safe(out_dir, DL_ROOTS)
    except ValueError as e:
        return f"Error: {e}"
    if not src.is_file():
        return f"No existe: {bundle}"
    wanted = {t.strip() for t in types.split(",") if t.strip()}
    rx = re.compile(name_filter, re.IGNORECASE) if name_filter else None
    done, errors, other = [], [], Counter()

    def clean(s: str) -> str:
        return re.sub(r"[^\w.\- ]", "_", s)

    def free(path: Path, oid) -> Path:
        return path if not path.exists() else path.with_name(f"{path.stem}_{oid}{path.suffix}")

    env = UnityPy.load(str(src))
    for obj in list(env.objects)[:5000]:
        t = obj.type.name
        if t not in wanted:
            other[t] += 1
            continue
        try:
            data = obj.read()
            name = clean(str(getattr(data, "m_Name", "") or getattr(data, "name", "") or f"{t}_{obj.path_id}"))
            if rx and not rx.search(name):
                continue
            sub = out / t
            sub.mkdir(parents=True, exist_ok=True)
            if t in ("Texture2D", "Sprite"):
                f = free(sub / f"{name}.png", obj.path_id)
                data.image.save(f)
                done.append(rel_of(f))
            elif t == "AudioClip":
                for n, b in data.samples.items():
                    f = free(sub / clean(n), obj.path_id)
                    f.write_bytes(b)
                    done.append(rel_of(f))
            elif t == "TextAsset":
                raw = data.m_Script
                b = raw.encode("utf-8", "surrogateescape") if isinstance(raw, str) else bytes(raw)
                f = free(sub / f"{name}.txt", obj.path_id)
                f.write_bytes(b)
                done.append(rel_of(f))
            else:
                errors.append(f"{t} {name}: tipo sin exportador")
        except Exception as e:
            errors.append(f"{t} {obj.path_id}: {type(e).__name__}: {e}")
    lines = [f"OK: {len(done)} archivos exportados a {rel_of(out)}"]
    lines += done[:60]
    if len(done) > 60:
        lines.append(f"... y {len(done) - 60} más")
    if other:
        lines.append("otros objetos en el bundle (no exportados): " + ", ".join(f"{k}={v}" for k, v in other.most_common(8)))
    lines += [f"error: {e}" for e in errors[:15]]
    return "\n".join(lines)


# ---------------- logs del juego (fuera del proyecto) ----------------
def game_log_dir(area: str = "BBPC.Logs") -> Path:
    """<LocalLow>/<companyName>/<productName>/BBPC.Logs  (= Application.persistentDataPath en Windows)."""
    txt = (PROJECT / "ProjectSettings" / "ProjectSettings.asset").read_text(encoding="utf-8", errors="ignore")
    company = re.search(r"^\s*companyName:\s*(.+)$", txt, re.M)
    product = re.search(r"^\s*productName:\s*(.+)$", txt, re.M)
    if not company or not product:
        raise ValueError("no pude leer companyName/productName de ProjectSettings.asset")
    base = Path(os.environ.get("BBPC_LOCALLOW", "")) if os.environ.get("BBPC_LOCALLOW") else \
        Path(os.environ.get("USERPROFILE", str(Path.home()))) / "AppData" / "LocalLow"
    return base / company.group(1).strip() / product.group(1).strip() / area


@mcp.tool(annotations=RO)
def game_logs(name: str = "", max_lines: int = 80, contains: str = "", area: str = "logs") -> str:
    """Lee los logs que escribe el juego en BBPC.Logs (ui-errors.log, songload/<cancion>-<fecha>.log...).
    Sin name: lista los archivos (más recientes primero). Con name (ruta relativa de la lista): devuelve las
    últimas max_lines líneas; contains filtra por texto (sin distinguir mayúsculas).
    area="audit" lee BBPC.Audit (los .jsonl del comando audit del driver) en vez de BBPC.Logs."""
    try:
        root = game_log_dir("BBPC.Audit" if area.lower() == "audit" else "BBPC.Logs")
    except ValueError as e:
        return f"Error: {e}"
    if not root.is_dir():
        return f"No existe {root} (el juego aún no escribió logs)"
    if not name:
        files = sorted((f for f in root.rglob("*") if f.is_file()), key=lambda f: f.stat().st_mtime, reverse=True)
        lines = [f"{f.relative_to(root).as_posix()}  {f.stat().st_size} B  {datetime.fromtimestamp(f.stat().st_mtime):%Y-%m-%d %H:%M:%S}"
                 for f in files[:60]]
        return f"{root}\n" + "\n".join(lines)
    p = (root / name).resolve()
    if root.resolve() not in p.parents or not p.is_file():
        return f"No existe o fuera de BBPC.Logs: {name}"
    lines = read_text(p).splitlines()
    if contains:
        lines = [l for l in lines if contains.lower() in l.lower()]
    max_lines = max(1, min(int(max_lines), 400))
    return "\n".join(l[:300] for l in lines[-max_lines:])


# ---------------- subida de archivos desde el sandbox de la IA ----------------
# La IA pide un ticket temporal (upload_ticket) y sube con un PUT HTTP directo a este servidor (por ngrok),
# sin pasar el archivo por el chat. El token real del conector NO se expone: el ticket vale unos minutos.
# Solo funciona si el sandbox de la IA tiene salida a internet hacia PUBLIC_URL (se prueba con un archivo pequeño).
TICKETS: dict = {}
MAX_UPLOAD_MB = 500


def _purge_tickets():
    now = time.time()
    for k in [k for k, v in TICKETS.items() if v < now]:
        TICKETS.pop(k, None)


@mcp.tool(annotations=RW)
def upload_ticket(minutes: int = 15) -> str:
    """Crea un ticket temporal para subir archivos (imágenes, zips, audio) desde tu sandbox directo a la PC con un PUT HTTP.
    Devuelve la URL base y ejemplos. Prueba primero con un archivo pequeño: si tu sandbox no tiene internet, usa write_binary_b64."""
    _purge_tickets()
    t = secrets.token_urlsafe(12)
    TICKETS[t] = time.time() + max(1, min(int(minutes), 60)) * 60
    base = f"{PUBLIC_URL}/up/{t}"
    return (
        f"Ticket válido {max(1, min(int(minutes), 60))} min. URL base: {base}\n"
        "Parámetros (query): dest=<ruta relativa, solo Assets/ o _mcp_data/>  [extract=<carpeta destino si es un zip>]  "
        "[include=<glob|glob>]  [overwrite=0 para no pisar; por defecto pisa con respaldo]\n"
        "Ejemplos (cuerpo = el archivo en crudo, máx 500 MB, sin .cs/.dll/.exe/scripts):\n"
        f'  curl -sS -X PUT -H "ngrok-skip-browser-warning: 1" --data-binary @pack.zip "{base}?dest=_mcp_data/downloads/pack.zip&extract=Assets/BBPC/Resources/Mi"\n'
        f'  curl -sS -X PUT -H "ngrok-skip-browser-warning: 1" --data-binary @icono.png "{base}?dest=Assets/BBPC/Resources/Mi/icono.png"\n'
        "  Python: requests.put(url, data=open(ruta,'rb'), headers={'ngrok-skip-browser-warning':'1'}, timeout=300)\n"
        "Respuesta JSON con bytes, sha256 y archivos extraídos. Comprueba después con file_info / view_image."
    )


async def upload_route(request):
    from starlette.concurrency import run_in_threadpool
    from starlette.responses import JSONResponse

    def fail(msg, code=400):
        return JSONResponse({"ok": False, "error": msg}, status_code=code)

    _purge_tickets()
    if request.path_params.get("ticket") not in TICKETS:
        return fail("ticket inválido o vencido (pide otro con upload_ticket)", 403)
    q = request.query_params
    try:
        p = safe(q.get("dest", ""), DL_ROOTS)
    except ValueError as e:
        return fail(str(e))
    if p.is_dir() or not q.get("dest"):
        return fail("dest debe ser una ruta de archivo")
    if _blocked(p):
        return fail(f"no se aceptan archivos {p.suffix}")
    overwrite = q.get("overwrite", "1").lower() not in ("0", "false", "no")
    if p.exists() and not overwrite:
        return fail("ya existe (overwrite=0)", 409)
    p.parent.mkdir(parents=True, exist_ok=True)
    tmp = p.with_name(p.name + ".part")
    h, total = hashlib.sha256(), 0
    try:
        with tmp.open("wb") as f:
            async for chunk in request.stream():
                total += len(chunk)
                if total > MAX_UPLOAD_MB * 1024 * 1024:
                    raise ValueError(f"supera {MAX_UPLOAD_MB} MB")
                h.update(chunk)
                f.write(chunk)
    except Exception as e:
        tmp.unlink(missing_ok=True)
        return fail(f"subida interrumpida: {type(e).__name__}: {e}")
    _backup(p)
    os.replace(tmp, p)
    out = {"ok": True, "path": rel_of(p), "bytes": total, "sha256": h.hexdigest()}
    ext = q.get("extract", "")
    if ext:
        try:
            dest = safe(ext, DL_ROOTS)
            done, skipped = await run_in_threadpool(_extract_zip, p, dest, overwrite, q.get("include", ""), 2000)
            out["extracted"] = len(done)
            out["files"] = done[:40]
            out["skipped"] = skipped[:20]
        except Exception as e:
            out["ok"] = False
            out["error"] = f"subido, pero no se pudo extraer: {type(e).__name__}: {e}"
    return JSONResponse(out)


# ---------------- scripts Python (ejecución de código) ----------------
# La IA escribe un script en _mcp_data/scripts/<nombre>.py y lo ejecuta con el Python de este servidor
# (cwd = carpeta del proyecto). Es ejecución de código real en tu PC: en claude.ai deja estas dos
# herramientas en "pedir aprobación" (no "Always allow") y revisa los scripts guardados cuando quieras.
import sys

SCRIPTS = DATA / "scripts"
SCRIPT_NAME = re.compile(r"[A-Za-z0-9_\-]{1,60}")
DESTRUCTIVE = ToolAnnotations(readOnlyHint=False, destructiveHint=True)


@mcp.tool(annotations=DESTRUCTIVE)
def write_script(name: str, content: str) -> str:
    """Guarda un script Python en _mcp_data/scripts/<name>.py (nombre simple, sin extensión). Con respaldo."""
    if not SCRIPT_NAME.fullmatch(name):
        return "Error: nombre inválido (solo letras, números, _ y -)"
    SCRIPTS.mkdir(parents=True, exist_ok=True)
    p = SCRIPTS / f"{name}.py"
    _backup(p)
    p.write_text(content, encoding="utf-8")
    return f"OK: {rel_of(p)} ({len(content)} chars)"


@mcp.tool(annotations=DESTRUCTIVE)
def run_script(name: str, args: str = "", timeout: int = 120) -> str:
    """Ejecuta _mcp_data/scripts/<name>.py con el Python del servidor (cwd = proyecto, sin shell).
    args: argumentos separados por espacios. timeout en segundos (5-900). Devuelve exit code y la salida
    (últimos 12000 caracteres). No lo uses para compilar: para eso están unity_build_and_test / start_build."""
    if not SCRIPT_NAME.fullmatch(name):
        return "Error: nombre inválido"
    p = SCRIPTS / f"{name}.py"
    if not p.is_file():
        return f"No existe {rel_of(p)} (créalo con write_script)"
    timeout = max(5, min(int(timeout), 900))
    env = dict(os.environ, PYTHONIOENCODING="utf-8", PYTHONUTF8="1")
    t0 = time.time()
    try:
        r = subprocess.run([sys.executable, str(p)] + shlex.split(args, posix=False), cwd=PROJECT, env=env,
                           capture_output=True, timeout=timeout, creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
        out = (r.stdout or b"").decode("utf-8", "replace") + (r.stderr or b"").decode("utf-8", "replace")
        head = f"exit={r.returncode} ({time.time() - t0:.1f}s)"
    except subprocess.TimeoutExpired as e:
        out = ((e.stdout or b"").decode("utf-8", "replace") + (e.stderr or b"").decode("utf-8", "replace"))
        head = f"TIMEOUT tras {timeout}s (proceso terminado)"
    if len(out) > 12000:
        out = "[...recortado...]\n" + out[-12000:]
    return head + "\n" + out


# ---------------- carpeta de trabajo (workspace) fuera del proyecto ----------------
# El workspace es la carpeta padre del proyecto Unity (…\BB_PC con tools/, docs/, analysis/, unity/).
# Lectura: tools/, docs/, analysis/. Escritura: solo texto/código dentro de tools/ (con respaldo).
# Sirve para que la IA edite y recompile el conversor (tools/freeplay/StagePackWorker.cs) sin ayuda.
WORKSPACE = PROJECT.parent.parent
WS_READ = ("tools", "docs", "analysis")
WS_WRITE = ("tools",)
WS_EXT = {".cs", ".py", ".ps1", ".md", ".json", ".txt", ".cmd"}
CONVERTER_BUILD = "tools/freeplay/build_stage_worker.ps1"


def ws_safe(rel: str, roots) -> Path:
    p = (WORKSPACE / rel).resolve()
    for r in roots:
        b = (WORKSPACE / r).resolve()
        if p == b or b in p.parents:
            return p
    raise ValueError(f"Ruta fuera de {roots} del workspace: {rel}")


def _ws_backup(p: Path) -> None:
    if p.exists():
        b = BACKUPS / "workspace" / datetime.now().strftime("%Y%m%d_%H%M%S") / p.relative_to(WORKSPACE)
        b.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(p, b)


@mcp.tool(annotations=RO)
def ws_list(path: str = "tools/freeplay", pattern: str = "*", max_items: int = 200) -> str:
    """Lista archivos del workspace (solo tools/, docs/, analysis/). pattern: glob, ej. '*.cs'. No recursivo."""
    try:
        d = ws_safe(path, WS_READ)
    except ValueError as e:
        return f"Error: {e}"
    if not d.is_dir():
        return f"No es una carpeta: {path}"
    rows = sorted(d.glob(pattern), key=lambda f: f.name.lower())
    out = [f"{f.name}{'/' if f.is_dir() else ''}  {f.stat().st_size if f.is_file() else ''}" for f in rows[:max(1, min(int(max_items), 500))]]
    return f"{d}  ({len(rows)} entradas)\n" + "\n".join(out)


@mcp.tool(annotations=RO)
def ws_read(path: str, start_line: int = 1, end_line: int = 0, max_chars: int = 40000) -> str:
    """Lee un archivo de texto del workspace (tools/, docs/, analysis/) con rango de líneas opcional.
    Ojo: algunos .cs del conversor tienen líneas larguísimas; usa max_chars."""
    try:
        p = ws_safe(path, WS_READ)
    except ValueError as e:
        return f"Error: {e}"
    if not p.is_file():
        return f"No existe: {path}"
    lines = read_text(p).splitlines()
    seg = lines[max(start_line, 1) - 1:(end_line or len(lines))]
    out = "\n".join(f"{i}| {l}" for i, l in enumerate(seg, start=max(start_line, 1)))
    if len(out) > max_chars:
        out = out[:max_chars] + f"\n... [truncado, {len(lines)} líneas en total]"
    return out


@mcp.tool(annotations=DESTRUCTIVE)
def ws_write(path: str, content: str) -> str:
    """Crea o reemplaza un archivo de texto dentro de tools/ del workspace (.cs .py .ps1 .md .json .txt .cmd), con respaldo.
    Para cambios pequeños usa ws_edit."""
    try:
        p = ws_safe(path, WS_WRITE)
    except ValueError as e:
        return f"Error: {e}"
    if p.suffix.lower() not in WS_EXT:
        return f"Error: extensión {p.suffix} no permitida"
    _ws_backup(p)
    p.parent.mkdir(parents=True, exist_ok=True)
    p.write_text(content, encoding="utf-8")
    return f"OK: {p.relative_to(WORKSPACE).as_posix()} ({len(content)} chars)"


@mcp.tool(annotations=DESTRUCTIVE)
def ws_edit(path: str, old_str: str, new_str: str) -> str:
    """Reemplaza old_str por new_str (debe aparecer exactamente una vez) en un archivo de tools/ del workspace, con respaldo."""
    try:
        p = ws_safe(path, WS_WRITE)
    except ValueError as e:
        return f"Error: {e}"
    if not p.is_file() or p.suffix.lower() not in WS_EXT:
        return f"No existe o extensión no permitida: {path}"
    raw = p.read_bytes().decode("utf-8-sig", "replace")
    crlf = "\r\n" in raw
    text = raw.replace("\r\n", "\n")
    n = text.count(old_str.replace("\r\n", "\n"))
    if n != 1:
        return f"Error: old_str aparece {n} veces (debe ser 1)"
    _ws_backup(p)
    text = text.replace(old_str.replace("\r\n", "\n"), new_str.replace("\r\n", "\n"))
    p.write_bytes((text.replace("\n", "\r\n") if crlf else text).encode("utf-8"))
    return f"OK: {p.relative_to(WORKSPACE).as_posix()} editado"


@mcp.tool(annotations=DESTRUCTIVE)
def build_converter(timeout: int = 300) -> str:
    """Recompila el conversor de canciones ejecutando tools/freeplay/build_stage_worker.ps1 (mcs de MonoBleedingEdge +
    AssetStudio). Deja StagePackWorker.exe en Assets/StreamingAssets/Recovered606/StageConverter y regenera files.json
    (el juego verifica esos hashes). No lo uses con el Editor de Unity abierto."""
    script = WORKSPACE / CONVERTER_BUILD
    if not script.is_file():
        return f"No existe {script}"
    with BUILD_LOCK:
        t0 = time.time()
        try:
            r = subprocess.run(["powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", str(script)], cwd=WORKSPACE,
                               capture_output=True, timeout=max(30, min(int(timeout), 900)),
                               creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
        except FileNotFoundError:
            return "Error: no se encontró powershell en esta PC"
        except subprocess.TimeoutExpired:
            return "TIMEOUT compilando el conversor"
    out = (r.stdout or b"").decode("utf-8", "replace") + (r.stderr or b"").decode("utf-8", "replace")
    return f"exit={r.returncode} ({time.time() - t0:.0f}s)\n" + out[-6000:]


# ---------------- servidor ----------------
import uvicorn


class DebugLog:
    """Muestra qué manda Claude y qué responde el servidor (solo con DEBUG_HTTP = True)."""

    def __init__(self, app):
        self.app = app

    async def __call__(self, scope, receive, send):
        if scope["type"] != "http":
            return await self.app(scope, receive, send)
        req = []
        resp = {"status": None, "body": b""}

        async def rcv():
            msg = await receive()
            if msg["type"] == "http.request":
                req.append(msg.get("body", b""))
            return msg

        async def snd(msg):
            if msg["type"] == "http.response.start":
                resp["status"] = msg["status"]
            elif msg["type"] == "http.response.body":
                resp["body"] += msg.get("body", b"")
            await send(msg)

        await self.app(scope, rcv, snd)
        print(f"\n[DEBUG] {scope['method']} -> {resp['status']}")
        print("  REQ :", b"".join(req)[:300].decode("utf-8", "ignore"))
        print("  RESP:", resp["body"][:300].decode("utf-8", "ignore"))


if __name__ == "__main__":
    print("\n=== Unity MCP listo ===")
    print(f"Ruta local : http://127.0.0.1:{PORT}/{SECRET}/mcp")
    print(f"Token en   : {TOKEN_FILE}\n")
    app = mcp.streamable_http_app()
    from starlette.routing import Route
    app.router.routes.insert(0, Route("/up/{ticket}", upload_route, methods=["PUT", "POST"]))
    print(f"Subidas    : {PUBLIC_URL}/up/<ticket>  (tickets temporales; los pide la IA con upload_ticket)")
    if DEBUG_HTTP:
        app = DebugLog(app)
    uvicorn.run(app, host="127.0.0.1", port=PORT)