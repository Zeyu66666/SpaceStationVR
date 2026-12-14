import sys, os, wave, glob
import numpy as np

def read_wav(path):
    with wave.open(path, 'rb') as w:
        n = w.getnframes(); sr = w.getframerate(); ch = w.getnchannels(); sw = w.getsampwidth()
        data = w.readframes(n)
    if sw != 2:
        raise SystemExit(f"{path}: expected 16-bit PCM, got {sw*8}-bit")
    x = np.frombuffer(data, dtype='<i2').astype(np.float32) / 32768.0
    if ch > 1:
        x = x.reshape(-1, ch).mean(axis=1)
    return x, sr

def write_wav(path, x, sr):
    x = np.clip(x, -1.0, 1.0)
    with wave.open(path, 'wb') as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(sr)
        w.writeframes((x * 32767.0).astype('<i2').tobytes())

def biquad(x, b, a):
    y = np.zeros_like(x)
    x1 = x2 = y1 = y2 = 0.0
    b0, b1, b2 = b; a1, a2 = a
    for i in range(len(x)):
        v = b0 * x[i] + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2
        x2, x1 = x1, x[i]; y2, y1 = y1, v
        y[i] = v
    return y

def design(kind, f0, sr, q=0.7071):
    w0 = 2 * np.pi * f0 / sr
    alpha = np.sin(w0) / (2 * q)
    cw = np.cos(w0)
    if kind == 'hp':
        b = ((1 + cw) / 2, -(1 + cw), (1 + cw) / 2)
    else:
        b = ((1 - cw) / 2, 1 - cw, (1 - cw) / 2)
    a = (1 + alpha, -2 * cw, 1 - alpha)
    return (b[0] / a[0], b[1] / a[0], b[2] / a[0]), (a[1] / a[0], a[2] / a[0])

def process(x, sr, seed):
    rng = np.random.default_rng(seed)
    x = x - x.mean()
    peak = np.max(np.abs(x)) or 1.0
    x = x / peak * 0.92
    bh, ah = design('hp', 320, sr)
    bl, al = design('lp', 3100, sr, 0.62)
    y = biquad(biquad(x, bh, ah), bl, al)
    # radio saturation
    y = np.tanh(y * 1.55) / np.tanh(1.55)
    # band limited noise floor
    n = rng.normal(0, 1, len(y))
    nh, nah = design('hp', 500, sr)
    nl, nal = design('lp', 2600, sr, 0.6)
    n = biquad(biquad(n, nh, nah), nl, nal)
    n = n / (np.max(np.abs(n)) or 1.0) * 0.012
    y = y * 0.86 + n
    # squelch tail: short noise burst at both ends
    tail = int(0.055 * sr)
    burst = rng.normal(0, 1, tail)
    bh2, ah2 = design('hp', 700, sr)
    burst = biquad(burst, bh2, ah2)
    burst = burst / (np.max(np.abs(burst)) or 1.0) * 0.05
    env = np.linspace(0, 1, tail) ** 2
    out = np.concatenate([burst * env, np.zeros(int(0.02 * sr)), y, np.zeros(int(0.04 * sr)), burst * env[::-1]])
    # 8 ms fades
    f = int(0.008 * sr)
    out[:f] *= np.linspace(0, 1, f); out[-f:] *= np.linspace(1, 0, f)
    return out

def main():
    src, dst = sys.argv[1], sys.argv[2]
    os.makedirs(dst, exist_ok=True)
    files = sorted(glob.glob(os.path.join(src, '*.wav')))
    if not files:
        raise SystemExit('no input wav')
    for i, f in enumerate(files):
        x, sr = read_wav(f)
        y = process(x, sr, 1000 + i)
        out = os.path.join(dst, os.path.basename(f))
        write_wav(out, y, sr)
        print(f"{os.path.basename(f)}\t{len(y)/sr:.2f}s")
    print(f"processed {len(files)} -> {dst}")

if __name__ == '__main__':
    main()
