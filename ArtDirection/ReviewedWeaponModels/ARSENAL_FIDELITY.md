# Weapon presentation handoff

Source branch `codex/arsenal-fidelity` targets `origin/Sprint_5` from `58d42c010f1ff3b408642394ef80d06d0e8024b2`. The initial export checkpoint `220e588817f4afb02a3e3b675b4ba6efd3490a3f` needs its follow-up compile correction. Take the branch together. No new Core or network state.

Run `python ArtDirection/ReviewedWeaponModels/weapon_faces.py` with NumPy in a hydrated checkout. It reads every WART payload and checks triangle orientation, bounds on indices, finite vertex data and multiple colors. The four Blender exporter families run the same check with correction on staged output. Preserve existing Unity meta files. Review any change to the mesh section keys or local bounds before copying into Resources.

The fourth finish coordinate is shared by the exporter and DuplexSurface. Existing tags below 10 retain their legacy behavior. Codes 10 through 13 select jawbreaker speckles, waffle relief, melon pulp and sugar. Codes 14 through 18 drive the mint disk, cola bubbles, paired end accents and chocolate bar. Codes 30 through 43 and 50 through 55 count down belt beads and toffee stamps. Keep an entire triangle on the same code. The held renderer sets per-instance spent fraction and bite phase. Pickups default to a full model.

For desktop validation use ArsenalExpansionChecks.RunGripRoster and RunCandyTrio, then WeaponLookCapture.Run for in-game inspection. Compare the first person and external views, dropped model, final shot and reload. Inspect tablet page changes in both columns. Listen for swing and contact cues under gameplay ambience. Check tracked controllers, stereo materials, frame time and remote avatars separately. Source checks alone do not establish device acceptance.

## December 15 desktop review

The verified remote runtime candidate on codex/arsenal-fidelity is b2a21a95b1cc185f6afeeac294c941d971e29ae3. Use the full branch from the base above for Sprint_5. The following handoff commit is documentation only. No new Core contract or changes to network state.

- 2639b2c9622f3cd58f3a1937d7e5314d62875f91 passed 392 GripRoster, 73 SugarShots and 52 ConfectioneryFive checks. The initial 329 capture checks covered 39 held models but stacked drops obscured frames. RunFidelity now hides unrelated pickup renderers during held views only.
- 20e4b463f78e2fd5d4df6402967b18d58c31a49c passed 90 CandyTrio and 114 MeleeSix checks. Fifty swing takes have up to 7 dB lift with a soft knee above .68, targeting -12.7 dBFS maximum 50 ms RMS. All retained their sample counts and rates. The four chainsaw swings were already louder.
- b2a21a95b1cc185f6afeeac294c941d971e29ae3 changes only the melon shader after those tests. WeaponLookCapture.RunFidelity in Game, castle Demo passed 70 checks with no runtime errors. Both tablet groups wrapped and returned, every item was reachable, and all five sampled fire requests succeeded. Inspect MelonRush-bite-28 and MelonRush-bite-48 for the curved transition across adjacent pulp sections.

Ready for integration review. Verify the live mix, controller pointing, other avatar face shapes, stereo rendering and independent peers on the integrated build. No APK or headset result here.
