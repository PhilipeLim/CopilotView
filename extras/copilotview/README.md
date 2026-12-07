# CopilotView

A fork of [PhoneBox](https://github.com/ersinkoc/phonebox) (MIT) that turns a tablet into a context-aware second screen
for the PC: it changes page by what you are doing (the app in front, a Claude Code task that just ended, a 3D print,
the PC being locked) and carries shortcuts for CAD, a player, system controls and a Klipper printer view.
Work branch: `feat/window-title-rule` on `PhilipeLim/CopilotView` (`upstream` is the original project).

## What this fork adds

**Agent (C#, `agent/PhoneBox.Agent`)**

| Change | Where | What |
|---|---|---|
| `window-title` rule trigger | `RuleEngine.cs` | the title of the window in front contains a term (Windows) |
| `session-finished` rule trigger | `RuleEngine.cs` | an AI session went busy -> idle; stays until it works again or the app is looked at |
| `notInFront` rule condition | `RuleEngine.cs`, `Config.cs` | a rule holds only while none of those apps is in front |
| `pc-locked` rule trigger | `RuleEngine.cs` | the Windows lock screen is up (secure desktop / LockApp) |
| `icon` on App console keys | `AppConsole.cs`, `Config.cs`, `settings.html` | an emoji above the key's label; `icon \| Label = keys` in the editor |
| `PrinterMonitor` | `PrinterMonitor.cs` | reads a Klipper printer through Moonraker (read-only) and publishes `printer`, `printer-thumb`, `printer-event` |
| `LocationMonitor` | `LocationMonitor.cs` | the weather's city and coordinates follow where this computer is (Settings › Weather › *Follow this computer's location*) |
| Settings card | `settings.html` | Settings › Connections › 3D printer (Klipper) |

**Panel (JS/CSS inside the APK, `android/app/src/main/assets/www`)**: the key icon drawing (`widgets/console.js`, `style.css`).
Everything else here is configuration and Custom HTML pages (this folder), which live in the agent and reach the tablet
without reinstalling the app.

**Tests**: 4 new in `AuditRegressionTests` (window title, finished task, lock), 1 in `AppConsoleTests` (key icon) and
`PrinterMonitorTests` (4, with a fake Moonraker). Whole suite: 4472 of 4475 pass; the 3 that fail are symlink tests of the
WSL / Cursor hooks and fail on the untouched upstream commit too (Windows symlink permission).

## Pages and rules in use

| Page | Content | Rule | Priority |
|---|---|---|---|
| Home | clock (centered, card style), music / printer card with the album cover, 4 metric tiles | default | - |
| Claude | status card, AI sessions, quotas, notifications | `session-finished` + `notInFront: claude` | 8 |
| AutoCAD, Fusion | App console keys with icons, Claude card, Windows controls column | `app-in-front` `acadlt\|acad` / `Fusion360` | 5 |
| Shortcuts | media keys, music card, Windows controls column | - | - |
| Impressora 3D | model picture, progress, time left, temperatures | `push` `printer-event` | 7 |
| Bloqueio | big clock over a landscape (Bing photo of the day) | `pc-locked` | 9 |

`config.example.json` is a sanitized export of that setup (pages, rules, shortcuts, App console profiles, printer address);
the `html` widgets point to the files in this folder.

## Running it

- **Agent**: `dotnet run --project agent/PhoneBox.Agent -f net10.0-windows10.0.19041.0 -- --config <dir>\config.json --port 18765`
  (.NET 10 SDK). An isolated config and port keep it apart from an installed PhoneBox. Set `adbPath` / `deviceSerial` to
  attach a tablet over USB, and turn **updates.auto off** (it swaps the phone app for the upstream release over USB).
- **App**: `cd android && gradlew assembleDebug` with **JDK 21** and `ANDROID_HOME` (platform 35 installs by itself). Run Gradle
  from a normal terminal: on this machine it failed with "Unable to establish loopback connection" when started by the
  assistant's own shell. The Play Protect "sensitive data" block stops a sideloaded APK in the browser or file manager;
  install over adb (`adb install`), which is not blocked. A debug-signed APK cannot replace the official one: uninstall first
  (the pairing is lost). Pair over Wi-Fi with `POST /api/pair/start` and send the link with
  `adb shell am start -a android.intent.action.VIEW -d 'phonebox://pair?<fragment of the link>'`, then confirm on the tablet.
- **Screenshots of the tablet**: `adb exec-out screencap -p > shot.png`.

## Pending (next session)

1. **Upstream 0.10.9** is out (the panel shows "0.10.9: connect USB to update"; informational, `updates.auto` stays off).
   `main` is at upstream 0.10.8. Decision 2026-12-03: **not yet**. When wanted: `git fetch upstream && git merge
   upstream/main`, rebuild APK (Gradle in the app Terminal, JDK 21 at `C:\Program Files\Eclipse Adoptium\jdk-21.0.13.10002-hotspot`,
   `ANDROID_HOME=E:\Android\Sdk`) and `adb install -r` (same debug key, no new pairing).
   Done 2026-12-03: the 0.10.8 APK was built from `main` and installed on a **Galaxy A54** (SM-A546E) over wireless adb
   (pair with the code from Developer options › Wireless debugging, then `adb connect <ip>:<port>`), then paired with the
   agent (`/api/pair/start` + `phonebox://pair?...` intent). The tablet (Tab A9+) still runs an older fork APK. The test
   agent (port 18765) runs a build from before the latest upstream merges: rebuild it too.
2. ~~Weather city~~ done: it follows the computer's location now (see *Automatic location*).
0. **State at 2026-12-07**: the agent now runs as a published exe (`E:\ProjetosCode\CopilotView-dev\app\PhoneBoxAgent.exe`), started from the Desktop shortcut **CopilotView** (firewall rule *CopilotView agent* installed). The user does NOT want it to start with Windows (uses CopilotView only sometimes). The phone (Galaxy A54) has the automatic network search on and reconnects by itself. After changing agent code, publish again (see *Install on Windows*) with the agent stopped. The APK built with the auto-search default ON is not installed on the A54 (not needed there; install it on the tablet / J7). Claude page: Claude quotas only, clock in card style (done).
0. **Photos for the lock page** (2026-12-03): the folder `E:\ProjetosCode\CopilotView-dev\wallpapers` has 20 pictures (8 Bing,
   12 Wikimedia Commons; Commons answered 429 after 12). Run `get-bing-wallpapers.ps1 -Folder ... -Commons 50` again later
   to reach up to 200. Open choice: how to refresh daily (by hand / a Windows task the user sets up / an agent downloader;
   the user does not want scheduled tasks created without asking).
   Lock page is done and committed (corner clock, no dim, 30 s, shuffled). AutoCAD switch tested and fast; Fusion has the
   same settings but was not tried yet.
3. **A small cover on the player strip** inside the printer card.
4. **Claude Code conversation mirror** (optional, off on purpose): Settings › Claude Code › "Show the conversation on the phone".
5. **J7 Prime**: its cable only charges; with a data cable it installs the same way as the tablet (adb), Android 8 has no wireless debugging.
6. A real **print end-to-end** (end-of-print page and notification) was only driven with a simulated value.
7. ~~Housekeeping~~ done 2026-12-03: all old branches deleted, locally and in the fork (only `main` is left).

To get the tablet working again after a restart of the PC, start the agent (command in *Running it*; the isolated config is
in `E:\ProjetosCode\CopilotView-dev\config.json`, outside git) and make sure the tablet is on the same Wi-Fi.

## Install on Windows (one click, no adb)

The phone and the PC talk over Wi-Fi; the app finds the PC again by itself on the same network (it asks the pinned
certificate, so a new IP after a reboot or another Wi-Fi is no problem). Two things were missing after a reboot: the agent
was not running, and Windows Firewall blocked the phone (the Wi-Fi was marked *Public* and there was no rule).

1. **Publish the agent** once (and again after changing agent code):
   `dotnet publish agent/PhoneBox.Agent -c Release -f net10.0-windows10.0.19041.0 -r win-x64 --self-contained true -p:PublishSingleFile=true -o E:\ProjetosCode\CopilotView-dev\app`
   (`PhoneBoxAgent.exe`, about 170 MB, kept outside git). The config stays in `E:\ProjetosCode\CopilotView-dev\config.json`.
2. **Double-click `extras\copilotview\Instalar CopilotView.cmd`** once and approve the administrator prompt. It adds the
   firewall rule *CopilotView agent* (inbound TCP 8766, this program only, local subnet only, Private and Public networks)
   and puts a **CopilotView** shortcut on the Desktop. `install-copilotview.ps1 -Remove` undoes both.
3. **Click the Desktop shortcut** (runs `start-copilotview.ps1`; does nothing if the agent already runs). The agent has a
   tray icon; its menu has *Start with Windows* if you want it at every login (not done by default).
4. Phone and PC on the same Wi-Fi, the panel app open on the phone: it reconnects on its own within a minute or so. If it
   does not, Settings › Phones › the pairing QR / link, or the app's "search the network" button.

**Why the phone did not find the PC (2026-12-03):** the app's *automatic network search* is off by default upstream. After the reboot the PC had a new address (another Wi-Fi), so the phone only knew the old one. Fixed on the phone by turning on the search switch in the connection settings and tapping "Search this Wi-Fi"; in this fork the switch is **on by default** (`AgentLink.autoSearch`), so a fresh install does it by itself. The search runs only while the panel is on screen, on the phone's own private /24.

## Fast page switching (app in front)

The switch to the AutoCAD / Fusion page can be held back by three things, all settings, none in the code:

- **Priority**: a held page blocks rules of lower priority. "Claude finished" (8) stays up until Claude is in front, so an
  app rule at 5 never got through after a finished task. The app rules (`autocad-em-foco`, `fusion-em-foco`) are now **8**
  as well (equal priority goes through; lock 9 still wins).
- **Display › `touchGraceSec`** (default 20): no automatic switch for that long after a touch on the tablet. Set to **3**.
- **Display › `minDwellSec`** (default 15): minimum time on a page after an automatic switch. Set to **2**.

Also `forSec: 0` on those rules and the agent reads the front window afresh on every 1 s pass on Windows (it kept the
answer for 1.5 s before). With two monitors the foreground window is still the one global window, whichever screen it is on.

## Known limits and loose ends

- The weather follows the computer's location when *Settings › Weather › Follow this computer's location* is on (see *Automatic location*); otherwise it is the city typed there.
- `pc-locked` was tested by really locking the PC (fired in about 4 s, released on unlock); a UAC prompt is a secure
  desktop too, so the rule waits 2 s.
- The Details button of the printer card and the end-of-print notification were tried on the tablet; the end event was also
  driven with a simulated value. A full real print end-to-end was not seen.
- The key icons need the APK built from this fork; the official app shows labels only.
- Not done: the conversation mirror of Claude Code (Settings › Claude Code › "Show the conversation on the phone", off on
  purpose), a small cover on the player strip inside the printer card, the J7 Prime (its cable only charges).
- No scheduled jobs are installed; `get-bing-wallpapers.ps1` is run by hand.

## Claude page (`claude-status.html`)

A big status card for the Claude Code session: **Tarefa concluída** (green), **Trabalhando…** (blue) or **Precisa de
você** (amber), with the project, the session name and the time. Put it on a page together with the *AI sessions*,
*AI quotas*, *Notifications* and *Clock* widgets (12 x 6 grid, tablet layout used here: status 7x3, sessions 5x3,
quotas 5x3, notifications 3x3, clock 4x3).

Rule that brings the page up when a task ends and the app is not being looked at (the page id is `work`):

```json
{ "id": "claude-terminou-pagina", "name": "Claude terminou", "when": "session-finished",
  "notInFront": "claude", "then": "goto", "page": "work", "whileActive": true,
  "priority": 8, "forSec": 3, "countdownSec": 0 }
```

and a notification with the same condition:

```json
{ "id": "claude-terminou-aviso", "name": "Claude terminou", "when": "session-finished",
  "notInFront": "claude", "then": "notify", "text": "Tarefa concluida: {detail}",
  "level": "ok", "whileActive": false, "forSec": 3 }
```

- `session-finished` and `notInFront` are this fork's additions (`RuleEngine.cs`).
- Priority 8 beats the normal (5) rules for app pages, so the Claude page wins over e.g. a CAD shortcuts page; when you
  come back to the app (`claude` in front) the rule lets go and the panel returns to the page it was on.
- `countdownSec: 0` skips the "Ficar / Ir agora" countdown for this rule.

## Music card (`music-card.html`)

Replaces the *Now playing* widget on the home page: with nothing playing it shows a big green button that opens
Spotify; with music playing it shows the album cover (the agent keeps the picture of the current track: `/agent/api/art?id=<artId>`) on the left and the track and prev / play-pause / next on the right (centered, without the picture, when the track has no cover). It needs four shortcuts:

| id | cmd | args |
|---|---|---|
| `spotify-open` | `spotify:` | |
| `media-prev` | `builtin:keys` | `prevtrack` |
| `media-playpause` | `builtin:keys` | `playpause` |
| `media-next` | `builtin:keys` | `nexttrack` |

## AutoCAD page (App console)

A page with one *App console* widget (12 x 6, "Send keys to the computer" on, dial off) and a profile for the process
names `acadlt, acad` (AutoCAD LT / AutoCAD). The keys type the usual command aliases and press Enter, and the agent
checks that AutoCAD is still the focused window before every press, so nothing lands in another app. Profile
(Settings › General › App console):

| Key | Keys sent | Key | Keys sent |
|---|---|---|---|
| Linha | `l,enter` | Offset | `o,enter` |
| Polilinha | `p,l,enter` | Zoom extensão | `z,enter,e,enter` |
| Círculo | `c,enter` | Desfazer | `ctrl+z` |
| Mover | `m,enter` | Cancelar | `esc` |
| Copiar | `c,o,enter` | Recortar | `t,r,enter` |
| Girar | `r,o,enter` | Estender | `e,x,enter` |

The aliases are AutoCAD's defaults; edit them to match your `acad.pgp`. Rule (normal priority 5, so the Claude page,
priority 8, still takes over when a task finishes):

