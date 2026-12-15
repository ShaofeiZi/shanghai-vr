#!/usr/bin/env python3
"""
Generate studio-mastered 44.1 kHz 16-bit PCM combat SFX WAVs for 《血战上海滩 VR》.
Outputs directly into unity-project/Assets/ShanghaiVR/Resources/ShanghaiVR/Audio/.
Uses pure numpy + stdlib wave (zero external binary dependencies, deterministic seeds).
"""
import math
import os
import wave
import numpy as np

SR = 44100
OUT_DIR = os.path.join(
    os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))),
    "unity-project", "Assets", "ShanghaiVR", "Resources", "ShanghaiVR", "Audio",
)


def biquad_filter(x: np.ndarray, mode: str, fc: float, q: float = 0.707) -> np.ndarray:
    """Fast pure-numpy FFT-domain exact biquad magnitude/phase filter (zero loop overhead)."""
    n = len(x)
    nfft = 1 << (n - 1).bit_length()
    if nfft < n * 2:
        nfft *= 2
    freqs = np.fft.rfftfreq(nfft, 1.0 / SR)
    w = 2.0 * np.pi * freqs / SR
    w0 = 2.0 * np.pi * np.clip(fc, 15.0, SR * 0.45) / SR
    alpha = math.sin(w0) / (2.0 * max(q, 0.05))
    cosw0 = math.cos(w0)
    if mode == "lp":
        b0 = (1 - cosw0) * 0.5
        b1 = 1 - cosw0
        b2 = (1 - cosw0) * 0.5
    elif mode == "hp":
        b0 = (1 + cosw0) * 0.5
        b1 = -(1 + cosw0)
        b2 = (1 + cosw0) * 0.5
    elif mode == "bp":
        b0 = alpha
        b1 = 0.0
        b2 = -alpha
    else:
        raise ValueError(mode)
    a0 = 1 + alpha
    a1 = -2 * cosw0
    a2 = 1 - alpha
    z1 = np.exp(-1j * w)
    z2 = z1 * z1
    H = (b0 + b1 * z1 + b2 * z2) / (a0 + a1 * z1 + a2 * z2)
    X = np.fft.rfft(x, n=nfft)
    y = np.fft.irfft(X * H, n=nfft)[:n]
    return y


def alley_reverb(x: np.ndarray, wet: float = 0.32, decay_s: float = 0.35, seed: int = 1937) -> np.ndarray:
    """1937 Shanghai Shikumen brick-alley early reflections + smooth diffuse tail."""
    rng = np.random.default_rng(seed)
    n = len(x)
    tail_len = int(SR * (decay_s * 2.2))
    out = np.zeros(n + tail_len, dtype=np.float64)
    out[:n] += x
    # Brick alley early slapbacks (6-18m street walls)
    taps = [(0.019, 0.36), (0.037, 0.28), (0.064, 0.22), (0.098, 0.16), (0.145, 0.11)]
    for dt, g in taps:
        d = int(dt * SR)
        if d < len(out):
            end = min(len(out), d + n)
            out[d:end] += x[: end - d] * (g * wet)
    # Filtered exponential noise impulse response for street canyon tail
    ir_t = np.arange(tail_len, dtype=np.float64) / SR
    ir = rng.standard_normal(tail_len) * np.exp(-ir_t / max(0.05, decay_s))
    ir[: int(0.012 * SR)] *= np.linspace(0.0, 1.0, int(0.012 * SR))
    ir = biquad_filter(ir, "lp", 2600.0, 0.7)
    ir = biquad_filter(ir, "hp", 140.0, 0.7)
    ir /= np.sqrt(np.mean(ir * ir) + 1e-12) * 18.0
    nfft = 1 << (len(out) - 1).bit_length()
    conv = np.fft.irfft(np.fft.rfft(x, nfft) * np.fft.rfft(ir, nfft), nfft)[: len(out)]
    out += conv * wet
    return out


def env(t: np.ndarray, start: float, attack: float, decay: float) -> np.ndarray:
    age = t - start
    e = np.where(age >= 0.0, (1.0 - np.exp(-np.maximum(0.0, age) / max(attack, 1e-5))) * np.exp(-np.maximum(0.0, age) / max(decay, 1e-5)), 0.0)
    return e


def soft_clip(x: np.ndarray, drive: float = 1.6) -> np.ndarray:
    return np.tanh(x * drive) / math.tanh(drive)


