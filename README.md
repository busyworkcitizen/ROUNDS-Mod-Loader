# ROUNDS Mod Loader

Drop mod files onto the window and they go into your modded ROUNDS. Then click **Play ROUNDS Modded** to play with them. For Windows and Mac.

It is made for passing mods to friends: one player makes a zip of their mods, the other drops that zip in, and both games have the same mods. No unzipping and no copying files by hand.

![The window](docs/window.png)

## Download

Get it from the [**Releases** page](../../releases/latest):

| Computer | File |
|---|---|
| Windows | `ROUNDS-Mod-Loader-Windows.exe` |
| Mac with an Apple chip (M1, M2, M3, M4 …) | `ROUNDS-Mod-Loader-Mac-Apple-chip.zip` |
| Older Mac with an Intel chip | `ROUNDS-Mod-Loader-Mac-Intel.zip` |

Not sure which Mac you have? Apple menu → **About This Mac**. "Chip: Apple …" means Apple chip; "Processor: … Intel …" means Intel.

**The first time on a Mac:** unzip it, move **ROUNDS Mod Loader** to Applications and double-click it. The Mac says it can't check the app, because it isn't from the App Store. Click **Done**, open **System Settings → Privacy & Security**, scroll down and click **Open Anyway**. After that it opens normally.
If the Mac ever says the app "is damaged", open Terminal and run `xattr -cr "/Applications/ROUNDS Mod Loader.app"`, then try again.
Don't move the app, or replace it with a newer version, while it is open: quit it first (⌘Q). An app that was moved while open can't load its parts any more, and says **Open ROUNDS Mod Loader again**.

**The first time on Windows:** if a blue "Windows protected your PC" box comes up, click **More info**, then **Run anyway**.

## What you need

A ROUNDS that already has **BepInEx** (the mod loader ROUNDS mods run on): there is a `BepInEx` folder next to the game. This app puts mods into that game; it doesn't add BepInEx itself.

It finds the game by itself when it is in one of the usual places: a `ROUNDS Modded` folder (in your user folder on Windows, in Applications on a Mac), next to the app, or the Steam copy of ROUNDS. Otherwise click **Change game folder…** and pick it. The app remembers it.

## Putting mods in

1. Quit ROUNDS.
2. Drop the mod files onto the window, or click **Choose files…**. It takes:
   - a `.zip` from Thunderstore (what r2modman and the "Manual Download" button give you),
   - a mod's `.dll`,
   - a mod folder, or a zip or folder with many mods in it,
   - a zip made with this app (see below).
3. It shows what will happen, mod by mod:

   | Mark | Means |
   |---|---|
   | `+` | added |
   | `↑` | updated (the copy in your game is replaced) |
   | `=` | already in your game, the same files: nothing to do |
   | `!` | might not work: left out unless you tick the box for it |
   | `×` | can't be added: it needs another mod, which the line names |
   | `−` | taken out (only when you tick the box for it) |

4. Click **Put them in**, then **Play ROUNDS Modded**.

Before anything goes in, every mod is checked against your game: that the other mods and parts of the game it uses are there. A mod made for an older ROUNDS, or one that needs a mod you don't have, gets a `!` with the reason, so you don't find out by the game breaking.

A mod you switched off (in `BepInEx/plugins-disabled`) stays switched off when it is updated.

## Playing

Click **Play ROUNDS Modded**. It starts Steam first if Steam isn't running (click Play again once Steam has logged in), then starts the game with its mods and waits until BepInEx says every mod has loaded. If a mod didn't load, or the game closed, it says so.

Steam's own Play button starts your normal Steam copy of ROUNDS, which has no mods. Everyone who plays together needs to start the modded copy, so their mods match.

**On a Mac**, macOS can stop the mod loader: it says ROUNDS or `libdoorstop.dylib` "can't be opened", and the game closes. That happens when the game's files came from a download. There are two ways past it:

- Tick **Get past macOS's block** under the game folder and click Play again. The app then takes macOS's download mark off the files in that game folder (what `xattr -dr com.apple.quarantine` does) before it starts the game. When the app sees those marks before a start, it offers to do this itself.
- Or open **System Settings → Privacy & Security**, scroll down, click **Open Anyway**, and click Play again. After a blocked start, the app has a button that opens that page.

## Sharing your mods with a friend

1. Click **Make a zip of all mods…** and save the zip. To share only some mods, click them in the list first.
2. Send the zip. (Discord's free limit is 10 MB; for a bigger zip use a link, such as Google Drive or Dropbox.)
3. Your friend drops the zip, still zipped, onto ROUNDS Mod Loader and clicks **Put them in**.

A zip of *all* your mods makes their game match yours exactly: mods they have that you don't are taken out too (they can untick that). Mod settings files go along, but settings they already have stay as they are. Mods in a zip from this app go in even when the check isn't sure about them, because they already work in your game.

## Nothing is lost

- Nothing is deleted. Every mod that is replaced or taken out is moved into `BepInEx/mod-loader-backups/<date and time>`, to put back by hand if you want.
- If anything goes wrong halfway, every step before it is undone, so the game is never left half-changed.
- New files are copied next to their place and compared byte by byte before they are moved in.
- It won't change anything while ROUNDS is open.
- `BepInEx/mod-loader-backups/history.txt` lists every change it made.

To take mods out, click them in the list and click **Take out…**.

## Building it

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```
dotnet test                                   # the tests (they make fake games in a temp folder)
dotnet run --project src/RoundsModLoader      # start the app
```

- `src/RoundsModLoader.Core`: reading mods, checking them, planning and making the changes. No window code.
- `src/RoundsModLoader`: the window ([Avalonia](https://avaloniaui.net/)).
- `tests/RoundsModLoader.Tests`: tests of both, including the window drawn without a screen.
- `build/package-windows.ps1` and `build/package-mac.sh` (on a Mac) make the files on the Releases page.

Every push is built and tested on Windows and macOS. Pushing a tag such as `v1.0.1` makes a release with the Windows and Mac downloads.

## License

[MIT](LICENSE). ROUNDS Mod Loader is a fan-made tool. It isn't made by or connected with the makers of ROUNDS, and it doesn't contain any part of the game or any mod.
