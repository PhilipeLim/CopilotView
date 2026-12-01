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