def finish_wav(x: np.ndarray, peak: float = 0.92, fade_out_s: float = 0.025) -> np.ndarray:
    x = x - np.mean(x)
    x = biquad_filter(x, "hp", 26.0, 0.707)
    mx = np.max(np.abs(x)) + 1e-12
    x = x * (peak / mx)
    fi = min(int(0.0008 * SR), len(x))
    fo = min(int(fade_out_s * SR), len(x))
    if fi > 1:
        x[:fi] *= np.linspace(0.0, 1.0, fi)
    if fo > 1:
        x[-fo:] *= np.linspace(1.0, 0.0, fo)
    return np.clip(x, -0.99, 0.99)


def write_wav(name: str, samples: np.ndarray) -> None:
    os.makedirs(OUT_DIR, exist_ok=True)
    path = os.path.join(OUT_DIR, name + ".wav")
    pcm = (samples * 32767.0).astype(np.int16)
    with wave.open(path, "wb") as wf:
        wf.setnchannels(1)
        wf.setsampwidth(2)
        wf.setframerate(SR)
        wf.writeframes(pcm.tobytes())


def make_pistol() -> np.ndarray:
    """Mauser C96 7.63x25mm: razor-sharp supersonic crack + tight breech punch + crisp bolt snap + brick slapback."""
    rng = np.random.default_rng(101)
    n = int(SR * 0.22)
    t = np.arange(n) / SR
    noise = rng.standard_normal(n)
    # 1. Supersonic muzzle crack (high-energy transient 1.4-6.5 kHz)
    crack = biquad_filter(noise, "bp", 3100.0, 0.65) * env(t, 0.0, 0.0003, 0.011) * 2.2
    # 2. Breech punch body (swept 220 -> 58 Hz)
    phase = 2.0 * np.pi * (58.0 * t + (162.0 * 0.018) * (1.0 - np.exp(-t / 0.018)))
    body = np.sin(phase) * env(t, 0.0005, 0.0008, 0.032) * 1.35
    # 3. Mid powder bark
    bark = biquad_filter(noise, "bp", 680.0, 0.8) * env(t, 0.001, 0.0015, 0.038) * 1.5
    # 4. Crisp C96 steel bolt cycle snap at 32ms
    bolt = biquad_filter(noise, "bp", 4800.0, 2.2) * env(t, 0.032, 0.0004, 0.006) * 0.35
    raw = soft_clip(crack + body + bark + bolt, 1.9)
    wet = alley_reverb(raw, wet=0.34, decay_s=0.14, seed=101)
    return finish_wav(wet[: int(SR * 0.44)], peak=0.94, fade_out_s=0.05)


def make_smg() -> np.ndarray:
    """Thompson M1928A1 .45 ACP: punchy chest thump + heavy open-bolt slam + tight full-auto tail."""
    rng = np.random.default_rng(102)
    n = int(SR * 0.18)
    t = np.arange(n) / SR
    noise = rng.standard_normal(n)
    crack = biquad_filter(noise, "bp", 2200.0, 0.7) * env(t, 0.0, 0.0004, 0.013) * 1.9
    phase = 2.0 * np.pi * (48.0 * t + (115.0 * 0.022) * (1.0 - np.exp(-t / 0.022)))
    thump = np.sin(phase) * env(t, 0.0, 0.001, 0.042) * 1.65
    grit = biquad_filter(noise, "bp", 460.0, 0.75) * env(t, 0.001, 0.002, 0.045) * 1.6
    bolt = (biquad_filter(noise, "bp", 3400.0, 2.8) * env(t, 0.003, 0.0004, 0.008)) * 0.45
    raw = soft_clip(crack + thump + grit + bolt, 2.1)
    wet = alley_reverb(raw, wet=0.28, decay_s=0.11, seed=102)
    return finish_wav(wet[: int(SR * 0.34)], peak=0.95, fade_out_s=0.04)


