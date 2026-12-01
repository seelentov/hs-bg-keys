# HSKeys — keyboard controls for Hearthstone Battlegrounds

A BepInEx plugin that lets you play a whole Battlegrounds game from the keyboard. The mouse keeps working as usual, and you can mix both at any time.
A controls panel sits in the top-right corner, R / F / Q badges sit over the Tavern buttons, and numbers appear over cards whenever the digit keys pick something.

| Key | Action |
|---|---|
| Space | card under the cursor: Tavern — buy; hand minion — play at the right end of the warband; spell — cast; warband minion — sell |
| Shift+Space | Magnetic minion in hand: pick a Mech with a digit or E (no Mech — same as Space) |
| S | hand minion: play it (Choose One / target first) and sell it right away; warband minion — sell |
| E | target / option under the cursor (same as a click); in the Tavern — activate your hovered minion |
| R / F / Q | refresh / freeze / upgrade the Tavern |
| 1–8 | hero pick, Discover, Choose One option, target (your minions left to right), Mech for Magnetic |
| Esc | cancel |

Works in Battlegrounds only; it does nothing in menus or other modes. The panel follows the game language (Russian or English).

## Installation

Requires BepInEx 5. Download `HSKeys.dll` from [Releases](../../releases).

### Windows

1. Install BepInEx — the easiest way is the [HSFast](https://github.com/AgitoReiKen/hearthstone-speedhack/releases) package
   (faster animations, F2/F3): extract the .zip into the Hearthstone folder.
2. Put `HSKeys.dll` into `Hearthstone\BepInEx\plugins\`.
3. Launch from Battle.net as usual.

> Not tested on Windows — only on macOS.

### macOS (Apple Silicon and Intel)

The package expects the game in `/Applications/Hearthstone`.

1. Download `HSKeys-mac.zip` from Releases and extract it **into `/Applications/Hearthstone`**
   (you get `BepInEx/`, `libdoorstop.dylib`, `run_bepinex.sh`, `install-mac.sh`).
2. Optional — speed-up: take `BepInEx/plugins/HSFast.dll` from the [HSFast](https://github.com/AgitoReiKen/hearthstone-speedhack/releases) zip
   and put it into `/Applications/Hearthstone/BepInEx/plugins/`.
3. In Terminal:
   ```sh
   xattr -dr com.apple.quarantine /Applications/Hearthstone/BepInEx /Applications/Hearthstone/libdoorstop.dylib
   chmod +x /Applications/Hearthstone/run_bepinex.sh /Applications/Hearthstone/install-mac.sh
   /Applications/Hearthstone/install-mac.sh
   ```
4. Launch **only from Battle.net** ("Play"). Started directly, the game can't log in.

**After every Hearthstone update** Battle.net restores the original game executable and the mod is gone:
close the game, run `/Applications/Hearthstone/install-mac.sh` again, launch from Battle.net.
Uninstall: `/Applications/Hearthstone/install-mac.sh uninstall`.

How it works: `install-mac.sh` replaces `Hearthstone.app/Contents/MacOS/Hearthstone` with a script that starts
the original (`Hearthstone.real`) through BepInEx (`run_bepinex.sh`, doorstop). `BepInEx/unstripped_corlib` holds the full
Mono libraries for macOS (the game ships stripped ones).

Log: `/Applications/Hearthstone/BepInEx/LogOutput.log`.

## Building

```sh
dotnet build -c Release                       # macOS, game in /Applications/Hearthstone
dotnet build -c Release -p:HSDir="C:\Program Files (x86)\Hearthstone" -p:Managed="C:\Program Files (x86)\Hearthstone\Hearthstone_Data\Managed"
```

## Disclaimer

This is a client modification, which Blizzard's terms do not allow. Use at your own risk.
Hearthstone patches may change the game's internal methods; the plugin will then need an update.
