# Desktop handling for Sprint_5

Source branch `codex/desktop-handling` targets `origin/Sprint_5` from `58d42c010f1ff3b408642394ef80d06d0e8024b2`. No dependency on the separate arsenal art branch. No Core changes, network format changes or new packages.

## Local settings and behavior

Desktop Comfort offers mouse speed, stick speed, zoom sensitivity, vertical stick speed, stick curve and look dead zone. Values persist on that device. Default stick speed is 225 degrees per second horizontally and 82 percent vertically. The balanced curve blends 38 percent linear with 62 percent quadratic after removing the inner 11 percent and reaching maximum at 95 percent. Mouse deltas remain direct. Zoom uses the ratio of the half-angle tangents of the displayed lens and base field of view. Turning off camera motion also disables sprint widening. Aim suppresses render-only camera motion.

Standard desktop movement keeps instant direction changes and the existing speed limits. Jump taps during the last 100 ms of descent can be consumed on grounded contact. Normal climb and vault checks go first. A fire press and release received in one frame can reach an armed input reader once. Existing equipment and match rules still decide whether an action succeeds.

## Evidence and review

Run `DeadlyJenga.DevTools.Editor.AvatarFootworkChecks.RunGameBatch` through a checked desktop editor. The earlier e42628f484f3ca26a52ab1cae2318f0c2cdc2ddb request stopped before launch because a worker had local changes.

Verified candidate 48b763f44ffa3782076bea1ab8517fc788d44418 supersedes b21892807bd609c8f1847d829443c7212ec12ce6 (movement ran off tower) and 66f17115997368442b3719c9fc74252a8dc774a0 (Block collider excluded). Desktop Game, castle, virtual gamepad, successful exit with four passes. The artificial support uses a walkable Surface on a kinematic Block. The fixture simulates focus and clears input suspension before driving frames in batch mode.

- Response math passed at 101 stick samples and simulated 30, 60, 120 and 240 Hz. Projection math passed.
- A same-frame trigger tap registered for one armed frame only. This check covers input and does not assert an authoritative hit.
- Actual Game trial at 30 Hz capture stayed supported 72/72 frames, travelled 8.04 units and measured 0.000 degrees yaw drift after release. The jump tapped on frame 7 launched on frame 9.
- Pending integration by MAIN. Verify physical mouse, gamepad, menu interaction, quick zoom, aim tracking, controller wear, live comfort and multiplayer separately. No headset or build claim.
