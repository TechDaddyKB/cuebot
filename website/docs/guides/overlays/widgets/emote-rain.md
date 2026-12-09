# Emote rain

**Emote rain** makes the emotes your chat uses fly across the screen. Someone types three emotes, three emotes fall from
the top. A follow, sub or raid sets off a whole shower, and a `!rain` command sends a big burst.

!!! tip "Where to find it"
    **Overlays** (left rail) › **Overlays & Widgets** › your overlay's row › **Add Cuebot widget** › **Emote rain**. In
    the [designer](../overlay-designer.md): **+ Add** › **Emote rain**. To change it, click **Edit…** on its row.

![The emote rain in the widget editor](../../../assets/screens/widget-emoterain.png)

## Where the emotes come from

- **Chat:** the emote pictures in chat messages. Cuebot finds them in:
    - the platform's own emotes on **Twitch** and **Kick**;
    - **YouTube member emotes** you added by hand (YouTube sends them as text, with no picture);
    - **7TV**, **BetterTTV** and **FrankerFaceZ** emotes, when those are switched on (they are at first). 7TV works on
      Twitch, YouTube and Kick, BetterTTV on Twitch and YouTube, FrankerFaceZ on Twitch only.

    Switch them on or off, and add YouTube member emotes, on **Chat** (left rail) › **Chat** › **Options** › **Emotes**
    (the **7TV**, **BTTV** and **FFZ** boxes) and **YouTube member emotes**. Rumble sends no emote pictures. Plain emoji
    typed as text are not pictures, so they do not fly.
- **Alerts:** follows, subs, tips, cheers, Kicks, raids, Super Chats, charity donations, merch and Rumble rants set off
  a burst of up to 12 of the emotes chat used most recently.
- **The command:** a chat command sends a big burst of the emotes in that message.

## Set it up

1. On your overlay's row, click **Add Cuebot widget** › **Emote rain**. It covers the whole canvas, so emotes can fly
   anywhere. Make it smaller to keep them in one part of the screen, like away from your face cam.
2. Click **Edit…** on the widget's row. The widget editor opens in your browser.
3. Open the **Emotes** group and pick an **Animation**.
4. Open the **Command** group and check the command and **Who can use it**.
5. Click **Save**.

![Every settings group of the emote rain](../../../assets/screens/widget-emoterain-settings.png)

## Every setting

### Emotes

| Setting | What it does | Default |
| --- | --- | --- |
| **Animation** | **Rain from the top**, **Fountain from the bottom** (shot up, then they fall), **Float up** (slowly rise) or **Bounce around** (bounce off the edges). | Rain from the top |
| **Emotes in chat** | Every chat message with emotes sends them across. Untick it to show emotes only for alerts and the command. | on |
| **Emotes per chat message at most** | So one message full of emotes does not flood the screen. 1 to 20. | 3 |
| **Emote size** | In pixels, 16 to 256. | 64 |
| **Seconds on screen** | How long each emote stays before it fades, 1 to 20 seconds. | 5 |
| **Emotes on screen at most** | 10 to 600. When there are this many, the oldest goes first. Lower it if OBS gets slow. | 150 |

### Command

| Setting | What it does | Default |
| --- | --- | --- |
| **Chat command for a big burst (empty: off)** | The word that starts a burst. `!rain Kappa PogChamp` sends a burst of those emotes. Without emotes in the message, it uses the emotes chat used recently. It must be the first word of the message. | `!rain` |
| **Who can use it** | **Everyone**, **Subscribers, VIPs and mods**, or **Moderators and the broadcaster**. This works on every platform: Cuebot tells the widget who is a sub, VIP or mod whatever platform the message came from. | Moderators and the broadcaster |
| **Emotes in a command burst** | How many emotes one burst sends, 1 to 300. | 40 |
| **Command cooldown (seconds)** | The wait before the command works again, 0 to 3600. A command used too soon is ignored. | 30 |

The command is part of the widget, not a Cuebot command: it only works while the overlay is open in OBS, and it does not
show on **Automation > Commands**. The emotes in a command message go into the burst; they do not also fly as normal
chat emotes.

### Alerts

