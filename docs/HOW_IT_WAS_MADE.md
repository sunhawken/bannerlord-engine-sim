# How the engine sim was made

This is the build story, in order, including what failed. The goal: **test a Bannerlord mod on the real engine without a human playing**, fast enough to iterate. The mod being tested was a custom character port (armor, weapon, animations, jiggle, voice); the sim grew out of its needs.

## 1. The starting point: a module that is also a test harness

A Bannerlord module is a folder in `Modules\` with a `SubModule.xml`, XML data and a managed DLL. The DLL (`CirithSim.dll`, .NET Standard 2.0, built against the game's own `TaleWorlds.*.dll`) derives from `MBSubModuleBase`. When the environment variable `CIRITH_CHAR` is set, the module becomes a **harness**:

* it waits for the main menu, then starts a **Custom Battle** programmatically with one test unit (the character id from the env var) in a chosen scene;
* a mission behaviour (`SimBehavior` / later `CirithRuntimeBehavior`) runs every tick, finds the player agent, places a camera, waits, takes screenshots with `Utilities.TakeScreenshot`, writes `cirithsim.log` and exits the process.

Without the env var the same DLL is *passive* - items, jiggle, animations and hotkeys only - so the module can ship for normal play. That dual use is why the sim runs against the exact build users would run.

## 2. A launcher that never touches the user's desktop

`run_engine_sim.ps1` copies the module into `<game>\Modules\CirithSim`, sets the env vars and starts `Bannerlord.exe /singleplayer _MODULES_*...*_MODULES_` directly (no launcher). To keep the developer's mouse and keyboard free it creates a **separate Win32 desktop** (`CreateDesktopW`) and starts the game there with `STARTUPINFO.lpDesktop`. The game renders and ticks normally; nothing appears on the user's screen and it cannot grab input. Housekeeping done by the script:

* temporarily sets `postfx_motion_blur=0`, `postfx_dof=0`, `disable_sound=1` in `engine_config.txt` (restored afterwards) and marks `safely_exited=1` so the Safe Mode prompt never appears;
* kills the crash-reporter window if the game dies;
* converts the engine's `.bmp` screenshots to PNG.

## 3. Scripted views, then a one-shot test mode

Early tests were "boot, take N screenshots from scripted camera positions, quit" (`CIRITH_VIEWS=<file>` with lines `name azimuth elevation distance targetHeight fov`). The camera override is a `Camera` object assigned to `MissionScreen.CustomCamera` by reflection each tick. Later one-shot modes were added by env var (`CIRITH_WTEST`, `CIRITH_MOTION`, `CIRITH_ATTACKTEST`, ...), each a scripted scenario inside the DLL. They worked but every experiment cost a **full boot (1-5 minutes)**.

## 4. The key discovery that made animation testing possible

`Skeleton.SetBoneLocalFrame` followed by `UpdateEntitialFramesFromLocalFrames` called from `MissionBehavior.OnMissionTick` **sticks to the rendered pose** (probe: raising the head bone 0.3 m). The engine's animation system overwrites bones every tick, so the mod sets them again every tick. This gives a mod full control of bone poses at runtime without adding any engine animation asset (which a module cannot do). Everything bone-related (jiggle on spare bones, custom idle/walk/run/sprint clips) rests on this.

## 5. Why the hidden-desktop boot suddenly "hung" (and the fix)

After weeks of working, hidden boots started stalling forever right after `reading sound_files xml files` in the engine log. The visible window worked. Dumping the window list of the game process (EnumWindows) showed a top-level dialog `#32770` titled **"Mod change detected"** with an OK button: *"A change in your active mods was detected. Deleting the runtime shader cache..."* The game shows it whenever the list of active modules differs from the previous launch. On the hidden desktop nobody could see or click it, so the boot looked frozen (and the sim had changed the module list by loading Harmony, a camera mod, etc.).

Fix: the launcher polls for that dialog on the game's desktop (`EnumDesktopWindows` for the hidden desktop, `EnumWindows` otherwise) and sends `BM_CLICK` to its OK button. Lesson: when a headless Windows app hangs, enumerate its windows first.

Corollary: keep the module list identical between runs; every change wipes the shader cache and makes the next boot slow.

