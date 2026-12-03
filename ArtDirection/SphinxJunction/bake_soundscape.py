"""Install the approved Claude soundscape WAV masters, preserving Unity asset GUIDs."""
import argparse
import shutil
import wave
from pathlib import Path

LAYERS = {
    "01-Dune-Wind-and-Drifting-Sand": "DuneWind",
    "02-Stone-Chamber-Air": "StoneBreath",
    "03-Locomotive-Steam-and-Rails": "TrestleSteam",
    "04-Empty-Saloon-Awning-Sign-Sand": "SaloonPorch",
    "05-Quicksand-Edge-optional": "QuicksandEdge",
}

if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("masters", type=Path)
    masters = parser.parse_args().masters
    dest = Path(__file__).resolve().parents[2] / "Assets/_DeadlyJenga/Presentation/Audio/CandyAudio/Resources/CandyAudio/EgyptianCowboy"
    for name in LAYERS:
        with wave.open(str(masters / (name + ".wav")), "rb") as wav:
            if (wav.getframerate(), wav.getnchannels(), wav.getsampwidth(), wav.getnframes()) != (44100, 2, 3, 882000):
                raise ValueError(f"Unexpected format or length for {name}")
    for name, asset in LAYERS.items():
        shutil.copyfile(masters / (name + ".wav"), dest / (asset + ".wav"))
