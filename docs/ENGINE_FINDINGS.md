# Bannerlord (v1.5.7) engine findings

Facts established by experiments on the shipping game while building the sim and the mod it tests. Each is something that was not obvious and cost time. "Verified" means observed in the real engine; "unverified" means inferred.

## Process / launch

* **"Mod change detected" modal** (`#32770`, button OK) appears when the active module list differs from the last run and deletes the runtime shader cache. Invisible on a hidden desktop - click it programmatically. *Verified.*
* The game must live on a local drive; .NET refuses to load DLLs from a network path. *Verified.*
* Hidden-desktop launch (`CreateDesktopW` + `STARTUPINFO.lpDesktop`) works for rendering, ticking and in-engine screenshots; no audio output there. *Verified.*
* A game window pushed off-screen on the normal desktop, or turned into a layered click-through window, makes the mission tick stall and later crashes with an access violation in `TaleWorlds.Native.dll`. *Verified.*
* `engine_config.txt` options useful for headless runs: `postfx_motion_blur=0`, `postfx_dof=0`, `disable_sound=1`, `safely_exited=1` (prevents the Safe Mode prompt). *Verified.*
* Steam: moving a game to another library by hand needs an `appmanifest_<appid>.acf` in the new library's `steamapps` and a `libraryfolders.vdf` that lists the new path; a minimal manifest makes Steam run a full verify/update (here ~95 GB staged and committed) - plan for it. *Verified.*

## Bones and animation

* `Skeleton.SetBoneLocalFrame(i, frame)` + `UpdateEntitialFramesFromLocalFrames()` from `MissionBehavior.OnMissionTick` sticks to the render; animation overwrites every tick, so set it every tick. *Verified.*
* The human skeleton has exactly 28 bones (pelvis, l/r thigh, calf, foot, toe0, spine, spine1, spine2, neck, head, l/r clavicle, upperarm_twist (+1), foretwist (+1), hand, finger0). Spare bones (finger0, toe0) can carry custom skinning for jiggle. *Verified.*
* A module **cannot add engine animation assets**; custom motion = per-tick bone overrides. *Verified.*
* Actions map to animation clips: `Agent.GetCurrentAction(channel).GetName()` returns the action (`act_...`); `agent.ActionSet.GetAnimationName(ref ActionIndexCache)` returns the clip name used by the action sets (`ready_thrust_1h`, `release_slashright_1h`, ...). An `AnimationClip` is a time range (`Source1..Source2`, 30 fps keys) of a big `SkeletalAnimation`. `Agent.GetCurrentActionType(channel)` gives the broad type (`AttackMeleeAllBegin`, `JumpStart`, `Guard`, ...). *Verified.*
* Jump is channel 0/1 actions `act_jump`, `act_jump_loop`, `act_jump_end` (types `JumpStart`, `FallAllBegin`, `JumpEnd`). A controller that overrides bones must yield while these run. *Verified.*

## Weapons

* An engine-wielded weapon is attached with its own fixed frame and **ignores bone overrides**; a custom-posed weapon needs your own `GameEntity` (`GameEntity.CreateEmpty` + `AddMultiMesh` + `SetGlobalFrame` every tick). *Verified.*
* A custom weapon item **must** declare `body_name` and `item_holsters`, otherwise the game crashes when the agent spawns. *Verified.*
* Item flag `ForceAttachOffHandPrimaryItemBone` makes the engine hold - and hit with - the weapon in the **left** hand. If your visible sword is elsewhere, hits come from the wrong place. *Verified.*
* Item `weapon_length` (cm) extends the reach of the engine's melee check. The hit shape is the item's `body_name` physics shape (`bo_sword_one_handed` = two compiled capsules: blade radius 3.2 cm, guard 1.2 cm); there is no thickness attribute and the compiled shape cannot be authored with the available tools. *Verified (shapes read), thickness unverifiable.*
* `Mission.MeleeHitCallback(ref AttackCollisionData, Agent attacker, Agent victim, GameEntity, ref float, ref MeleeCollisionReaction, ...)` is the native-called per-contact hook; a Harmony prefix can filter contacts. Filtering by distance to the *visible* blade rejected everything because the engine's hold frame differs from the visible mesh. *Verified.*
* The engine weapon entity's frame (`Agent.GetWeaponEntityFromEquipmentSlot`) is not reliable for a hidden-mesh item. *Verified.*

## Voice and sound

* Engine voices (grunt, pain, death...) are played natively; `Agent.MakeVoice` is only the managed entry. The **voice definition index on the agent visuals** selects the voice set: `MBAgentVisuals.SetVoiceDefinitionIndex(-1, 1f)` silences an agent (definition string becomes empty), the game stayed stable. Definitions live in `Native/ModuleData/voice_definitions.xml` (`female_01`..). *Verified.*
* `SoundEvent.CreateEventFromExternalFile(programmerEventName, soundFilePath, scene, is3d, isBlocking)` needs the name of an existing FMOD *programmer sound* event; the game's own is `event:/Extra/voiceover`. An invented name returns an event that plays nothing. *Verified by ear by the developer.*

