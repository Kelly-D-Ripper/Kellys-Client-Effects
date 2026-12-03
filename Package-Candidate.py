"""Seal the tested 0.8.8 client release ZIP locally; never install or publish it."""
from __future__ import annotations

import argparse
import hashlib
import io
import json
from pathlib import Path
import re
import subprocess
import zipfile


ROOT = Path(__file__).resolve().parent
VERSION = "0.8.8"
BASELINE = ROOT.parent / "SinglePluginCandidate/dist/KellysClientEffects-v0.8.3-CLIENT.zip"
BASELINE_SHA = "CAA9E4AA43AEBEBBD9010651F9DA9919E1CB35948A3B50B71CEDFD3BE151BB02"
STARTUP_SHA = "35CC24B43BA7B8837052958E0DA01C3483ABDB44C743C9A723FA57DA0C8DB79A"
ARCHIVE_NAME = f"KellysClientEffects-v{VERSION}-CLIENT.zip"
NOTICES_NAME = "THIRD-PARTY-NOTICES.md"
MAIN_NAME = "BepInEx/plugins/UnifiedEffects/UnifiedEffects.dll"
STARTUP_NAME = "BepInEx/patchers/UnifiedEffectsStartup.dll"
SOURCE_URL = "https://github.com/Kelly-D-Ripper/Kellys-Client-Effects"


