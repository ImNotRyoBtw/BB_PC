#!/usr/bin/env python
"""CLI sin MCP para compilar/probar BB_PC. Reutiliza las funciones de unity_mcp.py (mismo build, mismo driver, mismas capturas).

Uso (desde cualquier carpeta):
  python tools\\handoff\\bbpc_cli.py build                       # compilación temporal + captura 'inicio'
  python tools\\handoff\\bbpc_cli.py build --final               # build final en Builds\\flan
  python tools\\handoff\\bbpc_cli.py test "wait 240; botplay on; play 6qbg j0Ab timeout=200 start; wait 30; shot" --rebuild --max 700
  python tools\\handoff\\bbpc_cli.py test "wait 20; shot"        # sin --rebuild reutiliza %TEMP%\\bbpc_mcp\\build
Las capturas quedan en _mcp_data\\shots\\<fecha>_N.jpg (leerlas con Read) y el texto del informe sale por stdout.
Pasos del driver: wait N (max 60) | botplay on | play SID AID timeout=S start | shot [etiqueta] | click x y | waitstate | audit ...
"""
import argparse, os, sys, time
from pathlib import Path

MCP_DIR = os.environ.get("BBPC_MCP_DIR", str(Path(__file__).resolve().parent))
sys.path.insert(0, MCP_DIR)
try:
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
except Exception:
    pass
import unity_mcp as m  # noqa: E402  (no arranca el servidor: solo `__main__` lo hace)


def save(shots):
    out = m.PROJECT / "_mcp_data" / "shots"
    out.mkdir(parents=True, exist_ok=True)
    stamp = time.strftime("%Y%m%d_%H%M%S")
    paths = []
    for i, jpg in enumerate(shots, 1):
        p = out / f"{stamp}_{i}.jpg"
        p.write_bytes(jpg)
        paths.append(str(p))
    return paths


def main():
    ap = argparse.ArgumentParser()
    sub = ap.add_subparsers(dest="cmd", required=True)
    b = sub.add_parser("build"); b.add_argument("--final", action="store_true")
    t = sub.add_parser("test"); t.add_argument("steps"); t.add_argument("--rebuild", action="store_true")
    t.add_argument("--max", type=int, default=0); t.add_argument("--args", default="")
    a = ap.parse_args()
    if a.cmd == "build":
        text, shots = m.do_build(not a.final)
    else:
        text, shots = m.do_run(a.steps, a.rebuild, a.args, False, a.max)
    print(text)
    for p in save(shots):
        print("captura:", p)


if __name__ == "__main__":
    main()
