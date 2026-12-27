# Discord bot

Cuebot can run **your own Discord bot** in your own Discord server. The bot can:

- post your "I'm live!" message, with a nice coloured box (an **embed**), and change it to "Stream ended" later;
- give people a role, like **Live notifications**, or take it away;
- answer **slash commands** that people type in Discord, like `/socials`;
- start your actions when someone posts a message or joins the server.

You make the bot yourself. It is free and takes about five minutes. Cuebot runs the bot from your computer, so the bot is
online while Cuebot is open. There is no website or server to rent.

!!! tip "Where to find it"
    **Connect** (left rail) › **Apps & devices** › sub-page **Discord bot**. Its cards are **1. Create your bot**, **2. Extra
    switches (only if you need them)**, **3. Invite the bot and connect**, **Your bot's servers** and **Slash commands**.
    Or press ++ctrl+k++ and type "Discord".

![Discord bot with the first three setup cards open](../../assets/shots/services/connect-apps-devices-discord-bot.png)

!!! warning "Not checked yet"
    The Discord bot is built and checked by Cuebot's own tests, with a pretend Discord. It has not been tried with a
    real bot token and a real Discord server yet, so parts of it may not work. The basic webhook is also only checked
    by Cuebot's own tests. If you try them, please tell us how it went: **Settings > Support**,
    **Send report**. See [What's experimental](../help/experimental.md).

## Two ways to post in Discord

There are two ways to post in your Discord server:

- **Basic webhook** (no bot): the **Discord > Basic webhook** step posts a message in one channel through a webhook
  address. Good for an "I'm live" post, with embeds and link buttons if you want them. See
  [Webhook embeds, threads and edits](#webhook-embeds-threads-and-edits) and the
  [Discord sub-actions](../../reference/sub-actions/discord.md#basic-webhook).
- **Your own Discord bot**: posts and edits messages, gives roles, answers slash commands like `/socials`, and starts
  actions when someone joins or writes. The rest of this page sets it up.

Make a bot when you want to give roles, use slash commands or start actions from Discord.

## Webhook embeds, threads and edits

To send an embed without a bot:

1. Design the message on [Discohook](https://discohook.app), then copy its JSON. Discord webhook JSON you wrote yourself
   works too.
2. In the **Basic webhook** step, set **Message body** to **JSON** and paste it into **Message JSON**.
3. Put variables inside quotes, like `"title": "%user% is live"`. Cuebot fills them in after reading the JSON, so a quote
   in someone's name cannot break the message.

```json
{
  "content": "@everyone we're live!",
  "embeds": [{ "title": "%streamTitle%", "color": "#9146ff" }],
  "components": [{ "type": 1, "components": [
    { "type": 2, "style": 5, "label": "Watch", "url": "https://twitch.tv/yourname" }
  ]}]
}
```

- **Pings:** in both **Simple** and **JSON**, only mentions you typed into the step can ping, so a viewer whose message
  is `@everyone` pings nobody. `<@%discordUserId%>` still works, because you typed the mention and the variable is only
  the ID. In JSON, you can add your own `allowed_mentions` to control this yourself.
- **If you kept a ping in a variable:** since 1.0.5, a variable holding `@everyone`, `@here`, `<@USER_ID>` or
  `<@&ROLE_ID>` shows as text and does not ping. Type the mention into the step instead, or keep only the ID in the
  variable and write `<@&~roleId~>`.
- **Buttons:** webhooks can only send **link** buttons. Buttons that run something need the bot.
- **Threads:** fill in **Thread ID** to post in a thread, or **New forum post title** to start a forum post.
- **Edit or delete later:** type a name like `live post` in **Remember it as**. Then use **Edit webhook message** or
  **Delete webhook message** with the same webhook and that name. The name survives a restart.

## 1. Make the bot in the Developer Portal

![Card 1. Create your bot, with the Bot token box](../../assets/shots/services/card-apps-devices-1-create-your-bot.png)

1. Open [discord.com/developers/applications](https://discord.com/developers/applications) and sign in with your
   normal Discord account. (In Cuebot, the card **1. Create your bot** has a button **Open the Developer Portal** that
   opens the same page, and **Step-by-step guide**, which opens this page.)
2. Click **New Application** (top right). Type a name, for example `MyStream Bot`. This is the name people will see.
   Tick the box to accept Discord's terms and click **Create**.
3. On the left, click **Bot**.
4. Click **Reset Token**, then **Yes, do it!**. Discord may ask for your password or a code from your phone.
5. Click **Copy**. The **token** is now copied. It is like a password for your bot.
6. In Cuebot, on the **Discord bot** sub-page, open the **1. Create your bot** card and paste the token into the **Bot
   token** box. Cuebot hides it and stores it encrypted.

!!! warning "Keep the token secret"
    Anyone with the token can control your bot. Never show it on stream and never send it to anyone. If it leaks, go back
    to the **Bot** page and click **Reset Token** again: the old one stops working, and you paste the new one into Cuebot.

## 2. Turn on the extra switches (only if you need them)

![Card 2. Extra switches, with the two intent boxes](../../assets/shots/services/card-apps-devices-2-extra-switches-only-if-you-need-them.png)

Discord keeps two things private unless you switch them on. You only need them for some triggers:

| Switch in the portal | Box in Cuebot | What it unlocks in Cuebot | Default |
| --- | --- | --- | --- |
| **Message Content Intent** | **Message Content Intent: read what people write** | The **Message posted in a channel** trigger can read what people write. | Off |
| **Server Members Intent** | **Server Members Intent: know when someone joins** | The **Member joined the server** trigger (welcome messages, starter roles). | Off |

Slash commands, posting messages and giving roles work **without** these switches.

To turn one on:

1. In the Developer Portal, on the **Bot** page, scroll down to **Privileged Gateway Intents**.
2. Turn on the switch (for example **Message Content Intent**) and click **Save Changes** at the bottom.
3. In Cuebot, in the card **2. Extra switches (only if you need them)**, tick the matching box (see the table).

Both places must match. If you tick a box in Cuebot but not in the portal, Discord refuses the bot, and Cuebot tells you
which switch to turn on. For a bot in your own server these are simple switches. Discord only asks for a review once a
bot is in 100 or more servers
([Discord: privileged intents](https://docs.discord.com/developers/events/gateway#privileged-intents)).

## 3. Invite the bot to your server

![Card 3. Invite the bot and connect, with Invite, Connect and Disconnect](../../assets/shots/services/card-apps-devices-3-invite-the-bot-and-connect.png)

1. In Cuebot, click **Invite the bot to your server**. Your browser opens a Discord page.
2. Pick your server under **Add to server** and click **Continue**.
3. The permissions are already ticked: View Channels, Send Messages, Embed Links, Manage Messages, Read Message History,
   Manage Roles and Use Application Commands. Click **Authorize**. (**Mention Everyone** is not among them: see
   [pings](#pings-everyone-and-roles) below.)
4. Back in Cuebot, click **Connect**. The status turns to **Connected**, and **Your bot's servers** lists your server,
   its channels and roles (click **Refresh** there to ask Discord again). Tick **Connect automatically on startup** so
   the bot is always there.

!!! note "Giving roles: the bot's role must be higher"
    Discord only lets a bot give roles that are **below** its own role. In Discord open **Server Settings > Roles** and
    drag the bot's role (it has the bot's name) **above** the roles it should give, like *Live notifications*.

## 4. Slash commands

![The Slash commands card with Add command, Register and Default reply](../../assets/shots/services/card-apps-devices-slash-commands.png)

1. On the **Discord bot** sub-page, open the **Slash commands** card and click **Add command**.
2. Type the name without the slash, like `socials` (lowercase letters, numbers, `-` or `_`, no spaces), and a short
   description, like `Shows my socials` (up to 100 characters).
3. Optional: a **Text box**, for something people type after the command (for example `song`), with a hint for it.
   Your action gets what they typed as `%option%`. Tick **Text box must be filled in** if Discord should only send the
   command when it is filled in.
4. Click **Register**. The commands appear in your server straight away: type `/` in Discord to see them.
5. Make an action with the trigger **Discord > Slash command used** and type the command name in **Command**.
6. Add the step **Discord > Reply to slash command** to answer.

Discord shows "*Bot is thinking…*" until the answer comes. If your action has no reply step, the bot answers with the
**Default reply** (normally `Done ✅`) when the action is done, so it never keeps thinking forever. Tick **Only they see
the answer** for answers just for the person who asked. **Remove** deletes a command here; click **Register** afterwards
to remove it from Discord too.

## Every setting

| Card | Setting | What it does | Default |
| --- | --- | --- | --- |
| 1. Create your bot | **Bot token** | Your bot's token. Hidden, stored locked (encrypted). | Empty ("No bot token saved") |
| 2. Extra switches | **Message Content Intent: read what people write** | Must match the portal switch. | Off |
| 2. Extra switches | **Server Members Intent: know when someone joins** | Must match the portal switch. | Off |
| 3. Invite the bot and connect | **Connect automatically on startup** | Ticked: the bot comes online every time Cuebot starts. | Off |
| Slash commands | Name, description | The command and the text Discord shows under it. | |
| Slash commands | **Text box** (name and hint) | Optional text people type after the command. | Empty (none) |
| Slash commands | **Text box must be filled in** | Ticked: Discord only sends the command when the text box is filled in. | Off |
| Slash commands | **Only they see the answer** | Ticked: only the person who used the command sees the answer. | Off |
| Slash commands | **Default reply** | What the bot says when the action finished without a **Reply to slash command** step. | `Done ✅` |

## Triggers and variables

| Trigger (under **Discord**) | When it runs | Settings | Variables |
| --- | --- | --- | --- |
| **Slash command used** | Someone uses one of your slash commands. | **Command** (empty = every command) | `%command%`, `%option%`, `%optionName%`, `%user%`, `%userName%`, `%userId%`, `%displayName%`, `%channelId%`, `%channelName%`, `%serverId%`, `%serverName%` |
| **Message posted in a channel** | Someone (not a bot) writes in a channel the bot can see. Needs **Message Content Intent** to read the text. | **Channel** (empty = every channel), **Text contains** (empty = every message) | `%message%`, `%messageId%`, `%messageLink%`, `%user%`, `%userName%`, `%userId%`, `%channelId%`, `%channelName%`, `%serverId%`, `%serverName%` |
| **Member joined the server** | Someone joins. Needs **Server Members Intent**. | none | `%user%`, `%userId%` and more |
| **Bot connected** / **Bot disconnected** | The bot comes online, or goes offline. | none | |

| Sub-action (under **Discord**) | What it does |
| --- | --- |
| **Send message (bot)** | Posts in a channel: **Channel**, **Text** (up to 2,000 characters), the embed boxes (**Embed title**, **Embed text**, **Embed link**, **Embed colour**, **Embed image URL**) and **Remember it as**. Gives `%discordMessageId%`, `%discordChannelId%`, `%discordMessageLink%`. |
| **Send a file (bot)** | Posts one file from this computer (at most 25 MB; Discord often allows less), with **Channel**, **File**, an optional **Text** and the same embed boxes and **Remember it as**. The bot needs **Attach Files** in that channel; Cuebot's invite link does not tick it, so allow it on the bot's role if Discord refuses. |
| **Edit message (bot)** | Changes a message the bot sent: **Message** (a remembered name or a message link), **New text**, the embed boxes, and **Remove the embed**. |
| **Delete message (bot)** | Deletes a message the bot sent: **Message**. |
| **Give a role** / **Take away a role** | **Member** (their ID or server name; `%userId%` from a Discord trigger works), **Role**, **Reason** (shown in the audit log). |
| **Reply to slash command** | Answers the slash command that started the action: **Answer** and the embed boxes. Leave **Slash command use** as it is. |
| **Send a direct message** | Sends a private message to a **Member**: **Text**. |
| **Set the bot's status** | **Status**: Online, Away, Do not disturb or Invisible (default Online). **Activity**: No activity, Playing …, Streaming …, Listening to …, Watching … (default), Competing in … or Just the text. **Activity text**, like `my stream`, and **Stream link** (only for Streaming). |
| **Basic webhook**, **Edit webhook message**, **Delete webhook message** | Post without a bot: see [above](#webhook-embeds-threads-and-edits). |

Full details: the [Discord sub-actions](../../reference/sub-actions/discord.md) and the
[Discord triggers](../../reference/triggers/discord.md).

## Pings: @everyone and roles

Cuebot's invite link does **not** give the bot **Mention Everyone**. So `@everyone`, `@here` and role pings from the bot
do nothing until you allow them: in Discord open **Server Settings** › **Roles**, pick the bot's role and turn on
**Mention @everyone, @here and All Roles** (or allow it in one channel's **Permissions**). To ping one role without that
permission, open the role and turn on **Allow anyone to @mention this role**.

## Examples

### Going-live post that changes when the stream ends

1. Make an action **Going live** with the trigger **Twitch > Stream online** (or YouTube, Kick…).
2. Add **Discord > Send message (bot)**:
    - **Channel**: pick `#announcements` from the list.
    - **Text**: `@everyone I'm live! Come say hi` (to ping a role instead, see [Pings](#pings-everyone-and-roles)).
    - **Embed title**: `I'm live!`, **Embed link**: your channel link, **Embed colour**: `twitch`,
      **Embed image URL**: a picture of you or your game.
    - **Remember it as**: `live post`.
3. Make an action **Stream ended** with the trigger **Twitch > Stream offline**.
4. Add **Discord > Edit message (bot)**: **Message** `live post`, **New text** `Stream ended. Thanks for watching!`,
   **Embed colour** `#808080`.

Pinging `@everyone` only works when the bot is allowed to **Mention @everyone, @here and All Roles** in that channel
(see [Pings](#pings-everyone-and-roles)).

### A "Live notifications" role with /notify

1. Make a role **Live notifications** in Discord (Server Settings > Roles) and drag the bot's role above it.
2. In Cuebot add a slash command `notify` with the description `Get pinged when I go live`, and click **Register**.
3. Make an action with the trigger **Slash command used**, command `notify`, and add:
    - **Discord > Give a role**: **Member** `%userId%`, **Role** `Live notifications`.
    - **Discord > Reply to slash command**: `You will now be pinged when I go live, %user%!`
4. In your going-live post write `<@&ROLE_ID>` to ping that role. (Get the role ID in Discord: turn on **User Settings >
   Advanced > Developer Mode**, then right-click the role in Server Settings > Roles and choose **Copy Role ID**.)
   For the ping to work, open the role in Server Settings > Roles and turn on **Allow anyone to @mention this role**.

Want an "unsubscribe" command too? Make `/unnotify` the same way with **Take away a role**.

### /socials

1. Add a slash command `socials` (description `My socials`) and click **Register**.
2. Make an action with the trigger **Slash command used**, command `socials`, and the step **Reply to slash command**
   with the text `Twitch: twitch.tv/yourname · YouTube: youtube.com/@yourname · TikTok: tiktok.com/@yourname`.

## Something wrong?

| What you see | What to do |
| --- | --- |
| "Discord did not accept the bot token" | The token is wrong or was reset. In the portal open **Bot**, click **Reset Token**, **Copy**, and paste it into Cuebot again. |
| "Discord refused the bot's switches" | A box is ticked in Cuebot but the switch is off in the portal. Turn it on under **Bot > Privileged Gateway Intents** and click **Save Changes**, or untick it in Cuebot. Then click **Connect**. |
| "The bot is missing a permission: it needs …" | Give the bot's role that permission in **Server Settings > Roles**, or in the channel's settings under **Permissions**. Or invite the bot again with Cuebot's button. |
| Giving a role fails with "Manage Roles" | Drag the bot's role **above** the role it gives (Server Settings > Roles). Discord does not let bots give roles higher than their own. |
| "The bot cannot see that channel" | Open the channel's settings, **Permissions**, add the bot's role and allow **View Channel** and **Send Messages**. |
| Slash commands do not show up | Click **Register** again while the bot is in your server. If Discord says "Use Application Commands", invite the bot again with Cuebot's button (it adds the slash command permission). |
| "Message posted" runs but `%message%` is empty | Turn on **Message Content Intent** in the portal and tick it in Cuebot, then click **Connect**. |
| "Member joined" never runs | Turn on **Server Members Intent** in the portal and tick it in Cuebot, then click **Connect**. |
| The bot shows "thinking…" and then fails | Discord allows 15 minutes to answer a slash command. Keep slow steps (long waits) out of slash command actions. |
| `@everyone` or a role ping shows as text | Give the bot **Mention Everyone**, or turn on **Allow anyone to @mention this role** (see [Pings](#pings-everyone-and-roles)). |
| "Discord says this bot is in too many servers for one connection (sharding)..." | Cuebot supports bots in up to 2,500 servers. Use a bot made just for your own server. |