## Input

* The user's real key bindings are in `Documents\Mount and Blade II Bannerlord\Configs\BannerlordGameKeys.xml`; nearly every letter is bound. Number keys 1-4 in a battle open the order menu (not weapon slots). *Verified.*
* Input polling: `Input.IsKeyDown(InputKey.X)` works from a mission tick; combos need explicit modifier checks. *Verified.*

## Misc

* Agent scale (~1.055) makes `MatrixFrame.TransformToLocal` (assumes orthonormal) give wrong results; compose with `TransformToParent` and normalise manually. *Verified.*
* The Windows desktop-capture of the *user's* screen must never be used for sim screenshots - only in-engine `Utilities.TakeScreenshot`.
* Modules loaded through Harmony: the Harmony module must come first in the module list; the mod should only touch `HarmonyLib` types when the `0Harmony` assembly is present, so it still loads without it.

## BannerlordVR interaction (engine-verified with a simulated hand/finger write)

* BannerlordVR poses the hand's `finger0` bone (weapon grip, finger curl) and drives the hands from the controllers **after** a module's tick. A jiggle rig hung on `l_finger0` (breast) / `r_finger0` (ponytail), children of the hands, follows that pose: simulating a finger rotation visibly collapses the breast and throws the ponytail out. *Verified (screenshots, `sim.py vr`).*
* Writes made in `MissionBehavior.OnPreDisplayMissionTick` are **not rendered** (the pose is already submitted); writes in `OnMissionTick` are. A "fix late in the frame" therefore does nothing.
* What works: a Harmony postfix on `Skeleton.UpdateEntitialFramesFromLocalFrames` that re-seats the spare bones on their body bones (stored relative to spine2/pelvis/head) whenever anyone updates the skeleton. Simulated finger pose: breast bone 57.3 deg off its target before, 0.2 deg after. *Verified.*
* Jiggle strength in VR is the same as the normal game (25 m/s^2 clamp); only single-frame spikes above 90 m/s^2 (tracking snap/recentre) are dropped.
* `sim.py vr` / `sim.py test vr` run this on the headless sim; `sim.py up --vr` boots in VR mode (remembered by build --restart/test).
* "Unable to initialize Steam API" (`#32770` "Warning") blocks a hidden boot when Steam is not logged in. `enginesim/listwin.ps1` lists the windows on the sim's hidden desktop.

## Flowing hair (ponytail) physics
* The ponytail is one bone (`r_finger0`), so "water-like" hair = a lighter, longer, less-damped pendulum (damping 0.3 -> 0.2, buoyant gravity x0.65), trailing drag against body velocity, a slow idle drift, and a second lagging spring stage (wave overshoot), blended 60/40. `CIRITH_HAIR` scales it (0 = old stiff pendulum). Same in VR and non-VR (tilt cap 0.8 rad VR, 1.05 rad otherwise).
* `sim.py hair [--vr]` runs a stress sequence, records per-tick ponytail angle / breast / glute offsets (`jigrec start|stop <file>`), and writes `out/gifs/hair_<mode>.gif`, a stills strip and a graph (examples in `docs/media`). Screenshot hitches suppress jiggle excitation, so judge motion from the graph, not only the GIF. Large GIFs (>15 MB) may not animate in previews: frames are cropped, 64 colours (~5 MB).
* **Fake curl on one bone:** the ponytail has a single bone, so it cannot bend for real. The bone matrix is sheared toward the lagging 2nd stage (`I + k * bend (x) restDir`, bend capped at 0.55, ~15% stretch at the cap) so the tip trails the root in any direction. The engine renders a sheared bone matrix (verified in screenshots); the Harmony re-seat still works because it only composes frames. Real segments would need extra skeleton bones, which a module cannot add.

## Fit against the mesh the engine actually draws (arm-angle trap)
The packaging step (dump_slots.angle_arms) rotates the arm vertices ~19.2 deg about the shoulder, weighted by arm-bone weight, before they go into the tpac. Any offline fit/overlay made on the un-rotated glb is
therefore wrong in game (measured 10-17 cm at the arm; symptom: hollow/thin forearm). Fit against the rotated mesh (transplant/armangle.py, fit_exact.py FIT_ANGLE=1).
Verifying: sim command `bones` then `bonesw` dumps the engine skeleton's entitial bone frames (ModuleData-side shots/bones.txt); transplant/ingame_cmp.py compares it with the offline FK (identical, 0.00 cm), so a
mismatch is always in the mesh/skinning, not the pose. Direct geometry scan: transplant/geoscan2.py (ANGLE=0/1) = nearest-surface distance both ways vs the mirrored original.
Result after refit: right arm mean 0.67 cm, p95 1.6 cm.

## Jiggle spike hardening (2026-11-29)
Jiggle.Update now, in VR and flat alike: (1) drops single-frame accelerations >90 m/s^2 (was VR only), (2) low-passes the acceleration input (tau 25 ms), (3) slew-limits the breast/glute output (3 m/s) and the ponytail direction (20 rad/s) so nothing can pop between frames. Sim: flat walk recording max per-frame step breast 0.27 cm, glute 0.24 cm, pony 4.8 deg; vrsim: breast 0.56 cm, pony 1.5 deg, re-seat angle error 0.2 deg.

