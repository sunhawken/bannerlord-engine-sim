# How the "headless" Bannerlord works

Bannerlord has no headless mode for the singleplayer/custom-battle client, so the sim runs the **real game on a hidden Windows desktop**. Nothing appears on your screen, the game cannot grab your mouse or keyboard, and the engine still renders, ticks, simulates physics and takes screenshots from *inside* the process. This page is the short recipe; `HOW_IT_WAS_MADE.md` has the story and the dead ends, `ENGINE_FINDINGS.md` the engine facts.

## 1. The recipe

1. **A module that is also the test harness** (`enginesim/CirithSim`). It is installed into `<game>\Modules\CirithSim` (SubModule.xml + `bin\Win64_Shipping_Client\CirithSim.dll` + ModuleData). With no environment variables set it is a *passive* gameplay mod; the harness only wakes up when `CIRITH_CHAR` is set (`SimSubModule.Harness`).
2. **Own desktop.** `run_engine_sim.ps1` creates a desktop object and starts the game on it, so no window ever reaches the user's desktop:
   ```powershell
   $desk = [Dsk]::CreateDesktopW("CirithSimDesk_xxxx", 0, 0, 0, 0x000F01FF, 0)       # user32
   $si.lpDesktop = "CirithSimDesk_xxxx"                                              # STARTUPINFO
   [Dsk]::CreateProcess($exe, "`"$exe`" /singleplayer _MODULES_*Native*SandBoxCore*CustomBattle*CirithSim*_MODULES_", ..., $bin, [ref]$si, [ref]$pi)
   ```
   Rendering, the mission tick and `Utilities.TakeScreenshot` all work there; there is no audio device (`SoundEvent.Play()` returns false).
3. **Straight into a battle.** The harness (env `CIRITH_CHAR` = test character id, `CIRITH_SCENE` = scene, default `battle_terrain_a`) skips the menus: at `OnInitialState` it starts a Custom Battle with one test unit through `CustomBattleHelper`, then waits for the agent to exist. `CIRITH_RUNTIME=1`, `CIRITH_LIVE=1` and `CIRITH_SIMCMD=1` switch on the normal-game behaviours and the live command channel.
4. **Make the boot unattended.**
   * `engine_config.txt` (Documents\Mount and Blade II Bannerlord\Configs): `safely_exited = 1` before and after every run (the sim kills the game, otherwise the next launch shows the Safe Mode prompt); for sim runs `postfx_motion_blur=0`, `postfx_dof=0`, `disable_sound=1`. The user's own file is saved and restored.
   * **Never leave the user muted:** the sim switches `disable_sound=1` (and blur/DoF off) in `engine_config.txt` while it runs. A pristine copy of the user's file is kept in `engine_config.txt.cirith_user` (refreshed only while the file does not look sim-edited) and is restored right after boot and again by `sim.py down`; a crashed run can no longer leave the user's game without sound. The headless game itself stays silent (no audio device on the hidden desktop + `disable_sound=1` read at startup).
   * The game shows a modal **"Mod change detected"** box (class `#32770`, button OK = delete shader cache) whenever the active module list differs from the last launch, and "Unable to initialize Steam API" when Steam is not logged in. On a hidden desktop nobody can click, so the boot just sits there. The launcher polls the game's desktop (`EnumDesktopWindows`) every 300 ms and presses OK (`BM_CLICK`) - this was the cause of weeks of "random" hangs.
   * `opera_crashreporter` is killed on sight so a crash dialog never appears on the real desktop.
5. **Persistent mode (`-Persist`, what `sim.py up` uses).** Boot once (~65 s), keep the process alive, and talk to it through two files in `Modules\CirithSim`:
   * `simcmd.txt` - the client writes `id|command args`;
   * `simout.txt` - the engine (`SimCommands.cs`, polled from the mission tick) answers `id|ok|text`;
   * `simready.txt` appears when the mission is running; `shots\*.bmp` are in-engine screenshots (`Utilities.TakeScreenshot`), converted to PNG by the client.
   Commands include: `state`, `script on|off` (take the controller away from the player), `wield [off]`, `move forward|back|left|right <s>`, `attack ...`, `sprint [off]`, `cam az el dist h`, `shot name [az el dist h]`, `bring`, `freeze`, `hp`, `jigrec start|stop file`, `bones`/`bonesw` (dump the engine skeleton), `brdbg*`, `vrsim`, `reload`, `quit`. Camera: azimuth in radians, elevation ~0.1, distance ~1.5, target height ~1.2.
6. **A CLI for scripts and AI assistants (`enginesim/sim.py`).** One JSON document per call, exit codes 0 ok / 1 check failed / 2 sim not running:
   ```
   python enginesim/sim.py up                     # boot once
   python enginesim/sim.py run "script on; wield; wait 4; shot a 1.57 0.1 1.5 1.2"
   python enginesim/sim.py build                  # dotnet build the DLL (add --restart to reload it)
   python enginesim/sim.py down
   ```
   `up --vr` boots with `CIRITH_VR=1` so the VR code path (hand-driven bones, re-seat patch) can be tested without a headset (`vrsim`).

## 2. Things that bite
* The game must be on a **local** drive (.NET refuses DLLs from network paths).
* While the sim runs, `Modules\CirithSim\AssetPackages\*.tpac` is **locked**: `sim.py down` before copying a new package, then `up`. Rebuilding the DLL needs a restart too (`build --restart`).
* The first screenshot after a boot or after a long `wait` often has a bad camera; take a throw-away shot first.
* Never change the module list between runs (it triggers the Mod change box; the launcher handles it, but boots are slower). Extra modules (Harmony, ButterLib, camera mods, Sandbox/StoryMode) did not reach the battle on the hidden desktop in 560-1000 s - use `-Visible` for those setups.
* A window pushed off-screen on the *normal* desktop stalls the mission tick; that is why the hidden desktop is used instead.
* Do not point the sim at a personal Bannerlord profile you care about: it edits `engine_config.txt` (and restores it).

## 3. Letting a human play the same build
`powershell -File enginesim\run_engine_sim.ps1 -Visible` starts a normal visible game window (no hidden desktop, no command channel) that boots straight into the test battle with the full outfit and a free camera; close the window when done. If `Modules\StuffedHoleEnhancedThirdPerson` is installed, its camera mod and requirements are added to the module list automatically. Without BannerlordVR in the module list the run is non-VR.

## 4. What it is good for
Engine-accurate checks that offline tools cannot give: skinned-mesh rendering with the real shaders, animation overrides (`SetBoneLocalFrame`), jiggle physics numbers (`jigrec`), VR re-seat behaviour, hit/damage tests, and A/B screenshots of texture/mesh changes - all scripted, repeatable, and invisible to the person using the PC.
