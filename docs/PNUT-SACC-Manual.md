# PNUT-SACC — Player Manual

**P**ersonal **N**avigation **&** **U**pdate **T**racker

PNUT-SACC is the player-only face of the SACC app. It drops every admin tool and leaves you with
the two things a player actually wants out in the world: **a live map and minimap that follow you
around**, and an **Update Tracker** that puts you and your friends on the same map over Discord — no
server to host, no RCON, nothing to pay for.

It is the *same program* as SACC; it just runs in "player mode." That means it never sends a single
command to your SCUM server. It only reads the position SCUM already hands you.

---

## 1. What it does (and what it doesn't)

**It does:**
- Show a full map of the island plus a small **position minimap** that recenters on you as you move.
- Read your current coordinates from SCUM's own in-game **Ctrl+C** copy.
- Draw **range rings** around you so you can judge distance at a glance.
- Share your live position with a group of friends over a **Discord channel**, and show theirs on your map.
- Keep a private, purgeable **Watch** log of every identity it has seen, to spot impersonation / multi-accounting.

**It does NOT:**
- Send any admin command to your SCUM server (no teleport, no spawn, no kick — none of SACC's admin surface exists here).
- Require you to be a SCUM server admin, or to have RCON.
- Phone home to anyone but Discord. Your location only goes where *you* turn it on to go.

---

## 2. Install & launch

1. Unzip the PNUT-SACC / SACC build anywhere (e.g. `Documents\PNUT-SACC`).
2. Run `SACC.exe`.
3. Turn on player mode one of two ways:
   - **In the app:** tick the **PNUT** checkbox in the header. The title changes to
     *"PNUT-SACC — Personal Navigation & Update Tracker"* and the admin tools disappear. This choice is
     remembered between runs.
   - **At launch (forces it on every time):** start it with the `--player` argument, or set the
     environment variable `SACC_PLAYER=1`. Handy for a dedicated shortcut you hand to friends.

> **Separate settings folder.** In player mode the app stores its profile in
> `%LocalAppData%\PNUT-SACC\` instead of `%LocalAppData%\SACC\`, so it can never clobber an admin
> SACC install on the same machine. Your sharing setup, minimap preferences and Watch log live there.

There is nothing to run as administrator and no game files are touched.

---

## 3. Seeing yourself on the map — the position minimap

PNUT-SACC doesn't read SCUM's memory. It uses the coordinate copy the game already gives you:

**In SCUM, press `Ctrl+C`.** SCUM copies your current world position to the Windows clipboard.
PNUT-SACC is watching the clipboard; the moment those coordinates appear, it drops a marker and
recenters the minimap on you.

Do it once and you're placed. Do it again after you move and the minimap follows. If you'd rather not
keep pressing it, turn on **Auto Ctrl+C** and the app will tap it for you on a timer (see below).

### Minimap settings (Settings → Position minimap)

| Setting | What it does |
|---|---|
| **Position minimap (from SCUM's Ctrl+C)** | Master on/off for the floating minimap. |
| **Minimap mode** | *Always* keeps it on screen; *Pulse* shows it briefly when your position updates, then fades. |
| **Minimap zoom** | How tight the minimap is around you. |
| **Fade after (s)** | In Pulse mode, how long it stays before fading. |
| **Rotate to direction of travel (North arrow)** | Spins the map so "up" is where you're heading; a North arrow shows true north. Off = north-up. |
| **Auto Ctrl+C (refresh position on a timer)** | Let the app press Ctrl+C for you so the minimap keeps following without you touching it. |
| **Auto-copy every (s)** | How often the auto press fires. |
| **Range rings (centred on you)** | Draw distance rings around your marker (see next). |
| **Altitude readout** | Shows your height — AGL (above ground) and MSL (above sea level), in feet by default. |

> **Auto Ctrl+C and typing.** The auto-copy only fires while the minimap is on, and it steps aside
> whenever the app is otherwise busy, so it won't fight you. Even so, if you're typing in chat and don't
> want a stray Ctrl+C, flip it off — a manual Ctrl+C whenever you want a fix works just as well.

### Range rings

Turn on **Range rings** to get evenly-spaced circles centred on you, labelled in metres, that scale as
you zoom. Set them up two ways:

- **Ring step (m)** sets the gap between rings (e.g. 100 m).
- Then choose either an **Outer range (m)** — rings fill out to that distance — **or** tick
  **Set by ring count** and give a **Number of rings** instead.

A live summary line tells you what you'll get. Rings are capped at **100**; ask for more and a warning
appears rather than drawing an unreadable mess.

---

## 4. The Update Tracker — sharing locations over Discord

This is how you and your friends see each other on one map. Discord is the relay: your position is
posted into a channel your group shares, and everyone's PNUT-SACC reads that channel back. There is no
server of ours in the middle.

> **Two different "servers" — don't mix them up.**
> - **Your SCUM server** is the game server you're *playing on*. PNUT-SACC never talks to it, never
>   needs its admin, and doesn't care who runs it.
> - **A Discord server** is where the sharing happens — your group uses a Discord server *you* control
>   (a free private one is perfect) to hold the locations channel. It has nothing to do with the SCUM
>   server or its owner.
>
> The whole Update Tracker is **client-side**: a group of friends sets it up among themselves and shares
> among themselves. You do **not** need the SCUM server's owner to install anything or lift a finger.
>
> **But check your SCUM server's rules first.** Some servers forbid player location-sharing / helper
> apps, because coordinating live positions can be a balance or fair-play issue. Being *able* to set it
> up doesn't mean a given server *allows* it — confirming that is on you.

*(Location sharing is available in SACC / PNUT-SACC **0.8.40 and later** — every current and future build
has it; there's no "if your build supports it.")*

### 4.1 How it's wired (one minute of theory)

Two separate, deliberately weak credentials do the work — neither is your personal Discord login, and
neither can manage your Discord server:

- **Read** — a **read-only bot** that's a member of your locations channel. It can *only* read messages
  in channels it's been invited to (View Channel + Read Message History). It's how you *see* friends.
- **Post** — a channel **webhook URL**. It can *only* post into that one channel — it can't read,
  delete, or manage anything. It's how you *broadcast* your own position.

Because a webhook posts on its URL alone, **you don't need channel access to post**, and the bot reads
on its token alone, so your personal Discord membership is never what makes it work. Your sign-in is
only used to stamp a *verified identity* on your marker (see 4.4).

Every current build comes with the **SACC Helper** bot pre-selected as your read path, so you don't have
to paste a bot token just to *watch*. "Built-in" only means *pre-selected* — the SACC Helper bot still
has to be **invited to your Discord server once** (see 4.2); after that, players need nothing but the
channel ID. If you'd rather your locations weren't readable by anyone else the shared SACC Helper bot is
invited by, run your own bot instead (4.5). Posting (broadcasting) always needs your group's webhook URL.

### 4.2 Group setup (one person in your group does this once, on Discord)

This is set up on a **Discord server your group controls** — make a free private one if you don't have
one. It is *not* done on, or by, your SCUM server. One person does it and hands the others two short
strings.

1. In your Discord server, create (or pick) a **channel** for locations.
2. **Invite the read bot** to that server — pick one path:
   - **Built-in SACC Helper bot (the default, zero tokens to paste):** open this link in a browser,
     choose your server, and leave the pre-ticked permissions as they are:

     ```
     https://discord.com/oauth2/authorize?client_id=1577184848311754805&scope=bot&permissions=66560
     ```

     That `permissions=66560` grants **exactly View Channel + Read Message History** and nothing else.
     The SACC Helper app already has **Message Content Intent** enabled, so there is nothing else to flip.
     If your locations channel is private, also add the SACC Helper to that channel so it can see it.
   - **Your own bot instead:** see 4.5 — you invite your own bot and enable Message Content Intent
     yourself. Use this when you want a read path nobody else shares.
3. Create a **webhook** on the locations channel: channel → **Edit → Integrations → Webhooks → New
   Webhook → Copy Webhook URL**.
4. Hand each player:
   - the **Channel ID** (right-click the channel → **Copy Channel ID**; needs Discord's Developer Mode on), and
   - the **Webhook URL** (only needed by players who want to broadcast, not just watch).

> The SACC Helper bot only ever *reads*. It can't post, kick, or manage anything, and it has no bearing
> on your SCUM server — it just lets your group's apps see each other's messages in that one channel.

### 4.3 Player setup (Settings → Location sharing)

1. Tick **Location sharing** on.
2. Paste the **Channel ID** you were given.
3. To broadcast, paste the **Webhook URL** too. (Leave it blank to watch only.)
4. Click **Test connection**. You want *"Connected: reading the channel and the webhook looks good."*
   Reading-only is fine too if you didn't add a webhook.
5. Decide whether to broadcast: **Broadcast my location (off = watch only)**. Off means you see
   everyone but stay invisible yourself.

Positions refresh about every **20 seconds**. How long a friend's last ping lingers is yours to set —
**Keep pings for (s)** in the sharing settings:

- A **high** number (default **300 s** = 5 min) keeps friends on the map for a while after their last
  update — fewer gaps, but a dot can be minutes old.
- A **low** number makes friends **pulse**: their dot shows when a ping arrives and vanishes until the
  next one.
- **0** keeps each friend's last dot **until a newer one replaces it** — it never expires, so nobody
  disappears, but an old dot stays put with no hint that it's old.

Your own marker edits a single message in the channel rather than spamming it.

> **It's not a live feed.** A friend's dot is where they *were when their ping was sent*, relayed
> through Discord — not where they are right now. Between the ~20 s update interval and ordinary network
> latency, treat shared locations as **rough awareness, not real-time tactical positioning**. Don't bet
> your life in a firefight on a dot being current.

### 4.4 Sign in with Discord (verified identity)

Click **Log in with Discord**. Your browser opens Discord's own consent page; approve it and you're
back. From then on your shared marker carries your **verified Discord ID and name**, and your
**SteamID64** (detected locally from your running Steam) is attached as well.

Why bother: the name shown on a message is just a label and can be faked by anyone with the webhook URL.
The signed-in Discord ID and your SteamID are the parts PNUT-SACC actually trusts, and they're what the
Watch log and the impersonation checks key on. If you don't sign in, you still share — just as a plain
name, with no verified identity behind it.

You can **Sign out** at any time; it only forgets the identity stamp, not your channel setup.

### 4.5 Running your own read bot (maximum privacy)

The built-in **SACC Helper** bot is shared by every copy of PNUT-SACC, so in principle it can read any
Discord channel anyone has invited it to. If your group wants a read path **nobody else shares** — a
closed crew, a competitive scene, anywhere you don't want outside eyes — run your own bot:

1. Create your own application + bot in the Discord Developer Portal, and enable **Message Content
   Intent** on it (Bot tab).
2. Invite *your* bot to your Discord server with **View Channel + Read Message History only** (no Send,
   no Manage), and make sure it can see the locations channel.
3. In PNUT-SACC, tick **Use my own Discord bot** and paste your **Read bot token** (Developer Portal →
   your app → **Bot → Reset Token**).

A typed-in token always overrides the built-in SACC Helper one.

---

## 5. The Watch tab — spotting impersonation & multi-accounting

PNUT-SACC keeps a private, local ledger of every identity combination it has seen in the channel: the
unique mix of **SteamID + display name + Discord ID**. It keeps the most recent info per unique combo,
with a **first-seen** and **last-seen** time — not a trail of every observation.

Open the **Watch** tab (next to the map's Locations) to see the table. What it's for:

- A player whose **SteamID, name and Discord ID don't line up the way they used to** — e.g. one SteamID
  suddenly posting under a new Discord account, or one name attached to two SteamIDs — gets **flagged**.
- Flagged rows are highlighted, and if **Highlight suspicious on the map** is on, those players' dots
  turn **red** with a ⚠ so you notice them out in the world instead of buried in a table.
- A **brand-new combo you've never seen** is exactly the signal a player (who has no server roster) can
  act on — that's why first-seen is captured.

> **Admin extra.** If you're running the full SACC (not player mode) and have built up a player
> database, the map check also compares each shared **display name against the real in-game character
> name** for that SteamID and flags mismatches. In pure player mode there's no roster to check against,
> so the signal is the never-before-seen combo.

**Purge log** wipes the ledger clean whenever you want a fresh start. It's yours and local — nothing is
uploaded.

---

## 6. Privacy & safety

- **Broadcasting is opt-in and off by default.** Watch-only shares nothing about you.
- Your location only goes to the **one Discord channel** you configured, via a webhook you were given.
- The credentials are least-privilege by design: the read bot can only read the channels it's in; the
  webhook can only post to its one channel. Neither can touch your Discord account or your Discord server
  — and neither has any reach into your **SCUM** server.
- **Respect your SCUM server's rules.** This is a player-to-player tool and some servers disallow it as
  a balance / fair-play issue. PNUT-SACC never asks the SCUM server's permission, so making sure your
  server allows location sharing is on you.
- A built-in read token shipped in the build is extractable by anyone who has the build — which is why
  it's invited read-only, to one channel. Worst case if it leaks: someone reads locations already shared
  in that channel. For anything sensitive, run your own bot (4.5).
- The **name** on a shared message is cosmetic and spoofable; trust the **verified Discord ID / SteamID**
  (and the Watch flags), not the label.
- Sign-in uses Discord's standard OAuth consent in your own browser. PNUT-SACC never sees your Discord
  password, and uses a bot/webhook for transport — never account automation.

---

## 7. Quick start (TL;DR)

1. Unzip, run `SACC.exe`, tick **PNUT** in the header (or launch with `--player`).
2. In SCUM, press **Ctrl+C** — you appear on the minimap. Turn on **Auto Ctrl+C** to keep it following.
3. Turn on **Range rings** if you want distance circles.
4. Settings → **Location sharing**: paste your group's **Channel ID**, hit **Test connection**.
5. **Log in with Discord** so your marker is verified.
6. To be seen by friends, paste the **Webhook URL** and tick **Broadcast my location**.
7. Watch friends appear on the map; check the **Watch** tab if a dot turns **red**.

---

## 8. Troubleshooting

| Symptom | Likely cause / fix |
|---|---|
| Minimap never appears | Position minimap is off, or you haven't pressed **Ctrl+C** in SCUM yet. Press it once in-game. |
| "Connected" but no friends show up | First confirm the bot is actually invited to **this** channel (a private channel needs it added). If you run your **own** bot, it's probably missing **Message Content Intent** (Developer Portal → Bot tab) — enable it. The built-in SACC Helper already has it. |
| Test says it can read but not post | No **Webhook URL** set, or a bad one. You only need it to broadcast; paste the channel's webhook. |
| Steam shows as "not detected" | Steam wasn't running when the app started. Start Steam, then relaunch PNUT-SACC. Sharing still works; the SteamID just won't be attached. |
| Friends drop off the map | Their last ping aged past your **Keep pings for (s)** window (default 5 min). Raise it, or set **0** to keep the last dot until a newer one arrives. They also reappear on their next broadcast. |
| A dot is red | The Watch tab flagged that identity (a new or conflicting SteamID/name/Discord combo). Open **Watch** to see why. |
| Discord sign-in didn't finish | The browser consent was closed or blocked. Click **Log in with Discord** again; approve the page. |

---

*PNUT-SACC is a mode of SACC — SCUM Admin Command Console. Clean-room, no RCON, no game files touched.*