def sha(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest().upper()


def require(condition: bool, message: str) -> None:
    if not condition:
        raise ValueError(message)


def read_json(path: Path) -> dict:
    return json.loads(path.read_text(encoding="utf-8-sig"))


def verify_run(directory: Path, payload: dict[str, bytes]) -> dict:
    directory = directory.resolve(strict=True)
    launch_path = directory / "launch.json"
    result_path = directory / "BepInEx/plugins/Probe/result.txt"
    protected_path = directory / "player-data-verification.json"
    launch = read_json(launch_path)
    protected = read_json(protected_path)
    result = result_path.read_text(encoding="utf-8-sig")
    require(re.match(r"\APASS(?:\s|$)", result) is not None, f"No passing result: {result_path}")
    require(re.search(r"(?m)^\s*FAIL\b", result) is None, f"Failure in result: {result_path}")
    require(protected.get("playerPrefsMatchBaseline") is True, f"Player preferences not verified: {directory}")
    require(protected.get("playerFilesUnchanged") is True, f"Player files not verified: {directory}")
    require(not protected.get("changedPlayerFiles", []), f"Changed player files recorded: {directory}")
    recorded = launch.get("componentSha256", {})
    for name, expected in payload.items():
        key = name.removeprefix("BepInEx/")
        require(str(recorded.get(key, "")).upper() == sha(expected), f"Launch used different {key}: {directory}")
        staged = directory / name
        require(staged.is_file() and sha(staged.read_bytes()) == sha(expected), f"Staged artifact differs: {staged}")
    checks = len(re.findall(r"(?m)^PASS [^\r\n]", result))
    require(checks > 0, f"Empty passing result: {directory}")
    menu_path = directory / "BepInEx/plugins/Probe/effect-menu-coverage.json"
    menu = read_json(menu_path) if menu_path.exists() else None
    if menu is not None:
        require(not menu["failures"], "Menu audit has failures")
        require(len(menu["booleans"]) == menu["booleanCount"] and len(menu["mfdRows"]) == menu["mfdRowCount"], "Incomplete menu inventory")
        require(menu["rootSha256"].upper() == sha(payload[MAIN_NAME]), "Menu inventory uses a different main DLL")
    f1_path = directory / "BepInEx/plugins/Probe/f1-render-status.json"
    transition_path = directory / "BepInEx/plugins/Probe/volumetric-weather-transitions.json"
    transition = read_json(transition_path) if transition_path.exists() else None
    if "plugins/NoAtmoFX/NoAtmoFX.dll" in recorded and not launch.get("disabledBoot", False):
        require(transition is not None, "Missing volumetric weather regression evidence")
        require(transition["configurationFilesUnchanged"] and transition["configurationsRestored"], "Weather regression did not preserve settings")
        require([sample["selection"] for sample in transition["samples"]] == [0, 5, 0, 5], "Repeated weather changes not tested")
        require(all(sample["source"] == "api" and 5 <= sample["gameSeconds"] < 5.5 and
                    abs(sample["conditions"] - sample["targetConditions"]) < .06
                    for sample in transition["samples"]), "Five-second cloud changes not verified")
    return {
        "directory": str(directory),
        "checks": checks,
        "resultSha256": sha(result_path.read_bytes()),
        "launchSha256": sha(launch_path.read_bytes()),
        "playerDataVerificationSha256": sha(protected_path.read_bytes()),
        "disabledBoot": bool(launch.get("disabledBoot", False)),
        "doormanInstalled": "plugins/KellysJOINCHECK.dll" in recorded,
        "noAtmoInstalled": "plugins/NoAtmoFX/NoAtmoFX.dll" in recorded,
        "shaderNightVisionInstalled": "plugins/ShaderNightVision/ShaderNightVision.dll" in recorded,
        "configurationManagerInstalled": "plugins/ConfigurationManager/ConfigurationManager.dll" in recorded,
        "menuAuditSha256": sha(menu_path.read_bytes()) if menu is not None else None,
        "menuBooleans": menu["booleanCount"] if menu is not None else None,
        "menuRows": menu["mfdRowCount"] if menu is not None else None,
        "f1CustomDrawerRendering": read_json(f1_path) if f1_path.exists() else None,
        "volumetricWeatherSha256": sha(transition_path.read_bytes()) if transition is not None else None,
        "protectedPlayerFiles": protected.get("checkedPlayerFiles"),
        "playerPrefsMatchBaseline": True,
        "playerFilesUnchanged": True,
    }


def packaged_notices(baseline: zipfile.ZipFile) -> bytes:
    """Only the licence notices the bundled third-party code requires to travel with the binaries."""
    old = baseline.read("README.md").decode("utf-8-sig")
    opening = re.search(r"<details>\r?\n<summary>Third-party licence notices</summary>", old)
    require(opening is not None, "Pinned baseline has no original inline licence notices")
    notices = old[opening.start():]
    require("</details>" in notices, "Pinned licence block is incomplete")
    header = (
        "# Third-party notices\n\n"
        "Client Effects & Weather " + VERSION + " includes code from Boscali Summer, Better Night and KROP. "
        "The canopy-rain shader uses LGPL-2.1 material; its source and masks are at " + SOURCE_URL +
        "/tree/954a4640da16fd81871b598463da8ce294e9bec7/third-party/RainyGlassShader\n\n"
    )
    require("—" not in header, "Notices header must use regular hyphens")
    return (header + notices).encode("utf-8")


def zip_bytes(payload: dict[str, bytes]) -> bytes:
    buffer = io.BytesIO()
    with zipfile.ZipFile(buffer, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
        for name, data in sorted(payload.items()):
            item = zipfile.ZipInfo(name, date_time=(2026, 11, 11, 0, 0, 0))
            item.compress_type = zipfile.ZIP_DEFLATED
            item.external_attr = 0o100644 << 16
            archive.writestr(item, data, compress_type=zipfile.ZIP_DEFLATED, compresslevel=9)
    sealed = buffer.getvalue()
    with zipfile.ZipFile(io.BytesIO(sealed)) as archive:
        require(archive.testzip() is None, "ZIP CRC validation failed")
        require(set(archive.namelist()) == {MAIN_NAME, STARTUP_NAME, NOTICES_NAME}, "Unexpected archive contents")
        for name, data in payload.items():
            require(archive.read(name) == data, f"ZIP extraction differs: {name}")
    return sealed


def write_sealed(files: dict[Path, bytes]) -> None:
    # Validate the whole output set before creating anything, and never replace existing bytes.
    for path, data in files.items():
        require(not path.exists() or path.read_bytes() == data, f"Refusing to overwrite a different sealed file: {path}")
    for path, data in files.items():
        if path.exists():
            continue
        path.parent.mkdir(parents=True, exist_ok=True)
        with path.open("xb") as handle:
            handle.write(data)
        require(path.read_bytes() == data, f"Sealed write verification failed: {path}")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--evidence", nargs="+", required=True, type=Path, metavar="DIRECTORY",
                        help="Passing isolated mission evidence directories for these exact runtime bytes")
    parser.add_argument("--output-dir", type=Path, default=ROOT / "dist", metavar="DIRECTORY",
                        help="Seal into a separate directory to retain an earlier candidate unchanged")
    args = parser.parse_args()
    baseline_bytes = BASELINE.read_bytes()
    require(sha(baseline_bytes) == BASELINE_SHA, "Pinned public 0.8.3 ZIP hash mismatch")
    main_path = ROOT / "Weather/bin/Release/netstandard2.1/BoscaliUnifiedWeather.dll"
    startup_path = ROOT / "Startup/bin/Release/net472/UnifiedEffectsStartup.dll"
    payload = {MAIN_NAME: main_path.read_bytes(), STARTUP_NAME: startup_path.read_bytes()}
    require(sha(payload[STARTUP_NAME]) == STARTUP_SHA, "Startup helper changed unexpectedly")
    directories = sorted({p.resolve(strict=True) for p in args.evidence}, key=str)
    require(len(directories) == len(args.evidence), "Duplicate evidence directories")
    runs = [verify_run(p, payload) for p in directories]
    require(any(not run["disabledBoot"] for run in runs), "At least one enabled-pack mission test is required")
    with zipfile.ZipFile(io.BytesIO(baseline_bytes)) as baseline:
        payload[NOTICES_NAME] = packaged_notices(baseline)
    archive = zip_bytes(payload)
    manifest = {
        "version": VERSION,
        "status": "release build, not published",
        "archive": ARCHIVE_NAME,
        "sha256": sha(archive),
        "size": len(archive),
        "installed": False,
        "published": False,
        "databaseImpact": "none",
        "configurationImpact": "Adds 09 Night vision/NVG style (Auto) and Lighting/Street light performance budget (true), Street glow draw distance km (30), Street ground pools (1024). New-install defaults change for Compact street lighting, Reduce street glow at altitude, SunGlare and Harness strain (now off); Street pool radius range widens to 15-250 m (default stays 35 m). Existing saved values are retained. ShaderNightVision settings are edited only through its own entries when the user changes them. No config files included.",
        "baseline": {"archive": BASELINE.name, "sha256": BASELINE_SHA},
        "featureBaseline": {"version": "0.8.7", "sourceCommit": "0f0ef7e86067fd3f2626083b8f3aec72f889df48"},
        "sourceBranch": "codex/feedback-shader-nvg-0.8.8",
        "sourceCommit": subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip(),
        "sourceDirty": bool(subprocess.check_output(["git", "status", "--porcelain"], cwd=ROOT, text=True).strip()),
        "files": [{"path": name, "size": len(data), "sha256": sha(data)} for name, data in sorted(payload.items())],
        "missionTests": runs,
        "limits": [
            "ShaderNightVision 1.1.3 style switching is verified in an isolated offline mission (prefix ownership, canvas, screen-copy hook, native NVG hand-over). Visible goggle rendering and its = / - gain keys were not checked by a person.",
            "Street-light budget output matches Better Night's passes exactly on the test map (3,085 lamps) and its two CPU passes ran about 3x faster; frame rate and GPU cost with street lamps were not measured.",
            "Own-airframe glare occlusion was verified on one aircraft (single collider); canopy-frame bows are not treated as blocking.",
            "Pack CPU cost was profiled in the hidden mission (about 0.5 ms/frame day cockpit, 0.27 ms night, 0.25 ms rain); GPU cost was not measured. Street-lamp frame drops are attributed to Better Night ground-pool overdraw by analysis, not by GPU measurement.",
            "Canopy rain/HUD: the native HUD is a Screen Space Overlay canvas drawn after all cameras. The tester's screenshot was not reproduced; the pane-size floor and inner-shell de-duplication were checked against every stock aircraft prefab and one aircraft in flight, not on modded aircraft.",
            "NOAtmoFX 1.4.0 regression was not re-run for 0.8.8 (its test assets were not available); the volumetric weather code is unchanged from 0.8.7.",
            "Fast cloud transitions and direct volumetric presets are verified for NOAtmoFX 1.4.0 in single player only. Wind drift keeps the add-on's own smoothing; feature switches and personal cloud-shape settings remain respected.",
            "F1 custom-drawer visible rendering remains OPEN when the hidden fixture receives no OnGUI events. Original config bindings, checkbox callbacks and real F1 menu discovery are tested separately.",
            "Visible ordinary-frame NVG auto-gain sampling remains open: hidden tests suppress normal camera rendering; actual URP render-request sampling and cleanup pass.",
            "Live multiplayer acceptance against an unmodified server/client remains open.",
            "Sustained frame-time and performance acceptance remains open; no FPS improvement claimed.",
            "Human flight, audio and visual acceptance across aircraft/airfields remains open.",
            "Physical keyboard delivery and visible Ctrl+F8 IMGUI rendering remain open; native MFD and simulated shortcut logic were checked separately.",
            "NOAtmoFX and ShaderNightVision remain separately downloaded optional add-ons and are not included.",
        ],
    }
    dist = args.output_dir.resolve()
    manifest_bytes = (json.dumps(manifest, indent=2) + "\n").encode("utf-8")
    sums = (sha(archive) + "  " + ARCHIVE_NAME + "\n").encode("ascii")
    write_sealed({dist / ARCHIVE_NAME: archive, dist / "manifest.json": manifest_bytes, dist / "SHA256SUMS.txt": sums})
    print(json.dumps(manifest, indent=2))


if __name__ == "__main__":
    main()
