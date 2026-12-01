#!/usr/bin/env python3
"""Procedural audio for Ashfall Vigil.

Every clip is synthesised from scratch (shaped noise, modal partials, additive and spectral pads,
feedback-delay reverb) using numpy and the standard `wave` module only, then written as 44.1 kHz
16-bit WAV into Assets/Resources/Audio.

    python3 gen_audio.py            # build everything, then verify
    python3 gen_audio.py hit step   # rebuild only ids starting with these names
    python3 gen_audio.py --verify   # only re-read and report the files on disk
"""
import os
import sys
import time
import wave
import zlib

import numpy as np

SR = 44100
ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
OUT = os.path.join(ROOT, "Assets", "Resources", "Audio")
TAU = 2.0 * np.pi


# ------------------------------------------------------------------ basics
def rng(seed):
    return np.random.default_rng(seed)


def secs(t):
    return max(1, int(round(t * SR)))


def tt(n):
    return np.arange(n) / SR


def midi(m):
    return 440.0 * 2.0 ** ((m - 69) / 12.0)


def pk(x):
    m = np.max(np.abs(x))
    return x / m if m > 1e-12 else x


def unit(x):
    s = np.std(x)
    return x / s if s > 1e-12 else x


def sat(x, drive):
    return np.tanh(x * drive) / np.tanh(drive)


def tail(x, frac=0.0, t=0.02):
    """Fade the end of a buffer (a fraction of it, or at least `t` seconds) so truncated partials never click."""
    k = min(len(x), max(secs(t), int(len(x) * frac)))
    x[-k:] *= 0.5 + 0.5 * np.cos(np.linspace(0.0, np.pi, k))
    return x


def place(buf, sig, t, gain=1.0):
    i = int(round(t * SR))
    if i < 0 or i >= buf.shape[-1]:
        return
    k = min(len(sig), buf.shape[-1] - i)
    buf[i:i + k] += gain * sig[:k]


def place2(buf, sig, t, gain=1.0, pan=0.0):
    """Equal-power pan into a (2, n) bus; pan is -1 (left) .. 1 (right)."""
    a = (pan + 1.0) * np.pi / 4.0
    place(buf[0], sig, t, gain * np.cos(a) * 1.414)
    place(buf[1], sig, t, gain * np.sin(a) * 1.414)


def fold(y, n):
    """Wrap everything past the loop length back onto the start, so tails cross the loop point."""
    out = y[..., :n].copy()
    rest = y[..., n:]
    while rest.shape[-1] > 0:
        k = min(n, rest.shape[-1])
        out[..., :k] += rest[..., :k]
        rest = rest[..., k:]
    return out


def xfade_loop(x, n, k):
    """(.., n + k) -> (.., n): the overhang is cross-faded (equal power) into the head of the loop."""
    a = np.linspace(0.0, 1.0, k)
    y = x[..., :n].copy()
    y[..., :k] = y[..., :k] * np.sin(a * np.pi / 2) + x[..., n:n + k] * np.cos(a * np.pi / 2)
    return y


# ------------------------------------------------------------------ envelopes
def seg(n, pts, curve=1.0):
    ts, vs = zip(*pts)
    e = np.interp(tt(n), ts, vs)
    return e ** curve if curve != 1.0 else e


def decay(n, tau, attack=0.001):
    t = tt(n)
    a = max(attack, 1.0 / SR)
    return np.minimum(t / a, 1.0) * np.exp(-np.maximum(t - a, 0.0) / tau)


def hump(n, peak=0.4, sharp=2.0):
    x = (np.arange(n) + 0.5) / n
    a = sharp * peak / (1.0 - peak)
    e = x ** a * (1.0 - x) ** sharp
    return e / e.max()


def pwin(n, a, b, fade):
    """Periodic raised-cosine gate over [a, b] seconds; neighbouring gates sum to one."""
    length = n / SR
    c, half = 0.5 * (a + b), 0.5 * (b - a)
    d = np.abs((tt(n) - c + length / 2) % length - length / 2) - (half - fade / 2)
    return 0.5 + 0.5 * np.cos(np.pi * np.clip(d / fade, 0.0, 1.0))


# ------------------------------------------------------------------ spectral shaping
# Filters are analog Butterworth / resonator transfer functions sampled on the FFT grid: complex, so the
# result is causal (no pre-ringing ahead of a transient) without any per-sample Python loop.
def m_lp(fc, o=2):
    def tf(f):
        s = 1j * f / fc
        return 1.0 / (1.0 + s) if o == 1 else 1.0 / (s * s + 1.41421356 * s + 1.0)
    return tf


def m_hp(fc, o=2):
    def tf(f):
        s = 1j * f / fc
        return s / (1.0 + s) if o == 1 else s * s / (s * s + 1.41421356 * s + 1.0)
    return tf


def m_bp(lo, hi, o=2):
    return lambda f: m_hp(lo, o)(f) * m_lp(hi, o)(f)


def m_res(f0, q):
    """Two-pole band-pass resonance with unity gain at f0."""
    def tf(f):
        s = 1j * f / f0
        return (s / q) / (s * s + s / q + 1.0)
    return tf


def _pow2(n):
    return 1 << (max(n, 2) - 1).bit_length()


