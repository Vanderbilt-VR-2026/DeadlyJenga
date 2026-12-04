# Marina harbor audio (Q53 boats, Q54 lobby footsteps)

All 40 clips in Resources/CandyAudio/MarinaHarbor are original procedural audio made for Deadly Jenga
(NumPy noise, sines and resonators). No recordings, sample packs or downloads were used.
The generator, 48 kHz masters, MP3 previews and SHA-256 list are in the Workboard folder
claude-catchup-20261203/evidence/audio/q53-q54-boats-footsteps (make_sounds.py, fixed seeds).

Installed copies are 32 kHz mono PCM; loops were resampled with an FFT (circular) resampler so they stay seamless.
Unity imports them as mono Vorbis: one-shots decompress on load, loops stay compressed in memory.

| Cue (MarinaHarborSounds) | Files | Played by |
| --- | --- | --- |
| HullLap, EngineIdle (loops) | BoatHullLap-01..03, BoatEngineIdle-01..03 | CandyBoatAudio, nearest boat only |
| CruiseDrone (loop) | CruiseShipDrone-01..03 | CandyBoatAudio, nearest cruise ship only |
| HullSlap, Splash | BoatHullSlap-01..05, BoatSplash-01..04 | CandyBoatAudio, on each bob trough (two nearest boats) |
| Creak, Rigging | BoatCreak-01..04, BoatRigging-01..05 | CandyBoatAudio, random timers (two nearest boats) |
| SandStep, WoodStep | FootstepLobbySand-01..06, FootstepLobbyWood-01..06 | CandyPlayerAudio via CandyLobbyFootsteps (lobby art only) |
