# PNUT location sharing — setup

Location sharing lets a group of players see each other on the SACC map. Each player broadcasts their
own position (opt-in) and watches their friends'. The relay is a **Discord channel** — there is no SACC
server to host and nothing to pay for. Positions are posted to, and read from, that one channel.

Two credentials, each doing only one thing, carry it:

- **Read** — a bot token. It *reads* the channel to see everyone's latest position. It is never given
  Send, Manage or any other permission.
- **Post** — a channel *webhook* URL. It can only *post* to that one channel. It can't read, edit or
  manage anything, and the group can regenerate it in a click if it leaks.

Who each marker is comes from the message itself (the broadcaster's Discord sign-in + detected SteamID64),
not from the transport — so the bot and webhook never need to be trusted with identity.

---

## Which bot: built-in, or your own?

The read side can use **one of two bots**, chosen per player in *Settings → Location sharing → Connection*:

### Built-in SACC bot (default)

SACC ships with a generic read-only bot baked in, so players don't paste a token. To use it on your
server, **you (the server owner) invite that bot to your Discord server** and give it access to the one
locations channel.

> **Read this first.** The built-in bot's token is shared by every copy of SACC, so anyone running SACC
> can read any channel that bot has been added to. That is fine for a casual/PvE group sharing positions
> in one channel — but it means you **must** add the bot with the narrowest possible access:
> **View Channel + Read Message History, on the locations channel only.** Never give it access to your
> whole server or to private channels.

Use the built-in bot when: it's a casual or PvE group, you can scope its channel access tightly, and
zero-config for players matters more than isolation.

### Your own bot (recommended for PvP or shared servers)

Create your own Discord application + bot and have players turn on **"Use my own Discord bot"** and paste
its token. The token is yours alone — no other SACC group can read your channel with it — and you control
its scope completely.

Use your own bot when: it's a PvP server, you can't guarantee the bot stays scoped to one channel, or you
simply want your group's reads isolated from everyone else's.

Either way, **posting is always via your channel's own webhook**, so a player can broadcast only to the
channel you set up.

---

## Server-owner setup (once)

1. **Make the channel.** Create a channel for locations, e.g. `#pnut-locations`. Keep it private to your
   players if you like — the bot only needs to see this one channel.

2. **Get the read bot into the channel.**
   - *Built-in bot:* invite the generic SACC bot (ask in the SACC community for its invite link), then in
     the channel's permissions give it **View Channel** and **Read Message History** — nothing else.
   - *Your own bot:* at <https://discord.com/developers/applications> create an application, add a **Bot**,
     copy its token (Bot → Reset Token). Invite it to your server (OAuth2 → URL Generator → scope `bot`,
     no privileged intents needed), then scope it in the channel to **View Channel + Read Message History**
     only. Give the token to your players.

3. **Make the post webhook.** Channel → Edit Channel → Integrations → Webhooks → New Webhook → **Copy
   Webhook URL**. One webhook for the channel is enough; SACC overrides the display name per player.

4. **Get the channel id.** Turn on Discord Developer Mode (User Settings → Advanced), then right-click the
   channel → **Copy Channel ID**.

5. **Hand your players:** the **channel id**, the **webhook URL**, and — only if you're running your own
   bot — the **bot token**.

## Player setup

1. *Settings → Location sharing.* **Log in with Discord** so your marker is a verified identity (your
   SteamID64 is detected and attached automatically).
2. Under **Connection**: leave *Use my own Discord bot* **off** to use the built-in bot, or turn it **on**
   and paste the token your server owner gave you.
3. Paste the **Channel id** and the **Webhook URL**.
4. Tick **Enable location sharing**. **Broadcast my location** is opt-in — off means you only watch others.
5. **Test connection** confirms the bot can read and the webhook is valid.

---

## Privacy & safety notes

- Broadcasting is **opt-in** and has a clear on/off switch; off, you only watch.
- Your position is only ever visible to people who can read that Discord channel — so keep the channel
  private to your group.
- A leaked **read token** at worst lets someone read positions already shared in that channel; a leaked
  **webhook** at worst lets someone spam that one channel (regenerate it to cut them off).
- The **Watch** tab logs the identity combos (SteamID / display name / Discord) it sees and flags
  collisions, so multi-accounting or impersonation stands out. In admin mode it also checks a shared
  display name against the known character name for that SteamID.