```json
{ "id": "autocad-em-foco", "name": "AutoCAD em foco", "when": "app-in-front", "match": "acadlt|acad",
  "then": "goto", "page": "autocad", "whileActive": true, "priority": 5, "forSec": 1, "countdownSec": 0 }
```

## Fusion page and the Windows controls column

Same layout as the AutoCAD page, for the process `Fusion360` (Autodesk Fusion): an *App console* widget (9 x 6) with
Fusion's default one-key shortcuts, plus a rule `fusion-em-foco` (`when app-in-front`, `match Fusion360`, page
`fusion`, priority 5).

| Key | Keys sent | Key | Keys sent |
|---|---|---|---|
| Linha | `l` | Filete | `f` |
| Retângulo | `r` | Mover | `m` |
| Círculo | `c` | Ajustar | `f6` |
| Cota | `d` | Desfazer | `ctrl+z` |
| Recortar | `t` | Cancelar | `esc` |
| Extrudar | `e` | Press/Pull | `q` |

Every shortcut page (AutoCAD, Fusion and the original *Shortcuts* page) has the same 3-column strip on the right
(x 9, width 3, three widgets 3 x 2 high): *Volume* (bar, mute, − / +), *Microphone* (mute / volume of the PC
microphone) and *Lock and displays* (lock the PC, turn the displays off). Power controls (shut down / restart) stay off
unless Settings › Control Deck › power is turned on.

