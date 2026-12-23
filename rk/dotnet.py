"""Compiles the C# projects with the installed .NET SDK."""

import os

from .common import MANAGED, ROOT, TABLES, WORK, need, run

TFM = None


def sdk():
    global TFM
    exe = need("dotnet", "Install the .NET SDK 8 or newer: https://dotnet.microsoft.com/download")
    if TFM is None:
        os.environ.setdefault("DOTNET_CLI_TELEMETRY_OPTOUT", "1")
        os.environ.setdefault("DOTNET_NOLOGO", "1")
        TFM = "net" + run(exe, "--version").strip().splitlines()[-1].split(".")[0] + ".0"  # the SDK can always build for itself
    return exe


def build(project, name, **props):
    """Builds a project folder and returns the resulting DLL. Settings with value None are left out."""
    exe = sdk()
    out = WORK / "bin" / name
    props = {"RkTfm": TFM, "RkGame": MANAGED, "RkTables": TABLES, "RkCecil": os.environ.get("RK_CECIL"), **props}
    # A list inside a property ("MAC;BOT") must be escaped on the command line
    args = [f"-p:{k}={str(v).replace(';', '%3B')}" for k, v in props.items() if v]
    run(exe, "build", ROOT / project, "-c", "Release", "-o", out, "--nologo", *args)
    dll = {"src/Server": "RKOffline.dll", "tests/Server": "ServerTest.dll", "tests/Client": "ClientTest.dll"}.get(project)
    return out / (dll or os.path.basename(project) + ".dll")


def execute(dll, *args):
    return run(sdk(), dll, *args)
