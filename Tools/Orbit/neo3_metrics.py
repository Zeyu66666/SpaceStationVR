"""Summarize the app's own PxrMetric samples exported from adb logcat."""
import re
import sys
from pathlib import Path
from math import ceil
from statistics import median


def summarize(path):
    stage = "startup"
    groups = {}
    pose_errors = {}
    poses = []
    previous = None
    for line in path.read_text(encoding="utf-8-sig").splitlines():
        if "[OrbitXR] page=" in line:
            stage = line.split("page=")[1].strip()
        if re.search(r"(fallback=|trigger=True native=True aim=)Btn_(Start|ShortPatrol)", line):
            stage = "opening"
        if "[OrbitXR] flight input restored" in line:
            stage = "flight"
        pose = re.search(r"headYaw=([\d.]+) cameraLocalYaw=([\d.]+) poseError=([\d.]+) .*page=(\w+)", line)
        if pose:
            page = pose[4]
            pose_errors.setdefault(page, []).append(float(pose[3]))
            poses.append((page, float(pose[1]), float(pose[2])))
        if "Pkg=com.DefaultCompany.SpaceStationVR," not in line:
            continue
        m = re.search(r"FPS=(\d+)/(\d+),.*FrmCpu=([\d.]+)ms,FrmGpu=([\d.]+)ms", line)
        if not m:
            continue
        fps, hz, cpu, gpu = map(float, m.groups())
        # Skip the first interval on each transition, which includes the previous page.
        key = (stage, hz)
        if key == previous and fps > 0:
            groups.setdefault(key, []).append((fps, cpu, gpu))
        previous = key
    for (stage, hz), samples in groups.items():
        fps, cpu, gpu = zip(*samples)
        def p95(values):
            return sorted(values)[ceil(len(values) * .95) - 1]
        print(f"{path.stem} {stage} {hz:g} Hz n={len(samples)} "
              f"FPS median={median(fps):g} range={min(fps):g}..{max(fps):g} "
              f"CPU median/P95={median(cpu):.2f}/{p95(cpu):.2f} ms "
              f"GPU median/P95={median(gpu):.2f}/{p95(gpu):.2f} ms")
    for page, errors in pose_errors.items():
        def delta(start, end):
            return (end - start + 180) % 360 - 180
        moves = [(delta(a[1], b[1]), delta(a[2], b[2])) for a, b in zip(poses, poses[1:])
                 if a[0] == b[0] == page and 5 <= abs(delta(a[1], b[1])) <= 120]
        print(f"{path.stem} {page} n={len(errors)} head/camera error median/max="
              f"{median(errors):.2f}/{max(errors):.2f} deg, "
              f"same yaw direction={sum(x*y > 0 for x,y in moves)}/{len(moves)} sampled moves")


if __name__ == "__main__":
    for filename in sys.argv[1:]:
        summarize(Path(filename))
