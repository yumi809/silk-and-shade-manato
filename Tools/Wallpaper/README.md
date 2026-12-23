# Interactive wallpaper for Windows

**English** · [Русский](../../Docs/Readme/wallpaper-ru.md)

Manato lives on your desktop, behind the icons: he breathes, blinks and follows the cursor with his eyes.

> Only want something to download? Take a [ready live wallpaper](https://yumi809.github.io/silk-and-shade-manato/wallpapers.html?en). This page is about the 3D version you can touch and dress.

## Build it

There is no ready file: the model would be inside, and its terms do not allow sharing it. Building your own takes one click.

1. Do steps 1–4 of [the main guide](../../README.md#run-it-in-unity), so that Manato already works in Unity
2. Choose **Tools → Silk and Shade → Build Windows wallpaper (local only)** and wait. The first time takes a few minutes
3. The folder `Build/Wallpaper` opens. Run **`SilkAndShadeWallpaper-Setup-x64.exe`** in it

Windows may warn about an unknown publisher: the file was built on your computer and is not signed.

## Controls

| Action | How |
|---|---|
| Turn or touch | hold the left button on the character and drag |
| Zoom | mouse wheel |
| Menu with poses, backgrounds and outfits | **Ctrl+Alt+W**, or double-click the icon next to the clock |
| Pause, sound, monitor, 45 or 60 fps, start with Windows | right-click the icon next to the clock |
| Remove the wallpaper | same menu, **Quit and restore my wallpaper** |

- Icons, the taskbar and windows always come first: clicks on them never reach the character
- A full-screen game or video pauses the wallpaper, so it does not load the computer
- Sound is off until you turn it on, and the wallpaper does not start with Windows by itself
- If you added the Genshin characters, choose any of them by the portraits in the menu
- The pose, background and camera are remembered

## Something does not work

- **The wallpaper did not appear:** right-click the icon next to the clock → **Open settings folder**. The reason is in `host.log` and `player.log`
- **It disappeared after a Windows update:** quit the wallpaper and start it again
- **The build fails:** you need Python and the Windows Build Support (Mono) module, which usually comes with Unity

Do not upload the installer anywhere: the model is inside.