## Breast spike with the sword unequipped (2026-11-29)
Without a custom clip the engine leaves only the ENTITIAL bone frames current; the local frames are stale. Jiggle re-seated l_finger0 (breasts) with SetBoneLocalFrame computed from the parent's entitial frame, so after UpdateEntitialFramesFromLocalFrames the bone landed ~15 cm off the chest and the bra stretched into a spike (WeaponAnim does not have the problem because it rewrites every local frame each tick). Fix: before placing spare bones, Jiggle rewrites ALL local frames from the current entitial frames. Verified offline (transplant/stretch_unw.py skins the body mesh with the engine bones dumped by sim commands brdbg2/brdbg3: stretched breast-bone edges 86 verts -> 0) and in the engine render.

## Stronger jiggle (2026-11-29)
Default gain 1 -> 2.0 (CIRITH_JIG=1 restores the old strength), springs a little softer/less damped (breast 5.8 Hz zeta 0.09, glutes 4.2/4.4 Hz zeta 0.11), displacement cap 3.5 -> 5 cm, acceleration clamp 25 -> 35 m/s^2, output slew limit 3 -> 6 m/s. Walk/strafe recording in the sim: breast rms 0.76 -> 2.30 cm (max 1.9 -> 5.0), glutes rms 1.38 -> 3.22 cm (max 3.35 -> 5.0). Spike gate, input low-pass and ponytail rate limit unchanged.

## Jiggle bugs out when the player dies (2026-11-29)
On death the agent leaves Mission.Agents and IsActive() turns false, so the runtime loop stopped touching it, and the engine's ragdoll hangs the spare bones (l_finger0 = breasts, r_finger0 = ponytail, toe0 = glutes) off the hands and feet they are parented to - the breast mesh shot out to the hand. Fix: `Jiggle.Corpse()` re-seats the spare bones on the chest/pelvis/head every tick for dead agents, driven from the `jig` dictionary (not Mission.Agents), and the dictionary entry is kept until the agent is deleted / has no visuals. Sim (`kill` test command): ragdoll placement was 22-52 deg off the body, after the re-seat 0.0-0.1 deg (log lines "corpse reseat: ... angleOff pre=.. post=.."). Corpse bones keep the last jiggle offset (no more spring motion). Could not frame the corpse in a screenshot (it lies in the grass), so the visual result is only confirmed by those numbers. CIRITH_NOCORPSE=1 disables the fix for A/B. New sim commands: `kill` (lethal blow on the player), and `shot/cam` work on the corpse.

Death fix in VR mode (2026-11-29): checked headless with `sim.py up --vr` + `vrsim on` + `kill`: ragdoll placement 25-52 deg off the body, after the re-seat 0.1-0.2 deg and breast-to-chest distance 0.740 m (= rest value) every tick; the VR re-seat patch and Corpse() do not fight.

## Custom health HUD + slow regen while wearing her armor (2026-11-29)
* **HUD swap (desktop only; VR keeps the default):** `Hud.cs`. The default player health bar is `AgentHealthWidget id=HeroHealthWidget` inside the `MissionGauntletAgentStatus` view's movie (private field `_gauntletLayer`, `GauntletLayer.UIContext.Root`; widget tree dump = sim command `widgets`). While the main agent wears a cirith_ piece the default widget is hidden (`ShowHealthBar=false`, `IsHidden`, `IsVisible=false`, `SetGlobalAlphaRecursively(0)` - its own `CheckVisibility()` re-shows it otherwise) and our own `ImageWidget`s (track, damage trail, fill, frame) are created in the same parent, so they inherit layer, scale and visibility. Layout unit = 0.8333 px at 1600x900. Animation: smoothed fill, lagging trail after damage (0.45 s hold), flash on damage, shimmer, low-health pulse.
* **Sprites from files:** `SpriteFromTexture` is internal (create by reflection: `(Texture, width, height)`), the texture is `TaleWorlds.Engine.Texture` -> `EngineTexture` -> `TaleWorlds.TwoDimension.Texture`. Use **`Texture.LoadTextureFromPath(file, folder)`** (absolute folder works, PNG ok). `Texture.CreateFromByteArray` / `CreateFromMemory` silently hand back the FIRST texture created for every later call (all sprites showed the first image) - do not use them for more than one image.
* Art pipeline: `enginesim/mk_hud.py` splits the user's HP art into frame (window cut out of the track), track and fill strips (power-of-two strips; 848x18 did not render). Files in ModuleData/hud (not in the repo).
* **Regen:** 0.4 HP/s (env `CIRITH_REGEN`, 0 = off) for agents wearing her armor, starting 3 s after the last damage. The engine rounds health writes UP to whole points: writing `Health + 0.007` each tick healed ~120 HP/s - collect the fraction and write whole HP only.
* New sim commands: `widgets`, `types <substr>`, `members <Type>`, `sethp <n>`, `army`, `kill`.
