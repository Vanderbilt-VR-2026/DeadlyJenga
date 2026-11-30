# Approved tsunami soundscape

Evan approved the tsunami auditions and requested gameplay wiring on November 30, 2026.

The approved recordings and production trigger routes are already included in base
`800732611598b211e1fcc84dd32fe9840a784c53`; this change records approval and checks their imported bindings rather than adding duplicate playback.

Presentation/Audio owns recorded defaults in CandyTsunamiSounds. Presentation/Visuals
routes warning, approach, crest, lip crash, splash impact, falling spray, swept blocks,
barrel, immersion and aftermath through CandyWaveFeedback and CandyWaveContactVisual.
CandyEnvironment attaches the feedback component. The ten stable cue IDs remain
editable/discoverable in Candy Audio Sound Studio; authored bank overrides remain supported.

All 15 WAVs were SHA-256 compared with the approved audition files, including the
revised swept-block and underwater recordings: all match. Default.asset has no authored
tsunami overrides. No Core, World physics, scene or package changes are needed.

Validation entry point:
`DeadlyJenga.CandyAudio.Editor.CandySoundStudioChecks.RunTsunamiDefaults`
checks the effective authored/default cue, imported AudioClip identity, variant count,
nonempty sample data, loop settings and enabled volume for all ten cues / fifteen clips.
This is an imported-asset/binding check, not a live gameplay or headset listening test.
Runtime timing, spatial mix, repeat cleanup, independent peers and Quest listening remain
separate checks. No new runtime pass or APK inclusion is claimed here.

Owner: Codex Disasters-Bots-Multiplayer, branch codex/disasters-visual-closeout.
Target: origin/Evan_FINAL_Sprint; MAIN owns integration/publication.