def make_rifle() -> np.ndarray:
    """Mauser 7.92mm bolt-action: thunderous supersonic whip-crack + booming barrel chest thud + deep urban echo."""
    rng = np.random.default_rng(103)
    n = int(SR * 0.32)
    t = np.arange(n) / SR
    noise = rng.standard_normal(n)
    whip = biquad_filter(noise, "hp", 1800.0, 0.7) * env(t, 0.0, 0.0002, 0.014) * 2.4
    phase = 2.0 * np.pi * (38.0 * t + (150.0 * 0.028) * (1.0 - np.exp(-t / 0.028)))
    boom = np.sin(phase) * env(t, 0.0005, 0.0012, 0.068) * 1.85
    mid = biquad_filter(noise, "bp", 420.0, 0.65) * env(t, 0.001, 0.002, 0.075) * 1.9
    ring = np.sin(2.0 * np.pi * 2650.0 * t) * env(t, 0.002, 0.0005, 0.035) * 0.14
    raw = soft_clip(whip + boom + mid + ring, 2.3)
    wet = alley_reverb(raw, wet=0.44, decay_s=0.26, seed=103)
    return finish_wav(wet[: int(SR * 0.76)], peak=0.96, fade_out_s=0.09)


def make_heavy() -> np.ndarray:
    """Maxim Type 24 / ZB-26 heavy MG: deep mechanical toggle-lock clatter + heavy 7.92mm sustained bark."""
    rng = np.random.default_rng(104)
    n = int(SR * 0.24)
    t = np.arange(n) / SR
    noise = rng.standard_normal(n)
    phase = 2.0 * np.pi * (34.0 * t + (95.0 * 0.032) * (1.0 - np.exp(-t / 0.032)))
    thump = np.sin(phase) * env(t, 0.0, 0.0012, 0.062) * 1.9
    bark = biquad_filter(noise, "bp", 520.0, 0.7) * env(t, 0.0005, 0.0015, 0.055) * 1.8
    snap = biquad_filter(noise, "bp", 2400.0, 0.8) * env(t, 0.0, 0.0003, 0.012) * 1.6
    clank = (biquad_filter(noise, "bp", 1650.0, 3.2) * env(t, 0.022, 0.0005, 0.014)) * 0.55
    raw = soft_clip(thump + bark + snap + clank, 2.2)
    wet = alley_reverb(raw, wet=0.35, decay_s=0.16, seed=104)
    return finish_wav(wet[: int(SR * 0.44)], peak=0.95, fade_out_s=0.05)


def make_rocket() -> np.ndarray:
    """Bazooka ignition pop + roaring turbulent rocket motor whoosh."""
    rng = np.random.default_rng(105)
    n = int(SR * 0.78)
    t = np.arange(n) / SR
    noise = rng.standard_normal(n)
    pop = np.sin(2.0 * np.pi * (55.0 * t + 110.0 * 0.03 * (1 - np.exp(-t / 0.03)))) * env(t, 0.0, 0.002, 0.07) * 1.6
    # Dual-band rocket exhaust jet roar
    roar_lo = biquad_filter(noise, "bp", 260.0, 0.8) * env(t, 0.008, 0.035, 0.28) * 1.5
    roar_mid = biquad_filter(noise, "bp", 920.0, 0.9) * env(t, 0.015, 0.045, 0.22) * 1.2
    hiss = biquad_filter(noise, "hp", 2400.0, 0.7) * env(t, 0.005, 0.02, 0.16) * 0.65
    raw = soft_clip(pop + roar_lo + roar_mid + hiss, 1.8)
    return finish_wav(raw, peak=0.93, fade_out_s=0.09)


def make_throw() -> np.ndarray:
    """Crisp arm whip + sleeve rustle + subtle pull-cord tug."""
    rng = np.random.default_rng(106)
    n = int(SR * 0.30)
    t = np.arange(n) / SR
    noise = rng.standard_normal(n)
    whoosh_lo = biquad_filter(noise, "bp", 380.0, 1.1) * np.exp(-((t - 0.10) / 0.055) ** 2) * 1.1
    whoosh_hi = biquad_filter(noise, "bp", 1250.0, 1.3) * np.exp(-((t - 0.115) / 0.040) ** 2) * 0.75
    tug = biquad_filter(noise, "bp", 2800.0, 2.0) * env(t, 0.018, 0.001, 0.012) * 0.35
    return finish_wav(whoosh_lo + whoosh_hi + tug, peak=0.80, fade_out_s=0.04)