def shape(x, tf, circular=False):
    """Apply a transfer function in the frequency domain; circular=True wraps the tail (loops and noise)."""
    n = len(x)
    m = n if circular else _pow2(n + SR // 4)
    h = tf(np.fft.rfftfreq(m, 1.0 / SR))
    return np.fft.irfft(np.fft.rfft(x, m) * h, m)[:n]


def lp(x, fc, o=2):
    return shape(x, m_lp(fc, o))


def hp(x, fc, o=2):
    return shape(x, m_hp(fc, o))


def bp(x, lo, hi, o=2):
    return shape(x, m_bp(lo, hi, o))


def res(x, f0, q):
    return shape(x, m_res(f0, q))


def colored(n, r, mag):
    return unit(shape(r.standard_normal(n), mag, circular=True))


def nz(n, r, lo, hi, o=2):
    """Unit-variance band-limited noise."""
    return colored(n, r, m_bp(lo, hi, o))


def smooth(n, r, rate):
    """Slow zero-mean random control signal with roughly unit variance."""
    def mag(f):
        h = m_lp(rate, 2)(f)
        h[0] = 0.0
        return h
    return colored(n, r, mag)


def band_noise(n, r, fc, bw):
    """Noise band with a moving centre: complex low-passed noise shifted up by a swept carrier."""
    z = r.standard_normal(n) + 1j * r.standard_normal(n)
    f = np.fft.fftfreq(n, 1.0 / SR)
    z = np.fft.ifft(np.fft.fft(z) / np.sqrt(1.0 + (np.abs(f) / (bw / 2.0)) ** 4))
    ph = TAU * np.cumsum(np.broadcast_to(np.asarray(fc, float), (n,))) / SR
    return unit(np.real(z * np.exp(1j * ph)))


def warp(x, speed):
    """Read x at a varying speed (constant-Q pitch sweep of whatever is in x)."""
    pos = np.cumsum(speed)
    return np.interp(pos, np.arange(len(x)), x)


def svf_bp(x, fc, q):
    """Time-varying band-pass (trapezoidal state-variable filter) for moving formants."""
    n = len(x)
    g = np.tan(np.pi * np.clip(np.broadcast_to(np.asarray(fc, float), (n,)), 20.0, SR * 0.45) / SR)
    k = 1.0 / q
    a1 = 1.0 / (1.0 + g * (g + k))
    a2 = g * a1
    a3 = g * a2
    xs, l1, l2, l3 = x.tolist(), a1.tolist(), a2.tolist(), a3.tolist()
    out = [0.0] * n
    ic1 = ic2 = 0.0
    for i in range(n):
        v3 = xs[i] - ic2
        v1 = l1[i] * ic1 + l2[i] * v3
        v2 = ic2 + l2[i] * ic1 + l3[i] * v3
        ic1 = 2.0 * v1 - ic1
        ic2 = 2.0 * v2 - ic2
        out[i] = v1
    return np.array(out) * k


# ------------------------------------------------------------------ reverb (feedback delays, no convolution)
def _comb(x, d, g, damp):
    """Feedback comb with a two-tap low-pass in the loop, evaluated one delay-length block at a time."""
    n = len(x)
    y = np.zeros(n + 1)
    if d >= n:
        return y[1:]
    y[1 + d:] = x[:n - d]
    for s in range(d, n, d):
        e = min(s + d, n)
        y[1 + s:1 + e] += g * ((1.0 - damp) * y[1 + s - d:1 + e - d] + damp * y[s - d:e - d])
    return y[1:]


def _allpass(x, d, g):
    n = len(x)
    y = -g * x
    if d >= n:
        return y
    y[d:] += x[:n - d]
    for s in range(d, n, d):
        e = min(s + d, n)
        y[s:e] += g * y[s - d:e - d]
    return y


def rev_wet(x, rt, size=1.0, damp=0.25, seed=1, pre=0.008):
    """Wet-only mono reverb: early taps + 8 parallel damped combs + 4 series all-passes."""
    r = rng(5000 + seed)
    n = len(x)
    acc = np.zeros(n)
    base = np.array([0.0297, 0.0371, 0.0411, 0.0437, 0.0313, 0.0479, 0.0353, 0.0269]) * size
    for b in base:
        d = secs(b * r.uniform(0.94, 1.06)) | 1
        g = 10.0 ** (-3.0 * d / (rt * SR))
        acc += _comb(x, d, g, damp) * np.sqrt(1.0 - g * g)
    acc /= np.sqrt(len(base))
    for ap, g in ((0.0050, 0.6), (0.0017, 0.6), (0.0113, 0.55), (0.0079, 0.5)):
        acc = _allpass(acc, secs(ap * size * r.uniform(0.9, 1.1)), g)
    early = np.zeros(n)
    for _ in range(6):
        d = secs(r.uniform(0.004, 0.045) * size)
        if d < n:
            early[d:] += x[:n - d] * r.uniform(0.2, 0.5) * (1.0 if r.random() < 0.5 else -1.0)
    wet = acc + 0.5 * early
    p = secs(pre)
    out = np.zeros(n)
    if p < n:
        out[p:] = wet[:n - p]
    return shape(out, m_bp(140.0, 7000.0, 1))


def reverb(x, rt, mix, size=1.0, damp=0.25, seed=1):
    """Dry + wet, padded so the tail survives. The dry end is faded so a still-ringing partial cannot click."""
    x = x.copy()
    k = min(len(x), secs(0.03))
    x[-k:] *= np.linspace(1.0, 0.0, k)
    xp = np.concatenate([x, np.zeros(secs(rt * 1.15 + 0.05))])
    return xp + mix * rev_wet(xp, rt, size, damp, seed)


def rev2(x, rt, size=1.0, damp=0.25, seed=1):
    """Stereo wet signal for a (2, n) bus, with a little cross-feed so hard-panned hits fill the room."""
    return np.stack([rev_wet(x[0] + 0.35 * x[1], rt, size, damp, seed),
                     rev_wet(x[1] + 0.35 * x[0], rt, size, damp, seed + 17)])


# ------------------------------------------------------------------ building blocks
def modal(n, freqs, amps, taus, r, detune=0.0, attack=0.0005):
    """Sum of exponentially decaying partials; `detune` adds a close twin per partial for beating."""
    out = np.zeros(n)
    for f, a, tau in zip(freqs, amps, taus):
        if f >= SR * 0.45:
            continue
        k = min(n, secs(tau * 9.0))
        t = tt(k)
        s = np.sin(TAU * f * t + r.uniform(0, TAU))
        if detune > 0.0:
            s = 0.6 * s + 0.4 * np.sin(TAU * f * (1.0 + r.uniform(-detune, detune)) * t + r.uniform(0, TAU))
        out[:k] += a * s * np.exp(-t / tau)
    k = min(n, secs(attack))
    out[:k] *= np.linspace(0.0, 1.0, k)
    return tail(out)


METAL = np.array([1.0, 1.58, 2.24, 2.76, 3.47, 4.2, 5.4, 6.3, 7.9, 8.93, 10.7, 13.3])
WOOD = np.array([1.0, 2.05, 3.3, 4.85, 6.6])


def metal(n, f0, tau0, r, count=10, bright=0.6, detune=0.004):
    """Inharmonic ring of struck iron or steel."""
    ratios = METAL[:count] * (1.0 + r.uniform(-0.03, 0.03, count))
    amps = r.uniform(0.4, 1.0, count) / np.arange(1, count + 1) ** bright
    taus = tau0 * ratios ** -0.7 * r.uniform(0.7, 1.2, count)
    return modal(n, f0 * ratios, amps, taus, r, detune)


def wood(n, f0, tau0, r):
    """Heavily damped plank modes."""
    ratios = WOOD * (1.0 + r.uniform(-0.05, 0.05, len(WOOD)))
    amps = r.uniform(0.5, 1.0, len(WOOD)) / np.arange(1, len(WOOD) + 1)
    return modal(n, f0 * ratios, amps, tau0 * ratios ** -0.5, r)


def thump(n, f0, f1, tau, sweep=0.03, drive=1.5, attack=0.002):
    """Pitch-dropping sine body of an impact."""
    t = tt(n)
    f = f1 + (f0 - f1) * np.exp(-t / sweep)
    return tail(sat(np.sin(TAU * np.cumsum(f) / SR) * decay(n, tau, attack), drive))


def grains(n, r, times, amps, lo, hi, tau=(0.0008, 0.004)):
    """Scatter of tiny noise ticks (gravel, splinters, mail)."""
    out = np.zeros(n)
    for t0, a in zip(times, amps):
        k = secs(r.uniform(*tau) * 6.0)
        place(out, r.standard_normal(k) * np.exp(-np.arange(k) / (k / 6.0)), t0, a)
    return bp(out, lo, hi)


def creak(n, r, f, resonances, jitter=0.18):
    """Stick-slip pulse train through body resonances: wood, leather or iron groans."""
    f = np.broadcast_to(np.asarray(f, float), (n,))
    j = 1.0 + jitter * smooth(n, r, 28.0) + 0.5 * jitter * smooth(n, r, 4.0)
    ph = np.cumsum(f * np.maximum(j, 0.2)) / SR
    saw = 2.0 * (ph % 1.0) - 1.0
    exc = np.diff(saw, prepend=saw[0]) + 0.015 * r.standard_normal(n)
    out = np.zeros(n)
    for f0, q, g in resonances:
        out += g * res(exc, f0, q)
    return pk(out)


def tone(n, f, r, harm=10, rolloff=1.4, voices=3, cents=8.0, vib_rate=0.0, vib_depth=0.0, max_f=12000.0):
    """Small detuned ensemble of additive saw-like voices (string section colour)."""
    t = tt(n)
    f = np.broadcast_to(np.asarray(f, float), (n,))
    out = np.zeros(n)
    for _ in range(voices):
        fv = f * 2.0 ** (r.uniform(-cents, cents) / 1200.0)
        if vib_depth > 0.0:
            fv = fv * (1.0 + vib_depth * np.sin(TAU * vib_rate * r.uniform(0.9, 1.1) * t + r.uniform(0, TAU)))
        ph = TAU * np.cumsum(fv) / SR
        for k in range(1, harm + 1):
            if np.max(fv) * k > max_f:
                break
            out += np.sin(k * ph + r.uniform(0, TAU)) / k ** rolloff
    return pk(out)


def pluck(f, r, dur=4.0):
    """Harp-like plucked string: harmonic comb from the pluck point, upper partials die first."""
    n = secs(dur)
    t = tt(n)
    out = np.zeros(n)
    p = r.uniform(0.18, 0.3)
    for k in range(1, 16):
        fk = f * k * np.sqrt(1.0 + 0.00025 * k * k)
        if fk > 9000.0:
            break
        a = abs(np.sin(np.pi * k * p)) / k ** 1.3
        tau = 1.5 * (220.0 / f) ** 0.4 / k ** 0.75
        out += a * np.sin(TAU * fk * t + r.uniform(0, TAU)) * np.exp(-t / tau)
    k = secs(0.003)
    out[:k] *= np.linspace(0.0, 1.0, k)
    return tail(pk(out), 0.3)


BELL_RATIOS = np.array([0.5, 1.0, 1.19, 1.5, 2.0, 2.51, 2.66, 3.01, 4.1, 5.43, 6.8, 8.3, 9.9, 11.8])
BELL_AMPS = np.array([0.5, 1.0, 0.7, 0.3, 0.6, 0.25, 0.2, 0.2, 0.14, 0.1, 0.07, 0.05, 0.035, 0.025])
BELL_TAUS = np.array([3.0, 2.2, 1.8, 1.2, 1.0, 0.7, 0.6, 0.5, 0.3, 0.2, 0.14, 0.1, 0.07, 0.05])


def bell(f, r, dur=6.0, scale=1.0, attack=0.004):
    """Church-bell partial set (hum, prime, tierce, quint, nominal...) with beating twins."""
    return tail(pk(modal(secs(dur), f * BELL_RATIOS, BELL_AMPS, BELL_TAUS * scale, r, detune=0.0012, attack=attack)), 0.3)


def padsynth(n, notes, r, harm_amp, bw_cents=18.0, max_f=9000.0):
    """Spectral pad: each harmonic is a Gaussian band of random-phase bins, so the result loops exactly."""
    m = n // 2 + 1
    spec = np.zeros(m)
    fbin = SR / n
    for note, gain in notes:
        f0 = midi(note)
        k = 1
        while f0 * k < max_f:
            fk = f0 * k
            a = gain * harm_amp(k, fk)
            if a > 1e-5:
                sigma = max((2.0 ** (bw_cents / 1200.0) - 1.0) * fk / (2.0 * fbin), 1.0)
                c = fk / fbin
                lo, hi = max(1, int(c - 4 * sigma)), min(m - 1, int(c + 4 * sigma) + 1)
                idx = np.arange(lo, hi)
                spec[lo:hi] += a * np.exp(-0.5 * ((idx - c) / sigma) ** 2) / np.sqrt(sigma)
            k += 1
    return unit(np.fft.irfft(spec * np.exp(1j * r.uniform(0, TAU, m)), n))


def finish(x, peak_db=-3.0, trim_db=-52.0, fade=0.012, maxlen=None):
    """DC-block, trim the dead tail, fade the ends and normalise."""
    x = hp(x, 20.0)
    if maxlen is not None:
        x = x[:secs(maxlen)]
    p = np.max(np.abs(x))
    live = np.nonzero(np.abs(x) > p * 10.0 ** (trim_db / 20.0))[0]
    x = x[:min(len(x), live[-1] + secs(0.03))].copy()
    k = min(secs(fade), len(x))
    x[-k:] *= np.linspace(1.0, 0.0, k)
    x[:22] *= np.linspace(0.0, 1.0, 22)
    return x * (10.0 ** (peak_db / 20.0) / np.max(np.abs(x)))


# ------------------------------------------------------------------ combat
def g_swing(seed, pitch=1.0, dur=0.26, heavy=False):
    r = rng(seed)
    n = secs(dur)
    x = (np.arange(n) + 0.5) / n
    base = (380.0 if heavy else 820.0) * pitch
    # Constant-Q noise read at a bell-shaped speed gives the doppler-like rise and fall of a passing blade.
    src = colored(n * 4, r, lambda f: m_res(base, 1.0)(f) + 0.3 * m_res(base * 3.3, 1.6)(f))
    body = warp(src, 0.6 + 1.7 * np.exp(-((x - 0.5) / 0.22) ** 2))
    env = hump(n, 0.46, 2.2)
    out = pk(body * env)
    edge = pitch * ((700.0 if heavy else 1500.0) + (1500.0 if heavy else 2600.0) * np.exp(-((x - 0.5) / 0.2) ** 2))
    out += 0.3 * pk(band_noise(n, r, edge, 160.0 if heavy else 240.0) * env ** 2)
    out += (0.2 if heavy else 0.3) * pk(nz(n, r, 3500, 11000) * env ** 1.5)
    if heavy:
        out += 0.7 * pk(band_noise(n, r, 70.0 + 110.0 * np.exp(-((x - 0.5) / 0.25) ** 2), 70.0) * env)
    out = hp(out, 60.0 if heavy else 150.0)
    return finish(reverb(out, 0.18, 0.06, size=0.5, seed=seed), trim_db=-40.0, fade=0.02)


def g_hit(seed, pitch=1.0, heavy=False):
    r = rng(seed)
    n = secs(1.0 if heavy else 0.7)
    if heavy:
        out = 0.6 * thump(n, 135 * pitch, 62 * pitch, 0.11, sweep=0.04, drive=2.2)
        out += 0.6 * pk(nz(n, r, 70, 520) * decay(n, 0.07, 0.001))
        out += 1.0 * pk(nz(n, r, 300, 3000) * decay(n, 0.06, 0.0006))
        out += 0.95 * pk(metal(n, r.uniform(560, 720) * pitch, 0.2, r, count=11, bright=0.5))
        out += 0.35 * pk(metal(n, r.uniform(1500, 1900) * pitch, 0.07, r, count=6))
    else:
        out = 0.5 * thump(n, 160 * pitch, 72 * pitch, 0.06)
        out += 0.5 * pk(nz(n, r, 90, 700) * decay(n, 0.035, 0.001))
        out += 0.95 * pk(nz(n, r, 700, 4200) * decay(n, 0.024, 0.0006))
        out += 0.8 * pk(metal(n, r.uniform(1150, 1500) * pitch, 0.11, r, count=10))
    out += 0.6 * pk(nz(n, r, 3000, 12000) * decay(n, 0.0025, 0.0002))
    # A few links of mail settling just after the blow.
    ts = 0.02 + 0.12 * r.random(6) ** 1.5
    out += 0.16 * pk(grains(n, r, ts, r.uniform(0.3, 1.0, 6), 3500, 10000))
    out = sat(out * 1.2, 2.0)
    return finish(reverb(out, 0.4 if heavy else 0.3, 0.12, size=0.7, seed=seed))


def g_block(seed, pitch=1.0):
    r = rng(seed)
    n = secs(0.85)
    out = pk(wood(n, 250 * pitch * r.uniform(0.93, 1.07), 0.045, r))
    out += 0.7 * pk(wood(n, 540 * pitch * r.uniform(0.9, 1.1), 0.028, r))
    out += 0.6 * pk(nz(n, r, 120, 1400) * decay(n, 0.018, 0.0008))
    out += 0.6 * pk(nz(n, r, 1500, 6000) * decay(n, 0.005, 0.0003))
    out += 0.35 * thump(n, 145 * pitch, 80 * pitch, 0.045)
    out += 0.16 * pk(metal(n, 1900 * pitch, 0.05, r, count=6))
    # Rattle: boards and iron fittings bouncing, each gap shorter than the last.
    t0, gap, amp = 0.055, r.uniform(0.045, 0.06), 0.6
    for _ in range(int(r.integers(4, 7))):
        k = secs(0.12)
        tick = pk(wood(k, r.uniform(320, 520) * pitch, 0.018, r))
        tick += 0.5 * pk(nz(k, r, 1200, 5000) * decay(k, 0.004, 0.0004))
        tick += 0.3 * pk(metal(k, r.uniform(2400, 3600), 0.02, r, count=4))
        place(out, tick, t0, amp)
        t0 += gap
        gap *= r.uniform(0.62, 0.78)
        amp *= 0.68
    out = sat(out, 1.6)
    return finish(reverb(out, 0.3, 0.1, size=0.6, seed=seed))


def g_parry(seed=310):
    r = rng(seed)
    n = secs(2.4)
    out = pk(metal(n, 1750.0, 0.55, r, count=12, bright=0.35, detune=0.006))
    out += 0.5 * pk(metal(n, 2620.0, 0.35, r, count=10, bright=0.4, detune=0.006))
    out += 0.8 * pk(nz(n, r, 2000, 14000) * decay(n, 0.004, 0.0002))
    out += 0.3 * thump(n, 320, 180, 0.03)
    k = secs(0.09)
    scrape = band_noise(k, r, np.linspace(3500, 8200, k), 1500.0) * hump(k, 0.3, 2.0)
    place(out, pk(scrape), 0.004, 0.35)
    out = hp(sat(out, 1.3), 250.0)
    return finish(reverb(out, 0.9, 0.18, size=1.0, seed=seed), trim_db=-44.0, fade=0.12)


def g_guard_break(seed=320):
    r = rng(seed)
    n = secs(1.3)
    out = np.zeros(n)
    for t0, a in ((0.0, 1.0), (0.017, 0.6), (0.041, 0.8)):
        k = secs(0.2)
        crack = pk(nz(k, r, 300, 9000) * decay(k, 0.012, 0.0003)) + 0.8 * pk(wood(k, r.uniform(300, 600), 0.03, r))
        place(out, crack, t0, a * 1.5)
    ts = 0.02 + 0.18 * r.random(18) ** 1.3
    out += 0.5 * pk(grains(n, r, ts, r.uniform(0.2, 1.0, 18), 1500, 8000))
    # The low drop: a guard giving way.
    t = tt(n)
    f = 52.0 + 130.0 * np.exp(-t / 0.16)
    drop = np.sin(TAU * np.cumsum(f) / SR) * decay(n, 0.28, 0.012)
    place(out, sat(drop, 2.5), 0.03, 0.5)
    out += 0.25 * pk(nz(n, r, 45, 160) * decay(n, 0.3, 0.02))
    place(out, pk(metal(secs(0.9), 800.0, 0.15, r, count=9)), 0.02, 0.4)
    out = sat(out, 1.8)
    return finish(reverb(out, 0.5, 0.15, size=0.9, seed=seed))


# ------------------------------------------------------------------ movement and interaction
def g_step(seed, pitch=1.0):
    r = rng(seed)
    n = secs(0.3)
    out = 0.5 * thump(n, 115 * pitch, 65 * pitch, 0.03, sweep=0.02)
    out += 0.8 * pk(nz(n, r, 70, 420) * decay(n, 0.03, 0.003))
    out += 0.5 * pk(nz(n, r, 500, 2500) * decay(n, 0.04, 0.008))
    k = secs(0.15)
    toe = pk(nz(k, r, 100, 600) * decay(k, 0.025, 0.004)) + 0.4 * pk(nz(k, r, 800, 3000) * decay(k, 0.02, 0.004))
    place(out, toe, r.uniform(0.05, 0.07), 0.45)
    cnt = int(r.integers(14, 22))
    ts = 0.003 + 0.13 * r.random(cnt) ** 1.4
    out += 0.7 * pk(grains(n, r, ts, r.uniform(0.2, 1.0, cnt) * (1.0 - ts / 0.16), 1400 * pitch, 7000))
    return finish(lp(out, 6000.0), peak_db=-12.0)


def g_roll(seed, pitch=1.0):
    r = rng(seed)
    n = secs(0.95)
    sweep = seg(n, [(0, 0), (0.08, 0.7), (0.3, 1.0), (0.55, 0.5), (0.75, 0.0), (0.95, 0.0)])
    rough = 0.35 + np.abs(smooth(n, r, 22.0))
    out = 0.5 * pk(nz(n, r, 1200 * pitch, 6500) * sweep * rough)
    out += 0.35 * pk(nz(n, r, 300, 1200) * sweep * (0.35 + np.abs(smooth(n, r, 14.0))))
    out += 0.3 * pk(nz(n, r, 200, 900) * seg(n, [(0, 0), (0.2, 0), (0.3, 1), (0.5, 0.4), (0.6, 0), (0.95, 0)]))
    for _ in range(int(r.integers(5, 8))):
        k = secs(0.2)
        place(out, pk(metal(k, r.uniform(1400, 3200) * pitch, 0.035, r, count=5)), r.uniform(0.08, 0.6), r.uniform(0.12, 0.28))
    ts = r.uniform(0.1, 0.62, 30)
    out += 0.16 * pk(grains(n, r, ts, r.uniform(0.2, 1.0, 30), 4000, 9500))
    for t0, a, f in ((0.22, 1.0, 125.0), (0.47, 0.55, 110.0)):
        k = secs(0.4)
        thud = thump(k, f * pitch, f * 0.52 * pitch, 0.06, drive=1.8) + 0.9 * pk(nz(k, r, 70, 500) * decay(k, 0.045, 0.003))
        place(out, thud, t0 + r.uniform(-0.01, 0.01), a * 0.55)
    return finish(reverb(sat(out, 1.4), 0.3, 0.08, size=0.6, seed=seed))


def g_drink(seed=400):
    r = rng(seed)
    n = secs(2.3)
    out = np.zeros(n)
    for t0 in (0.06, 0.40, 0.73):
        k = secs(0.25)
        gulp = 0.45 * pk(nz(k, r, 250, 900) * seg(k, [(0, 0), (0.025, 1), (0.07, 0.3), (0.11, 0), (0.25, 0)]))
        gulp += 0.4 * thump(k, 150, 95, 0.04)
        for dt, f0 in ((0.02, r.uniform(260, 340)), (0.085, r.uniform(380, 470))):
            kb = secs(0.14)
            tb = tt(kb)
            f = f0 * (1.0 + 0.9 * (1.0 - np.exp(-tb / 0.03)))
            place(gulp, np.sin(TAU * np.cumsum(f) / SR) * decay(kb, 0.028, 0.004), dt, 0.9)
        place(out, gulp, t0 + r.uniform(-0.01, 0.01), 0.9)
    slosh = nz(n, r, 400, 2500) * (0.4 + np.abs(smooth(n, r, 13.0))) * seg(n, [(0, 0.4), (0.9, 0.6), (1.1, 0), (2.3, 0)])
    out += 0.07 * pk(slosh)
    out = reverb(out, 0.25, 0.06, size=0.5, seed=seed)
    # Shimmer: the draught taking hold.
    sh = np.zeros(n)
    ratios = [1, 9 / 8, 5 / 4, 3 / 2, 5 / 3, 2, 9 / 4, 5 / 2, 3, 10 / 3, 4, 9 / 2]
    for i, ratio in enumerate(ratios):
        k = secs(0.9)
        tb = tt(k)
        f = 1174.66 * ratio
        note = (np.sin(TAU * f * tb) + 0.3 * np.sin(TAU * f * 2.76 * tb + 1.0)) * decay(k, 0.2, 0.008)
        place(sh, note, 0.98 + 0.062 * i + r.uniform(-0.012, 0.012), 0.5 + 0.5 * np.sin(np.pi * (i + 0.5) / len(ratios)))
    air = nz(n, r, 2500, 7000) * seg(n, [(0, 0), (0.9, 0), (1.3, 1), (1.7, 0.6), (2.2, 0), (2.3, 0)])
    sh = 0.4 * pk(sh) + 0.04 * pk(air)
    sh = reverb(sh, 1.2, 0.4, size=1.1, seed=seed + 1)
    m = max(len(out), len(sh))
    mix = np.zeros(m)
    mix[:len(out)] += out
    mix[:len(sh)] += sh
    return finish(mix, trim_db=-50.0, fade=0.1)


def g_pickup(seed=410):
    r = rng(seed)
    n = secs(1.5)
    out = np.zeros(n)
    for f, t0, a in ((1174.66, 0.0, 0.7), (1760.0, 0.055, 0.8), (2349.32, 0.11, 1.0), (2959.96, 0.175, 0.7)):
        note = modal(secs(1.2), f * np.array([1.0, 2.0, 2.76, 5.4]), [1.0, 0.25, 0.35, 0.12], [0.42, 0.28, 0.2, 0.08], r,
                     detune=0.001, attack=0.002)
        place(out, pk(note), t0, a)
    ts = r.uniform(0.0, 0.3, 10)
    out += 0.06 * pk(grains(n, r, ts, r.uniform(0.3, 1.0, 10), 5000, 11000))
    return finish(reverb(lp(out, 9000.0), 1.0, 0.3, size=1.0, seed=seed), trim_db=-50.0, fade=0.1)


def g_level_up(seed=420):
    r = rng(seed)
    n = secs(3.6)
    t = tt(n)
    out = np.zeros(n)
    voices = ((50, 0.0, 1.0), (57, 0.15, 0.9), (62, 0.3, 0.9), (66, 0.5, 0.8), (69, 0.7, 0.7),
              (74, 0.95, 0.6), (78, 1.15, 0.45), (81, 1.3, 0.35), (86, 1.45, 0.25))
    for note, on, g in voices:
        v = tone(n, midi(note), r, harm=9, rolloff=1.6, voices=3, cents=7.0, vib_rate=5.0, vib_depth=0.002)
        env = np.clip((t - on) / 0.8, 0.0, 1.0) ** 1.5 * np.exp(-np.maximum(t - 1.9, 0.0) / 0.6)
        out += g * v * env
    out = pk(out)
    # The swell brightens as it rises.
    bright = seg(n, [(0, 0.0), (1.7, 1.0), (3.6, 0.4)])
    out = (lp(out, 700.0) * (1.0 - bright) + lp(out, 4500.0) * bright) * seg(n, [(0, 1), (2.8, 1), (3.6, 0)])
    out += 0.3 * np.sin(TAU * midi(38) * t) * seg(n, [(0, 0), (1.4, 1), (2.2, 0.6), (3.4, 0), (3.6, 0)])
    place(out, bell(midi(86), r, dur=2.0, scale=0.35), 1.62, 0.3)
    ts = 1.6 + r.uniform(0.0, 0.5, 14)
    out += 0.05 * pk(grains(n, r, ts, r.uniform(0.3, 1.0, 14), 5000, 11000))
    return finish(reverb(out, 1.8, 0.35, size=1.3, seed=seed), trim_db=-48.0, fade=0.25, maxlen=4.2)


def fire_bed(n, r):
    roar = nz(n, r, 35, 420, 1) * (0.65 + 0.35 * np.clip(smooth(n, r, 8.0), -1.5, 1.5))
    mid = nz(n, r, 300, 1600, 1) * (0.5 + 0.3 * np.clip(smooth(n, r, 3.0), -1.5, 1.5))
    hiss = nz(n, r, 1800, 8000, 1) * (0.5 + 0.3 * np.clip(smooth(n, r, 5.0), -1.5, 1.5))
    return roar + 0.45 * mid + 0.18 * hiss


def crackles(n, r, times, lo=1200.0, hi=9000.0):
    """Sap pops and snaps: heavy-tailed loudness, each with its own colour."""
    out = np.zeros(n)
    for t0 in times:
        a = min(0.04 + 0.07 * r.pareto(1.5), 1.0)
        tau = r.uniform(0.0003, 0.002) * (1.0 + 2.0 * a)
        k = secs(tau * 7.0)
        t = tt(k)
        fr = lo * (hi / lo) ** r.random()
        g = (0.6 * np.sin(TAU * fr * t + r.uniform(0, TAU)) + 0.5 * r.standard_normal(k)) * np.exp(-t / tau)
        if a > 0.45:
            tb = tt(secs(0.05))
            place(out, np.sin(TAU * r.uniform(350, 900) * tb) * np.exp(-tb / 0.007), t0, 0.6 * a)
        place(out, g, t0, a)
    return out


def g_kindle(seed=430):
    r = rng(seed)
    n = secs(2.4)
    t = tt(n)
    fc = 150.0 + 380.0 * np.exp(-((t - 0.16) / 0.12) ** 2) + 90.0 * np.exp(-t / 0.6)
    whoomph = band_noise(n, r, fc, 260.0) * decay(n, 0.42, 0.09)
    out = pk(whoomph)
    out += 0.4 * thump(n, 92, 56, 0.22, sweep=0.1, drive=1.6, attack=0.04)
    out += 0.3 * pk(nz(n, r, 800, 5000) * decay(n, 0.3, 0.12))
    burn = seg(n, [(0, 0), (0.1, 0.1), (0.45, 1.0), (1.2, 0.6), (2.2, 0.0), (2.4, 0.0)])
    out += 0.45 * pk(fire_bed(n, r)) * burn
    ts = np.concatenate([0.12 + r.exponential(0.45, 40), r.uniform(0.2, 2.2, 14)])
    ts = ts[ts < 2.25]
    out += 1.0 * pk(crackles(n, r, ts)) * np.interp(t, [0, 0.12, 0.3, 2.4], [0, 0.3, 1.0, 0.5])
    return finish(reverb(sat(out, 1.3), 0.5, 0.1, size=0.9, seed=seed), trim_db=-50.0, fade=0.15, maxlen=2.5)


def g_chest(seed=440):
    r = rng(seed)
    n = secs(1.9)
    out = np.zeros(n)
    for t0, a in ((0.0, 1.0), (0.09, 0.5)):
        k = secs(0.25)
        latch = 0.6 * pk(metal(k, 2300.0 * r.uniform(0.9, 1.1), 0.02, r, count=5)) + 0.4 * thump(k, 240, 150, 0.025)
        latch += 0.5 * pk(nz(k, r, 1000, 6000) * decay(k, 0.003, 0.0003))
        place(out, latch, t0, a * 0.8)
    k = secs(1.05)
    x = np.linspace(0.0, 1.0, k)
    f = 36.0 + 62.0 * x ** 1.3 + 10.0 * np.sin(TAU * 1.7 * x)
    cr = creak(k, r, f, [(420, 9, 1.0), (870, 12, 0.8), (1650, 10, 0.5), (2600, 8, 0.3), (2950, 20, 0.12)])
    cr *= hump(k, 0.55, 1.6) * (0.4 + 0.6 * np.clip(np.abs(smooth(k, r, 7.0)), 0.0, 1.5))
    place(out, pk(cr), 0.22, 1.0)
    k = secs(0.4)
    lid = pk(wood(k, 150.0, 0.06, r)) + 0.8 * thump(k, 112, 70, 0.05) + 0.6 * pk(nz(k, r, 80, 500) * decay(k, 0.03, 0.002))
    place(out, lid, 1.3, 0.5)
    return finish(reverb(sat(out, 1.4), 0.5, 0.14, size=0.9, seed=seed))


def g_break(seed, pitch=1.0):
    r = rng(seed)
    n = secs(1.3)
    out = pk(nz(n, r, 150, 7000) * decay(n, 0.02, 0.0005))
    out += 0.5 * thump(n, 135 * pitch, 62 * pitch, 0.07, drive=2.0)
    out += 0.8 * pk(wood(n, 180 * pitch, 0.06, r))
    cnt = int(r.integers(14, 19))
    for t0 in 0.015 + 0.6 * r.random(cnt) ** 2.2:
        k = secs(0.25)
        plank = pk(wood(k, r.uniform(170, 900) * pitch, r.uniform(0.015, 0.05), r))
        plank += 0.6 * pk(nz(k, r, 800, 6000) * decay(k, 0.006, 0.0004))
        place(out, plank, t0, (1.0 - t0 / 0.7) ** 1.5 * r.uniform(0.3, 1.0) * 0.9)
    ts = 0.01 + 0.5 * r.random(40) ** 1.5
    out += 0.25 * pk(grains(n, r, ts, r.uniform(0.2, 1.0, 40) * (1.0 - ts / 0.6), 2000, 8500))
    out += 0.25 * pk(nz(n, r, 55, 240) * decay(n, 0.12, 0.004))
    return finish(reverb(sat(out, 1.8), 0.4, 0.12, size=0.8, seed=seed))


def g_gate(seed=450):
    r = rng(seed)
    n = secs(2.2)
    body = seg(n, [(0, 0), (0.15, 1), (1.6, 1), (1.72, 0.25), (1.9, 0), (2.2, 0)])
    out = 0.6 * pk(nz(n, r, 45, 170) * (0.6 + 0.4 * np.clip(smooth(n, r, 11.0), -1.5, 1.5)) * body)
    groan = creak(n, r, 52.0 + 14.0 * smooth(n, r, 0.8), [(170, 14, 1.0), (265, 18, 0.9), (540, 22, 0.7), (910, 16, 0.4), (1430, 12, 0.25)])
    out += 0.8 * pk(groan * body * (0.5 + 0.5 * np.clip(np.abs(smooth(n, r, 3.0)), 0.0, 1.5)))
    out += 0.2 * pk(nz(n, r, 700, 2600) * body * (0.4 + np.abs(smooth(n, r, 9.0))))
    t0 = 0.1
    while t0 < 1.66:
        k = secs(0.15)
        link = pk(metal(k, r.uniform(1500, 2600), 0.03, r, count=7)) + 0.5 * pk(nz(k, r, 2500, 9000) * decay(k, 0.003, 0.0003))
        place(out, link, t0, r.uniform(0.25, 0.5))
        t0 += r.uniform(0.065, 0.105)
    for t0 in np.arange(0.2, 1.6, 0.34):
        k = secs(0.3)
        pawl = thump(k, 185, 110, 0.03) + 0.6 * pk(metal(k, 700.0 * r.uniform(0.9, 1.1), 0.04, r, count=6))
        place(out, pawl, t0 + r.uniform(-0.015, 0.015), 0.4)
    k = secs(1.2)
    clunk = 0.8 * thump(k, 112, 56, 0.14, sweep=0.04, drive=2.2) + 0.8 * pk(metal(k, 240.0, 0.3, r, count=9, bright=0.5))
    clunk += 0.7 * pk(nz(k, r, 60, 800) * decay(k, 0.05, 0.001))
    place(out, clunk, 1.7, 1.0)
    return finish(reverb(sat(out, 1.5), 0.9, 0.2, size=1.3, seed=seed), trim_db=-46.0, fade=0.12, maxlen=2.45)


def g_locked(seed=460):
    r = rng(seed)
    n = secs(0.6)
    k = secs(0.3)
    hit = thump(k, 172, 105, 0.035) + 0.7 * pk(nz(k, r, 80, 700) * decay(k, 0.02, 0.0008))
    hit += 0.8 * pk(modal(k, [310, 487, 705, 1130, 1720, 2480], [1, 0.8, 0.6, 0.4, 0.25, 0.12],
                          [0.07, 0.06, 0.045, 0.03, 0.02, 0.012], r))
    hit += 0.3 * pk(nz(k, r, 1500, 5000) * decay(k, 0.003, 0.0003))
    out = np.zeros(n)
    for t0, a in ((0.0, 1.0), (0.085, 0.4), (0.15, 0.2)):
        place(out, hit, t0, a)
    return finish(reverb(lp(sat(out, 1.5), 3500.0), 0.3, 0.1, size=0.7, seed=seed))


# ------------------------------------------------------------------ deaths, stingers, voices
def g_death(seed, pitch=1.0):
    r = rng(seed)
    n = secs(2.3)
    out = np.zeros(n)

    def plate(f):
        k = secs(1.3)
        return pk(metal(k, f * pitch, r.uniform(0.08, 0.2), r, count=9, bright=0.5)) + 0.5 * pk(nz(k, r, 600, 5000) * decay(k, 0.01, 0.0005))

    def thud(f, tau, lo_tau):
        k = secs(1.2)
        return thump(k, f * pitch, f * 0.5 * pitch, tau, drive=2.0) + 0.9 * pk(nz(k, r, 70, 520) * decay(k, lo_tau, 0.002))

    place(out, thud(135, 0.08, 0.05), 0.0, 0.5)
    for _ in range(3):
        place(out, plate(r.uniform(500, 1300)), r.uniform(0.0, 0.04), r.uniform(0.4, 0.6))
    t1 = r.uniform(0.38, 0.46)
    place(out, thud(115, 0.13, 0.07), t1, 0.7)
    for _ in range(5):
        place(out, plate(r.uniform(350, 1600)), t1 + r.uniform(0.0, 0.09), r.uniform(0.5, 0.8))
    ts = t1 + 0.3 * r.random(26) ** 1.4
    out += 0.25 * pk(grains(n, r, ts, r.uniform(0.2, 1.0, 26), 3000, 9500))
    t2 = t1 + r.uniform(0.4, 0.48)
    for _ in range(2):
        place(out, plate(r.uniform(700, 1500)), t2 + r.uniform(0.0, 0.05), 0.28)
    place(out, pk(metal(secs(1.0), 900.0 * pitch, 0.12, r, count=7)), t2 + 0.14, 0.2)
    out += 0.12 * pk(nz(n, r, 1000, 5000) * seg(n, [(0, 0), (0.05, 0.4), (0.3, 1), (t1, 0.3), (t1 + 0.2, 0), (2.3, 0)]))
    out += 0.12 * pk(nz(n, r, 300, 1500) * seg(n, [(0, 0), (t2 - 0.05, 0), (t2 + 0.03, 1), (t2 + 0.2, 0), (2.3, 0)]))
    return finish(reverb(sat(out, 1.5), 0.45, 0.12, size=0.9, seed=seed))


def g_death_toll(seed=500):
    r = rng(seed)
    n = secs(4.6)
    out = np.zeros(n)
    place(out, bell(midi(50), r, dur=4.6, scale=1.5, attack=0.003), 0.0, 1.0)
    out += 0.5 * pk(nz(n, r, 300, 4500) * decay(n, 0.014, 0.0005))
    out += 0.25 * thump(n, 180, midi(38), 0.06)
    out = lp(out, 5000.0)
    return finish(reverb(out, 2.6, 0.25, size=1.6, seed=seed), trim_db=-70.0, fade=1.2, maxlen=4.6)


def g_alert(seed, pitch=1.0, vowel=0):
    r = rng(seed)
    dur = 0.5 if vowel == 0 else 0.58
    n = secs(dur)
    t = tt(n)
    f0 = pitch * np.interp(t, [0, 0.05, dur], [112, 124, 84]) * (1.0 + 0.04 * smooth(n, r, 40.0))
    ph = np.cumsum(f0) / SR
    glot = lp(2.0 * (ph % 1.0) - 1.0, 900.0, 1)
    glot = glot * (1.0 + 0.5 * np.sin(np.pi * ph))  # every other pulse weaker: a rough, pressed voice
    env = seg(n, [(0, 0), (0.035, 1), (0.12, 0.75), (dur * 0.62, 0.15), (dur * 0.9, 0), (dur, 0)])
    src = (0.55 * pk(glot) + 0.45 * pk(nz(n, r, 300, 6000)) * (0.5 + 0.5 * env)) * env
    forms = ([(620, 5, 1.0), (1050, 7, 0.7), (2450, 9, 0.35), (3300, 9, 0.15)] if vowel == 0 else
             [(470, 5, 1.0), (840, 7, 0.65), (2300, 9, 0.3), (3100, 9, 0.12)])
    out = 0.12 * lp(src, 260.0)
    for f, q, g in forms:
        out += g * res(src, f * r.uniform(0.96, 1.04), q)
    return finish(reverb(sat(pk(out) * 1.5, 2.0), 0.25, 0.06, size=0.6, seed=seed))


def g_victory(seed=510):
    r = rng(seed)
    n = secs(5.8)
    t = tt(n)
    out = np.zeros(n)
    # D minor climbing, the third lifting to major at the crest.
    voices = ((38, 0.0, 9.0, 1.0), (45, 0.0, 9.0, 0.9), (50, 0.3, 9.0, 0.9), (53, 0.7, 2.7, 0.8), (57, 1.1, 9.0, 0.8),
              (62, 1.6, 9.0, 0.7), (66, 2.7, 9.0, 0.7), (69, 2.9, 9.0, 0.55), (74, 3.1, 9.0, 0.4), (78, 3.3, 9.0, 0.25))
    for note, on, off, g in voices:
        v = tone(n, midi(note), r, harm=10, rolloff=1.3, voices=4, cents=9.0, vib_rate=5.2, vib_depth=0.003)
        env = np.clip((t - on) / 1.2, 0.0, 1.0)
        env = env * env * (3.0 - 2.0 * env) * np.clip(1.0 - (t - off) / 0.7, 0.0, 1.0)
        out += g * v * env
    out = pk(out)
    master = seg(n, [(0, 0.0), (3.2, 1.0), (4.0, 0.9), (5.6, 0.0), (5.8, 0.0)], curve=1.5)
    bright = seg(n, [(0, 0.0), (3.2, 1.0), (5.8, 0.3)])
    out = (lp(out, 900.0) * (1.0 - bright) + lp(out, 5000.0) * bright) * master
    k = secs(1.6)
    place(out, thump(k, 110, 55, 0.32, sweep=0.05, drive=1.8), 3.15, 0.45)
    place(out, bell(midi(74), r, dur=2.6, scale=0.5), 3.2, 0.22)
    return finish(reverb(out, 2.2, 0.35, size=1.5, seed=seed), trim_db=-50.0, fade=0.5, maxlen=6.0)


def g_boss_rise(seed=600):
    r = rng(seed)
    n = secs(3.4)
    t = tt(n)
    swell = seg(n, [(0, 0.0), (0.1, 0.35), (2.7, 1.0), (3.0, 0.8), (3.4, 0.0)])
    slip = np.clip(0.5 + 0.8 * smooth(n, r, 18.0), 0.0, None) * (0.5 + 0.5 * np.clip(np.abs(smooth(n, r, 2.5)), 0.0, 1.5))
    out = 0.8 * pk(nz(n, r, 90, 900) * slip) * swell
    out += 0.4 * pk(nz(n, r, 900, 3500) * slip ** 2) * swell
    for _ in range(9):
        k = secs(0.3)
        f = r.uniform(140, 220)
        rock = thump(k, f, f * 0.42, 0.04, drive=1.8) + 0.7 * pk(nz(k, r, 100, 900) * decay(k, 0.02, 0.001))
        place(out, rock, r.uniform(0.15, 2.9), r.uniform(0.15, 0.4))
    groan = creak(n, r, 34.0 + 28.0 * (t / 3.4), [(210, 16, 1.0), (380, 20, 0.8), (760, 18, 0.5), (1250, 14, 0.3)])
    out += 0.65 * groan * swell * (0.5 + 0.5 * np.clip(np.abs(smooth(n, r, 2.0)), 0.0, 1.5))
    for t0 in (0.9, 1.7, 2.4):
        place(out, pk(metal(secs(1.0), r.uniform(420, 700), 0.25, r, count=10, bright=0.5)), t0 + r.uniform(-0.05, 0.05), 0.25)
    drone = tone(n, midi(38), r, harm=14, rolloff=1.1, voices=4, cents=10.0)
    drone += 0.5 * tone(n, midi(39), r, harm=10, rolloff=1.2, voices=3, cents=8.0) * np.clip((t - 1.2) / 1.0, 0.0, 1.0)
    drone += 0.3 * tone(n, midi(45), r, harm=8, rolloff=1.3, voices=3, cents=8.0)
    rise = seg(n, [(0, 0.05), (2.6, 1.0), (2.95, 1.0), (3.4, 0.0)], curve=1.6)
    out += 0.6 * pk(lp(drone, 750.0)) * rise
    out += 0.18 * np.sin(TAU * midi(26) * t) * rise
    return finish(reverb(sat(out, 1.6), 1.2, 0.2, size=1.4, seed=seed), trim_db=-46.0, fade=0.2, maxlen=3.7)


def g_boss_roar(seed=610):
    r = rng(seed)
    dur = 2.5
    n = secs(dur)
    t = tt(n)
    env = seg(n, [(0, 0.0), (0.1, 1.0), (0.5, 0.92), (1.5, 0.75), (2.1, 0.3), (2.45, 0.0), (2.5, 0.0)])

    def throat(pitch, fscale, lag):
        f0 = pitch * np.interp(t, [0, 0.22, 0.9, 1.7, 2.5], [62, 98, 88, 70, 48])
        f0 = f0 * (1.0 + 0.05 * smooth(n, r, 35.0) + 0.03 * smooth(n, r, 6.0))
        ph = np.cumsum(f0) / SR
        saw = 2.0 * (ph % 1.0) - 1.0
        src = saw * (1.0 + 0.7 * np.sin(np.pi * ph)) + 0.6 * (2.0 * ((0.5 * ph) % 1.0) - 1.0)
        src = src * (1.0 + 0.45 * np.sin(TAU * 27.0 * t + 2.0 * smooth(n, r, 3.0)))  # growl flutter
        src = 0.7 * pk(lp(src, 1200.0, 1)) + 0.5 * pk(nz(n, r, 200, 7000) * (0.5 + 0.5 * np.abs(saw)))
        f1 = fscale * np.interp(t, [0, 0.3, 1.4, 2.5], [380, 720, 640, 420])
        f2 = fscale * np.interp(t, [0, 0.3, 1.4, 2.5], [900, 1250, 1100, 850])
        y = svf_bp(src, f1, 4.0) + 0.7 * svf_bp(src, f2, 5.0)
        y += 0.35 * res(src, 2500.0 * fscale, 6.0) + 0.2 * res(src, 3500.0 * fscale, 6.0) + 0.2 * lp(src, 220.0)
        y = pk(y) + 0.12 * np.sin(np.pi * ph)
        return np.roll(y * env, secs(lag)) if lag > 0 else y * env

    out = throat(1.0, 1.0, 0.0) + 0.6 * throat(0.72, 0.85, 0.012) + 0.4 * throat(1.42, 1.15, 0.02)
    out = sat(pk(hp(out, 160.0, 1)) * 1.2, 4.0)
    out = lp(out, 6500.0) + 0.3 * lp(out, 180.0)
    return finish(reverb(out, 1.5, 0.22, size=1.5, seed=seed), trim_db=-40.0, fade=0.2, maxlen=3.0)


def g_slam(seed, pitch=1.0):
    r = rng(seed)
    n = secs(1.6)
    out = 0.5 * thump(n, 95 * pitch, 43 * pitch, 0.26, sweep=0.06, drive=3.0)
    out += 0.8 * thump(n, 200 * pitch, 82 * pitch, 0.09, sweep=0.03, drive=2.0)
    out += 1.0 * pk(nz(n, r, 200, 8000) * decay(n, 0.018, 0.0003))
    out += 0.6 * pk(nz(n, r, 60, 400) * decay(n, 0.18, 0.004))
    ts = 0.03 + 0.9 * r.random(90) ** 1.8
    out += 1.0 * pk(grains(n, r, ts, r.uniform(0.2, 1.0, 90) * (1.0 - ts / 1.0) ** 1.2, 700, 7000, tau=(0.001, 0.006)))
    for _ in range(11):
        k = secs(0.1)
        t0 = 0.06 + 0.8 * r.random() ** 1.5
        place(out, pk(modal(k, r.uniform(400, 1500) * np.array([1.0, 2.3, 3.9]), [1, 0.5, 0.3], [0.008, 0.006, 0.004], r)), t0,
              0.45 * (1.0 - t0))
    out += 0.2 * pk(nz(n, r, 1500, 6000) * decay(n, 0.35, 0.05))
    return finish(reverb(sat(out, 1.5), 0.8, 0.18, size=1.3, seed=seed), trim_db=-50.0, fade=0.08)


# ------------------------------------------------------------------ mount
def g_whistle(seed=700):
    r = rng(seed)
    n = secs(0.8)
    t = tt(n)
    f = np.interp(t, [0, 0.02, 0.06, 0.2, 0.235, 0.25, 0.3, 0.55, 0.64, 0.8], [1450, 1500, 1780, 1800, 1800, 1950, 2360, 2380, 2250, 2250])
    amp = np.interp(t, [0, 0.015, 0.05, 0.17, 0.205, 0.235, 0.27, 0.5, 0.63, 0.66, 0.8], [0, 0, 0.8, 0.85, 0, 0, 1.0, 0.9, 0.0, 0, 0])
    ph = TAU * np.cumsum(f * (1.0 + 0.004 * np.sin(TAU * 6.0 * t))) / SR
    out = (np.sin(ph) + 0.06 * np.sin(2.0 * ph)) * (1.0 + 0.08 * smooth(n, r, 20.0))
    out += 0.16 * band_noise(n, r, f, 350.0) + 0.02 * nz(n, r, 2000, 9000)
    return finish(reverb(out * amp, 0.7, 0.16, size=1.0, seed=seed), trim_db=-46.0, fade=0.08)


def g_whinny(seed=710):
    r = rng(seed)
    dur = 1.7
    n = secs(dur)
    t = tt(n)
    f0 = np.interp(t, [0, 0.10, 0.40, 0.95, 1.4, 1.7], [700, 1350, 1180, 760, 420, 330])
    vr = np.interp(t, [0, 0.3, 1.7], [15.0, 13.0, 8.5]) * (1.0 + 0.18 * smooth(n, r, 3.0))
    vd = np.interp(t, [0, 0.25, 0.8, 1.7], [0.0, 0.03, 0.09, 0.16])
    vph = TAU * np.cumsum(vr) / SR
    f = f0 * (1.0 + vd * (1.0 + 0.3 * smooth(n, r, 5.0)) * np.sin(vph)) * (1.0 + 0.02 * smooth(n, r, 30.0))
    ph = TAU * np.cumsum(f) / SR
    src = np.zeros(n)
    for k in range(1, 15):
        src += (k * f < 16000.0) / k ** 0.8 * np.sin(k * ph + r.uniform(0, TAU))
    src += 0.35 * np.sin(0.5 * ph) * np.interp(t, [0, 0.8, 1.3, 1.7], [0, 0, 1, 1])
    trem = 1.0 - np.interp(t, [0, 0.3, 1.0, 1.7], [0.05, 0.2, 0.55, 0.8]) * (0.5 + 0.5 * np.sin(vph + 1.2))
    src = pk(src) * (1.0 + 0.3 * smooth(n, r, 70.0)) + 0.28 * nz(n, r, 1500, 9000)
    out = 0.4 * src + 0.8 * res(src, 1150.0, 2.5) + 1.0 * res(src, 2700.0, 3.5) + 0.5 * res(src, 4300.0, 4.0)
    env = np.interp(t, [0, 0.05, 0.18, 1.0, 1.4, 1.62, 1.7], [0, 0.7, 1.0, 0.85, 0.45, 0.1, 0.0])
    out = hp(sat(pk(out) * env * trem * 1.6, 1.8), 250.0)
    return finish(reverb(out, 0.5, 0.1, size=0.9, seed=seed), trim_db=-46.0, fade=0.06)


def g_hoof(seed, pitch=1.0):
    r = rng(seed)
    n = secs(0.3)
    out = 0.8 * thump(n, 130 * pitch, 66 * pitch, 0.04, sweep=0.02, drive=1.8)
    out += 0.8 * pk(nz(n, r, 50, 500) * decay(n, 0.035, 0.002))
    out += 0.35 * pk(wood(n, 640 * pitch, 0.012, r)) + 0.4 * pk(nz(n, r, 700, 2200) * decay(n, 0.008, 0.0008))
    out += 0.06 * pk(nz(n, r, 2000, 7000) * decay(n, 0.03, 0.01))
    return finish(lp(out, 5000.0), peak_db=-5.0)


def g_mount(seed=720):
    r = rng(seed)
    n = secs(1.0)
    out = np.zeros(n)
    leather = [(520, 5, 0.6), (950, 7, 1.0), (1700, 8, 0.8), (3100, 7, 0.4)]
    for t0, dur, a in ((0.0, 0.38, 0.9), (0.5, 0.25, 0.35)):
        k = secs(dur)
        x = np.linspace(0.0, 1.0, k)
        cr = creak(k, r, 28.0 + 44.0 * x ** 1.2, leather, jitter=0.25)
        cr *= hump(k, 0.5, 1.5) * (0.4 + 0.6 * np.clip(np.abs(smooth(k, r, 9.0)), 0.0, 1.5))
        place(out, pk(cr), t0, a)
    out += 0.16 * pk(nz(n, r, 1500, 6000) * seg(n, [(0, 0), (0.15, 1), (0.42, 0.4), (0.55, 0), (1.0, 0)]) * (0.4 + np.abs(smooth(n, r, 16.0))))
    k = secs(0.5)
    seat = 0.7 * thump(k, 110, 62, 0.07, drive=1.8) + 0.8 * pk(nz(k, r, 70, 500) * decay(k, 0.045, 0.003))
    seat += 0.4 * pk(nz(k, r, 600, 2500) * decay(k, 0.012, 0.001))
    place(out, seat, 0.40, 0.6)
    for _ in range(4):
        place(out, pk(metal(secs(0.2), r.uniform(3500, 5500), 0.03, r, count=4)), r.uniform(0.41, 0.6), r.uniform(0.08, 0.16))
    return finish(reverb(sat(out, 1.4), 0.3, 0.08, size=0.6, seed=seed))


# ------------------------------------------------------------------ ambience loops
def g_amb_wind(seed=800):
    r = rng(seed)
    length, over = 20.0, 3.0
    n, k = secs(length), secs(over)
    m = n + k
    gust = np.clip(0.55 + 0.35 * smooth(m, r, 0.18) + 0.15 * smooth(m, r, 0.7), 0.12, 1.3)
    late = np.roll(gust, secs(0.35))

    def layer():
        low = nz(m, r, 25, 180) * (0.5 + 0.5 * gust) * 0.9
        mid = band_noise(m, r, 330.0 + 240.0 * gust + 60.0 * smooth(m, r, 0.4), 320.0) * gust ** 1.3 * 0.8
        howl = band_noise(m, r, 620.0 + 380.0 * late + 50.0 * smooth(m, r, 0.9), 55.0) * np.clip(late - 0.5, 0.0, None) ** 1.2 * 1.1
        hiss = nz(m, r, 1800, 7500) * gust ** 2 * 0.22
        grass = nz(m, r, 3000, 9000) * np.clip(smooth(m, r, 6.0), 0.0, None) * gust ** 2 * 0.06
        return low + mid + howl + hiss + grass

    mid, left, right = layer(), layer(), layer()
    st = np.stack([0.7 * mid + 0.7 * left, 0.7 * mid + 0.7 * right])
    return norm_loop(xfade_loop(st, n, k), -6.0)


def g_amb_interior(seed=810):
    r = rng(seed)
    length, over = 16.0, 2.0
    n, k = secs(length), secs(over)
    m = n + k

    def layer():
        bed = nz(m, r, 30, 120) * (0.8 + 0.2 * np.clip(smooth(m, r, 0.3), -1.5, 1.5))
        bed += 0.4 * nz(m, r, 110, 600, 1) + 0.1 * nz(m, r, 600, 3500, 1)
        for f in (47.0, 71.0, 96.0, 133.0):  # standing waves of a long stone hall
            bed += 0.25 * band_noise(m, r, f, 3.0) * (0.6 + 0.4 * np.clip(smooth(m, r, 0.2), -1.5, 1.5))
        return bed

    mid, left, right = layer(), layer(), layer()
    st = xfade_loop(np.stack([0.75 * mid + 0.6 * left, 0.75 * mid + 0.6 * right]), n, k) * 0.03
    # Distant drips, their reverb wrapped across the loop point.
    ev = np.zeros((2, n + secs(5.0)))
    for t0 in np.sort(r.uniform(0.3, length - 0.3, 7)):
        kd = secs(0.3)
        td = tt(kd)
        f1 = r.uniform(900, 2100)
        fd = f1 * (1.0 + 0.6 * (1.0 - np.exp(-td / 0.012)))
        drip = np.sin(TAU * np.cumsum(fd) / SR) * decay(kd, r.uniform(0.02, 0.04), 0.0008)
        kb = secs(0.2)
        tb = tt(kb)
        place(drip, 0.5 * np.sin(TAU * f1 * 0.7 * tb) * decay(kb, 0.025, 0.002), r.uniform(0.03, 0.06))
        place2(ev, lp(drip, 4000.0), t0, r.uniform(0.2, 0.6), r.uniform(-0.8, 0.8))
    ev = 0.35 * ev + 0.9 * rev2(ev, 2.6, size=1.7, damp=0.3, seed=seed)
    return norm_loop(st + fold(ev, n) * 0.25, -9.0)


def g_fire_loop(seed=820):
    r = rng(seed)
    length, over = 8.0, 1.0
    n, k = secs(length), secs(over)
    bed = xfade_loop(fire_bed(n + k, r), n, k) * 0.2
    cr = np.zeros(n + secs(0.2))
    ts = r.uniform(0.0, length, int(r.poisson(13.0 * length)))
    cr += crackles(len(cr), r, ts)
    # Squash the rare loud snaps so the bed is not buried under the normalisation.
    return norm_loop(bed + np.tanh(2.0 * fold(cr, n)), -3.0)


# ------------------------------------------------------------------ music loops
def strings_amp(k, f):
    body = 1.0 + 1.2 * np.exp(-((f - 500.0) / 250.0) ** 2) + 0.5 * np.exp(-((f - 1500.0) / 500.0) ** 2)
    return body / (k ** 1.1 * (1.0 + (f / 2200.0) ** 2))


def choir_amp(k, f):
    vowel = (np.exp(-((f - 700.0) / 140.0) ** 2) + 0.6 * np.exp(-((f - 1150.0) / 160.0) ** 2)
             + 0.3 * np.exp(-((f - 2700.0) / 260.0) ** 2) + 0.15 * np.exp(-((f - 3300.0) / 300.0) ** 2) + 0.03)
    return vowel / k ** 0.6


def drone_amp(k, f):
    return 1.0 / (k * (1.0 + (f / 600.0) ** 2))


def stereo_pad(n, notes, r, harm_amp, bw_cents, width=0.35, max_f=9000.0):
    a = padsynth(n, notes, r, harm_amp, bw_cents, max_f)
    b = padsynth(n, notes, r, harm_amp, bw_cents, max_f)
    return np.stack([a + width * b, b + width * a])


def g_music_explore(seed=900):
    r = rng(seed)
    length = 60.0
    n = secs(length)
    t = tt(n)
    out = np.zeros((2, n))
    # Slow D-minor progression over a D pedal; each chord owns a long window and they overlap by seven seconds.
    chords = ((0.0, 16.0, [(50, 1.0), (53, 0.8), (57, 0.9), (45, 0.6)]),     # Dm
              (16.0, 30.0, [(50, 1.0), (53, 0.8), (58, 0.9), (46, 0.6)]),    # Bb/D
              (30.0, 44.0, [(50, 1.0), (55, 0.8), (58, 0.9), (43, 0.6)]),    # Gm/D
              (44.0, 60.0, [(52, 0.8), (57, 1.0), (62, 0.7), (45, 0.7)]))    # Asus4
    for a, b, notes in chords:
        out += 0.42 * stereo_pad(n, notes, r, strings_amp, 16.0) * pwin(n, a, b, 7.0)
    out += 0.5 * stereo_pad(n, [(38, 1.0), (26, 0.5), (45, 0.25)], r, drone_amp, 10.0) * (0.8 + 0.2 * np.sin(TAU * 3.0 * t / length + 1.0))
    shimmer = stereo_pad(n, [(62, 1.0), (74, 0.6)], r, lambda k, f: (k >= 3) / k ** 0.8 / (1.0 + (f / 3000.0) ** 2), 30.0)
    out += 0.08 * shimmer * (0.5 - 0.5 * np.cos(TAU * 2.0 * t / length + 0.6)) ** 2
    for ch in range(2):
        air = colored(n, r, m_bp(300.0, 1400.0, 1))
        out[ch] += 0.03 * air * (0.5 + 0.5 * np.sin(TAU * 5.0 * t / length + ch))
    # Sparse distant plucks and bells, each voiced from the chord sounding at that moment.
    ev = np.zeros((2, n + secs(9.0)))
    events = ((3.0, "p", 62, 0.8), (3.9, "p", 69, 0.7), (9.5, "b", 74, 0.5),
              (18.5, "p", 65, 0.8), (19.3, "p", 70, 0.7), (20.4, "p", 74, 0.6),
              (33.0, "b", 67, 0.5), (38.2, "p", 70, 0.7), (39.0, "p", 67, 0.75), (39.9, "p", 62, 0.7),
              (47.5, "p", 64, 0.8), (48.4, "p", 69, 0.7), (54.0, "b", 69, 0.45), (55.8, "p", 64, 0.6), (56.6, "p", 62, 0.6))
    for t0, kind, note, gain in events:
        sig = pluck(midi(note), r) if kind == "p" else bell(midi(note), r, dur=6.0, scale=0.9)
        place2(ev, sig, t0, gain * (1.1 if kind == "p" else 0.8), r.uniform(-0.6, 0.6))
    ev = 0.4 * ev + 1.0 * rev2(ev, 3.4, size=1.8, damp=0.3, seed=seed)
    out += fold(ev, n)
    for ch in range(2):
        out[ch] = shape(out[ch], m_bp(28.0, 7000.0, 1), circular=True)
    return norm_loop(out, -8.0)


def g_music_boss(seed=950):
    r = rng(seed)
    beat = 60.0 / 100.0
    s16, bar, bars = beat / 4.0, beat * 4.0, 20
    length = bars * bar
    n = secs(length)
    big_n = n + secs(6.0)
    dry, drums, hall = np.zeros((2, big_n)), np.zeros((2, big_n)), np.zeros((2, big_n))

    def at(b, step):
        return b * bar + step * s16

    def section(b):
        return "A" if b < 8 else ("B" if b < 16 else "C")

    # --- low ostinato: staccato eighths on D with Phrygian neighbours, accented 3+3+2
    def bass_note(semi, dur=0.27):
        rr = rng(seed + 100 + semi)
        f = midi(38 + semi)
        k = secs(dur + 0.08)
        t = tt(k)
        o = np.zeros(k)
        for det in (-4.0, 5.0):
            fv = f * 2.0 ** (det / 1200.0)
            for h in range(1, 44):
                if fv * h > 3200.0:
                    break
                o += np.sin(TAU * fv * h * t + rr.uniform(0, TAU)) / h ** 0.9 * np.exp(-t * (2.5 + 1.1 * h))
        o += 0.5 * np.sin(TAU * f * t) * np.exp(-t * 3.0)
        o *= np.minimum(t / 0.004, 1.0) * np.clip((dur + 0.06 - t) / 0.06, 0.0, 1.0)
        return sat(pk(o) * 1.3, 1.6) + 0.12 * pk(nz(k, rr, 700, 2800) * decay(k, 0.012, 0.001))

    pa, pb = [0, 0, 0, 0, 0, 0, 3, 1], [0, 0, 0, 0, 0, 0, -2, 1]
    riffs = {16: [1, 1, 1, 1, 1, 1, 4, 3], 17: [1, 1, 1, 1, 1, 1, 0, -2], 18: [0, 0, 0, 0, 0, 0, 3, 1], 19: [0, 0, 3, 3, 1, 1, -2, -2]}
    notes = {}
    for b in range(bars):
        pattern = riffs.get(b, pa if b % 2 == 0 else pb)
        level = 0.8 if b < 4 else 1.0
        for i, semi in enumerate(pattern):
            if semi not in notes:
                notes[semi] = bass_note(semi)
                notes[semi + 12] = bass_note(semi + 12)
            acc = {0: 1.0, 3: 0.9, 6: 0.95}.get(i, 0.62) * level * r.uniform(0.94, 1.04)
            place2(dry, notes[semi], at(b, i * 2), 0.5 * acc, 0.0)
            if section(b) != "A":
                place2(dry, notes[semi + 12], at(b, i * 2), 0.2 * acc, 0.15)

    # --- taiko-like drums
    def taiko(f, tau, sd, stick=0.75):
        rr = rng(sd)
        k = secs(min(1.6, tau * 6.0 + 0.2))
        o = thump(k, f * 2.1, f, tau, sweep=0.028, drive=2.2, attack=0.0015)
        o += 0.35 * pk(modal(k, f * np.array([1.59, 2.14, 2.30, 2.65, 2.92, 3.16]), [1, 0.7, 0.5, 0.4, 0.3, 0.2],
                             tau * np.array([0.4, 0.3, 0.28, 0.22, 0.2, 0.16]), rr))
        o += stick * pk(nz(k, rr, 350, 4200) * decay(k, 0.01, 0.0004))
        o += 0.45 * pk(nz(k, rr, 70, 600) * decay(k, 0.05, 0.001))
        return pk(sat(o, 1.5))

    def rim_hit(sd):
        rr = rng(sd)
        k = secs(0.12)
        return pk(wood(k, 880.0 * rr.uniform(0.95, 1.05), 0.012, rr) + 0.6 * pk(nz(k, rr, 2000, 7000) * decay(k, 0.003, 0.0003)))

    big = [taiko(58.0 * (1.0 + 0.02 * i), 0.30, seed + 200 + i) for i in range(3)]
    small = [taiko(128.0 * (1.0 + 0.03 * i), 0.11, seed + 210 + i, stick=0.9) for i in range(3)]
    rims = [rim_hit(seed + 220 + i) for i in range(3)]
    hits = 0
    for b in range(bars):
        sect = section(b)
        bg = {0: 1.0, 6: 0.8, 12: 0.9}
        sm = {4: 0.5, 10: 0.5, 15: 0.4}
        rm = {}
        if sect != "A":
            bg.update({3: 0.4, 14: 0.6})
            sm = {2: 0.4, 4: 0.6, 8: 0.45, 10: 0.6, 11: 0.35, 15: 0.5}
            rm = {1: 0.3, 5: 0.3, 7: 0.25, 9: 0.3, 13: 0.3}
        if sect == "C":
            bg.update({8: 0.7, 10: 0.5})
        if b in (7, 15):
            for s in range(8, 16):
                sm[s] = max(sm.get(s, 0.0), 0.3 + 0.6 * (s - 8) / 7.0)
        if b == 19:
            for s in range(8, 16):
                amp = 0.35 + 0.65 * (s - 8) / 7.0
                if s % 2 == 0:
                    bg[s] = max(bg.get(s, 0.0), amp)
                else:
                    sm[s] = max(sm.get(s, 0.0), amp)
        for table, bank, gain, pan in ((bg, big, 0.95, 0.0), (sm, small, 0.6, -0.35), (rm, rims, 0.4, 0.4)):
            for s, amp in table.items():
                hits += 1
                when = max(0.0, at(b, s) + (r.normal(0.0, 0.003) if s else 0.0))
                place2(drums, bank[hits % 3], when, gain * amp * r.uniform(0.9, 1.05), pan + r.uniform(-0.08, 0.08))

    # --- section downbeats: tam-tam and sub boom
    for b in (0, 8, 16):
        gong = tail(lp(pk(metal(secs(5.5), 92.0, 1.6, rng(seed + 300 + b), count=12, bright=0.4, detune=0.003)), 2500.0), 0.35)
        place2(hall, gong, at(b, 0), 0.32, 0.0)
        place2(dry, tail(thump(secs(2.4), 66, 40, 0.4, sweep=0.08, drive=2.0), 0.3), at(b, 0), 0.35, 0.0)

    # --- dissonant string stabs
    def stab(chord, sd, dur=0.3):
        rr = rng(sd)
        k = secs(dur + 0.25)
        o = np.zeros(k)
        for note, g in chord:
            o += g * tone(k, midi(note), rr, harm=16, rolloff=1.0, voices=3, cents=11.0, max_f=7000.0)
        env = seg(k, [(0, 0), (0.012, 1), (0.09, 0.55), (dur, 0.4), (dur + 0.12, 0), (dur + 0.25, 0)])
        o = pk(o) * env + 0.15 * pk(nz(k, rr, 1500, 5500) * decay(k, 0.025, 0.002))
        return bp(o, 120.0, 5200.0, 1)

    chords = {"a": [(50, 1.0), (57, 0.9), (63, 0.9), (69, 0.7)],              # D A Eb A
              "b": [(51, 1.0), (58, 0.9), (64, 0.9), (69, 0.7)],              # Eb Bb E A
              "c": [(50, 1.0), (56, 0.9), (62, 0.8), (63, 0.9), (68, 0.6)]}   # D Ab D Eb Ab
    stabs = {key: (stab(ch, seed + 400 + i * 2), stab(ch, seed + 401 + i * 2)) for i, (key, ch) in enumerate(chords.items())}
    plan = []
    for b in (4, 6):
        plan.append((b, 0, "a", 0.45))
    for b in range(8, 16):
        plan += [(b, 0, "a", 0.9), (b, 3, "a", 0.6)] if b % 2 == 0 else [(b, 6, "b", 0.8), (b, 12, "b", 0.9)]
    for b, key in ((16, "c"), (17, "b"), (18, "c")):
        plan += [(b, 0, key, 1.0), (b, 6, key, 0.8), (b, 12, key, 0.9)]
    for i, s in enumerate((0, 3, 6, 9, 12, 14)):
        plan.append((19, s, "c", 0.6 + 0.08 * i))
    for b, s, key, amp in plan:
        left, right = stabs[key]
        place(hall[0], left, at(b, s), 0.75 * amp)
        place(hall[1], right, at(b, s), 0.75 * amp)

    # --- noise risers into each section change
    for b in (7, 15, 19):
        k = secs(bar)
        rise = nz(k, r, 1500, 9000) * np.linspace(0.0, 1.0, k) ** 3
        place2(hall, pk(rise), at(b, 0), 0.16, 0.0)

    wet = dry + drums + hall + 0.05 * rev2(dry, 1.0, size=1.0, seed=seed) + 0.2 * rev2(drums, 1.3, size=1.2, seed=seed + 1) \
        + 0.3 * rev2(hall, 2.4, size=1.5, seed=seed + 2)
    out = fold(wet, n)

    # --- choir-like pad and low drone: spectral pads that loop exactly, gated per chord
    t = tt(n)
    position = t / bar
    intensity = np.interp(position, [0, 4, 4.5, 8, 8.4, 16, 16.4, 19.7, 20], [0.35, 0.35, 0.6, 0.6, 0.9, 0.9, 1.0, 1.0, 0.35])
    dm = [(50, 1.0), (57, 0.9), (62, 0.9), (65, 0.8)]
    eb = [(51, 1.0), (58, 0.9), (63, 0.9), (67, 0.8)]
    am = [(45, 1.0), (57, 0.9), (61, 0.9), (64, 0.8)]
    gates = ((dm, ((0, 10), (12, 14), (18, 19))), (eb, ((10, 12), (14, 18))), (am, ((19, 20),)))
    for chord, spans in gates:
        gate = np.zeros(n)
        for a, b in spans:
            gate += pwin(n, a * bar, b * bar, 0.8)
        pad = stereo_pad(n, chord, r, choir_amp, 45.0, width=0.3, max_f=6000.0)
        high = stereo_pad(n, [(note + 12, g) for note, g in chord[1:]], r, choir_amp, 45.0, width=0.3, max_f=6000.0)
        out += (0.24 * pad + 0.12 * high * np.clip((intensity - 0.6) / 0.3, 0.0, 1.0)) * gate * intensity
    out += 0.1 * stereo_pad(n, [(26, 1.0), (38, 0.8)], r, drone_amp, 8.0, width=0.2) * (0.6 + 0.4 * intensity)

    out = sat(out / np.max(np.abs(out)) * 1.15, 1.2)
    for ch in range(2):
        out[ch] = shape(out[ch], m_hp(26.0, 2), circular=True)
    return norm_loop(out, -3.0)


def norm_loop(x, peak_db):
    x = x - np.mean(x, axis=-1, keepdims=True)
    return x * (10.0 ** (peak_db / 20.0) / np.max(np.abs(x)))


# ------------------------------------------------------------------ registry, output, verification
def registry():
    items = []

    def add(name, fn, **kw):
        items.append((name, fn, kw))

    for i, p in enumerate((1.0, 1.1, 0.92)):
        add("swing_%d" % (i + 1), g_swing, seed=110 + i, pitch=p, dur=0.25 + 0.015 * i)
    for i, p in enumerate((1.0, 0.9)):
        add("swing_heavy_%d" % (i + 1), g_swing, seed=120 + i, pitch=p, dur=0.44 + 0.03 * i, heavy=True)
    for i, p in enumerate((1.0, 1.08, 0.93)):
        add("hit_%d" % (i + 1), g_hit, seed=130 + i, pitch=p)
    for i, p in enumerate((1.0, 0.9)):
        add("hit_heavy_%d" % (i + 1), g_hit, seed=140 + i, pitch=p, heavy=True)
    for i, p in enumerate((1.0, 1.1, 0.9)):
        add("block_%d" % (i + 1), g_block, seed=150 + i, pitch=p)
    add("parry", g_parry)
    add("guard_break", g_guard_break)
    for i, p in enumerate((1.0, 0.9, 1.1, 0.96)):
        add("step_%d" % (i + 1), g_step, seed=160 + i, pitch=p)
    for i, p in enumerate((1.0, 0.92)):
        add("roll_%d" % (i + 1), g_roll, seed=170 + i, pitch=p)
    add("drink", g_drink)
    add("pickup", g_pickup)
    add("level_up", g_level_up)
    add("kindle", g_kindle)
    add("chest", g_chest)
    for i, p in enumerate((1.0, 0.88)):
        add("break_%d" % (i + 1), g_break, seed=180 + i, pitch=p)
    add("gate", g_gate)
    add("locked", g_locked)
    for i, p in enumerate((1.0, 0.9)):
        add("death_%d" % (i + 1), g_death, seed=190 + i, pitch=p)
    add("death_toll", g_death_toll)
    add("alert_1", g_alert, seed=200, pitch=1.0, vowel=0)
    add("alert_2", g_alert, seed=201, pitch=0.84, vowel=1)
    add("victory", g_victory)
    add("boss_rise", g_boss_rise)
    add("boss_roar", g_boss_roar)
    for i, p in enumerate((1.0, 0.88)):
        add("slam_%d" % (i + 1), g_slam, seed=210 + i, pitch=p)
    add("whistle", g_whistle)
    add("whinny", g_whinny)
    for i, p in enumerate((1.0, 0.92, 1.08, 0.97)):
        add("hoof_%d" % (i + 1), g_hoof, seed=220 + i, pitch=p)
    add("mount", g_mount)
    add("amb_wind", g_amb_wind)
    add("amb_interior", g_amb_interior)
    add("fire_loop", g_fire_loop)
    add("music_explore", g_music_explore)
    add("music_boss", g_music_boss)
    return items


LOOPS = ("amb_wind", "amb_interior", "fire_loop", "music_explore", "music_boss")


def write_wav(name, x, dither):
    """Mono (n,) or stereo (2, n) float -> 16-bit PCM. Written under a dot-name first so Unity never imports a half file."""
    data = x.T if x.ndim == 2 else x
    scaled = data * 32767.0
    if dither:
        d = rng(zlib.crc32(name.encode()))
        scaled = scaled + d.random(scaled.shape) - d.random(scaled.shape)
    pcm = np.clip(np.round(scaled), -32768, 32767).astype("<i2")
    path = os.path.join(OUT, name + ".wav")
    tmp = os.path.join(OUT, "." + name + ".tmp")
    with wave.open(tmp, "wb") as w:
        w.setnchannels(2 if x.ndim == 2 else 1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(pcm.tobytes())
    os.replace(tmp, path)


def read_wav(path):
    with wave.open(path, "rb") as w:
        ch, width, rate, frames = w.getnchannels(), w.getsampwidth(), w.getframerate(), w.getnframes()
        raw = w.readframes(frames)
    x = np.frombuffer(raw, dtype="<i2").astype(np.float64) / 32768.0
    return x.reshape(-1, ch).T, ch, width, rate


def dbfs(v):
    return 20.0 * np.log10(max(v, 1e-9))


def verify(names):
    print("\n%-16s %2s %8s %8s %8s %8s  %s" % ("file", "ch", "dur(s)", "peak dB", "rms dB", "centroid", "notes"))
    bad = 0
    for name in names:
        path = os.path.join(OUT, name + ".wav")
        if not os.path.isfile(path):
            print("%-16s MISSING" % name)
            bad += 1
            continue
        x, ch, width, rate = read_wav(path)
        mono = x.mean(axis=0)
        peak, rms = np.max(np.abs(x)), np.sqrt(np.mean(x ** 2))
        spec = np.abs(np.fft.rfft(mono)) ** 2
        freq = np.fft.rfftfreq(len(mono), 1.0 / rate)
        centroid = float(np.sum(freq * spec) / max(np.sum(spec), 1e-20))
        notes = []
        if rate != SR or width != 2:
            notes.append("FORMAT %d Hz %d bit" % (rate, width * 8))
            bad += 1
        if peak < 0.05 or rms < 1e-4:
            notes.append("SILENT")
            bad += 1
        if peak >= 0.999:
            notes.append("CLIPPED")
            bad += 1
        if name in LOOPS:
            # Seam check: the step across the loop point and the level either side, against the body of the file.
            step = np.max(np.abs(x[:, 0] - x[:, -1]))
            typical = np.percentile(np.abs(np.diff(x, axis=1)), 99.5)
            w = rate // 10
            head, tail = np.sqrt(np.mean(x[:, :w] ** 2)), np.sqrt(np.mean(x[:, -w:] ** 2))
            notes.append("seam step %.4f (p99.5 step %.4f), rms head/tail %.1f/%.1f dB" % (step, typical, dbfs(head), dbfs(tail)))
            if step > 2.5 * typical + 2e-3:
                notes.append("SEAM CLICK")
                bad += 1
        print("%-16s %2d %8.2f %8.1f %8.1f %8.0f  %s" % (name, ch, x.shape[1] / rate, dbfs(peak), dbfs(rms), centroid, "; ".join(notes)))
    print("\n%d files checked, %d problems" % (len(names), bad))
    return bad


def main(argv):
    os.makedirs(OUT, exist_ok=True)
    items = registry()
    only_verify = "--verify" in argv
    wanted = [a for a in argv if not a.startswith("--")]
    if wanted:
        items = [it for it in items if any(it[0] == w or it[0].startswith(w + "_") for w in wanted)]
    if not only_verify:
        for name, fn, kw in items:
            t0 = time.time()
            x = fn(**kw)
            write_wav(name, x, dither=name in LOOPS)
            print("wrote %-16s %6.2fs  (%.1fs)" % (name + ".wav", x.shape[-1] / SR, time.time() - t0))
    return verify([it[0] for it in items])


if __name__ == "__main__":
    sys.exit(1 if main(sys.argv[1:]) else 0)
