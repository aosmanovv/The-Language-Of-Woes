"""Procedural ambience and sound effects for The Language of Woes (all original, no third-party audio)."""
import numpy as np
from scipy.signal import butter, sosfilt
from scipy.io import wavfile
import os

SR = 44100
rng = np.random.default_rng(42)
OUT = "out"
os.makedirs(OUT, exist_ok=True)


def t(sec):
    return np.arange(int(SR * sec)) / SR


def bp(x, lo, hi, order=2):
    return sosfilt(butter(order, [lo, hi], btype="band", fs=SR, output="sos"), x)


def lp(x, f, order=2):
    return sosfilt(butter(order, f, btype="low", fs=SR, output="sos"), x)


def hp(x, f, order=2):
    return sosfilt(butter(order, f, btype="high", fs=SR, output="sos"), x)


def env(n, a=0.005, r=0.2, curve=4.0):
    e = np.ones(n)
    na = max(1, int(a * SR))
    e[:na] = np.linspace(0, 1, na)
    tt = np.arange(n) / SR
    e *= np.exp(-curve * np.maximum(tt - a, 0) / max(r, 1e-3))
    return e


def norm(x, peak=0.9):
    m = np.max(np.abs(x)) or 1.0
    return x / m * peak


def fade(x, fi=0.01, fo=0.05):
    n = len(x)
    a, b = min(int(fi * SR), n // 2), min(int(fo * SR), n // 2)
    if a: x[:a] *= np.linspace(0, 1, a)
    if b: x[-b:] *= np.linspace(1, 0, b)
    return x


def save(name, x, peak=0.9):
    x = norm(x, peak)
    wavfile.write(os.path.join(OUT, name + ".wav"), SR, (x * 32767).astype(np.int16))


def noise(sec):
    return rng.standard_normal(int(SR * sec))


def bell(freq, sec, decay=1.5, partials=((1, 1), (2.76, 0.4), (5.4, 0.2), (8.9, 0.08))):
    tt = t(sec)
    x = np.zeros_like(tt)
    for m, a in partials:
        x += a * np.sin(2 * np.pi * freq * m * tt) * np.exp(-tt * decay * (1 + m * 0.3))
    return x


# ---------------------------------------------------------------- ambience (seamless loop)
def ambience(sec=32.0):
    tt = t(sec)
    n = len(tt)
    # low drone: two detuned voices with slow breathing
    drone = (np.sin(2 * np.pi * 55 * tt) * 0.5 + np.sin(2 * np.pi * 82.4 * tt + 1.0) * 0.3
             + np.sin(2 * np.pi * 110.3 * tt) * 0.12)
    drone *= 0.6 + 0.4 * np.sin(2 * np.pi * tt / sec * 2) ** 2
    # room / wind: brown-ish noise, slowly swelling
    brown = np.cumsum(rng.standard_normal(n)); brown -= np.convolve(brown, np.ones(4000) / 4000, "same")
    wind = bp(brown, 120, 900) * (0.5 + 0.5 * np.sin(2 * np.pi * tt / sec * 3 + 0.7) ** 2)
    wind = norm(wind, 0.35)
    # candle crackles
    crack = np.zeros(n)
    for _ in range(int(sec * 2.2)):
        p = rng.integers(0, n - 2000)
        L = rng.integers(80, 600)
        crack[p:p + L] += rng.standard_normal(L) * env(L, 0.0005, L / SR / 2) * rng.uniform(0.2, 1.0)
    crack = hp(crack, 1500) * 0.25
    # distant bells, sparse
    bells = np.zeros(n)
    for start, f in ((3.0, 196.0), (13.5, 233.1), (23.0, 174.6)):
        b = bell(f, 6.0, decay=0.6) * 0.18
        s = int(start * SR)
        bells[s:s + len(b)] += b[: n - s]
    bells = lp(bells, 1800)
    x = norm(drone, 0.35) + wind + bells  # no crackles: they sounded like typing
    # seamless loop: crossfade the tail into the head
    cf = int(2.0 * SR)
    head, tail = x[:cf].copy(), x[-cf:].copy()
    ramp = np.linspace(0, 1, cf)
    x[:cf] = head * ramp + tail * (1 - ramp)
    x = x[:-cf]
    return x


save("amb_room", ambience(), 0.7)

# ---------------------------------------------------------------- effects
def paper(sec=0.35):
    x = noise(sec)
    x = bp(x, 1500, 7000) * env(len(x), 0.01, sec * 0.5, 3)
    grains = (rng.random(len(x)) < 0.002) * rng.standard_normal(len(x)) * 3
    return fade(x + hp(grains, 2000))


save("sfx_paper", paper(), 0.6)
save("sfx_hover", fade(bp(noise(0.03), 3000, 9000) * env(int(0.03 * SR), 0.001, 0.01)), 0.25)


def scratch(sec=0.32):
    n = int(sec * SR)
    x = np.zeros(n)
    pos = 0
    while pos < n - 800:
        L = rng.integers(300, 900)
        x[pos:pos + L] += rng.standard_normal(L) * env(L, 0.002, L / SR / 2)
        pos += L + rng.integers(50, 400)
    return fade(bp(x, 2500, 9000) * np.linspace(1, 0.6, n))


save("sfx_scratch", scratch(), 0.5)

found = bell(880, 1.2, 3.0) + 0.6 * bell(1318.5, 1.2, 3.2)
found[int(0.06 * SR):] += 0.5 * bell(1760, 1.2, 3.5)[: len(found) - int(0.06 * SR)]
save("sfx_found", fade(found), 0.55)


def whisper(sec=1.4):
    n = int(sec * SR)
    src = noise(sec)
    x = bp(src, 450, 650) * 0.8 + bp(src, 1300, 1700) * 0.6 + bp(src, 2400, 2900) * 0.4 + hp(src, 4500) * 0.35
    tt = t(sec)
    syll = np.clip(np.sin(2 * np.pi * (5.5 + np.sin(tt * 3) * 1.5) * tt), 0, None) ** 1.5
    x *= syll * env(n, 0.15, sec * 0.6, 2)
    # second voice slightly later
    y = np.roll(x, int(0.12 * SR)) * 0.6
    return fade(x + y)


save("sfx_whisper", whisper(), 0.6)


def thud(sec=0.45):
    tt = t(sec)
    f = 90 * np.exp(-tt * 18) + 45
    x = np.sin(2 * np.pi * np.cumsum(f) / SR) * env(len(tt), 0.001, 0.12, 3)
    x += lp(noise(sec), 1200) * env(len(tt), 0.0005, 0.02) * 0.6
    return fade(x)


save("sfx_stamp", thud(), 0.9)

correct = np.zeros(int(1.2 * SR))
for i, f in enumerate((523.3, 659.3, 784.0)):
    b = bell(f, 1.0, 3.0) * 0.6
    s = int(i * 0.09 * SR)
    correct[s:s + len(b)] += b[: len(correct) - s]
save("sfx_correct", fade(correct), 0.6)

tt = t(1.0)
wrong = (np.sin(2 * np.pi * 110 * tt) + np.sin(2 * np.pi * 116.5 * tt) + 0.5 * np.sin(2 * np.pi * 164.8 * tt))
wrong = lp(wrong * env(len(tt), 0.01, 0.5, 3), 900)
save("sfx_wrong", fade(wrong), 0.7)

tt = t(2.2)
boom = np.sin(2 * np.pi * (38 + 20 * np.exp(-tt * 4)) * tt) * env(len(tt), 0.005, 1.2, 2.5)
swell = lp(noise(2.2), 400) * np.linspace(0, 1, len(tt)) ** 2 * np.linspace(1, 0, len(tt)) * 3
save("sfx_blackout", fade(boom + 0.4 * swell, 0.005, 0.3), 0.9)

tt = t(0.9)
saw = 2 * ((tt * 95) % 1) - 1
fax = lp(saw, 1200) * (0.5 + 0.5 * np.sin(2 * np.pi * 7 * tt)) * 0.4 + paper(0.9) * 0.8
save("sfx_fax", fade(fax * env(len(tt), 0.05, 0.6, 1.5), 0.02, 0.15), 0.6)

tt = t(0.45)
sweep = noise(0.45)
whoosh = np.zeros_like(sweep)
for i, (lo, hi) in enumerate(((300, 900), (600, 1800), (1200, 3600))):
    whoosh += bp(sweep, lo, hi) * np.sin(np.pi * np.clip(tt / 0.45 * 3 - i, 0, 1)) ** 2
save("sfx_whoosh", fade(whoosh), 0.45)

print(sorted(os.listdir(OUT)))


# ---------------------------------------------------------------- v2: softer sounds (no "trrr")
def pen_stroke(sec, lo=1800, hi=6500, level=1.0):
    n = int(sec * SR)
    tt = np.arange(n) / SR
    x = bp(noise(sec), lo, hi)
    shape = np.sin(np.pi * np.clip(tt / sec, 0, 1)) ** 0.8          # smooth in and out, no grains
    wobble = 0.85 + 0.15 * np.sin(2 * np.pi * 3 * tt)                # hand pressure
    return x * shape * wobble * level


# cross-out: two quick pen strokes over paper
s1 = pen_stroke(0.28)
s2 = pen_stroke(0.18, 2200, 7000, 0.8)
found = np.zeros(int(0.6 * SR))
found[:len(s1)] += s1
o = int(0.22 * SR)
found[o:o + len(s2)] += s2
found += lp(noise(0.6), 900) * env(len(found), 0.01, 0.25) * 0.15  # paper body
save("sfx_found", fade(found), 0.5)

# a single soft pen touch for each written letter
save("sfx_scratch", fade(pen_stroke(0.12, 2000, 6000)), 0.3)

# fax replaced by a soft paper slide
tt = t(0.8)
slide = bp(noise(0.8), 250, 1400) * 0.7 + bp(noise(0.8), 1400, 4500) * 0.35
slide *= np.sin(np.pi * np.clip(tt / 0.8, 0, 1)) ** 1.2
save("sfx_fax", fade(slide, 0.02, 0.15), 0.45)