def make_explosion() -> np.ndarray:
    """Battlefield-1 style layered M24/rocket blast: sharp shockwave + sub-bass drop + masonry debris + urban roar."""
    rng = np.random.default_rng(107)
    n = int(SR * 1.45)
    t = np.arange(n) / SR
    noise = rng.standard_normal(n)
    # 1. Instant shockwave transient crack
    shock = biquad_filter(noise, "hp", 950.0, 0.65) * env(t, 0.0, 0.0004, 0.028) * 2.5
    # 2. Earth-shaking sub-bass drop (95 -> 30 Hz)
    phase = 2.0 * np.pi * (30.0 * t + (68.0 * 0.095) * (1.0 - np.exp(-t / 0.095)))
    sub = np.sin(phase) * env(t, 0.001, 0.004, 0.24) * 2.4
    # 3. Massive low-mid concussion rumble
    rumble = biquad_filter(noise, "lp", 260.0, 0.75) * env(t, 0.002, 0.012, 0.42) * 2.6
    mid_blast = biquad_filter(noise, "bp", 620.0, 0.65) * env(t, 0.004, 0.008, 0.24) * 1.8
    # 4. Cascading masonry / brick / shrapnel debris patter (0.12s - 1.10s)
    debris = np.zeros(n, dtype=np.float64)
    for k in range(28):
        dt = 0.09 + (k / 28.0) ** 1.35 * 0.92 + rng.uniform(-0.02, 0.02)
        if dt < 0.02 or dt >= 1.32:
            continue
        fc = rng.uniform(700.0, 4200.0)
        amp = rng.uniform(0.14, 0.42) * math.exp(-dt * 1.4)
        burst = biquad_filter(rng.standard_normal(int(SR * 0.04)), "bp", fc, 2.2)
        burst *= np.exp(-np.arange(len(burst)) / (SR * rng.uniform(0.004, 0.014)))
        idx = int(dt * SR)
        end = min(n, idx + len(burst))
        debris[idx:end] += burst[: end - idx] * amp
    raw = soft_clip(shock + sub + rumble + mid_blast + debris * 0.75, 2.4)
    wet = alley_reverb(raw, wet=0.38, decay_s=0.34, seed=107)
    return finish_wav(wet[: int(SR * 1.55)], peak=0.98, fade_out_s=0.14)


def make_headshot() -> np.ndarray:
    """Authentic steel M35/Type-90 combat helmet 'DING!' + crisp kinetic impact crunch."""
    rng = np.random.default_rng(108)
    n = int(SR * 0.38)
    t = np.arange(n) / SR
    noise = rng.standard_normal(n)
    # Kinetic impact transient
    hit = biquad_filter(noise, "bp", 2400.0, 0.9) * env(t, 0.0, 0.0003, 0.008) * 1.35
    thud = np.sin(2.0 * np.pi * 165.0 * t) * env(t, 0.0, 0.0006, 0.018) * 0.75
    # Steel dome inharmonic bell modes
    modes = [(1860.0, 0.14, 0.95), (2980.0, 0.11, 0.65), (4420.0, 0.075, 0.42), (6180.0, 0.04, 0.22)]
    ring = np.zeros(n, dtype=np.float64)
    for f, dec, g in modes:
        ring += np.sin(2.0 * np.pi * f * t) * env(t, 0.0005, 0.0006, dec) * g
    raw = soft_clip(hit + thud + ring * 0.9, 1.45)
    return finish_wav(raw, peak=0.90, fade_out_s=0.05)


def make_hit() -> np.ndarray:
    """Tactile body-hit thud + muted cloth/armor impact tick."""
    rng = np.random.default_rng(109)
    n = int(SR * 0.11)
    t = np.arange(n) / SR
    noise = rng.standard_normal(n)
    thud = np.sin(2.0 * np.pi * (85.0 * t + 70.0 * 0.012 * (1 - np.exp(-t / 0.012)))) * env(t, 0.0, 0.0008, 0.022) * 1.2
    slap = biquad_filter(noise, "bp", 1350.0, 1.2) * env(t, 0.0, 0.0004, 0.009) * 0.85
    return finish_wav(soft_clip(thud + slap, 1.4), peak=0.72, fade_out_s=0.02)


