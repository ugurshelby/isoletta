# Changelog

Isoletta follows [semantic versioning](https://semver.org). Each section below becomes the notes of its release.

## 1.3.0

This release is for Windows. The macOS app does not change.

New:

- **Quieter music during focus.** While the countdown runs, the app that plays your music goes down to 30% of its own level and comes back softly when you pause, stop or finish. The main volume and other apps stay as they are, and a level you set yourself is kept. *Panel settings → Lower music during focus* turns it off.
- **Headphones in Ada.** When Bluetooth headphones connect, Ada shows them with their name, and their battery level if they report one.
- The Bluetooth button on the home page shows the name of the connected device.

Fixed:

- Connecting paired Bluetooth headphones from the panel did nothing on some computers.

In a browser all tabs get quieter, because Windows has one level for all of them. If Isoletta stops during focus, a small helper process puts the level back.

## 1.2.2

This release is for Windows. The macOS app does not change.

- **AI limits open at once.** The page shows the last reading while a new one loads, also after a restart.
- A clearer page: a ring for each limit, the reset time beside it, and the tool with the most left.
- Each card says how old its numbers are, and whether its tool is signed out.
- Claude was not read when a broken older installation came first on the path.
- The weekly reset of Claude was missing when it falls in the next year.

The last reading is kept in `%LOCALAPPDATA%\Isoletta`: percentages, reset times, and the names of the tools and model groups. Nothing about your account is saved.

## 1.2.1

This release is for Windows. The app itself does not change, and neither does the macOS app.

- **A setup file.** Open `Isoletta-Setup.exe` and choose *Install*: Isoletta is added to the Start menu and to the installed apps of Windows. No administrator password is needed.
- Opening a newer setup file updates Isoletta. It closes the app, saves your note first and keeps your settings, also when you used the ZIP before.
- Uninstalling asks whether to delete your note and settings too.

The ZIP is still here for anyone who prefers it. Windows can still warn about an unknown publisher, because Isoletta has no paid certificate: choose *More info*, then *Run anyway*.

## 1.2.0

This release is for Windows. The macOS app does not change.

New:

- **Ada makes way.** While a window is under Ada, it becomes a thin line at the top edge, so browser tabs and title bar buttons stay clickable. Rest the pointer on the edge, drag a file there or press `Ctrl+Alt+A` to open it. *Island settings → Make way for windows* brings the old behaviour back.
- **More controls**, a page behind the new button on the home page: brightness of external monitors that support DDC/CI, projection (one screen, duplicate, extend), mobile hotspot, and on Windows 11 hiding Isoletta from screen sharing.
- A projection change returns by itself after 15 seconds unless you keep it, so a dark screen cannot lock you out.
- On computers without a built-in display, the brightness bars control the monitor.
- The volume mixer also chooses and mutes the microphone.
- With more than one screen, you choose where the panel and Ada stand. Both stay sharp on screens with different scaling.
- *Also clear in Windows* removes the notifications you dismiss in Ada from Windows too. It is off by default.
- With several players, Ada lets you choose one.

Monitor brightness and projection have not been tried with a real external monitor yet. If something is wrong with yours, please open an issue.

Fixed:

- Unmuting opened a microphone that was already muted before Isoletta. A microphone that was unplugged and connected again could end the mute protection, and after a restart without Ada a new one stayed open.
- `Delete`, `Esc` and arrow keys went to the app behind Ada after a click on the shelf or a bar.
- Snapping a window to the edge or top opened the panel or Ada.
- On two screens, Ada came back over a fullscreen app when you clicked the other screen. Returning from fullscreen could take the keyboard.
- *Hide to edge* was forgotten after each use.
- The muted microphone is visible in Ada also during music and focus. Short messages show at once while Ada is open.
- Computers without a battery no longer show one, and a cable connection no longer looks offline.
- Changing the clock of Windows no longer changes a running focus timer. Notifications arrive normally while focus is paused.

## 1.1.2

This release fixes the macOS app. Nothing changes on Windows.

Fixed on macOS:

- *Mute* says so when the current sound output cannot be muted. Before, nothing happened.
- The low battery warning also shows when *Keep screen on* turns itself off at 20%.

## 1.1.1

This release fixes the macOS app. Nothing changes on Windows.

Fixed on macOS:

- *Hide in full screen* now hides the handle and Ada over full-screen apps. The keyboard shortcuts still open the panel there.
- −5 min no longer ends a focus session that has less than five minutes left.
- Ada shows a finished focus session until you open it, instead of for 2.5 seconds.
- The focus timer has a timer icon and the dim slider no longer has a sun, so they are not mistaken for the Focus mode and the screen brightness of macOS.
- The example in the calculator works in the calculator, and an expression with `x` or an open parenthesis says what to do.

## 1.1.0

New on Windows:

- **Shelf**: drop files on Ada and they wait there until you drag them to another folder, app or message. The originals never move.
- **Microphone**: mute or unmute every active microphone in Windows from Ada or with `Ctrl+Alt+M`. Ada shows when all of them are off.
- **First start**: three short steps show the panel and Ada. You can skip them.
- **Keep screen on**: one tap in Ada or the tray menu. It turns itself off when the battery reaches 20%.
- **Audio output**: switch between speakers, headphones and displays at the top of the volume mixer.
- **Check for updates** in settings. Isoletta asks GitHub only when you press it.
- Single alerts can be dismissed from Ada, and the arrow keys move the graph.

New on macOS:

- **Keyboard shortcuts**: `⌃⌥K` opens the panel and `⌃⌥A` opens Ada.
- **Keep screen on** in the menu bar menu.

Fixed on Windows:

- The edge panel no longer opens black, with its content cut off or missing.
- The volume and brightness bars move straight to the new level. They used to jump to the end after each step.
- Ada follows the volume keys and other apps at once instead of up to a second later.
- Isoletta now runs on .NET 10, which receives security fixes until November 2028. Support for .NET 9 has ended.
- `2e+1` in the calculator is now Euler's number times two plus one. It was read as 20.
- Fractions and powers draw `Ans`, `%`, `!` and `1.2e-3` where they belong, and `Ans` keeps the right value after you change the tab or the angle unit.
- Pressing an operator after a symbolic result continues the expression instead of clearing it.
- Keyboard focus stays in Ada when its content changes. Long alerts and the timeline scroll with the wheel.
- Saved Wi-Fi networks are matched by their real name and security, not by the profile name.
- Isoletta uses about a quarter less processor time at startup, and one unexpected error no longer closes it.
- Resuming from sleep no longer announces devices that were already connected.
- Isoletta waits for changes that Windows reports instead of asking every second, so it uses much less processor time while idle.
- A note that cannot be saved is never dropped by quitting twice, and two Windows sessions no longer overwrite each other's note.
- Checking AI limits cannot spend Claude quota, even with a Claude Code version that does not know the command.
- A notification you dismissed no longer comes back, and one that arrived during focus in a fullscreen app stays quiet. A limit warning waits until you leave fullscreen.
- The red microphone stays visible in Ada while notifications wait.
- *Automatic* language follows the language Windows shows you, and English is used for languages other than Turkish.
- A file on an unreachable network drive, a slow display driver or a busy audio device no longer freezes the panel.
- Brightness moves on displays with coarse steps, and the Wi-Fi and Bluetooth buttons work with two adapters.
- A fullscreen app on a second screen no longer hides the panel and Ada on the main one.

Fixed on macOS:

- Ada stays below the notch and a hidden menu bar, and the panel stays beside a Dock on the same edge.
- Closing the panel returns the keyboard to the app you were using.
- Isoletta stops asking a player every second after you decline access to it.

## 1.0.0

First public release for Windows and macOS.

- **Edge panel**: volume, brightness, media, focus timer, quick notes and connections open from the side of the screen.
- **Ada**: a small live island at the top of the screen for playback, the running timer and level changes.
- **Calculator**: scientific functions, derivatives, integrals and graphs. Windows also shows worked solutions, and roots and intersections on graphs.
- **AI limits** (Windows): the remaining 5-hour and weekly limits of Claude Code, Codex and Antigravity, with optional alerts.
- **Languages**: Turkish and English. Isoletta follows the system language, and you can change it in settings.
- **Everyday options**: start with the system, keyboard shortcuts and a tray icon on Windows, a menu bar icon on macOS.

### Install

- **Windows 10 2004 or later, x64**: extract `Isoletta-Windows-x64.zip` and open `Isoletta\Isoletta.exe`. .NET is included.
- **macOS 13 or later, Apple silicon and Intel**: open `Isoletta-macOS.dmg` and drag Isoletta to Applications.

The packages have no publisher certificate, so SmartScreen or Gatekeeper may warn on first launch. The [website](https://ugurshelby.github.io/isoletta/#download) shows how to open them. Compare your download with `SHA256SUMS.txt`.
