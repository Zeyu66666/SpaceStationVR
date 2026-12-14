from pathlib import Path
import wave
import numpy as np

ROOT = Path(r"D:\jianmo\大作业\SpaceStationVR")
VOICE = ROOT / "Assets" / "_Project" / "Dawn" / "Resources" / "FlightControl"

for name in ["wake_00.wav", "window_01.wav", "return_00.wav", "short_00.wav"]:
    p = VOICE / name
    with wave.open(str(p), "rb") as w:
        rate, ch, sw = w.getframerate(), w.getnchannels(), w.getsampwidth()
        a = np.frombuffer(w.readframes(w.getnframes()), dtype=np.int16).astype(np.float32) / 32768.0
    print(name, "rate", rate, "ch", ch, "sw", sw, "sec", round(len(a) / rate, 3),
          "peak", round(float(np.abs(a).max()), 3), "rms", round(float(np.sqrt(np.mean(a * a))), 4))