def make_shell() -> np.ndarray:
    """Spent brass cartridge casing bouncing twice on wet Shanghai granite cobblestones."""
    rng = np.random.default_rng(110)
    n = int(SR * 0.36)
    t = np.arange(n) / SR
    out = np.zeros(n, dtype=np.float64)
    bounces = [(0.01, 1.0, 1.0), (0.135, 0.58, 1.02), (0.225, 0.28, 0.99)]
    for t0, gain, detune in bounces:
        modes = [(5850.0 * detune, 0.022, 0.7), (8920.0 * detune, 0.016, 0.5), (11400.0 * detune, 0.010, 0.3)]
        for f, dec, g in modes:
            out += np.sin(2.0 * np.pi * f * np.maximum(0.0, t - t0)) * env(t, t0, 0.0002, dec) * (gain * g)
        # Tiny stone clink transient
        click = biquad_filter(rng.standard_normal(n), "hp", 3500.0, 0.8) * env(t, t0, 0.0002, 0.003) * (gain * 0.35)
        out += click
    return finish_wav(out, peak=0.52, fade_out_s=0.03)


def make_reload_start() -> np.ndarray:
    """Metallic mag release click + sliding steel magazine draw."""
    rng = np.random.default_rng(111)
    n = int(SR * 0.38)
    t = np.arange(n) / SR
    noise = rng.standard_normal(n)
    latch = biquad_filter(noise, "bp", 3600.0, 2.8) * env(t, 0.005, 0.0003, 0.008) * 1.1
    latch += np.sin(2.0 * np.pi * 2100.0 * t) * env(t, 0.005, 0.0003, 0.012) * 0.35
    slide = biquad_filter(noise, "bp", 1650.0, 1.4) * np.exp(-((t - 0.11) / 0.048) ** 2) * 0.65
    clear = biquad_filter(noise, "bp", 2900.0, 2.2) * env(t, 0.20, 0.0005, 0.012) * 0.9
    body = np.sin(2.0 * np.pi * 190.0 * t) * env(t, 0.20, 0.001, 0.025) * 0.4
    return finish_wav(soft_clip(latch + slide + clear + body, 1.3), peak=0.82, fade_out_s=0.04)


def make_reload_end() -> np.ndarray:
    """Solid magazine seat thud + heavy two-stage steel bolt rack ('KA-CHAK!')."""
    rng = np.random.default_rng(112)
    n = int(SR * 0.42)
    t = np.arange(n) / SR
    noise = rng.standard_normal(n)
    # Mag seat thud
    seat = np.sin(2.0 * np.pi * 145.0 * t) * env(t, 0.005, 0.001, 0.028) * 1.1
    seat += biquad_filter(noise, "bp", 1900.0, 1.8) * env(t, 0.005, 0.0004, 0.011) * 0.85
    # Bolt pull back ("KA-")
    ka = biquad_filter(noise, "bp", 3100.0, 2.4) * env(t, 0.135, 0.0004, 0.016) * 1.05
    ka += np.sin(2.0 * np.pi * 1750.0 * t) * env(t, 0.135, 0.0004, 0.020) * 0.30
    # Bolt slam forward ("-CHAK!")
    chak = biquad_filter(noise, "bp", 3900.0, 2.0) * env(t, 0.225, 0.0003, 0.014) * 1.35
    chak += np.sin(2.0 * np.pi * 240.0 * t) * env(t, 0.225, 0.0008, 0.026) * 0.85
    chak += np.sin(2.0 * np.pi * 2650.0 * t) * env(t, 0.225, 0.0003, 0.022) * 0.35
    return finish_wav(soft_clip(seat + ka + chak, 1.5), peak=0.88, fade_out_s=0.04)


def make_shutter() -> np.ndarray:
    """1937 mechanical folding camera leaf-shutter click + soft film wind."""
    rng = np.random.default_rng(113)
    n = int(SR * 0.32)
    t = np.arange(n) / SR
    noise = rng.standard_normal(n)
    c1 = biquad_filter(noise, "bp", 4200.0, 2.5) * env(t, 0.002, 0.0002, 0.006) * 1.2
    c2 = biquad_filter(noise, "bp", 3300.0, 2.2) * env(t, 0.052, 0.0002, 0.008) * 0.95
    gear = biquad_filter(noise, "bp", 2200.0, 1.8) * np.exp(-((t - 0.16) / 0.045) ** 2) * (0.35 + 0.25 * np.sin(2 * np.pi * 45 * t))
    return finish_wav(c1 + c2 + gear, peak=0.78, fade_out_s=0.03)


