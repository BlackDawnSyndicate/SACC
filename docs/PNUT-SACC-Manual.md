# SACC / PNUT-SACC — Manual

**SACC** is the SCUM Admin Command Console. **PNUT-SACC** — *Personal Navigation & Update Tracker* —
is the **same program** with the admin half switched off: just a live map, a minimap that follows you
around, and an Update Tracker that puts you and your friends on one map over Discord.

This manual covers both faces. Jump to what you need:

1. [First-time setup](#1-first-time-setup) — PNUT-SACC vs SACC, install, and getting *yourself* on the map.
2. [PNUT functionality](#2-pnut-functionality) — the map, minimap, range rings, Update Tracker and Watch tab (present in **both** modes).
3. [SACC functionality](#3-sacc-functionality) — what admin mode adds on top.
4. [Discord setup](#4-discord-setup) — the one-time group job that makes location sharing work.
5. [Troubleshooting](#5-troubleshooting).
6. [Other docs](#6-other-docs).

---

## 1. First-time setup

### PNUT-SACC vs SACC — one program, two faces

There is **one exe**. A checkbox in the header decides which face you get:

| | **PNUT-SACC** (player mode) | **SACC** (admin mode) |
|---|---|---|
| Who it's for | Any player | SCUM server admins |
| Map + position minimap | ✅ | ✅ |
| Range rings, grids, overlays | ✅ | ✅ |
| Update Tracker (share locations over Discord) | ✅ | ✅ |
| Watch tab (impersonation / multi-account flags) | ✅ | ✅ |
| Sending admin commands (teleport, spawn, kick, kits, missions, player DB…) | ❌ none | ✅ full console |

**SACC is a superset: it has everything PNUT-SACC has, plus the admin command console.** PNUT-SACC is
simply SACC with every admin surface hidden and no way to send a command to your server. So a player runs
PNUT-SACC; an admin runs SACC and gets the player navigation features for free alongside the admin tools.

> **It never talks to your SCUM server in player mode.** PNUT-SACC only *reads* the position SCUM already
> hands you (via Ctrl+C, below). No RCON, no admin rights, no game files touched.

### Install & launch

1. Unzip the build anywhere (e.g. `Documents\PNUT-SACC`).
2. Run `SACC.exe`.
3. Choose your mode:
   - **In the app:** tick the **PNUT** checkbox in the header. The title changes to *"PNUT-SACC —
     Personal Navigation & Update Tracker"* and the admin tools disappear. Untick it to go back to full
     SACC. The choice is remembered between runs.
   - **Forced at launch:** start it with the `--player` argument, or set the environment variable
     `SACC_PLAYER=1`. Handy for a dedicated shortcut you hand to friends — it comes up as PNUT-SACC every
     time, with no admin mode to stumble into.

> **Separate settings folder.** In player mode the app stores its profile in `%LocalAppData%\PNUT-SACC\`
> instead of `%LocalAppData%\SACC\`, so a player install can never clobber an admin SACC install on the
> same machine. Your sharing setup, minimap preferences and Watch log live there.

Nothing runs as administrator and no game files are touched.

### Get yourself on the map (30 seconds)

PNUT-SACC reads the coordinate copy the game already gives you — it does **not** read SCUM's memory.

**In SCUM, press `Ctrl+C`.** The game copies your world position to the clipboard; PNUT-SACC is watching,
and the moment it appears it drops your marker and recenters the minimap on you. Press it again after you
move and the minimap follows. Prefer not to keep pressing it? Turn on **Auto Ctrl+C** (Settings → Position
minimap) and the app taps it for you on a timer. Full minimap and range-ring options are in
[§2](#the-position-minimap).

### Set up location tracking **for yourself**

This is the per-player side — joining a group that already has its Discord channel set up. (Setting that
channel up for your whole group is a **one-time Discord job** — see [§4 Discord setup](#4-discord-setup).)

Someone in your group gives you two short strings: a **Channel ID** (always) and a **Webhook URL** (only
if you want to broadcast your own position). Then, in **Settings → Location sharing**:

1. Tick **Location sharing** on.
2. Paste the **Channel ID**.
3. To broadcast, paste the **Webhook URL** too. Leave it blank to watch only.
4. Click **Test connection** — you want *"Connected: reading the channel and the webhook looks good."*
   (Read-only is fine if you didn't add a webhook.)
5. **Log in with Discord** so your marker carries a verified identity (details in [§2](#sign-in-with-discord-verified-identity)).
6. Decide whether to broadcast: **Broadcast my location (off = watch only)**. Off means you see everyone
   but stay invisible.

That's it — friends start appearing on your map. How they behave (lingering vs pulsing, the "not a live
feed" caveat) and the Watch tab are covered next.

---

## 2. PNUT functionality

Everything in this section is in **both** PNUT-SACC and full SACC.

### The position minimap

Press **Ctrl+C** in SCUM to place yourself (see [§1](#get-yourself-on-the-map-30-seconds)). Tune it in
**Settings → Position minimap**:

| Setting | What it does |
|---|---|
| **Position minimap (from SCUM's Ctrl+C)** | Master on/off for the floating minimap. |
| **Minimap mode** | *Always* keeps it on screen; *Pulse* shows it briefly when your position updates, then fades. |
| **Minimap zoom** | How tight the minimap is around you. |
| **Fade after (s)** | In Pulse mode, how long it stays before fading. |
| **Rotate to direction of travel (North arrow)** | Spins the map so "up" is where you're heading; a North arrow shows true north. Off = north-up. |
| **Auto Ctrl+C (refresh position on a timer)** | Let the app press Ctrl+C for you so the minimap keeps following without you touching it. |
| **Auto-copy every (s)** | How often the auto press fires. |
| **Range rings (centred on you)** | Draw distance rings around your marker (see below). |
| **Altitude readout** | Shows your height — AGL (above ground) and MSL (above sea level), in feet by default. |

> **Auto Ctrl+C and typing.** The auto-copy only fires while the minimap is on, and it steps aside
> whenever the app is otherwise busy, so it won't fight you. Even so, if you're typing in chat and don't
> want a stray Ctrl+C, flip it off — a manual Ctrl+C whenever you want a fix works just as well.

### Range rings

Turn on **Range rings** for evenly-spaced circles centred on you, labelled in metres, that scale as you
zoom:

- **Ring step (m)** sets the gap between rings (e.g. 100 m).
- Then choose either an **Outer range (m)** — rings fill out to that distance — **or** tick **Set by ring
  count** and give a **Number of rings** instead.

A live summary line tells you what you'll get. Rings are capped at **100**; ask for more and a warning
appears rather than drawing an unreadable mess.

### The Update Tracker — friends on your map over Discord

This is how you and your friends see each other on one map. **Discord is the relay:** your position is
posted into a channel your group shares, and everyone's app reads that channel back. There is no server of
ours in the middle.

*(Available in SACC / PNUT-SACC **0.8.40 and later** — every current and future build has it; there's no
"if your build supports it.")*

#### How it's wired (one minute of theory)

Two separate, deliberately weak credentials do the work — neither is your personal Discord login, and
neither can manage your Discord server:

- **Read** — a **read-only bot** that's a member of your locations channel. It can *only* read messages in
  channels it's been invited to (View Channel + Read Message History). It's how you *see* friends.
- **Post** — a channel **webhook URL**. It can *only* post into that one channel — it can't read, delete,
  or manage anything. It's how you *broadcast* your own position.

Because a webhook posts on its URL alone, **you don't need channel access to post**, and the bot reads on
its token alone, so your personal Discord membership is never what makes it work. Your sign-in is only
used to stamp a *verified identity* on your marker (below).

Every current build comes with the **SACC Helper** bot pre-selected as your read path, so you don't have
to paste a bot token just to *watch*. "Built-in" only means *pre-selected* — the SACC Helper bot still has
to be **invited to your Discord server once** ([§4](#4-discord-setup)); after that, players need nothing
but the Channel ID. Want a read path nobody else shares? Run your own bot ([§4](#your-own-bot-maximum-privacy)).
Posting (broadcasting) always needs your group's webhook URL.

#### How long a friend's dot lingers

Positions refresh about every **20 seconds**. How long a friend's last ping stays on the map is yours to
set — **Keep pings for (s)** in the sharing settings:

- A **high** number (default **300 s** = 5 min) keeps friends on the map for a while after their last
  update — fewer gaps, but a dot can be minutes old.
- A **low** number makes friends **pulse**: their dot shows when a ping arrives and vanishes until the next.
- **0** keeps each friend's last dot **until a newer one replaces it** — it never expires, so nobody
  disappears, but an old dot stays put with no hint that it's old.

Your own marker edits a single message in the channel rather than spamming it.

> **It's not a live feed.** A friend's dot is where they *were when their ping was sent*, relayed through
> Discord — not where they are right now. Between the ~20 s update interval and ordinary network latency,
> treat shared locations as **rough awareness, not real-time tactical positioning**. Don't bet your life
> in a firefight on a dot being current.

#### Sign in with Discord (verified identity)

Click **Log in with Discord**. Your browser opens Discord's own consent page; approve it and you're back.
From then on your shared marker carries your **verified Discord ID and name**, and your **SteamID64**
(detected locally from your running Steam) is attached as well.

Why bother: the name shown on a message is just a label and can be faked by anyone with the webhook URL.
The signed-in Discord ID and your SteamID are the parts the app actually trusts, and they're what the
Watch log and impersonation checks key on. If you don't sign in, you still share — just as a plain name,
with no verified identity behind it. You can **Sign out** at any time; it only forgets the identity stamp,
not your channel setup.

### The Watch tab — spotting impersonation & multi-accounting

The app keeps a private, local ledger of every identity combination it has seen in the channel: the unique
mix of **SteamID + display name + Discord ID**. It keeps the most recent info per unique combo, with a
**first-seen** and **last-seen** time — not a trail of every observation.

Open the **Watch** tab (next to the map's Locations) to see the table. What it's for:

- A player whose **SteamID, name and Discord ID don't line up the way they used to** — e.g. one SteamID
  suddenly posting under a new Discord account, or one name attached to two SteamIDs — gets **flagged**.
- Flagged rows are highlighted, and if **Highlight suspicious on the map** is on, those players' dots turn
  **red** with a ⚠ so you notice them out in the world instead of buried in a table.
- A **brand-new combo you've never seen** is exactly the signal a player (who has no server roster) can act
  on — that's why first-seen is captured.

> **Admin extra.** In full SACC with a player database built up, the map check *also* compares each shared
> **display name against the real in-game character name** for that SteamID and flags mismatches. In pure
> player mode there's no roster to check against, so the signal is the never-before-seen combo.

**Purge log** wipes the ledger clean whenever you want a fresh start. It's yours and local — nothing is
uploaded.

### Privacy & safety

- **Broadcasting is opt-in and off by default.** Watch-only shares nothing about you.
- Your location only goes to the **one Discord channel** you configured, via a webhook you were given.
- The credentials are least-privilege by design: the read bot can only read the channels it's in; the
  webhook can only post to its one channel. Neither can touch your Discord account or your Discord server
  — and neither has any reach into your **SCUM** server.
- **Respect your SCUM server's rules.** This is a player-to-player tool and some servers disallow it as a
  balance / fair-play issue. The app never asks the SCUM server's permission, so making sure your server
  allows location sharing is on you.
- A built-in read token shipped in the build is extractable by anyone who has the build — which is why it's
  invited read-only, to one channel. Worst case if it leaks: someone reads locations already shared in that
  channel. For anything sensitive, run your own bot ([§4](#your-own-bot-maximum-privacy)).
- The **name** on a shared message is cosmetic and spoofable; trust the **verified Discord ID / SteamID**
  (and the Watch flags), not the label.
- Sign-in uses Discord's standard OAuth consent in your own browser. The app never sees your Discord
  password, and uses a bot/webhook for transport — never account automation.

The bot's own terms and privacy policy are bundled with the build — see [§6](#6-other-docs).

---

## 3. SACC functionality

Untick **PNUT** (or launch without `--player`) and you get full **SACC**: everything above, plus an admin
command console. SACC sends commands the way you would by hand — it focuses the SCUM window, opens chat,
types the line and presses Enter. **It never touches the game process or memory, and there's no RCON.**

Safety rails: **Dry run** (on by default) logs every command and sends nothing; SACC only sends lines that
start with `#` and refuses any with a line break; it stops if the game window loses focus mid-send;
kick/ban/destroy-all ask first; **Esc**/**Stop** cancels.

What admin mode adds, at a glance:

| Area | What it does |
|---|---|
| **Console** | Searchable command catalog with a generated form, a live preview of the exact line, and a raw command box with history. Commands live in editable `data/commands.json`, each with an honest confidence level. |
| **Players & Database** | Online/offline player list on the map's right bar; double-click for a full pop-out (fame, money, sector, actions: go to, bring, locate, kick, ban, mute…). A full multi-column player **Database** window with import. |
| **Tracking** | Reads `#ListPlayers` on a timer to record everyone's movements to `tracks.csv`, drawn as a **Player tracks** map layer; export/clear. |
| **Spawner** | Item and vehicle spawning from the game's own `#ListItems` catalog (2,578 codes), with stack counts, fill-magazines, and container fills. |
| **Kits** | Named item loadouts grouped in folders; spawn, clone, edit, copy-to-macro; import from SCUM Admin Helper. |
| **GM spawn** | Right-click the map to spawn animals, NPC squads, zombie groups, razors, vehicles or a kit at a spot, with automatic ground-height finding (and an optional bundled terrain grid). |
| **Missions** | A planning map of ordered phases with spawn pins, trigger/hold radii, reusable prefab scenes, a run engine and cleanup. |
| **Flags & Vehicles** | Map layers from `#ListFlags` / `#ListSpawnedVehicles`. |
| **Locations / Macros / Log** | Saved X/Y/Z bookmarks; plain-text command scripts with waits and variables; a full send log with resend/edit. |
| **WhalleyBot export** | Copies macros, kits and map spots in WhalleyBot's own formats to paste into its panel. SACC never connects to it. |

The full admin reference — every tab, the command catalog, map data, terrain grids, island overlays and
building — is in the shipped **`README.md`** (see [§6](#6-other-docs)). The map and its markers come from
**scum-map.com** (operated by the map operator), shown with their permission.

---

## 4. Discord setup

Location sharing needs a Discord channel to relay through. Setting that up is a **one-time job for one
person in your group**; everyone else just pastes what they're handed ([§1](#set-up-location-tracking-for-yourself)).

> **Two different "servers" — don't mix them up.**
> - **Your SCUM server** is the game server you're *playing on*. The app never talks to it, never needs
>   its admin, and doesn't care who runs it.
> - **A Discord server** is where the sharing happens — your group uses a Discord server *you* control (a
>   free private one is perfect) to hold the locations channel. It has nothing to do with the SCUM server
>   or its owner.
>
> The whole Update Tracker is **client-side**: a group of friends sets it up among themselves and shares
> among themselves. You do **not** need the SCUM server's owner to install anything or lift a finger.
>
> **But check your SCUM server's rules first.** Some servers forbid player location-sharing / helper apps,
> because coordinating live positions can be a balance or fair-play issue. Being *able* to set it up doesn't
> mean a given server *allows* it — confirming that is on you.

### Group setup (one person, once, on a Discord server you control)

Make a free private Discord server if you don't already have one. This is *not* done on, or by, your SCUM
server. One person does it and hands the others two short strings.

1. In your Discord server, create (or pick) a **channel** for locations, e.g. `#pnut-locations`.
2. **Invite the read bot** to that server — pick one path:
   - **Built-in SACC Helper bot (the default, zero tokens to paste):** open this link in a browser, choose
     your server, and leave the pre-ticked permissions as they are:

     ```
     https://discord.com/oauth2/authorize?client_id=1577184848311754805&scope=bot&permissions=66560
     ```

     That `permissions=66560` grants **exactly View Channel + Read Message History** and nothing else. The
     SACC Helper app already has **Message Content Intent** enabled, so there is nothing else to flip. If
     your locations channel is private, also add the SACC Helper to that channel so it can see it.
   - **Your own bot instead:** see [below](#your-own-bot-maximum-privacy) — you invite your own bot and
     enable Message Content Intent yourself. Use this when you want a read path nobody else shares.
3. Create a **webhook** on the locations channel: channel → **Edit → Integrations → Webhooks → New Webhook
   → Copy Webhook URL**. One webhook for the channel is enough; the app overrides the display name per
   player.
4. Hand each player:
   - the **Channel ID** (right-click the channel → **Copy Channel ID**; needs Discord's Developer Mode on,
     under User Settings → Advanced), and
   - the **Webhook URL** (only needed by players who want to broadcast, not just watch).

> The SACC Helper bot only ever *reads*. It can't post, kick, or manage anything, and it has no bearing on
> your SCUM server — it just lets your group's apps see each other's messages in that one channel.

Players then follow [§1 → Set up location tracking for yourself](#set-up-location-tracking-for-yourself).

### Your own bot (maximum privacy)

The built-in **SACC Helper** bot is shared by every copy of the app, so in principle it can read any Discord
channel anyone has invited it to. If your group wants a read path **nobody else shares** — a closed crew, a
competitive scene, anywhere you don't want outside eyes — run your own bot:

1. Create your own application + bot in the Discord Developer Portal
   (<https://discord.com/developers/applications>), and enable **Message Content Intent** on it (Bot tab).
2. Invite *your* bot to your Discord server with **View Channel + Read Message History only** (no Send, no
   Manage), and make sure it can see the locations channel.
3. In the app, tick **Use my own Discord bot** and paste your **Read bot token** (Developer Portal → your
   app → **Bot → Reset Token**).

A typed-in token always overrides the built-in SACC Helper one. Posting still uses your channel's webhook.

---

## 5. Troubleshooting

| Symptom | Likely cause / fix |
|---|---|
| Minimap never appears | Position minimap is off, or you haven't pressed **Ctrl+C** in SCUM yet. Press it once in-game. |
| "Connected" but no friends show up | First confirm the bot is actually invited to **this** channel (a private channel needs it added). If you run your **own** bot, it's probably missing **Message Content Intent** (Developer Portal → Bot tab) — enable it. The built-in SACC Helper already has it. |
| Test says it can read but not post | No **Webhook URL** set, or a bad one. You only need it to broadcast; paste the channel's webhook. |
| Steam shows as "not detected" | Steam wasn't running when the app started. Start Steam, then relaunch. Sharing still works; the SteamID just won't be attached. |
| Friends drop off the map | Their last ping aged past your **Keep pings for (s)** window (default 5 min). Raise it, or set **0** to keep the last dot until a newer one arrives. They also reappear on their next broadcast. |
| A dot is red | The Watch tab flagged that identity (a new or conflicting SteamID/name/Discord combo). Open **Watch** to see why. |
| Discord sign-in didn't finish | The browser consent was closed or blocked. Click **Log in with Discord** again; approve the page. |
| Admin tools are missing | You're in PNUT player mode. Untick the **PNUT** checkbox in the header (or launch without `--player`). |
| Keystrokes don't reach SCUM (admin mode) | If SCUM runs as administrator, Windows blocks keystrokes from non-elevated programs — the header shows this. Use **Settings → Restart as administrator**. |

---

## 6. Other docs

All of these ship inside the build zip, next to `SACC.exe`:

| File | What's in it |
|---|---|
| **`README.md`** | The full **SACC admin reference** — every tab, the command catalog and confidence levels, map data and scum-map.com attribution, terrain height grids, island overlays, SAH import, WhalleyBot export, item icons and building. |
| **`CHANGELOG.md`** | What changed in each version, in plain release-note style. |
| **`SACC-Helper-Terms.md`** | The SACC Helper bot's terms of use ("don't be a dick"). |
| **`SACC-Helper-Privacy.md`** | The SACC Helper bot's privacy policy (it collects nothing — there's no server or database behind it). |
| **`LICENSE`** | SACC's code is GPL v3.0. Game icons, map data and terrain grids are the game's / scum-map.com's and are carved out — the README's License section explains each. |

A deeper, more technical write-up of the sharing setup (`SHARING.md`) lives in the source repository.

---

*PNUT-SACC is a mode of SACC — SCUM Admin Command Console. Clean-room, no RCON, no game files touched.*
