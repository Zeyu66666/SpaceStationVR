"""Summarize an OrbitPilot -p0 run and optionally mux its synchronized views."""
import argparse
import csv
import math
from pathlib import Path
import subprocess


def video(root, pairs, ffmpeg, stem="motion"):
    if not pairs:
        raise ValueError("No camera samples in trace")
    inputs = []
    for view in ("eye", "side"):
        playlist = root / (stem + "-" + view + ".ffconcat")
        with playlist.open("w", encoding="ascii") as out:
            out.write("ffconcat version 1.0\n")
            for i, (pair, stage, t) in enumerate(pairs):
                name = f"motion/{view}-{pair:05}.jpg"
                if not (root / name).is_file():
                    raise FileNotFoundError(name)
                # Both the cabinet and the hatch stop recording before the next stage.
                dt = pairs[i+1][2] - t if i+1 < len(pairs) else .08
                if stage in ("power", "hatch") and i+1 < len(pairs) and pairs[i+1][1] != stage:
                    dt = .08
                out.write(f"file '{name}'\nduration {dt:.5f}\n")
            out.write(f"file '{name}'\n")
        inputs.extend(["-f", "concat", "-safe", "1", "-i", playlist.name])
    movie = stem + ".mp4"
    cmd = [ffmpeg, "-hide_banner", "-loglevel", "error", "-xerror"]
    subprocess.run(cmd + ["-y"] + inputs + ["-filter_complex", "hstack=inputs=2,fps=25",
                   "-pix_fmt", "yuv420p", "-c:v", "libx264", "-crf", "17",
                   "-movflags", "+faststart", movie], cwd=root, check=True)
    subprocess.run(cmd + ["-i", movie, "-f", "null", "-"], cwd=root, check=True)


def review(root, ffmpeg, baseline):
    events = (root / "events.txt").read_text(encoding="utf-8-sig")
    if not events.rstrip().endswith(" FINISHED") or " FAIL  " in events:
        raise ValueError("A completed OrbitPilot run is required")
    stats, pairs, alerts = {}, [], []
    pending = None
    with (root / "motion.csv").open(encoding="utf-8-sig") as src:
        rows = csv.reader(src)
        header = next(rows)
        for frame, seconds, stage, pair, hand, post, *values in rows:
            sample = frame, seconds, stage, pair
            if hand == "0" and pending is None:
                pending = sample
            elif hand == "1" and pending == sample:
                pending = None
            else:
                raise ValueError("Unpaired sample at frame " + frame)
            if hand == "0" and int(pair):
                if int(pair) != len(pairs)+1:
                    raise ValueError("Missing image pair " + pair)
                pairs.append((int(pair), stage, float(seconds)))
            gaps = list(map(float, values[:4]))
            errors = list(map(float, values[4:]))
            if not all(map(math.isfinite, errors)) or (stage not in ("power","hatch") and not all(map(math.isfinite, gaps))):
                raise ValueError("Invalid sample at frame " + frame)
            key = stage, hand
            s = stats.setdefault(key, [0, seconds, seconds, *([math.inf]*4), 0, 0, 0])
            s[0] += 1
            s[2] = seconds
            s[3:7] = map(min, s[3:7], gaps)
            s[7:] = map(max, s[7:], errors)
            if min(gaps) < 0 or max(errors[:2]) > .1 or errors[2] > 18:
                alerts.append([frame, seconds, stage, pair, hand, post, *values])
    required = {"power", "rail1", "rail2", "rail3", "coast", "approach",
                "dock", "transfer", "solar", "returnCoast", "thermal"}
    if "cargo delivered" in events:
        required.add("cargo")
    if "P1 hatch disc" in events:
        required.add("hatch")
    if "rail 12 contact radius" in events:
        required.update(f"rail{i}" for i in range(1, 13))
    if pending is not None or required.difference(stage for stage, hand in stats):
        raise ValueError("Incomplete trace")
    with (root / "summary.csv").open("w", newline="") as out:
        w = csv.writer(out)
        w.writerow(["stage", "side", "frames", "start", "end", *header[6:]])
        for k, s in stats.items():
            w.writerow([*k, *s])
    with (root / "alerts.csv").open("w", newline="") as out:
        w = csv.writer(out)
        w.writerow(header)
        w.writerows(alerts)
    print(root.name, sum(s[0] for (stage, hand), s in stats.items() if hand == "0"),
          "frames", len(pairs), "pairs", len(alerts), "flagged hand samples", flush=True)
    if ffmpeg:
        video(root, pairs, ffmpeg)
        if "hatch" in required:
            video(root, [item for item in pairs if item[1]=="hatch"], ffmpeg, "hatch")
    if alerts and not baseline:
        raise SystemExit("Inspect alerts.csv")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("run", type=Path)
    parser.add_argument("--ffmpeg", help="Encode and decode-check a side-by-side MP4")
    parser.add_argument("--baseline", action="store_true", help="Allow flags on a pre-fix reference")
    args = parser.parse_args()
    review(args.run, args.ffmpeg, args.baseline)
