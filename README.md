<p align="center"><img src="assets/brand/logo.png" width="96" alt="Batware logo"></p>

# Batware — filters, crosshairs, clips and setups for every game

Batware changes the colors of your whole screen, the way the old NVIDIA game filters worked: brightness, contrast, saturation, hue and a night-vision shadow lift. It has built-in presets, your own profiles, hotkeys that work in game, an auto night mode for games that get dark, a crosshair with 13,463 built-in designs and a designer, and a Boost page that sets Windows up for games. Every game can have its own setup, including a stretched resolution, that switches on when the game opens and goes away when it closes. It checks what holds your PC back, cleans up leftovers, tells you why a game lagged, and keeps interruptions away while you play. There's also a stats overlay, clips with a trimmer, a sound mixer, notes and timers over the game, a Rust page, and themes for the app itself.

Filters change colors at the display level and Boost changes ordinary Windows settings. Batware never opens, reads or modifies a game's files or memory, and it doesn't inject anything into a game. Auto night mode looks at three thin lines of your screen every 2 seconds to see how bright it is, like a screenshot would, and keeps nothing.

**What goes over the internet:** update checks to GitHub; a ping to 1.1.1.1 and to your own router while a game session is being noted, while the stats overlay shows ping, and when you run a check. your installed Steam games' numbers, to fetch their patch notes from Steam; the words you pick in the Translator, which go to [MyMemory](https://mymemory.translated.net); and, when you use the Programs page, Windows' own installer looking for updates. Discord status only talks to the Discord app on your PC. Nothing else about you is sent, and none of it needs an account.

## Running it