### Layout of the shortcut pages (tablet, 12 x 6 grid)

The *App console* widget fills as many 84 px columns as fit its width, so it is 5 columns wide (6 keys per row,
2 rows for 12 keys). AutoCAD and Fusion: console x 0 w 5; *Claude status* card x 5 y 0 w 4 h 3; *AI sessions* x 5 y 3
w 4 h 3; the Windows strip x 9 w 3. The original *Shortcuts* page: the four media keys in a row (x 0 y 0 w 9 h 2,
4 columns) and the music card below (y 2 h 4), plus the same strip. The Claude card's fonts scale with its width
(`min(15vh, 8vw)`), so it also fits the narrow slot.

### Icons on the console keys

Each *App console* key can have an `icon` (a short symbol, normally an emoji) that is drawn above the label; the label
may take two lines. In Settings › General › App console write the key as `icon | Label = keys`, for example
`📏 | Linha = l,enter`; without the `icon |` part the key is text only, as before. The AutoCAD and Fusion profiles use
`📏 Linha`, `⭕ Círculo`, `✂️ Recortar`, `🧱 Extrudar`, `↩️ Desfazer`, `❌ Cancelar`, and so on. This needs the app built
from this fork (the key is drawn by the panel inside the APK); an older panel shows the label only.

## 3D printer page (Klipper)

