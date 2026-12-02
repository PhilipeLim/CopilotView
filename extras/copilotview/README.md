# CopilotView extras

Custom pages for the second screen (tablet / phone). They are plain "Custom HTML" widgets (Settings › Pages ›
add widget › Custom HTML, paste the file) plus a few shortcuts and rules. Nothing here changes the agent.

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
Spotify; with music playing it shows the track and prev / play-pause / next. It needs four shortcuts:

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
- **Page `lock`**: one *Clock* widget, 12 x 6, centered, without the status line and weather, and **Photo background**
  on (Settings › Pages) with the dim at about 55 %. The picture comes from the Photo frame's folder (Settings › Photo frame).
- **Rule**: `{ "id": "pc-bloqueado", "when": "pc-locked", "then": "goto", "page": "lock", "whileActive": true,
  "priority": 9, "forSec": 2, "countdownSec": 0 }`. Priority 9: the lock page wins over everything, the Claude page included.
- **Photos**: `get-bing-wallpapers.ps1` downloads the latest Bing "photo of the day" images (landscapes, cities, nature,
  picked by Bing's editors) into a folder, keeping the newest 24; point the Photo frame at that folder. Personal wallpaper
  use only; the pictures are not ours, so keep them out of the repository. Run it by hand or from Task Scheduler once a
  day. The panel changes the picture every minute, and the first picture after the agent starts can take up to a minute
  (the agent scans the folder first).

### Clock card with a sky that follows the weather (`clock-card.html`)

Replaces the *Clock* widget on the home page (6 x 4) with a Custom HTML card, **without** "no card background", so it is
a rounded rectangle like the other blocks. Everything is centered: the time (seconds small), the date, then the weather
(icon, temperature, description, high / low and feels-like). The background is a sky drawn from the forecast the
panel already has (`phonebox.on('weather')`: Open-Meteo's `weather_code` and `is_day`): clear day (blue with a sun glow),
clear night (stars), partly cloudy and overcast (drifting clouds), rain (drops), thunderstorm (rain and flashes), snow
and fog, each with a day and a night palette. Canvas at ~30 fps, paused while the page is hidden. No external service, no
photos, no key. The weather is the one in Settings › Weather: set your own city there.