1. Download `Batware-Setup.exe` from the [latest release](https://github.com/zoxquie/batware/releases/latest) and run it. It installs for your account only (no admin prompt) and adds Batware to the Start menu, plus a desktop shortcut and **Start with Windows** if you leave those ticked. After that, open it from the Start menu or the desktop like any other app, or pin it to the taskbar. Uninstall it from **Settings → Apps**; that also puts back anything Boost changed. Prefer no install? `Batware.exe` in the same release runs on its own; keep it in a folder you own, like Downloads or Documents, so it can update itself. Either way it needs 64-bit Windows 10 or 11 (it uses the .NET Framework 4.8 that comes with Windows).
2. The installer and exe aren't code-signed, so Windows SmartScreen may say "Windows protected your PC". Click **More info**, then **Run anyway**.
3. Pick a preset on the left or move the sliders on the right. Changes show in the big preview in the middle first: **Before** is the picture with no filter, **After** is the preset or edits you're looking at (drag the line to compare). Press **Apply** to put them on screen and save them, or **Discard** to drop them. Turn on **Apply instantly** to skip that step. Hotkeys and the tray menu always apply straight away.

Closing the window keeps Batware running in the tray so your filters stay on. To quit, right-click the tray icon and choose **Quit**. Quitting always puts your screen back to normal.

## Features

- **Search:** just start typing, or use the bar at the top (`Ctrl+K`). It finds any setting, page, game, filter or action, also with a typo or another word for it. Picking a setting opens its page and lights it up; picking a filter, game or action does it right away.
- **First setup:** a new install offers to set up your games, how they run, clips and the look. Click anywhere outside it to skip it. It's always there again in **Settings → General → Set up Batware**.
- **Home:** the game you played last with its own picture and a Play button, the ones before it as covers, a switch for each main part (a press next to the switch opens its page), your newest clips, what you set up but left switched off, and **what to improve on this PC**: the most important things from the Boost and Gear pages, each with a button to its page and a cross to leave it alone. It looks again every few hours, never while a game is in front. **Game ready** turns on your filter, crosshair and boost, then checks for downloads, a full drive or memory, a muted microphone and the wrong headset, with a button to fix each.
- **Games:** give each game its own filter, crosshair, resolution, power plan, stats overlay and quiet mode. It switches on when the game comes to the front. Alt-tab and your desktop looks normal again; close the game and the resolution and volumes go back. If you pick a filter or crosshair yourself while playing, your pick wins until the game closes, and your desktop stays as you left it.
  - **Your games are found by themselves** from Steam, Epic, GOG, Ubisoft, Riot and Roblox, with their real names. That comes from the stores' own lists plus folder and program names; the games' files aren't opened. New ones join the list the first time you open them, also games no store lists, such as Minecraft with Java, whichever launcher opens it. One you remove stays off it.
  - **Start with** Competitive (full power, stats, other apps quiet, no mouse acceleration) or Story (HDR, bass, no stats), then change what you like.
  - **Play** sets the resolution first and then starts the game, through Steam or Epic if it came from there.
  - **Headset and mouse:** a game can have its own speakers, microphone, pointer speed, mouse acceleration and HDR. All of it goes back when the game closes, or at the next start after a crash. Games that read the mouse directly, like Rust while you aim, only use the pointer settings in menus.
- **Routines:** one click, key or tray entry opens the apps you pick from your Start menu, switches headset and microphone, loads a saved volume mix, and starts the game. It can tidy up when the game closes: the apps it opened are asked to close, and the headset goes back. What was already open is left alone.
- **Patch notes:** what the makers of your Steam games changed lately, readable in the app, with a dot on what's new since you last played. From Steam's public news, asked per game; nothing about you is sent along. Other stores have no list apps may read.
- **Crash doctor:** when a game crashes or freezes, or the whole PC goes down, it reads Windows' own event log and says in plain words what most likely did it (the graphics driver, an overlay, full memory, a drive, the game itself) and what to try, in order. It also notices when it began with a driver or game update. The game is never opened or watched.
- **What should I play?** (Library): say how much time you have and what you feel like, and it picks one of your installed games and says why, from your own playtime. Mark games as want to play, playing, finished or dropped with a right-click; finished ones aren't suggested.
- **Translator:** press a key, drag around text on the screen and read it in your language. **Same spot again** reads a chat box once more and shows the answer over the game. Windows reads the text on your PC; only the words go to MyMemory, a free website with a daily limit. Other alphabets need a small download from Windows, which the page starts for you.
- **Discord status:** your profile shows the game, your FPS, filter and time, with a button to get Batware. Games can stay hidden. It needs an application ID from Discord's developer page, once; the page shows how. Off until you switch it on.
- **Programs:** updates everything you have, one by one or all at once, and sets up a fresh PC from a list, through `winget`, Windows' own installer. Programs can be left alone.
- **Drive health:** the life left, temperature, bad spots and age of every drive, from the drive's own report, and a message when one starts to fail. No administrator needed. Nothing on the drive is read or changed.
- **Downloads:** what's downloading right now. **Hold downloads during a game** closes a launcher from another store while it's downloading and opens it again afterwards; the launcher your game came from is never touched. The PC can go to sleep or turn off when everything is finished, after a countdown you can stop with a click.
- **Library:** every installed game, and the ones you added yourself, with its cover, how long you played it and when last, and a Play button. Covers and playtime come from what Steam already keeps on your PC; nothing is downloaded. Other games get a drawn cover with their icon, or a picture you pick. Sort, search, hide, and pick three cover sizes.
- **Aim:** turns your sensitivity in one game into the right number for another (17 games, or any other by measuring a full turn), from the hip. The **trainer** is a full-screen room with three exercises that turns like the game you picked, with your crosshair, and keeps your scores.
- **Controller:** live sticks, buttons and triggers, a **drift test** that suggests a dead zone, a check whether the sticks reach the edge, battery and a vibration test. View + Menu (or two other combinations) opens the quick menu over a game. It only reads the controller, so the game gets those presses too. Battery and vibration work with Xbox-style controllers.
- **Gear:** finds your mouse, keyboard, headset, screen and controller, and the programs that come with them (Synapse, G HUB, iCUE, Armoury Crate and others). **Set up my gear** changes Windows' own settings for them: no Sticky Keys questions, the game stays loud in a call, USB gear stays awake, and G-Sync or FreeSync in more games. **Undo** puts every one back exactly. It also says what else to improve, such as a mouse on Bluetooth, a screen below its fastest rate, or two programs recording at once. Batware can't change settings inside those programs or on the devices, so it says what to set where.
  - **Tests:** how often the mouse reports (up to 8000 a second), buttons and keys that press twice by themselves, a wheel that jumps back, every key and how many work at once. The monitor test shows dead dots, ghosting, sharpness, dark and light steps, color bands and even light. The keyboard is only read while its test is open and in front, and nothing you press is kept.
- **Focus:** while a game is in front, the Windows key, Sticky Keys questions and notifications stay away (with Windows' own do not disturb where it has one, so what you miss waits for you). It can dim your other screens and remind you to take a break. Off until you switch it on.
- **Connection:** asks your router and the internet 40 times each and says where it goes wrong: your Wi-Fi, your line or neither.
- **Resolution:** switch to a stretched or lower resolution with one click or key. The first time you use a size it asks whether it looks right and goes back by itself if you don't answer. Choose the refresh rate, and whether a different shape is stretched or gets black bars. Sizes your monitor offers are listed, with **your custom resolutions from the NVIDIA panel** first and marked with a green dot, here, per game and for keys. One whose box isn't ticked in the NVIDIA panel is shown greyed until you tick it. Games in exclusive fullscreen choose their own resolution, so pick the same one there. Nothing is saved in Windows, and it's put back even after a crash. The page also has your monitor's own brightness and contrast (if it supports DDC/CI) and HDR.
- **Keybinds:** set a key for volumes (everything, every app, only the game, everything but the game, one app), the microphone, saved mixes, resolutions, filters, brightness, night vision, the overlay, the crosshair and more. Hold a volume key and it keeps going. The built-in keys are on the same page.
- **Stats overlay:** FPS with a graph of the last minute, 1% low, frame time, ping, CPU, GPU, GPU temperature (NVIDIA), memory, download speed, time played and a clock. Four styles (panel, bar, tiles, plain), any corner and distance, your own color. It's a window on top like the crosshair. `Ctrl+Alt+S` shows and hides it once you've used it.
  - **FPS needs one permission.** Frame times come from Windows' own graphics log, which only some users may read. **Allow** adds you to the built-in *Performance Log Users* group (Windows asks you to confirm), then sign out and in once. DirectX 10, 11 and 12 games report their frames themselves; for DirectX 9, OpenGL and Vulkan it listens to Windows' graphics kernel.
- **Bass boost:** on the Sound page. Pick Soft, Punchy, Deep or Heavy, or drag the point on the curve: 3 to 15 dB, up to 60–250 Hz. For everything, only your game or one app, always or only while you play, per game, with keys and in the quick menu.
  - **Built in** needs nothing installed. It listens to what Windows plays, keeps the low part and plays that on top, a tiny moment later. Programs aren't opened or touched, and it sleeps while nothing plays. Needs Windows 10 version 2004 or newer.
  - **With [Equalizer APO](https://sourceforge.net/projects/equalizerapo/)** (free, separate) the sound itself is changed, which is cleaner, and you get a 10-band equalizer. The app writes `batware.txt` in its config folder and adds one `Include` line to `config.txt`. Quitting gives the normal sound back.
- **Side bar:** Screen, Game, Overlays, Sound & input and PC. As many groups stay open as fit your window, the ones you used last first; in **Settings → Look** you can choose one at a time, or open and close them yourself. Right-click a page to keep it at the top. A green dot means it's on right now.
- **Keyboard and side buttons:** `Tab` and `Enter` reach everything, arrows change sliders and choices, `Page up` and `Page down` scroll, `Ctrl+Tab` goes to the next page, and `Alt+←` or your mouse's side button goes back. `F1` lists them all.
- **Clips:** keeps the last 15 seconds to 5 minutes of your game in memory. Press `Ctrl+Alt+C` and they're saved as an MP4 in `Videos\Batware`, with the PC's sound and your microphone if you want. It records only while a game from your list is in front, never the desktop, and nothing is written to the drive until you press the key. The picture comes from Windows' screen duplication and is compressed by the graphics card, or by the processor if the card can't. **Try it here** on the Clips page records 5 seconds and says how it went. Off until you switch it on.
  - **Up to 240 frames a second**, at 720p, 1080p, 1440p or the screen's own size. Never more than your screen shows, and if the graphics card can't compress that many it steps down to 120 or 60.
  - **Separate sound tracks:** the game, voice chat (Discord, TeamSpeak), other apps and your microphone each on their own, for editing. The first track always has everything, because that's the one players and Discord use. Needs Windows 10 version 2004 or newer. The PC and the microphone each have a volume, and a gate keeps the microphone quiet while you don't talk.
  - **Record until I stop** writes a whole raid straight to the drive, and **Take a picture** saves the game at full size, also with clips switched off. Both have a key you choose. If the PC goes down in the middle of a recording, what was recorded until shortly before is completed the next time Batware starts.
  - **Slow motion:** 1/2, 1/4 or 1/8 speed in the Trim window. A clip with 240 frames a second still plays 30 a second at 1/8. You can also keep all sound tracks, one or none, and save a single picture.
  - **Trim, slow down, make smaller** (a clip's ⋯ menu): drag the ends to keep the good part. Full quality copies it without compressing again; **Under 10, 20 or 50 MB** makes it fit for posting. Discord's free limit has been 20 MB since August 2026.
  - **Montage** (Clips → Make a montage): up to ten clips in one video. Choose the good part of each, the joins (cut, blend, black or flash) and your own music. Wide, square, or tall for TikTok and Shorts, cut to fit or with the whole picture over a blurred copy.
- **Notes & timers:** a list over your game that you can tick off with a key, countdown timers you start with a key (it starts with one for locked crates), and the song that's playing, with keys to skip and pause. A timer only counts; it doesn't know what happens in the game.
- **Overlay layout:** **Arrange** shows the stats, messages, notes, timers, song and quick menu on your real screen, to drag, resize and line up. Every game can have its own layout.
- **Quick menu:** `F10` opens a small panel over the game to change the filter, crosshair, stats overlay, quiet mode and volumes. Arrow keys choose and change, the game stays in front, and the mouse works too when the game shows its cursor. Those four keys are taken only while it's open. It can't be seen over exclusive fullscreen; use borderless. Pick its side, size and contents on its page.
- **Second screen:** a dashboard for your other monitor with FPS, how busy the PC is, a clock, music, volumes, clips, notes and timers. You can click and drag on it while the game keeps the keyboard. Pick what's on it, show it only while you play, or use it as a window if you have one monitor.
- **Pinned windows:** keeps a map, a guide, a video or a chat over your game. Drag it on a small picture of your screen, make it see-through, or let clicks go through to the game. Each program's place is remembered, and everything goes back to how it was when you let go, when the game closes, or at the next start after a crash. The game's own window is never touched. Needs a borderless or windowed game; programs run as administrator can't be pinned.
- **Streamer mode:** keeps the crosshair, stats, notes, messages, the dashboard and Batware's own window out of OBS, Discord and recordings while you still see them, and holds back notifications. On by hand, with a key, or by itself while OBS or another streaming program is open. Windows only allows this for an app's own windows, so pinned windows stay visible to viewers. Needs Windows 10 version 2004 or newer.
- **Your week:** a card with the hours you played, your most played games, the longest session and your aim, against the week before. Save it as a picture or copy it. On Home and the History page.
- **Undo:** `Ctrl+Z` takes back the last thing you changed anywhere in the app, `Ctrl+Y` does it again. **Settings → General → What you changed** lists the last 80 changes with a button to put back any single one, Windows settings from the Boost and Gear pages included.
- **Prove it (History page):** pick a setting and a game, and just play. Batware switches it on for some sessions and off for others, then says whether it helped, cost FPS or did nothing, and doesn't claim more than your sessions show. The setting goes back to how it was afterwards.
- **Backups (Settings → General):** one file with your settings, filters, crosshairs, keys, game setups, history, scores and pictures, for a new PC or just in case. Restoring shows what's in it first and keeps how it was. The last five weekly ones are kept by themselves in `%AppData%\Vivid\backups`. Clips and background videos aren't in it. If the settings file itself is ever damaged, by a power cut for example, the save before it takes its place.
- **Every switch in one list (Settings → General, the tray, or search for "not working"):** what's on, what's off, what each part does right now and what it still needs, such as a key or a permission.
- **Check that everything works (Settings → General):** tests recording, sound, keys, FPS, screens, the internet and more in about 20 seconds, says what to do, and makes a report you can copy. Your name, folders and mail address aren't in it.
- **History:** notes average FPS, 1% lows, the longest hitch, load, temperature and time played for each session of 2 minutes or more, with a chart. Compare two sessions to see whether a setting helped, along with what was set differently. Kept only on your PC, in `%AppData%\Vivid\history.json`. FPS needs the permission described above.
  - **Lag finder:** after a session it compares the slow seconds with the rest and names the likely reason (memory full, graphics card too hot, processor or graphics card at its limit, another program, Wi-Fi or internet) with one thing to do about it. It also shows the clips from that session.
  - **What changed:** notes the version of the game, the graphics driver and Windows for each session, and says when FPS dropped or rose after one of them was updated. The versions come from Steam's list, the file's date and the registry; the game isn't opened.
- **Sound:** the main volume, the microphone and every app, which headset and microphone Windows uses, **saved mixes** you can load with a click or key, and **Turn other apps down**, which leaves only your game loud. Mark apps like Discord to keep them loud too. `Ctrl+Alt+M` once you've used it. Volumes are put back when you turn it off, when you quit, or at the next start after a crash.
- **Game and chat balance:** one slider between your game and Discord, like the dial on a gaming headset, with keys and in the quick menu. In the middle both are as you set them, and quitting puts the volumes back.
- **Mic check:** on the Sound page. Two seconds of silence and five of talking tell whether you're too quiet, too loud or noisy, and you can hear yourself back. The recording stays in memory and is gone when you close it.
- **Rust** (only there if you play it): a countdown to the monthly forced wipe (first Thursday, about 7 PM UK time; Facepunch can move it). **Raid costs** shows how many C4, rockets, satchels or explosive ammo a wall or door takes, and which is cheapest in sulfur.
- **Setup codes:** put filters, crosshairs, a game setup, the overlay and the theme into one `BATWARE1:…` code or a `.batware` file. Pasting one shows what's in it and asks first. A code is only settings: it can't run anything and never contains your folders.
- **Complete looks (Settings → Look):** 20 to pick from, such as Eclipse, Midnight, Sakura, Desert, Paper and Dot matrix. Each sets the colors, background, panels and corners together, and you can change any part afterwards.
- **Themes (Settings → Look):** glass, flat, outline or raised panels, five ways for pages to change, a light that follows the mouse, ripples where you click (can be switched off), ten colors or your own, a second color for fades, five base colors or your own, glow, panel lines, text brightness, corners, size, font, animation speed, which side the side bar is on, the order of its pages (right-click one), the switches on Home, and where and how on-screen messages show.
- **System use (Settings → General):** Balanced slows the window down after 12 seconds without you, stops the background after 2 minutes and rests while a game is in front. Light keeps the background still (always on battery), Full never holds back.
- **Moving backgrounds (Settings → Background):** 39 in four groups. Clean: Soft colors, Ribbed glass, Halo, Bokeh, Paper waves, Dot wave, Light beams, Lava lamp, Marble. Space: Horizon, Orbits, Black hole, Meteor shower, Constellation, and scenes such as Dunes, Cherry blossom, Night city, Fireflies, Bubbles and Above the clouds. Also Honeycomb, Low poly, Digital rain, Tunnel, Nebula, Galaxy, Northern lights, Star flight, Liquid metal, Ink, Water, Flow, Silk, Embers, Snowfall, Rain on glass, Neon grid and Contour map, or your own picture, GIF or video. Set speed, brightness, detail, stars and colors, shuffle a random one, get a new one every start or every day, and save your favorites. They react to your mouse, and panels on top are frosted glass. Your graphics card draws them; they stop as soon as another window or a game is in front. Without a DirectX 10 card, or with **Use the graphics card** off, the background stands still.
- **Light on your PC:** pages load when you open them and are dropped when the window closes to the tray. There it does nothing until a game opens or you press a key. **Settings → General** shows what the app is using.
- **Filters:** Brightness, Contrast, Shadows, Highlights, Saturation, Temperature, Tint, Hue rotation and Night vision. Click any number to type a value, double-click a slider to reset it, or use **Reset all**.
- **Copy a look:** pick, paste or drop any picture on the window, and Batware works out the filter that gives your game the same tones and colors. Set how strong, try it out or save it.
- **Presets:** Grass, Winter, Desert and Night Vision for Rust; Shooter, Dark places, Racing, Fantasy and Neon city for other games. Each has its own picture in the preview. If you edit a preset, your changes go into **Custom** and the preset itself stays the same.
- **My profiles:** **Save as profile** stores the current values. Use a profile's ⋯ menu to rename, duplicate, bind a key, export or delete it.
- **Import / Export:** Profiles can be shared as `.json` files or as a one-line share code (`VIVID1:…`) you can paste in Discord.
- **Hotkeys:** These work while the game has focus. The defaults are:
  - `F8`: filters on/off
  - `F9`: next profile

  Each profile can also have its own key. Pressing that key a second time turns filters off, so it's easy to compare with and without filters. While a game is in front, your keys also work with `Shift`, `Ctrl` or `Alt` held, so sprinting or crouching doesn't get in the way. In a game with its own setup, a key changes that game only, until you close it.
- **Auto night mode (Day & night page):** Switches to your night profile when the game gets dark and back when it's light again, with a slow fade. It has to stay dark for a few seconds, so doorways and torches don't set it off. Drag the marker on the brightness bar to switch earlier or later. Pick a profile yourself with a hotkey and it leaves you alone until morning.
- **Filters only in game (Day & night page):** Your desktop keeps its normal colors and filters come on when a game from your list is in front.
- **Crosshair (Crosshair page):** A crosshair in the middle of your screen. It's a small click-through window on top, so it works in borderless, windowed and most fullscreen games; if a game hides it, set that game to borderless.
  - **Browse** 13,463 designs in 18 categories, 2,346 of them animated. Click one to use it, press the heart to keep it.
  - **Design** your own from lines, a dot, a circle, 12 shapes, an outline, a glow and 11 animations. **Live on screen** shows your edits over the game as you make them.
  - **Size, place and monitor**, and **Only while you play** to hide it on the desktop. Unless you pick a monitor it sits in the middle of the game's own picture, also in a window or on your second screen.
  - **Hotkeys:** `Ctrl+Alt+X` show/hide, `Ctrl+Alt+N` next, `Ctrl+Alt+B` previous. They're only taken once you've picked a crosshair.
  - **Coming from the separate crosshair app (Fjord Sight or Crosshair Studio)?** The first start copies your crosshairs, the one in use, its size and place, and your hotkeys. Share codes (`XHS1-…`) and backups from there work here too. A card on the page then offers to remove the old app.
- **Boost (Boost page):** One button sets Windows up for games, and **Undo everything** puts each setting back exactly as it was. No admin needed. Expect steadier frames rather than a much higher FPS number.
  - **What holds this PC back:** looks at memory speed and slots, room on your drives, whether Rust is on a hard disk, the graphics driver's age, GPU scheduling, the refresh rate and pending restarts, and says what to do.
  - **For games:** Windows Game Mode on, Game Bar recording and pop-ups off, and Windows 11's faster path for borderless games on.
  - **In the background:** no suggested apps and ads, no advertising ID, and if you like no web results in Start and no Store apps running while closed.
  - **Windows itself:** no transparency, and if you like no window animations.
  - **Startup programs:** the same switches as Task Manager's.
  - **Full power while you play:** switches to the High performance plan while a game from your list is in front, and back about 20 seconds after you leave it. It doesn't replace a plan you picked yourself, stays off on battery, and isn't offered on 12 and 16-core X3D Ryzens, which need the Balanced plan.
  - **No mouse acceleration:** a separate switch, because it changes how your aim feels.
  - **Refresh rate:** spots a monitor running slower than it can. The new rate goes back by itself unless you press **Keep**.
  - **Open programs:** the ones using the most memory, with a **Close** button that works like pressing X.
- **Clean up (Clean up page):** shows what can go and how big it is, and deletes only what's ticked.
  - **Leftovers:** old temporary files, browser and app caches, crash reports and unpacked driver installers. Shader caches and the Recycle Bin are there too, but not ticked. Links are never followed, files in use are skipped, and passwords, history and sign-ins aren't touched. This can't be undone.
  - **Apps you may not want:** Store apps that came with the PC, like News, Solitaire or Candy Crush. You pick, it uninstalls them for your account. The Store, Xbox and drivers are never offered, and the rest can be installed again from the Store.
  - **Big or forgotten files:** files over 200 MB, old downloads, and copies of the same file. Nothing is ticked for you, and what you pick goes to the Recycle Bin.
- **Color blind modes:** Red, green and blue, with a strength slider, on top of every profile (**Settings → Color vision**).
- **Smooth changes:** Profiles fade into each other instead of snapping. Turn it off in **Settings → Behavior**.
- **Automatic updates:** Batware checks this repository's releases, downloads the new version and swaps it in place, whatever you named the file. A **Restart to update** button appears when it's ready. Turn it off or check by hand in **Settings → Updates**.
- **On-screen messages:** A short message appears when a hotkey switches something while you're in game.
- **Tray, start with Windows, start minimized, single instance.**

## Using your own screenshots

The preset cards and the live preview can show your own game screenshots instead of the built-in artwork.

- **In the app:** open a preset's ⋯ menu and choose **Set card image…**. To change the preview, press the camera on it: **Take a picture of my screen** hides the window and uses whatever is behind it (your game, say), or choose a screenshot file. Your choices are saved in `%AppData%\Vivid\images`.
- **For everyone who runs your copy:** create an `images` folder next to the exe and put screenshots in it named `grass.jpg`, `winter.jpg`, `desert.jpg`, `night-vision.jpg`, `custom.jpg` or `preview.jpg`.
- **Built into the exe:** put the same files in `assets/presets` and rebuild.

Any preset without an image keeps the generated artwork.

## Changing the backgrounds

They're HLSL shaders in `assets/shaders/backdrops.hlsl`. `tools/shaders/build.sh` compiles them into `assets/shaders.bin`, which is committed, so building the app itself doesn't need a shader compiler. Add new ones to the list in `src/Backdrops.cs`.

## The two filter engines (Settings → Filter engine)

| | Screen matrix (default) | Gamma ramp |
|---|---|---|
| How | Windows' full-screen color matrix, the same mechanism as the Accessibility color filters | The monitor's gamma lookup table |
| Brightness / contrast | Yes | Yes |
| Saturation | Yes, including desaturation | Through NVIDIA Digital Vibrance (NVIDIA GPUs only) |
| Hue rotation | Yes | No |
| Temperature / tint | Yes | Yes |
| Color blind modes | Yes | No |
| Night vision, shadows, highlights | Yes (always use the gamma ramp) | Yes |
| Exclusive fullscreen games | Usually no; run the game in borderless or windowed mode | Yes |

**Strong night vision limited?** By default Windows limits how far gamma curves can move. Batware applies the strongest curve Windows accepts and tells you when it's capped. **Settings → Full gamma range → Unlock** sets the `GdiIcmGammaRange` registry value. This needs admin approval and a restart.

## Safety

- Batware records what it changed before it changes the display. If it ever crashes, the next launch puts your gamma and NVIDIA vibrance back the way they were. The screen-matrix effect ends on its own when the process exits.
- **Settings → Restore normal colors** resets everything right away.
- Settings live in `%AppData%\Vivid\settings.json` (the folder kept its old name so nothing is lost when you update). Errors, if any, are written to `error.log` in the same folder.
- Overlays and color filters are generally allowed, but every game sets its own rules. Check yours if you're unsure.

## Building from source

**On Windows** (with the .NET SDK installed):

```
dotnet build -c Release
```

The exe is written to `bin\Release\net48\Vivid.exe`.

**On Linux:**

```
sudo apt install dotnet-sdk-8.0 mono-devel
./build.sh
```

This writes `bin/Vivid.exe`. `tests/run.sh` runs the logic tests: the color matrix math, gamma ramps, settings and profile files, share codes, fades, color vision correction, the auto night and only-in-game rules, Boost and its undo, and the crosshairs, down to single pixels.

Code layout:

| File | What it does |
|---|---|
| `src/ColorMath.cs` | The filter math: the 5×5 matrix and the gamma curves |
| `src/ColorEngine.cs` | Applies filters through the matrix, gamma ramp or NVIDIA vibrance, and restores them |
| `src/NvCustom.cs` | Reads the custom resolutions made in the NVIDIA panel |
| `src/NvVibrance.cs` | NVIDIA Digital Vibrance through `nvapi64.dll` |
| `src/AutoNight.cs` | Auto night mode: reading how bright the screen is and deciding day or night |
| `src/GameWatch.cs` | Which program is in front |
| `src/Sight.cs`, `src/SightDraw.cs` | What a crosshair is, its share codes, and drawing it |
| `src/Crosshairs.cs` | The crosshair on screen, My crosshairs, and moving in from the old crosshair app |
| `src/CrosshairPage.cs`, `src/CrosshairParts.cs` | The Crosshair page |
| `tools/crosshairs` | Writes the built-in list, `assets/crosshairs.gz` (`node tools/crosshairs/make.js`) |
| `src/Boost.cs` | The Boost settings, their undo, and cleaning old temporary files |
| `src/BoostWindows.cs`, `src/BoostPage.cs` | The Windows calls behind Boost, and its page |
| `src/Overlays.cs` | The click-through overlay window and the on-screen messages |
| `src/Keybinds.cs` | Everything a key can do, and the Keybinds and Resolution pages |
| `src/GameSetups.cs` | Setups per game, and changing the resolution safely |
| `src/Sound.cs`, `src/Stats.cs` | Volumes and mixes; the stats overlay |
| `src/Library.cs` | Finds installed games |
| `src/Bass.cs`, `src/BassParts.cs` | Bass boost, equalizer, and their part of the Sound page |
| `src/ClipEngine.cs`, `src/ClipSound.cs`, `src/Mp4.cs`, `src/Clips.cs` | Recording and compressing the screen and sound, writing MP4 files, and the Clips page |
| `src/ClipTrim.cs` | Reading our own MP4 files, cutting, making smaller, and the Trim window |
| `src/Cleaner.cs`, `src/CleanPage.cs` | What the cleaner knows, startup programs, and the Clean up page |
| `src/PcCheck.cs`, `src/Lag.cs`, `src/Connection.cs` | What holds the PC back; why a game lagged; the connection check |
| `src/Focus.cs`, `src/Monitors.cs` | Focus mode, headset and mouse per game, the check before playing; monitor brightness and HDR |
| `src/Extras.cs`, `src/WinRt.cs` | Notes, timers and the song over the game; the newer Windows parts they need |
| `src/Shelf.cs`, `src/LibraryPage.cs` | Covers and playtime, and the Library page |
| `src/Controller.cs`, `src/ControllerPage.cs` | Reading controllers, the drift test, and the Controller page |
| `src/Finder.cs`, `src/SearchIndex.cs` | The search bar and the list of what it finds (`Shown name>Row name`) |
| `src/Welcome.cs`, `src/SelfTest.cs`, `src/Backup.cs` | The first setup, the check with its report, and backups |
| `src/SecondScreen.cs`, `src/Recap.cs` | The dashboard for another monitor, and the card about your week |
| `src/Gear.cs`, `src/GearWindows.cs`, `src/GearPage.cs`, `src/GearScreen.cs` | What's known about devices and their programs, asking Windows for them, the page and its tests, the monitor test |
| `src/Pins.cs`, `src/Streamer.cs` | Windows pinned over the game; keeping our own windows off a stream |
| `src/CopyLook.cs`, `src/Changes.cs` | A filter from any picture; updates against FPS |
| `src/Montage.cs`, `src/MontagePage.cs` | Joining clips with music, and its window |
| `src/Aim.cs`, `src/AimRoom.cs`, `src/AimPage.cs` | Sensitivity numbers and the rules of the trainer, its window, and the Aim page |
| `src/ForcedWipe.cs`, `src/RustPage.cs` | The Rust page |
| `tools/scenes` | Draws the preview pictures for games other than Rust (`scenes <0-4> 1280 720 3 > out.ppm`) |
| `src/OverlayEditor.cs` | Arranging the overlays on screen |
| `src/Mover.cs` | Moves an install from before 4.0 to its new name |
| `src/AppController.cs` | App state, profiles and hotkeys |
| `src/AppInfo.cs` | Name, version and the GitHub repo used for updates |
| `src/MainForm.cs`, `src/Pages.cs`, `src/Layout.cs`, `src/Widgets.cs` | The custom-drawn UI |

## Releasing a new version

Releases are built by GitHub Actions, and every copy of Batware (and of Vivid 1.3 and later) updates itself from the latest one.

1. Raise `Version` in `src/AppInfo.cs` (for example `2.2.0` → `2.2.1`).
2. Commit and push to `main`.

The workflow sees a version that hasn't been released yet, builds with `build.sh`, runs the tests and publishes release `v2.2.1` with the installer `Batware-Setup.exe` (built from `installer/Batware.nsi` with NSIS) and two copies of the exe: `Batware.exe` for people who don't want to install and `Vivid.exe`, the name the built-in updater looks for. Pushes that don't change the version don't publish anything.

## Branding

The logo is drawn by `python3 tools/make_icon.py`, which writes the app icon (`assets/batware.ico`), the window and tray icon (`assets/brand/window.ico`) and the one drawn in the app (`assets/brand/mark.png`).

Inside the code the app is still called Vivid: the assembly, the `Vivid.exe` build output, the `%AppData%\Vivid` folder and the single-instance names. Keep them, or copies installed under an earlier name stop updating. An older installed copy updates itself first and then moves to the Batware folder on its next start, with its settings, shortcuts and startup choice.

To build locally on Linux: `apt install dotnet-sdk-8.0 mono-devel`, then `./build.sh` (tests: `tests/run.sh`).
