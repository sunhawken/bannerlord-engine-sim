# Bannerlord engine sim

A **real-engine test rig for Mount & Blade II: Bannerlord (v1.5.7)** mods. It boots the actual game on a hidden Windows desktop (no window, no mouse/keyboard grab), starts a Custom Battle with your test character, and lets a script or an AI assistant drive it: move, jump, sprint, swing, spawn a target dummy, take in-engine screenshots, read game state, assert things. Nothing is emulated: every check runs on the shipping game.

It was built while porting a custom character (armor, weapon, animations, jiggle physics, voice) into Bannerlord - the example mod in this repo (`CirithSim`) is that project's DLL. The sim itself is generic; the Cirith parts are optional.

> Game assets are Taleworlds' property and are **not** included. You need your own Bannerlord install (Steam). The companion repo with the asset pipeline is <https://github.com/sunhawken/bannerlord-tpac-armor-port>.

## What you get

| piece | what it is |
|---|---|
| `enginesim/run_engine_sim.ps1` | installs the module into the game folder and launches Bannerlord (hidden desktop, or `-Visible`), auto-dismisses the game's blocking dialogs, collects log + screenshots. `-Persist` keeps the game running after boot |
| `enginesim/sim.py` | **machine-oriented CLI** (one JSON document per call, exit codes 0/1/2): `up`, `down`, `status`, `run "<cmds>"`, `test <suite>`, `log`, `build --restart` |
| `enginesim/simctl.ps1` | thin PowerShell client of the same command channel |
| `enginesim/CirithSim/src/SimCommands.cs` | the engine side of the live command channel (reads `simcmd.txt`, answers in `simout.txt`) |
| `enginesim/CirithSim/src/SimSubModule.cs` | module entry + the older one-shot harness (auto Custom Battle, scripted cameras, screenshots) |
| `docs/HEADLESS.md` | **start here:** the short recipe for how the headless (hidden-desktop) Bannerlord works, its command channel, CLI and gotchas |
| `docs/HOW_IT_WAS_MADE.md` | the full story: how it was built, in order, with the dead ends |
| `docs/ENGINE_FINDINGS.md` | Bannerlord engine facts discovered on the way (APIs, quirks, crash causes) |

## Quick start

Requirements: Windows, Bannerlord on a **local** drive (the .NET runtime refuses DLLs from network paths), Steam running, .NET SDK, Python 3 with Pillow, `Bannerlord.Harmony` module if you want the Harmony-based parts.

1. Edit the game path (`T:\SteamLibrary\...`) in `CirithSim.csproj`, `run_engine_sim.ps1` and `sim.py`.
2. Build the DLL: `cd enginesim\CirithSim; dotnet build -c Release -o bin`.
3. `python enginesim/sim.py up` - boots once (~65 s), stays up.
4. Drive it:

```
python enginesim/sim.py run "state; script on; wield; wait 1; bring 1.3; freeze; attack right 1.2; wait 1.5; hp; shot swing 0.6 0.15 3.2 1.0"
python enginesim/sim.py test all --keep
python enginesim/sim.py log --grep "hitbox|voice"
python enginesim/sim.py down
```

`state` returns one line such as `pos=(785,550,46) hp=100/100 wield=cirith_sword action=act_none/Other maxSpeedMult=0.74 weaponAnim=Idle boosted=False enemies=Elthild d=202 hp=100`.

### Engine-side commands

`ping`, `state`, `script [on|off]` (hand the player to the script), `cam az el dist h`, `camoff`, `shot name [az el dist h]`, `move forward|back|left|right sec`, `attack right|left|up|down sec`, `block sec`, `stop`, `jump`, `sprint [off]`, `wield [off]`, `give`, `voice <Type>`, `bring dist` (teleport the nearest enemy in front of you), `freeze [n]` (turn enemies into target dummies), `heal`, `hp`, `reload`, `log text`, `quit`. Client-side: `wait <seconds>`.

### Test suites (`sim.py test ...`)

`smoke`, `vr` (BannerlordVR finger-pose deformation of the jiggle bones must be re-seated), `sprint` (speed multiplier on and off), `voice`, `jump` (the engine's own jump must play), `attacks` (action/animation names recognised), `hit` (a swing at a frozen enemy must reduce its hp), `give`. Each check prints its evidence. Add your own in `sim.py` (`SUITES`).

A first full run on the real engine: sprint 0.74 -> 1.11 and back; jump plays `act_jump/JumpEnd` and rises 0.66 m; frozen enemy 1.3 m away went 89 -> 83 hp from swings.

### VR mode

`sim.py up --vr` boots with `CIRITH_VR=1` (no headset needed; remembered for `build --restart` / `test`). `sim.py vr` shoots a contact sheet (`out/shots/vr_sheet.png`): normal / simulated VR finger pose without the fix / with the fix. Engine commands: `vrsim [on|off] [nofix]`, `vrjig`. `enginesim/listwin.ps1` lists windows on the hidden desktop (finds blocking dialogs such as the Steam sign-in warning).

## Known limits

* The hidden desktop has **no audio**: sound events are created but cannot be heard; verify audio by ear in a visible run.
* Do not hide the game window on the *normal* desktop (off-screen, or a layered "ghost" window): the game stalls or crashes with an access violation in `TaleWorlds.Native`. Use the hidden desktop (the default) or a normal visible window.
* Keep the module list identical between runs: a different list triggers the game's "Mod change detected" box and a shader-cache wipe (slow boot). The launcher script clicks the box for you.
* `sim.py` assumes the Cirith test character `cirith_w_main` for some suites; change `--char` and the suites for your own mod.
* Campaign-only behavior (e.g. the inventory keeper) is not covered: the sim runs Custom Battle.

See `docs/HOW_IT_WAS_MADE.md` for how everything works and why it is built this way.
