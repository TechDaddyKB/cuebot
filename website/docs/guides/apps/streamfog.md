# StreamFog

StreamFog is an app that puts AR effects on your camera: lenses, outfits and video backgrounds that your viewers can set
off from chat. Cuebot **cannot** control StreamFog. This page explains why, and what you can do instead.

!!! tip "Where to find it"
    **Connect** (left rail) › **OBS & Stream Apps** › sub-page **StreamFog** (the last one in the list), card **Not supported**.
    ++ctrl+k++ finds pages and cards, not this sub-page: type "stream apps" there, then click **StreamFog**.

![The StreamFog sub-page: a Not supported card explaining that StreamFog publishes no API](../../assets/shots/apps/apps-stream-apps-streamfog.png)

There is nothing to set up on this sub-page: it only has the **Not supported** card, and no settings, triggers or
sub-actions.

## Why Cuebot cannot control it

To let other apps control it, an app needs a public **API**: a documented way in, like a list of commands other apps may
send. StreamFog has none: its [developer page](https://streamfog.com/developer-api) lists no commands, only a contact
address. Its lenses, outfits and backgrounds can only be reached through StreamFog's private Streamer.bot connection,
which uses a personal "Remote Key" made inside the StreamFog app, and how that connection works is not documented.
Cuebot only uses the public ways in that app makers publish, so it cannot drive StreamFog.

## What you can do instead

- **Let StreamFog handle chat itself.** StreamFog's chat-triggered effects run inside StreamFog, without Cuebot.
- **Show, hide or switch StreamFog in OBS from Cuebot.** StreamFog appears in OBS as a browser source or a virtual
  camera. Cuebot's [OBS](obs.md) steps can show or hide that source, or switch to a scene that has it. For example:
  show the StreamFog source for 30 seconds when someone redeems a channel point reward, with **Set source visibility**,
  **Core › Delay** and **Set source visibility** again.

If StreamFog publishes an API one day, lenses, outfits and backgrounds can be added to Cuebot.
