# Game categories

Cuebot sees which Steam game you are playing. When you start one, it can set your stream category to that game on
Twitch and Kick (and "Gaming" on YouTube). For example: start Helldivers 2, and Cuebot offers to switch Twitch to
Helldivers 2. It **asks first**: nothing changes until you, or a mod you trust, says yes.

!!! tip "Where to find it"
    **Platforms** (left rail) › **Game categories**. The page has the cards **Game detection**, **Switch the stream
    category** and **Try it**. Or press ++ctrl+k++ and type "game".

![Platforms > Game categories: Game detection with the Never a game list, and Switch the stream category](../../assets/shots/platforms/platforms-game-categories.png)

## Game detection

**Watch Steam for games** is on at first. The page then says what you are playing, like *Playing now: Helldivers 2*.

Cuebot reads what Steam itself records about running apps, so it works for Steam games on Windows, macOS and Linux
(including games that run through Proton). Steam does not document this for apps, and it was not tried on a Mac with
the real Steam yet.

Steam is checked every 5 seconds. A game that is gone for less than about 10 seconds (a quick restart) does not count
as closed. If you start a second game, the new one is the game you play.

**Never a game.** Streaming tools come from Steam too, and Steam reports them as running just like a game. The list
under **Never a game** keeps them out. It starts with: VTube Studio, VBridger, Wallpaper Engine, SteamVR, OBS Studio,
Voicemod, Soundpad, Lossless Scaling, Live2D Cubism, VSeeFace, Warudo, VNyan, Animaze, Streamer.bot, Spout2, and
Steam's own helpers (Proton, Steam Linux Runtime, Steamworks redistributables). Add your own, one per line:

- a name, as Steam shows it: `VTube Studio`
- a name with `*` as a wildcard: `Live2D Cubism*`
- a Steam app id (the number in the game's store address): `1325860`

The triggers **Game started (Steam)** and **Game stopped (Steam)** run your actions too, for example to change the
OBS scene when a game starts. See [Games triggers](../../reference/triggers/games.md).

## Switching the stream category

**Ask to switch the category when a game starts** is on at first, for **Twitch** and **Kick**. So a new Cuebot asks
about the category without you doing anything. Untick it to stop the questions.

| Platform | What changes | At first |
| --- | --- | --- |
| **Twitch** | The game (category) of your channel. | ticked |
| **Kick** | The category of your channel. | ticked |
| **YouTube (Gaming)** | YouTube only has broad categories, so a game sets **Gaming** on your live broadcast (or the next upcoming one). Each change costs 50 of YouTube's daily units. | unticked |
| Rumble | Rumble has no way for apps to change the category, so it is not listed. | |

A platform only changes when it is signed in (and, for YouTube, when there is a live or upcoming broadcast).

Cuebot only asks when a platform **has** a category for the game, and not when the category is already right. A tool
that slipped past the **Never a game** list (say, an art program) has no Twitch or Kick category, so nobody is
bothered. YouTube's **Gaming** fits any game, so Cuebot only offers it for a game Twitch or Kick knows (or when YouTube
is the only platform ticked), and it doesn't offer it again once Cuebot set it on that broadcast. A change made in
YouTube Studio is not seen.

### Who answers, and where

The question, like *Switch the stream category to Helldivers 2? Twitch: Helldivers 2 · Kick: HELLDIVERS 2*, shows
up in every one of these places at once:

- **In Cuebot:** a strip across the top of the window with **Switch**, **Always for this game** and **Ignore**, and a
  notification.

    ![The request strip at the top of Cuebot: Switch, Always for this game and Ignore](../../assets/shots/platforms/banner-request-dashboard.png)

- **In the [mod portal](../mods/mod-portal.md):** a **Needs a yes** card at the top of the Home page, for mods whose
  role may control the stream (**Lead Mod** and **Tech Lead** at first). Its buttons are **Switch** and **Ignore**;
  **Always for this game** is only in Cuebot.

    ![The mod portal's Home page with the Needs a yes card](../../assets/screens/portal-home.png)

- **In the [phone app](../mods/phone-app.md):** on your own paired phone or tablet, under **Waiting for your OK** on
  the [Mods](../mods/phone-app-screens.md#mods) screen, with a notification (Android, iPhone and iPad). A mod using
  the app gets a notification too and answers on the portal's Home page.

The **first answer wins**, and the question goes away everywhere. Cuebot's log notes who answered. If nobody answers
in time, the question expires and nothing changes. If you close the game first, the question is taken back.

- **Switch**: sets the category now.
- **Always for this game**: sets it now, and from now on switches for this game without asking. The game goes on the
  **Always switch, without asking** list, where you can take it off again.
- **Ignore**: changes nothing.

### Every setting

All on the **Switch the stream category** card:

| Setting | What it does | Default |
| --- | --- | --- |
| **Ask to switch the category when a game starts** | Turns the questions on or off. | on |
| **Twitch**, **Kick**, **YouTube (Gaming)** | The platforms to switch. | Twitch and Kick on, YouTube off |
| **Only while live** | Only asks while you are live. Off: it also asks before you go live, so the category is right from the first minute. | off |
| **A request waits for an answer for (minutes)** | After this, an unanswered question expires. | 10 (1–120) |
| **When the game closes, ask to switch back to (empty: do not ask)** | For example `Just Chatting`. YouTube only switches back when this is one of its own categories, like `Entertainment`. | empty |
| **Always switch, without asking** | One game per line. **Always for this game** adds to it. | empty |
| **Never ask for** | One game per line. These keep your category, but still run the **Game started (Steam)** trigger. | empty |
| **When the platform's name differs (one per line: Game = Category)** | Like `Counter-Strike 2 = Counter-Strike`. Cuebot already ignores capitals, spaces and symbols (*HELLDIVERS™ 2* is *Helldivers 2*). | empty |

### Try it

Open the **Try it** card, type a game's name and click **Ask now**. Cuebot acts as if that game just started: the
question shows up everywhere it would on stream. Answer **Ignore** if you don't want the category changed.

The **Request answered** trigger runs when anyone answers, so an action can thank the mod or post the new category in
chat.

## Something wrong?

- **It asks about a tool, not a game.** Add the tool to **Never a game** (by name or Steam app id).
- **It asks every time for a game you don't want switched.** Add it to **Never ask for**.
- **YouTube doesn't change.** It needs a live or upcoming broadcast, and YouTube's daily units left.
- **Nothing is detected.** Check that **Watch Steam for games** is on and that the game was started through Steam.
- **No notification on the phone.** Allow notifications for Cuebot Companion in the phone's settings. See
  [The phone app](../mods/phone-app.md).
