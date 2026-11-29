#!/usr/bin/env python3
"""The route checker without the Unity editor.

    tools/routes.py                     self-test, then measure the traffic
    tools/routes.py --selftest          self-test only
    tools/routes.py --seeds 1000        more drives

Compiles the driving logic with Unity's own compiler and runs it on the .NET runtime that ships
with the editor. Only the logic that needs no scene is built, so the editor never starts. Exit code
0 only if the self-test passes.
"""
import argparse
import json
import subprocess
import sys
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
GAME = ROOT / "CarGame" / "Assets" / "_Game"
DATA = Path.home() / "Unity/Hub/Editor/6000.0.85f1/Editor/Data"
DOTNET = DATA / "NetCoreRuntime/dotnet"
ENGINE = DATA / "Managed/UnityEngine/UnityEngine.CoreModule.dll"
SOURCES = [
    "Scripts/Core/RoadModel.cs", "Scripts/Core/DriveWorld.cs", "Scripts/Core/Collisions.cs",
    "Scripts/Traffic/TrafficCar.cs", "Scripts/Traffic/TrafficRow.cs", "Scripts/Traffic/TrafficAI.cs", "Scripts/Vehicle/PlayerCar.cs",
    "Editor/RouteCheck.cs", "Editor/TrafficMeasure.cs",
]
MAIN = """
using System;
using CarGame.EditorTools;

static class Program
{
    static int Main(string[] args)
    {
        var failed = 0;
        TrafficMeasure.SelfTest((name, ok, detail) =>
        {
            Console.WriteLine((ok ? "PASS  " : "FAIL  ") + name + ": " + detail);
            if (!ok) failed++;
        });
        var seeds = int.Parse(args[0]);
        if (failed == 0 && seeds > 0)
            Console.WriteLine(TrafficMeasure.Measure(seeds, float.Parse(args[1]), int.Parse(args[2])));
        return failed == 0 ? 0 : 1;
    }
}
"""


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--selftest", action="store_true")
    parser.add_argument("--seeds", type=int, default=40)
    parser.add_argument("--seconds", type=float, default=120)
    parser.add_argument("--threads", type=int, default=4)
    args = parser.parse_args()
    with tempfile.TemporaryDirectory() as tmp:
        out = Path(tmp)
        (out / "Main.cs").write_text(MAIN)
        runtime = max((DATA / "NetCoreRuntime/shared/Microsoft.NETCore.App").iterdir())
        references = [*runtime.glob("System*.dll"), runtime / "netstandard.dll", runtime / "mscorlib.dll", ENGINE]
        build = [str(DOTNET), str(DATA / "DotNetSdkRoslyn/csc.dll"),
                 "-nologo", "-noconfig", "-nostdlib", "-optimize+", "-langversion:9", "-warn:0",
                 f"-out:{out / 'routes.dll'}", *[f"-r:{r}" for r in references if r.name != "System.IO.Compression.Native.dll"],
                 str(out / "Main.cs"), *[str(GAME / s) for s in SOURCES]]
        if subprocess.run(build).returncode:
            return 1
        for library in (ENGINE, ENGINE.with_name("UnityEngine.SharedInternalsModule.dll")):
            (out / library.name).symlink_to(library)
        (out / "routes.runtimeconfig.json").write_text(json.dumps({"runtimeOptions": {
            "framework": {"name": "Microsoft.NETCore.App", "version": runtime.name},
            "configProperties": {"System.GC.Server": False}}}))
        seeds = 0 if args.selftest else args.seeds
        return subprocess.run([str(DOTNET), str(out / "routes.dll"), str(seeds), str(args.seconds),
                               str(args.threads)]).returncode


if __name__ == "__main__":
    sys.exit(main())