The agent reads a Klipper printer through its Moonraker API (read-only; it never sends a command). Set the address in
Settings › Connections › 3D printer (Klipper), or in `config.json`: `"printer": { "url": "http://192.168.0.51:7125" }`; empty = off.
`PrinterMonitor` looks every 5 s and writes three pushed values:

| key | what |
|---|---|
| `printer` | `{ value: printing / paused / complete / error / cancelled / standby / offline, file, progress, elapsed, remaining, estimated, nozzle {t,target}, bed {t,target}, fan, speed, layer, layers }` |
| `printer-thumb` | the picture the slicer put in the file, as a `data:` address (once per file) |
| `printer-event` | `{ value: complete / error / cancelled }` for 3 minutes after a print ends; never on the first look |

`printer-status.html` is the page (one Custom HTML widget, 12 x 6, "no card background"): the model's picture, the state,
the file, a big percentage and bar, time left and "ends at", the layer, and nozzle / bed / fan / speed chips. Rules
(priority 7: above the app pages, below the Claude page):

```json
{ "id": "impressora-fim-pagina", "when": "push", "match": "printer-event", "then": "goto", "page": "printer",
  "whileActive": true, "priority": 7, "countdownSec": 0 }
{ "id": "impressora-concluida-aviso", "when": "push", "match": "printer-event", "op": "=", "arg": "complete",
  "then": "notify", "text": "Impressão concluída", "level": "ok" }
{ "id": "impressora-erro-aviso", "when": "push", "match": "printer-event", "op": "=", "arg": "error",
  "then": "notify", "text": "A impressão falhou", "level": "error" }
```

