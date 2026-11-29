#!/usr/bin/env python3
"""One command from parameters to Unity renders.

    tools/run.py                      next renders/iterNN, every car in tools/blender/params
    tools/run.py --out renders/somewhere

Steps: surfcheck self-test; generate, determinism check and surfcheck for each car; Unity import and renders.
Exit code 0 only when every step passes. Renders are still produced if only surfcheck fails.
"""
import argparse
import json
import re
import shutil
import subprocess
import sys
import tempfile
import time
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
BLENDER_DIR = ROOT / "tools" / "blender"
PROJECT = ROOT / "CarGame"
UNITY = Path.home() / "Unity/Hub/Editor/6000.0.85f1/Editor/Unity"
# The default (Vulkan) GPU backend segfaults headless EEVEE on this machine.
BLENDER = ["blender", "-b", "--factory-startup", "--gpu-backend", "opengl", "--python-exit-code", "1"]


def run(command, log, timeout=600):
    with open(log, "w") as handle:
        return subprocess.run(command, stdout=handle, stderr=subprocess.STDOUT, timeout=timeout).returncode


def next_iteration():
    taken = [int(m.group(1)) for p in (ROOT / "renders").glob("iter*") if (m := re.fullmatch(r"iter(\d+)", p.name))]
    return ROOT / "renders" / f"iter{max(taken, default=0) + 1:02d}"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--car", default="testcar", help="the player's car")
    parser.add_argument("--out")
    args = parser.parse_args()
    started = time.time()
    cars = sorted((BLENDER_DIR / "params").glob("*.json"))
    out = Path(args.out).resolve() if args.out else next_iteration()
    (out / "logs").mkdir(parents=True, exist_ok=True)
    generated = PROJECT / "Assets/_Game/Art/Cars/Generated"
    results = {}

    def step(name, command, timeout=600):
        t = time.time()
        code = run(command, out / "logs" / f"{name}.log", timeout)
        results[name] = {"exit": code, "seconds": round(time.time() - t, 1)}
        print(f"{name:12s} exit {code}  {results[name]['seconds']} s", flush=True)
        return code == 0

    check = BLENDER_DIR / "surfcheck.py"
    gen = BLENDER_DIR / "generate.py"
    ok = step("selftest", BLENDER + ["-P", str(check), "--", "--selftest"])
    generated_all = ok
    for params in cars:
        if not generated_all:
            break
        car = params.stem
        shutil.copy(params, out / f"{car}.params.json")
        meta = generated / f"{car}.json"
        blend = out / f"{car}.blend"
        if not step(f"{car}-generate", BLENDER + ["-P", str(gen), "--", "--params", str(params), "--meta", str(meta),
                                                  "--fbx", str(generated / f"{car}.fbx"), "--blend", str(blend)]):
            generated_all = ok = False
            break
        with tempfile.TemporaryDirectory() as tmp:
            second = Path(tmp) / "meta.json"
            if step(f"{car}-repeat", BLENDER + ["-P", str(gen), "--", "--params", str(params), "--meta", str(second)]):
                same = json.loads(second.read_text())["vertex_hash"] == json.loads(meta.read_text())["vertex_hash"]
                results[f"{car}-deterministic"] = same
                print(car, "deterministic", same)
                ok &= same
            else:
                ok = False
        ok &= step(f"{car}-surfcheck", BLENDER + ["-P", str(check), "--", "--blend", str(blend), "--params", str(params),
                                                  "--meta", str(meta), "--report", str(out / f"{car}.surfcheck.json")])
    if generated_all:
        renders = out / "unity"
        shutil.rmtree(renders, ignore_errors=True)
        ok &= step("unity", [str(UNITY), "-batchmode", "-quit", "-force-vulkan", "-buildTarget", "Linux64",
                             "-projectPath", str(PROJECT),
                             "-executeMethod", "CarGame.EditorTools.Pipeline.Run", "-carName", args.car,
                             "-renderOut", str(renders), "-logFile", str(out / "logs" / "unity_editor.log")])
        checks = renders / "checks.txt"
        if checks.exists():
            results["render_checks"] = checks.read_text().splitlines()
            print("\n".join("  " + line for line in results["render_checks"]))
        log = out / "logs" / "unity_editor.log"
        if log.exists():
            problems = sorted({line.strip() for line in log.read_text(errors="replace").splitlines()
                               if re.search(r"error CS\d+|Shader error|Exception:", line)})
            results["unity_errors"] = problems[:30]
            for line in problems[:15]:
                print("  unity:", line[:300])
            ok &= not problems
    results.update(passed=bool(ok), total_seconds=round(time.time() - started, 1))
    (out / "report.json").write_text(json.dumps(results, indent=2) + "\n")
    print(("PASS" if ok else "FAIL"), out, f"{results['total_seconds']} s")
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