## 6. The persistent sim: boot once, drive live

Boot time dominated iteration. The fix is a **command channel**:

* the DLL (`SimCommands.cs`, enabled by `CIRITH_SIMCMD=1`) polls `Modules\CirithSim\simcmd.txt` about ten times a second from `OnMissionTick`;
* each line is `<id> <command> <args>`; the answer is appended to `simout.txt` as `<id> ok|err <text>`; a `simready.txt` marker appears when the channel is live;
* commands are tiny wrappers over engine APIs: `MovementFlags` / `EventControlFlags` for moves, attacks and jumps (with `Agent.Controller = None` so player input does not fight the script), `TeleportToPosition` + `Controller = None` to turn the nearest enemy into a frozen target dummy, `GetCurrentAction(1)` + `ActionSet.GetAnimationName` for the current animation, `GetAgentDrivenPropertyValue(MaxSpeedMultiplier)` to verify a speed boost, `Utilities.TakeScreenshot` for pictures.

`run_engine_sim.ps1 -Persist` boots on the hidden desktop, restores the user's engine config, and returns while the game keeps running.

### What did NOT work

* **Hiding the window on the normal desktop** (moved to -32000,-32000, or made a layered/click-through "ghost" window): the engine stalls its mission tick after a few seconds, then crashes with an access violation in `TaleWorlds.Native.dll`. Only a real window on a real or separate desktop is stable.
* Running with the extra camera/VR modules loaded on the hidden desktop wasted hours before the dialog was found (see section 5).

## 7. A client built for an AI assistant

The human-friendly PowerShell client (`simctl.ps1`) was replaced as the primary interface by `sim.py`, designed to be called by a script or an AI agent:

* **One JSON document per invocation**, nothing interactive, stable exit codes (0 ok, 1 check failed, 2 sim not running).
* `up` / `down` / `status` manage the process; `run "cmd1; cmd2; wait 1.5; cmd3"` executes a script and returns a result per command; `shot <name>` returns the PNG path.
* `test <suite>` runs scripted scenarios and returns **pass/fail with evidence** (numbers and log lines), e.g. sprint multiplier before/during/after, enemy hp before/after swings, the actions seen while jumping.
* `log --grep` and `build --restart` complete the edit-build-test loop without leaving the tool.

The state line is `key=value` text so it can be parsed without a schema.

## 8. What the sim found (examples)

* A hit test showed swings **did** damage a frozen enemy once the sword item's left-hand attach flag was removed (before that, hit contacts were 0.4-1.4 m from the visible blade).
* Jump: the unique animation controller overrode the engine's jump; the `jump` suite now proves the engine's `act_jump` / `JumpEnd` actions play and the character rises ~0.66 m.
* Sprint: the x1.5 speed boost is verified by reading `MaxSpeedMultiplier` while the sprint state is forced, and its removal on release.
* Voice: events are created for every voice type; because the hidden desktop has no audio, `Play()` returns false there - audible checks still need a visible run.

## 8b. VR mode without a headset

A user report ("breast shoots out in VR") was reproduced headless: `CIRITH_VR=1` puts the mod in VR mode, and a test-only `SimMod()` rotates the spare finger bones the way BannerlordVR's grip/curl does. Dead ends: perturbing the whole hand compounded each frame and exploded the mesh; a "late" re-seat in `OnPreDisplayMissionTick` did not render (pose already submitted); pixel-diff assertions were too noisy (idle sway) so the suite checks bone angles (`PreDeg`/`PostDeg`). What worked: a Harmony postfix on `Skeleton.UpdateEntitialFramesFromLocalFrames`. Another hang cause found on the way: Steam not signed in shows a modal "Unable to initialize Steam API" on the hidden desktop (`listwin.ps1` finds it).

## 9. Rebuilding it for your own mod

1. Keep your mod's DLL passive unless an env var is set, as in `SimSubModule.OnSubModuleLoad`.
2. Copy `SimCommands.cs`; add a call `simCmd.Tick(Agent.Main, dt)` from any `MissionBehavior.OnMissionTick`.
3. Add your own commands/suites (`Run` switch in `SimCommands.cs`, `SUITES` in `sim.py`).
4. Point the three path constants at your game folder; run `sim.py up`.