| Setting | What it does | Default |
| --- | --- | --- |
| **Bursts for follows, subs, tips, cheers and raids** | Tick it to send a burst for each alert. | on |
| **Emotes for a follow** | 0 to 300. | 10 |
| **Emotes for a sub (per sub in gifts)** | 0 to 300. A gift of 5 subs sends 5 × 20. | 20 |
| **Emotes for a raid** | 0 to 300, whatever the raid size. | 60 |
| **Emotes per 1.00 tipped or Super Chat** | 0 to 100. A $5 tip sends 5 × 4 = 20 emotes. Charity donations, merch and Rumble rants count the same way. | 4 |
| **Emotes per 100 bits or Kicks** | 0 to 100. 500 bits send 5 × 5 = 25 emotes. | 5 |
| **Images for alerts before any emote was seen (URLs or emoji, comma separated)** | What an alert burst uses when chat has not used any emote yet since the overlay loaded. Emoji or picture addresses (links that start with `https://`). | `🎉, ⭐, 💜` |

0 means that kind of alert sends no burst.

### Test

| Button | What it does |
| --- | --- |
| **Test a burst** | Sends 30 emotes in the preview. |

## What it reacts to

| Event | What happens |
| --- | --- |
| A chat message | Its emotes fly across (up to **Emotes per chat message at most**). Every emote seen is remembered for alert bursts (the last 40 different ones). |
| A chat message that starts with the command | A burst of **Emotes in a command burst**, if the person is allowed and the cooldown is over. |
| Follow | A burst of **Emotes for a follow**. |
| Sub, resub, gifted sub | A burst of **Emotes for a sub**. |
| Gift bomb (many gifts at once) | **Emotes for a sub** × the number of gifts, once. The single gifts that belong to the bomb add nothing more. |
| Raid | A burst of **Emotes for a raid**. |
| Tip, Super Chat, charity donation, merch, Rumble rant | **Emotes per 1.00 tipped** × the amount. |
| Cheer (bits), Kicks | **Emotes per 100 bits or Kicks** × the amount ÷ 100. |
| YouTube Jewels, channel points | Nothing. |

## Limits

- **One burst sends at most 300 emotes**, spread over about a second.
- **Older emote rains count gift bombs twice.** An emote rain added before Cuebot learned to count a gift bomb once
  keeps its old code: 5 gifted subs send 200 emotes instead of 100. Add the widget again to get the fix (copy your
  settings over first).
- **Only while the overlay is open.** Emotes, bursts and the command only work while the overlay is loaded in OBS or a
  browser.
- If overlay alerts are paused, alert bursts wait and come when you resume. Chat emotes never wait.

## Try it

- Click **Test a burst**.
- Pick **Twitch** next to **Emulate** and click **Follow**, **Sub** or **Raid**: each one sets off an alert burst
  (with your fallback images, since the preview has not seen any emotes yet).
- Click **Chat** next to **Emulate** to send a pretend chat message.

## Ideas

- **Only on the command:** untick **Emotes in chat** and **Bursts for follows, subs, tips, cheers and raids**. Now
  emotes fly only when a mod types `!rain`.
- **A hype moment for everyone:** set **Who can use it** to **Everyone** and **Command cooldown** to `60`.
- **Your own pictures for alerts:** put picture addresses (links that start with `https://`) in
  **Images for alerts before any emote was seen**.
- **Calm bubbles:** **Animation** Float up, **Emote size** `48`, **Seconds on screen** `8`.

## Something wrong?

- **Nothing flies in chat.** Check **Emotes in chat** is ticked, and that the message has real emotes (pictures), not
  emoji typed as text. 7TV, BetterTTV and FrankerFaceZ emotes need their box ticked on **Chat** › **Options** ›
  **Emotes**; click **Refresh emotes** there after you added new ones.
- **YouTube emotes do not fly.** YouTube sends no emote pictures. Add your member emotes under **YouTube member
  emotes** in the same place.
- **The command does nothing.** The person may not be allowed (**Who can use it**), the cooldown may still run, or the
  command is not the first word of the message.
- **Alerts send emoji instead of emotes.** Chat has not used an emote since the overlay loaded. The burst uses your
  fallback images until it has.
- **A gift bomb sent twice the emotes.** Your emote rain was added before the fix (see [Limits](#limits)). Add it
  again.
- **OBS gets slow.** Lower **Emotes on screen at most** and the burst sizes.
