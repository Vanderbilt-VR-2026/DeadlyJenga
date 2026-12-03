"""Master the licensed recordings listed in AudioSources/README.md. Requires FFmpeg, NumPy and SciPy."""
from functools import lru_cache
from pathlib import Path
import subprocess
import numpy as np
from scipy.io import wavfile
from scipy.signal import butter, resample_poly, sosfilt

from render_audio import BANK, RATE

SOURCES = Path(__file__).parent / "AudioSources"
# Separate gestures cut from the source recordings, in seconds.
CUTS = {
    "slosh-low": [(235625, 2.20, 2.53), (235625, 4.80, 5.14),
                  (235625, 5.75, 6.03), (386433, .36, .69)],
    "slosh": [(235625, .33, .94), (235625, .95, 1.58),
              (386433, .08, .65), (761913, 1.67, 2.14)],
    "slosh-high": [(761913, .03, .52), (761913, .78, 1.32),
                   (761913, 2.58, 3.16), (761913, 4.00, 4.52)]
}

@lru_cache(maxsize=4)
def recording(key):
    raw = subprocess.check_output(["ffmpeg", "-v", "error", "-i", str(SOURCES / f"{key}.mp3"),
                                   "-ar", str(RATE), "-ac", "1", "-f", "f32le", "-"])
    return np.frombuffer(raw, dtype="<f4").astype(float)

def write(name, take, signal, peak, fade):
    y = signal.copy()
    y[:fade] *= np.linspace(0, 1, fade)
    y[-700:] *= np.linspace(1, 0, 700)
    true_peak = np.max(np.abs(resample_poly(y, 4, 1)))
    wavfile.write(BANK / f"water-pistol_{name}_{take:02d}.wav", RATE,
                  np.rint(y * (32767 * peak / true_peak)).astype("<i2"))

def master():
    for name, cuts in CUTS.items():
        high, peak = {"slosh-low": (5700,.31), "slosh": (4700,.49), "slosh-high": (2600,.36)}[name]
        for take, (source, start, end) in enumerate(cuts, 1):
            clip = recording(source)[round(RATE*start):round(RATE*end)]
            filtered = sosfilt(butter(2, [95, high], btype="bandpass", fs=RATE, output="sos"), clip)
            write(name, take, filtered, peak, 550)
    original = recording(427592)
    onset = np.flatnonzero(abs(original) > .02 * max(abs(original)))[0]
    shot = original[max(0,onset-32):]
    # Preserve the report and reflections as a single performance. Subtle voicing
    # and tail differences keep the variations consistent in rapid succession.
    for take, (presence, body, tail) in enumerate([
        (.16,.22,1.15), (.21,.15,1.42), (.12,.28,1.32), (.19,.21,1.23)
    ], 1):
        y = shot[:round(RATE*tail)].copy()
        y += presence*sosfilt(butter(2,[1600,4800],btype="bandpass",fs=RATE,output="sos"),y)
        y += body*sosfilt(butter(2,[90,290],btype="bandpass",fs=RATE,output="sos"),y)
        write("fire",take,y,.89,12)

if __name__ == "__main__":
    master()
