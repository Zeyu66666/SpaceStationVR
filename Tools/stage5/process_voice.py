from __future__ import annotations

import json
import shutil
import wave
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw
from scipy import signal

ROOT = Path(r"D:\jianmo\大作业\SpaceStationVR")
VOICE = ROOT / "Assets" / "_Project" / "Dawn" / "Resources" / "FlightControl"
EVID = ROOT / "Docs" / "stage5" / "evidence"
BEFORE = EVID / "audio_before"
BEFORE.mkdir(parents=True, exist_ok=True)
FILES = ["wake_00.wav", "window_01.wav", "return_00.wav"]


def read_wav(path: Path):
    with wave.open(str(path), "rb") as w:
        rate = w.getframerate()
        ch = w.getnchannels()
        sw = w.getsampwidth()
        frames = np.frombuffer(w.readframes(w.getnframes()), dtype=np.int16).astype(np.float32) / 32768.0
    if ch > 1:
        frames = frames.reshape(-1, ch).mean(axis=1)
    return rate, frames


def write_wav(path: Path, rate: int, data: np.ndarray) -> None:
    pcm = np.clip(data, -1.0, 1.0)
    pcm = np.round(pcm * 32767.0).astype(np.int16)
    with wave.open(str(path), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(rate)
        w.writeframes(pcm.tobytes())


def active_bounds(x: np.ndarray, rate: int, floor_db: float = -43.0) -> tuple[int, int]:
    frame = max(1, int(rate * 0.03))
    n = len(x) // frame
    if n == 0:
        return 0, len(x)
    r = np.sqrt(np.mean(x[: n * frame].reshape(n, frame) ** 2, axis=1) + 1e-12)
    db = 20 * np.log10(r + 1e-9)
    voiced = np.where(db > floor_db)[0]
    if len(voiced) == 0:
        return 0, len(x)
    a = max(0, voiced[0] * frame - int(rate * 0.08))
    b = min(len(x), (voiced[-1] + 1) * frame + int(rate * 0.14))
    return a, b


def rms_db(x: np.ndarray) -> float:
    return float(20 * np.log10(np.sqrt(np.mean(x * x)) + 1e-9))


def peak_db(x: np.ndarray) -> float:
    return float(20 * np.log10(np.max(np.abs(x)) + 1e-9))


def compressor(x: np.ndarray, rate: int, threshold_db=-18.0, ratio=2.0) -> np.ndarray:
    # Smooth envelope, low-distortion gain computer. Kept gentle: only peaks are tamed.
    env = np.abs(x)
    a_att = np.exp(-1.0 / (0.006 * rate))
    a_rel = np.exp(-1.0 / (0.140 * rate))
    e = np.empty_like(env)
    v = 0.0
    for i in range(len(env)):
        coeff = a_att if env[i] > v else a_rel
        v = coeff * v + (1.0 - coeff) * env[i]
        e[i] = v
    db = 20 * np.log10(e + 1e-9)
    over = np.maximum(0.0, db - threshold_db)
    gain_db = -(over - over / ratio)
    return x * np.power(10.0, gain_db / 20.0)


def polish(path: Path):
    rate, x = read_wav(path)
    a, b = active_bounds(x, rate)
    x = x[a:b].copy()
    x -= float(np.mean(x))
    x = x / (np.max(np.abs(x)) + 1e-9) * 0.9

    # Remove rumble and tame the synthetic TTS hiss while adding a small presence lift.
    sos_hp = signal.butter(2, 72.0, btype="highpass", fs=rate, output="sos")
    x = signal.sosfiltfilt(sos_hp, x)
    sos_lp = signal.butter(2, 9800.0, btype="lowpass", fs=rate, output="sos")
    x = signal.sosfiltfilt(sos_lp, x)
    b_pres, a_pres = signal.iirpeak(3200.0 / (rate / 2), Q=0.9)
    x = x + 0.22 * signal.lfilter(b_pres, a_pres, x)
    b_low, a_low = signal.iirpeak(260.0 / (rate / 2), Q=1.1)
    x = x - 0.12 * signal.lfilter(b_low, a_low, x)

    x = compressor(x, rate, threshold_db=-19.0, ratio=2.1)

    # Consistent active-speech loudness across all flight-control lines.
    # Iterate level + soft peak limiting so the three lines land on the same RMS
    # instead of one line becoming hotter after the limiter.
    target_rms = 10 ** (-20.0 / 20.0)
    peak_limit = 10 ** (-1.5 / 20.0)
    for _ in range(5):
        x *= target_rms / (np.sqrt(np.mean(x * x)) + 1e-9)
        over = np.abs(x) > peak_limit
        if not np.any(over):
            break
        x[over] = np.sign(x[over]) * peak_limit * np.tanh(np.abs(x[over]) / peak_limit) / np.tanh(1.0)
    fade = int(rate * 0.012)
    x[:fade] *= np.linspace(0, 1, fade)
    x[-fade:] *= np.linspace(1, 0, fade)
    x = np.clip(x, -1.0, 1.0)
    write_wav(path, rate, x)
    return rate, x


def waveform_sheet(rows, path: Path) -> None:
    w, h = 1600, 210 * len(rows) + 80
    im = Image.new("RGB", (w, h), (6, 12, 18))
    d = ImageDraw.Draw(im)
    d.text((20, 16), "STAGE 5 VOICE / WAVEFORM BEFORE-AFTER", fill=(120, 220, 235))
    for i, (name, old, new, rate) in enumerate(rows):
        y0 = 68 + i * 210
        d.text((20, y0 - 18), name, fill=(210, 225, 235))
        for j, (label, data, color) in enumerate((("BEFORE", old, (120, 150, 168)), ("AFTER", new, (90, 220, 235)))):
            yy = y0 + j * 82
            mid = yy + 32
            d.line((20, mid, w - 20, mid), fill=(30, 55, 66))
            step = max(1, len(data) // (w - 40))
            for x in range(20, w - 20, 2):
                idx = (x - 20) * step
                seg = data[idx: idx + step]
                if len(seg) == 0:
                    break
                amp = float(np.max(np.abs(seg)))
                d.line((x, mid, x, mid - int(amp * 50)), fill=color)
                d.line((x, mid, x, mid + int(amp * 50)), fill=color)
            d.text((24, yy - 12), label, fill=color)
    im.save(path)


def main() -> None:
    metrics = {"before": {}, "after": {}, "processing": "HPF72Hz + presence 3.2kHz + gentle compression + RMS -20 dBFS + peak -1.5 dBFS"}
    rows = []
    for name in FILES:
        p = VOICE / name
        backup = BEFORE / name
        if not backup.exists():
            shutil.copy2(p, backup)
        shutil.copy2(backup, p)
        rate, old = read_wav(backup)
        old_active = old[active_bounds(old, rate)[0]:active_bounds(old, rate)[1]]
        metrics["before"][name] = {
            "seconds": round(len(old) / rate, 3), "rms_dbfs": round(rms_db(old_active), 2),
            "peak_dbfs": round(peak_db(old), 2), "rate": rate,
        }
        rate, new = polish(p)
        metrics["after"][name] = {
            "seconds": round(len(new) / rate, 3), "rms_dbfs": round(rms_db(new), 2),
            "peak_dbfs": round(peak_db(new), 2), "rate": rate,
        }
        rows.append((name, old, new, rate))
    metrics["rms_spread_db_before"] = round(max(v["rms_dbfs"] for v in metrics["before"].values()) -
                                             min(v["rms_dbfs"] for v in metrics["before"].values()), 2)
    metrics["rms_spread_db_after"] = round(max(v["rms_dbfs"] for v in metrics["after"].values()) -
                                            min(v["rms_dbfs"] for v in metrics["after"].values()), 2)
    (EVID / "audio_metrics_before_after.json").write_text(json.dumps(metrics, ensure_ascii=False, indent=2), encoding="utf-8")
    waveform_sheet(rows, EVID / "audio_waveform_before_after.png")
    print(json.dumps(metrics, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