The event goes away by itself after 3 minutes, so the page lets go and the panel goes back to where it was.

### Printer card on the home page (`home-card.html`)

Same card as `music-card.html` (music, or the Open Spotify button when nothing plays), and while a print runs or is
paused, and for the 3 minutes after it ends (the `printer-event`), it shows the printer instead: the model's picture,
state, file, percentage and bar, time left and "ends at", nozzle / bed, and a **Detalhes** button that goes to the
printer page (`phonebox.goto('printer')`). With no print it is the music card again. Put it on the home page in place
of the *Now playing* slot. Like the music card, its `ICON` is empty here.

While a print runs, the printer card also carries a small player strip (prev / play-pause / next and the track) when
something is playing, so the player does not disappear while the card is busy with the print. With no print the
big music card is the player; there is no second one.

## Lock page: only a clock over a landscape (`pc-locked`)

When the computer is locked the panel shows one big clock over a slowly changing photo, and goes back when it is unlocked.

- **`pc-locked` trigger** (agent, Windows): holds while the lock screen is up. A locked Windows switches to the secure
  desktop, which a normal process cannot open (`OpenInputDesktop` fails); the lock screen app (`LockApp` / `LogonUI`) in
  front counts too. A UAC prompt is a secure desktop as well, so the rule waits 2 s. (`WTSSessionInfoEx`'s lock flag is
  not used: it reads inverted on some Windows versions.) macOS has its own sync (`Display.FollowComputerLock`).
- **Page `lock`**: one small *Clock* widget (3 x 1, bottom-left corner, left aligned, no status line or weather) over a
  clean photo: **Photo background** on with **dim 0** (no veil; the clock gets a soft text shadow so it reads on bright
  pictures) and **`everySec` 30** (Settings › Pages › Photo background › Every). The picture comes from the Photo frame's
  folder (Settings › Photo frame). The list is shuffled each time the panel loads it, so it never starts on the same photo.
- **Rule**: `{ "id": "pc-bloqueado", "when": "pc-locked", "then": "goto", "page": "lock", "whileActive": true,
  "priority": 9, "forSec": 2, "countdownSec": 0 }`. Priority 9: the lock page wins over everything, the Claude page included.
- **Photos**: `get-bing-wallpapers.ps1` downloads the Bing "photo of the day" images (about the last 8 days) and random
  *Featured pictures of landscapes* from Wikimedia Commons (`-Commons N` per run; Commons answers 429 to fast clients, so
  it waits 4 s between pictures and a later run continues), keeping the newest 200 (`-Keep`). Point the Photo frame at that
  folder. Personal wallpaper use only; the pictures are not ours, so keep them out of the repository. It runs by hand; no
  scheduled job is installed (a daily refresh is an open choice: by hand, a Windows task the user sets up, or an agent
  downloader). The first picture after the agent starts can take up to a minute (the agent scans the folder first).

### Clock block on the home page

The native *Clock* widget (6 x 4) with `"options": { "status": true, "weather": true, "align": "center" }` and
`"appearance": { "style": "cards" }`: everything centered (status line, time, date, weather), in the same card as the other
blocks. An animated weather sky was tried and dropped: it broke the sober look of the panel.

## Automatic location (weather follows the computer)

For someone who works in one city and lives in another. `LocationMonitor` (agent) looks every 10 minutes, and within 30 s
of the option being turned on, and sets the weather's `city`, `lat` and `lon`:

1. **Windows Location** (Wi-Fi / GPS through the OS, about 100 m here). Nothing leaves the computer for this step. Needs
   Settings › Privacy & security › Location, with *Let desktop apps access your location* on.
2. Only if **`weather.autoIp`** is on and Windows cannot tell: the public IP through `ipwho.is` (the address goes to that
   service). Less exact: Brazilian providers often resolve to the provider's city. Off by default.

The place **name** comes from BigDataCloud's reverse lookup (no key), sent the position **rounded to two decimals**
(about 1 km), never the exact one. The municipality (administrative level 8) wins over the locality, and both over
BigDataCloud's own `city`, which can be a whole metropolitan region ("Região Metropolitana de Fortaleza"). If the lookup
fails the city is the coordinates. The place changes only after a move of **5 km or more**, so a wobbling position does not
make the weather flap. Off by default: `"weather": { "auto": true, "autoIp": false }`. The tablet shows the agent's
weather, so it follows the notebook.

