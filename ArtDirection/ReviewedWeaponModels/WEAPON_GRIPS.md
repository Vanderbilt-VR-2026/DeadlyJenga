# Weapon grip audit

Branch codex/candy-melee-six, target origin/Sprint_5 through the integration owner. The verified source candidate is 4ac2fe6915ba8c9ad483a2101ded606c874b6607. It follows 45c2702f337cd571daa64e8c1af65b21a52522dd for the 39-item version including the six new melee items, candy trio and Sugar Four. The published base used by the stack was 404d5c9dad529b76335de2705ba25921a01cf0e7. No further Core changes.

Characters/Player now resolves fingers in avatar space while preserving model-space poses. New or revised grips include 22 primary profiles, a separate chain gun handle, shaft wraps, offhand cradles and a moving Wafer Double fore-end. Powers and wearables retain their own pose paths. Checked mesh projections, approximate trigger reach, and staged diff. No hit, damage or packet changes.

Desktop fixture DeadlyJenga.DevTools.Editor.ArsenalExpansionChecks.RunGripRoster checks finger lengths, primary pose inversion, trigger movement and support placement on both sides, then checks the actual roster in Game. Submitted once as guns-grips-4ac2fe69 on the gameplay candidate. Read WeaponGripRoster.txt for the result. A numerical check does not establish visual clearance. Inspect close-up hand poses during swap, reload and aim in each hand, on an independent peer, and in tracked VR before acceptance.

The earlier melee test on 51f612f28fb6fd717db4b94832d51c6d9a16a59e passed Maul checks, logged a connection error and could not find the held Glaze Chain after a drop. The melee fixture now waits for the held object with state diagnostics. That drop sequence and the earlier trio automatic depletion failure remain separate open checks. No central integration or APK claimed.
