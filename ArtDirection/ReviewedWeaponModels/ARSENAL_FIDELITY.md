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

## Follow-up on playback and motion

Use verified remote candidate 416abae3a741409a897978d4bc0a35d8d52c4dec on codex/arsenal-fidelity for Sprint_5, superseding the earlier review above. The complete branch includes the earlier presentation changes. No Core or network schema changes. Pending MAIN integration.

- ArsenalExpansionChecks.RunMeleeSix on 2a1316eaa2b33fdd2bcd463628a256a0790d5e90 caught 19 of 20 local cue requests still loading. After preloading on local equip, 42b9c35a321ea01d9ec1b8c4fa5428b50991dbd0 passed 128 desktop checks. All 20 observed sources were loaded and unmuted at volume 0.832. Listen under gameplay ambience for final balance.
- Characters now tracks bash cancellation separately from firing and uses the replicated Spiker crystal number to select the recoiling hand. Last runtime code change aa852d4d1648340198c236c43143b01026862ec9. Its moving magazine comparison sampled during automatic fire. The next check at 6e087df60cd238b92c81a86200999f548529cd09 confirmed the shader value after release but counted seed descendants twice. The fixture now checks the numbered groups in order and requires enabled renderers.
- WeaponLookCapture.RunFidelity passed 91 checks at d6cecbd0c36e94576dcea9f8e71c71e7f75f1611. A first-person screenshot still showed the white rind through the red flesh. 8474674154edc525627a0ce9670e827e14f96f97 corrected the pulp, passed the same 91 checks and restored red flesh in the matching view. Both Spikers recoiled separately. Melon Rush had 11 visible pairs for 11 remaining rounds. Four shader depletion fractions matched their magazines. Selector reachability and row bounds passed.
- The final asset change extends weapon_faces.py to detect closed, consistently inverted components by signed volume. The slice uses a separate side test because it spans five animated sections. Before applying this to a new intentionally inward shell, review whether it represents a cavity. The 34-file check passed. The eight repaired assets changed 19,654 triangles and retained positions, colors, tags and section order.
- WeaponLookCapture.Run in desktop Game on castle Demo at 416abae3a741409a897978d4bc0a35d8d52c4dec passed 330 checks with zero runtime errors, including held shader checks on 39 models. Matched Melon Rush and Break Time captures show the restored pulp and wrapper. This does not establish exact Blender parity, other players' views, headset audio or APK inclusion.