def make_confirm() -> np.ndarray:
    """Crisp period brass mechanical switch / telegraph relay click."""
    rng = np.random.default_rng(114)
    n = int(SR * 0.16)
    t = np.arange(n) / SR
    click = biquad_filter(rng.standard_normal(n), "bp", 2800.0, 2.2) * env(t, 0.0, 0.0003, 0.007) * 0.7
    tone = (np.sin(2.0 * np.pi * 880.0 * t) * 0.5 + np.sin(2.0 * np.pi * 1320.0 * t) * 0.25) * env(t, 0.002, 0.001, 0.042)
    return finish_wav(click + tone, peak=0.62, fade_out_s=0.025)


def make_danger() -> np.ndarray:
    """Tense muffled double-heartbeat war-drum / low brass warning pulse."""
    rng = np.random.default_rng(115)
    n = int(SR * 0.38)
    t = np.arange(n) / SR
    noise = rng.standard_normal(n)
    p1 = (np.sin(2.0 * np.pi * 118.0 * t) + 0.45 * np.sin(2.0 * np.pi * 236.0 * t)) * env(t, 0.0, 0.004, 0.065)
    p2 = (np.sin(2.0 * np.pi * 105.0 * t) + 0.45 * np.sin(2.0 * np.pi * 210.0 * t)) * env(t, 0.15, 0.004, 0.085) * 0.9
    edge = biquad_filter(noise, "bp", 680.0, 1.5) * (env(t, 0.0, 0.002, 0.025) + env(t, 0.15, 0.002, 0.025)) * 0.45
    return finish_wav(soft_clip(p1 + p2 + edge, 1.4), peak=0.86, fade_out_s=0.04)


def make_brass_stinger(freqs, step_s: float, dur_s: float, seed: int) -> np.ndarray:
    """Warm period muted-brass & snare cadence."""
    rng = np.random.default_rng(seed)
    n = int(SR * dur_s)
    t = np.arange(n) / SR
    out = np.zeros(n, dtype=np.float64)
    for i, f in enumerate(freqs):
        t0 = i * step_s
        age = np.maximum(0.0, t - t0)
        e = env(t, t0, 0.018, 0.26)
        brass = (
            np.sin(2.0 * np.pi * f * age) * 0.55
            + np.sin(2.0 * np.pi * f * 2.0 * age) * 0.28
            + np.sin(2.0 * np.pi * f * 3.0 * age) * 0.14
        )
        out += brass * e * 0.42
    # Soft military snare brush accent on first beat
    snare = biquad_filter(rng.standard_normal(n), "bp", 1800.0, 1.1) * env(t, 0.0, 0.002, 0.045) * 0.22
    out = biquad_filter(out, "lp", 2400.0, 0.75) + snare
    out = alley_reverb(out, wet=0.28, decay_s=0.22, seed=seed)
    return finish_wav(out[:n], peak=0.78, fade_out_s=0.08)


def main() -> None:
    clips = {
        "sfx_pistol": make_pistol(),
        "sfx_shot": make_smg(),
        "sfx_rifle": make_rifle(),
        "sfx_heavy": make_heavy(),
        "sfx_rocket": make_rocket(),
        "sfx_throw": make_throw(),
        "sfx_explosion": make_explosion(),
        "sfx_headshot": make_headshot(),
        "sfx_hit": make_hit(),
        "sfx_shell": make_shell(),
        "sfx_reload_start": make_reload_start(),
        "sfx_reload_end": make_reload_end(),
        "sfx_shutter": make_shutter(),
        "sfx_confirm": make_confirm(),
        "sfx_danger": make_danger(),
        "sfx_stage": make_brass_stinger([293.66, 440.0], 0.16, 0.78, 116),
        "sfx_victory": make_brass_stinger([293.66, 369.99, 440.0, 587.33], 0.15, 1.15, 117),
        "sfx_defeat": make_brass_stinger([293.66, 261.63, 220.0], 0.22, 1.05, 118),
    }
    total_bytes = 0
    for name, data in clips.items():
        write_wav(name, data)
        sz = os.path.getsize(os.path.join(OUT_DIR, name + ".wav"))
        total_bytes += sz
        print(f"  {name}.wav: {len(data)/SR:.2f}s ({sz/1024:.1f} KB)")
    print(f"Generated {len(clips)} studio SFX WAVs ({total_bytes/1024:.1f} KB total) in {OUT_DIR}")


if __name__ == "__main__":
    main()
