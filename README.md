# evertried-dx

Quality-of-life and rebalance patches for **Evertried** (native Linux Steam build, Unity 2019.4 Mono,
Steam app id `1607040`). Nothing from the game is redistributed: the tools here modify your own
installed copy and keep backups of every file they touch.

## How the mods work
BepInEx cannot load on this build: the game's `mscorlib.dll` is stripped (no `File.WriteAllText`,
...), so the preloader dies before it can log. Instead `tools/Patcher` (Mono.Cecil) injects calls into
`Assembly-CSharp.dll` that run code from `src/EvertriedQoL`. It first checks that every game member the
helper uses still exists in the stripped assemblies, and always patches a fresh copy of the pristine
`Assembly-CSharp.dll` it saved to the backup folder, so reinstalling is safe.

## Features
- **Mastery** - skills with real mastery data (the game's 120/240/720 table) unlock their tiers at 40, 80 and
  120 casts (`MasteryScaler.CastsPerTier`, 40 casts per tier). The few trees that only have the game's small
  default thresholds (10/20/30) use a quarter of them, 3/5/8 (`MasteryScaler.Factor`). Each skill cast adds 1 xp
  and tiers are cumulative thresholds on `SkillTreeData`, so the thresholds are replaced once per skill tree
  before any of its data is read (this includes save loading). Saved xp is kept as is, but `SetXpAmount` clamps
  it to the top tier's threshold (`MasteryScaler.ClampXp`), so a skill past the new max sits exactly at max.

- **Halloween skin** - the Linux depot predates the Halloween update, so "Enter Code" with `trickortreat` did
  nothing. `DxSkin` ports the skin (Jack-o'-Warrior) from the Windows build: `tools/extract_skin.py` reads its
  sprite sheet, 141 sprite rects, scarf colours and One With All gradient from *your* Windows install into
  `Managed/halloween.dxskin` (game art, never committed; `WINDATA=<Windows Evertried_Data>`, which
  `tools/deploy-remote.sh` defaults to this machine's Steam copy when it is the Windows build). The Windows
  skin's animations are frame-for-frame copies of the Killer skin's, so the ported skin plays Killer's
  animations and a `LateUpdate` added to `PlayerCharacter` and `PlayerCharacterDemo` swaps each
  `Player_Killer_N` sprite for `Player_Halloween_N`. Its scarf is the default scarf with an orange gradient
  (`PlayerEffects.SetActiveScarf` argument rewrite). The stripped CoreModule has no `Sprite.Create`, so
  `SpriteIcall.cs` binds the engine's `UnityEngine.Sprite::CreateSprite_Injected` internal call directly.
  The skin is appended to `PlayerSkinsCollection` as index 5, as on Windows. Uninstalling resets a save that
  is wearing it back to the default skin, since the unmodded game has only 5.

- **Free floors** - winning an ordinary combat floor banks free floors that depend on how far that floor is
  below your floor record (`FloorRecord`, saved by the game over screen): 5 or fewer = none, 6-15 = 1,
  16-25 = 2, 26-35 = 3, 36-45 = 4, more than 45 = 5. Each banked free floor clears the next ordinary combat floor right after it is
  built, before the movement tiles are shown: input is locked, every hostile enemy is killed through the
  normal damage path (gold and xp are awarded; gold enemies first, because they pay nothing when they are the
  last one standing) and the level victory is triggered. Cleared floors earn nothing. Within 5 floors of the
  record banked floors are dropped and every floor is played. Stores, NPC floors, bosses, endless mode, custom
  floors, the tutorial and reloaded saved floors neither earn nor spend; banked floors wait for the next
  ordinary combat floor, and a new run starts with none. An Ekin killed by a clear dies like a normal enemy
  and does not arm its explosion (`Enemy_Explosive.OnDeath` prologue). Hazards and constructions left on the
  floor are destroyed through their own death path (animation included); like the enemies, they can give Focus.
  Hooks: `LevelManager.EndCurrentLevel` (prologue), `LevelManager.StartLevel` (epilogue), `Enemy_Explosive.OnDeath`.

- **Controllers** - the game reads pads through Unity's legacy joystick axes, numbered for Windows XInput.
  On Linux the same control lands on a different axis per driver: the right trigger shows up as the game's
  d-pad X, the d-pad hat as its d-pad Y, triggers rest at -1. Result: menus only answer to the left stick
  and the d-pad is swapped, dead or stuck. `DxPad` reads gamepads straight from evdev (`/dev/input/event*`)
  instead, where the kernel reports every pad with the same codes (BTN_SOUTH/EAST/..., ABS_X/Y/RX/RY/Z/RZ,
  ABS_HAT0X/Y or BTN_DPAD_*), and answers the game's own button and axis queries with the right values.
  It follows whichever pad was used last (rescans every 2 s, so hot-plugging works) and falls through to
  Unity's original behaviour if no pad can be opened. Face buttons are mapped by position, so
  Xbox/Steam-virtual pads (xpad reports BTN_X/BTN_Y), PlayStation (hid-playstation) and Nintendo
  (hid-nintendo) pads all give the same layout. The glyph set shown is still the one chosen in the game's
  controller menu; it no longer affects how input is read. Hooks: `ControllerInputs.GetControllerValue`,
  `InputHandler.GetControllerButtonIndex`, and every call to `Input.GetAxis`, `Input.GetAxisRaw` and
  `Input.anyKeyDown`. Create `/tmp/evertried-dx-debug` to log each pad press in `Player.log`.
  The settings entry that used to read "Gamepad Type" now reads "Glyph Set" (localized text patched in
  `DxText`), since it only picks the button icons.

- **Skippable splash** - the boot splash (`DxSplash`) takes one press per step: A/B/X/Y or Start on any gamepad
  (or Enter, Space, Escape, a click) jumps to the start of the next fade-out of the part currently on screen,
  and that fade plays normally. Presses only count while a logo is held (not during fades or the gaps), and the
  title screen ignores input until its 2 s fade-in is over (`MainMenu.ActiveUpdate` guard).
  The splash clip (`SplashScreen_Main`, 12.58 s) is a Dangen sting ending at 5.0 s, then three logos that fade
  out at 6.58, 9.08 and 11.58 s. The game's stripped UnityEngine has no `Animator.Play`, so the clip position
  is tracked in the helper and `Animator.speed` is raised just enough to land on the target. Hook:
  `SplashScreen.Start`.
- **Ascend runs once** - `MainMenu.StartSession` is guarded (`DxMenu`), so pressing Ascend again while its
  animation plays cannot restart it or replay its sound.
- **Ascend input lock** - while the Ascend animation plays after a run is chosen, the main menu ignores input
  (`DxMenu.SessionStarting` feeds the `MainMenu.ActiveUpdate` guard).
- **Trance only while meditating** - the game tests `MeditateTurns >= 0` (always true), so Meditate's top mastery
  stopped every Focus loss whenever the skill was merely selected. It is now `> 0`: protected only during the meditation turns.
- **Run start/leave input lock** - while a run starts (Ascend animation, including the mastery picker) or is left
  (pause menu or game over to the main menu), every panel ignores input (`PanelControllable.Update` guard).
  Cleared when the next scene starts.
- **Faster title fade-in** - the splash End clip (2.0 s) is played at 2.0/1.75 speed so the fade takes 1.75 s;
  the menu accepts input when it is over.
- **Mark follows the Denial boss** - the floor 10 boss (`Boss_Smoke`) has no body of its own (smoke cells move around
  and one is vulnerable); a Mark was parented to its fixed root and stayed on the ground. `DxBoss` re-parents
  the mark effect to the vulnerable cell (the Windows build overrides `ApplyMark` for this boss).
- **Zone intro cannot stick** - the zone intro art starts animating 0.5 s after it is shown; skipping it (Accept
  twice) inside that delay ended the sequence first, the animation then played anyway and its end event was
  ignored, so the art covered the game for the rest of the session while play went on under it. `DxCutscene`
  drops the delayed start once the sequence has ended and logs it to `Player.log`.
- **No freeze after a crash** - a turn is a chain of coroutines, and Unity never resumes a coroutine waiting on one
  that threw, so any exception mid-turn locked the game for good. Every game coroutine (286) is wrapped: an
  exception ends it as if it had finished and is logged (`[EvertriedQoL] Coroutine ... threw`). If a player action
  (attack, move, skill) was open and nothing ends it within 5 s, `DxGuard` raises `OnPlayerActionEnd` so the enemies
  take their turn (`The player action never ended ...`). Test: create `/tmp/evertried-dx-throw`; the next player
  attack throws inside its animation and the run must carry on.
- **Crash fixes from Player.log** (`DxGuard`) - an electric pylon pushed along its own link was hit by the link's
  new cell on the tile it was leaving, pushed again, and so on until a stack overflow (every turn it stood there);
  damage during its own move is ignored. An enemy the game removes as "defective" (a Dasher blocked mid-dash)
  stayed on the tile it was dashing to, and attacking that tile froze the run; its tiles are freed first.
  Ballista and ice projectiles with a non-cardinal direction threw on an array index of -1; alignment is skipped.
  `DxPad` no longer creates an empty `InputHandler` at boot (1000 exceptions during the splash).
- **Mastery progress is never lost** (`DxSave`) - the game keeps mastery xp in memory and writes it only when the
  scene changes, once per scene: any later save in that scene is "Blocked repeating save", and the next scene
  reloads everything from PlayerPrefs. The Disable Focus Timer row used to run a full save mid-run, so every cast
  after touching it was dropped at the next game over; it now writes only `GameData`. Every floor start also
  writes `PlayerProfile` straight to PlayerPrefs, so a frozen or killed game loses at most the current floor.
  Test: create `/tmp/evertried-dx-xp`; each floor start adds 1 Bomb xp, which must show in `prefs` at once and
  survive game over, the main menu and `kill -9`.
- **Battery always applies** (`DxBattery`) - Battery makes 1 random skill (cost 2+) cost 1 less from Focus Lv 5,
  and every skill from Focus Lv 10 (Generator); the slot is re-picked each floor. The game asked for the slot before
  Battery was in the modifier list (and not at all when Battery replaced another modifier), so a new Battery did
  nothing until the next floor or Focus tier change; it now applies at once. A skill swapped in or out no longer
  moves the discount blindly: the pick is kept if its skill still qualifies, otherwise re-picked. Test: create
  `/tmp/evertried-dx-battery` (add `/tmp/evertried-dx-battery-off` to see the game's own behaviour); floor 1 logs
  each step.
- **New skill slot cue** - the Windows build animates a freshly gained slot with a new outline shader/material
  that the Linux data lacks; `DxSlot` blinks the slot's outline instead.
- **Glyph set is only glyphs** - `InputHandler.PromptSwitchInversion` (which swapped A/B and X/Y for the Switch
  glyph set) does nothing while the evdev pad layer is active, and axis names are matched by prefix. The PS4
  glyph set also reads its horizontal d-pad from the axis named `VerticalDPad`, which prefix matching cannot
  tell from the real vertical d-pad, so `Axis.OnControllerTypeChange` always picks the Xbox names while a pad
  is active (and the game is told again when a pad becomes active).
- **Disable Focus Timer** - the Windows build has this setting (`GameData.FocusTimerDisabled`, a row under
  "Controls"), the Linux depot (older) does not. `DxFocus` stores it in the save under the Windows key
  (`GetKeys` slot 1, the Linux build's unused `GoldMultiplier`), stops `FocusMeter.TimerMultiplier` when on,
  and `DxSettings` clones the "Controls" dropdown into a new row. Texts are the Windows build's.
  While `/tmp/evertried-dx-debug` exists, the settings row layout and (via `DxHost`) large dark UI panels,
  cameras and the pixel camera are logged to `Player.log`, and `/tmp/evertried-dx-exp` accepts live
  experiments (see `DxHost.RunExperiments`).

- **No black world** - after a level starts or the game is unpaused the world went black on the native Linux
  build under gamescope (HUD fine, `Player.log` clean). Live experiments isolated it to the game's
  `Hidden/BilinearSharp` upscale shader (`PixelArtCamera.useUpscaleShader`); the game's other path (integer
  point-filtered upscale + stretch) never goes black and is crisper, so `DxPixel` switches to it when the
  pixel camera starts.

- **Steam achievements** - the Linux depot has no Steamworks, so unlocks never reached the Steam account.
  `DxSteam` loads a `libsteam_api.so` (a copy in `Evertried_Release_Data/Plugins`, else the one inside Proton or
  another installed game), connects to the Steam client that launched the game, and mirrors the game's saved
  unlock list (`AcheivementsUnlocked`) to Steam: past unlocks on the first run, new ones as they happen. The
  game's keys are Steam's API names. It does nothing, and logs why, when the game was not started from Steam.

## Linux build fix
The native Linux build does not start properly on current distros (glibc >= 2.41, e.g. Fedora 43+,
SteamOS 3.7+): FMOD's libraries are flagged as needing an executable stack, glibc refuses to load
them, and the game runs without audio (`DllNotFoundException: fmodstudio` in `Player.log`).
`tools/fix_fmod.py` clears that flag.

    ./install.sh              # needs the .NET SDK (DOTNET_ROOT, default ~/.dotnet) and python3
    ./install.sh uninstall    # restores the original files

Backups of every touched file live in `~/.local/share/evertried-mods/backup`. A Steam update or
"verify files" reverts the patches; run `./install.sh` again.

## Moving a Proton/Wine save to the native build
Under Proton, Unity keeps PlayerPrefs in the Wine registry. `tools/reg2prefs.py` converts the
`[Software\\Dan Domingues & Lunic Games\\Evertried]` section of `<prefix>/pfx/user.reg` into the
native `~/.config/unity3d/Dan Domingues & Lunic Games/Evertried/prefs` file. Close the game first;
the target is backed up as `prefs.bak-<timestamp>` and device-specific keys are kept from it.

    python3 tools/reg2prefs.py ~/.local/share/Steam/steamapps/compatdata/1607040/pfx/user.reg \
        "$HOME/.config/unity3d/Dan Domingues & Lunic Games/Evertried/prefs" [--dry-run]

The game has no Steam Cloud support, so saves are never synced; back up `prefs` yourself.
