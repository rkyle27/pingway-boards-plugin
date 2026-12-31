# Pingway plugins

This repository has two Dalamud plugins for FINAL FANTASY XIV. Both are in the same plugin list (see [Install](#install)):

- [Pingway Boards](#pingway-boards): the Boards of pingway.app in game
- [Pingway Tools](#pingway-tools): a Discord DM when your duty pops or someone sends you a tell

# Pingway Boards

A small Dalamud plugin for FINAL FANTASY XIV that shows the **Pingway Boards** from [pingway.app](https://pingway.app) in an in-game window:

- **Static recruitment**: Looking for members / Looking for a static
- **FC recruitment**: Looking for members / Looking for an FC
- **Community events**: the Featured top 3 first, then the events starting soonest

It has the same filters as the website (search, content, role / job, region / Data Center / world, FC style, event day and sort), and the boards look like the website (cork board, FC board, chalkboard, paper posters).

The plugin is **read-only and text only**. There are no sign-up, recruit, invite or star buttons: each poster has **View full poster**, which opens that poster on pingway.app in your browser after a warning (OK / Cancel). Links on posters are shown as text and also open only after a warning that names the site.

Open it with `/pboards`, or from the Dalamud plugin list. The texts follow your game client language (English, Français, Deutsch, 日本語).

In the settings you can tick **Demo: sample posters** to see built-in, made-up posters without any internet use.

## Install

1. In game, type `/xlsettings` and open the **Experimental** tab.
2. Under **Custom Plugin Repositories**, paste this address, tick the box next to it and press **Save**:

   ```
   https://raw.githubusercontent.com/rkyle27/pingway-boards-plugin/main/repo.json
   ```

3. Open `/xlplugins`, search for **Pingway Boards** or **Pingway Tools** and install it.

# Pingway Tools

Pingway sends you a Discord DM when

- your **duty pops** (with the name of the duty),
- someone sends you a **tell** (sender, world and the full text).

You can turn each of the two on or off. Open the window with `/ptools`. The texts follow your game client language (English, Français, Deutsch, 日本語).

**Link it to your Discord account**

1. Log in on [pingway.app](https://pingway.app), open **Dashboard > My Settings > Pingway Tools** and press **Get code**.
2. Paste the code in the plugin window and press **Link**. A code works once, for 10 minutes.
3. Check that the Discord name shown is yours and press **Yes, that's me**. Nothing is sent before that.

**Duty pops**

- **Deep Dungeons**, **Extreme** (with Unreal), **Savage** and **Ultimate** have their own checkbox. Deep Dungeons are off at the start, the others are on.
- The same duty is not sent again for 30 seconds. You can change the time.
- **Never a DM:** Trust, Duty Support, squadron missions, Occult Crescent, Eureka, Bozja, Zadnor, Delubrum Reginae, variant dungeons, quest battles, Hall of the Novice, the Masked Carnivale, treasure dungeons, the Diadem, ocean fishing, GATEs, seasonal events, explorer mode, and an unrestricted party when you are alone. Also not when you are alone and the duty is ready within 3 seconds: you have just registered and are still there.
- **Pop-up on queue:** shows what you are in queue for and whether a DM will come. If not, it asks "Want a DM for this?". **Yes** counts for this queue only and changes no setting. It closes by itself after 15 seconds (you can change that) or when the duty pops. A chime plays with it. It has its own volume slider and a test button, and also follows the game's Master and System Sounds volume. You can turn both off.

**Send test DM** shows whether Pingway can DM you: allow DMs from server members in Discord and be in a server with Pingway. If pingway.app or Discord can't be reached, tells wait and are sent later, as long as the game is running.

**Privacy.** If you link the Pingway Tools plugin, it sends Pingway your duty pops and the tells you receive (sender, world and text), so Pingway can DM them to you. Pingway does not save them. You can unlink it at any time, in the plugin or in My Settings. The plugin only talks to `https://pingway.app/api/tools-plugin`: no telemetry, no game automation. The key of the link is kept in the plugin's own config file on your PC; don't share that file.

# About both plugins

## Privacy of Pingway Boards

- The plugin only reads the public Boards feed: `GET https://pingway.app/api/boards-feed` (when the window opens, then at most every 2 minutes while it is open).
- No login, no cookies, no telemetry. Nothing about you or your character is sent.
- It does not read other players' data and does not automate anything in the game.
- In demo mode it makes no network requests at all.

## Good to know

- Pingway is not affiliated with or endorsed by Square Enix or Discord. FINAL FANTASY XIV is a registered trademark of Square Enix.
- Third-party tools, including Dalamud plugins, are against the FINAL FANTASY XIV terms of service. Pingway Boards only displays public text and Pingway Tools only reads your duty pops and incoming tells, which keeps the risk low, but it is never zero. Use them at your own risk.

## Building

The plugins are built by GitHub Actions (`.github/workflows/build.yml`): .NET 10, the Dalamud dev files from goatcorp's official distribution, and `Dalamud.NET.Sdk` 15.0.0 (the only package). Tagging `v*` publishes a Pingway Boards release with `latest.zip` (`.github/workflows/release.yml`). Pingway Tools has its own releases, `PingwayTools-v*` with `PingwayTools.zip`, which are never marked as latest (`.github/workflows/release-tools.yml`).

`python3 tools/check.py` checks the JSON files, the 4 language files, the demo posters and the images without .NET. `dotnet run --project tests/PingwayTools.Tests` tests the parts of Pingway Tools that need no game.

The board and poster pictures in `PingwayBoards/Assets` were made from the website's own Boards CSS with `tools/render_assets.py` and `tools/optimize_assets.py`.

## License

[AGPL-3.0](LICENSE)
