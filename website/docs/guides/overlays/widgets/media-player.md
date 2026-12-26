# Media request player

The **Media request player** plays the YouTube videos your viewers ask for in chat, one after another, right on your
stream. A bar under the video says what plays, who asked for it, and what is next. For example, a viewer types
`!sr` and a YouTube link, and the video plays on your overlay when its turn comes.

!!! tip "Where to find it"
    **On stream** (left rail) › **Overlays & Widgets** › your overlay's row › **Add Cuebot widget** › **Media request
    player**. In the [designer](../overlay-designer.md): **+ Add** › **Media request player**. To change it, click
    **Edit…** on its row. The queue itself is on **Audio** › **Media Requests**.

![The media request player in the widget editor](../../../assets/screens/widget-media.png)

## Where the videos come from

From Cuebot's media request queue on **Audio > Media Requests**. Viewers on every platform type the request command
(`!sr` at first) and a YouTube link; the video joins the queue. You pause, skip, set the volume and turn requests on
and off there. See [Media requests](../../sound/media-requests.md).

This widget is the player: without it, nothing plays. It follows the queue (play, pause, skip, volume), and tells Cuebot
when a video ends, so the next one starts. A video that cannot play (removed, or not allowed in other sites) is
skipped, and the viewer gets their points back. Videos longer than **Longest play (minutes, 0: whole video)** on the
Media Requests page stop at that limit.

## Set it up

1. On your overlay's row, click **Add Cuebot widget** › **Media request player**. It goes in the bottom right,
   640 × 420 pixels on a 1920 × 1080 canvas. YouTube videos are 16:9, so keep that shape (like 640 × 360 plus room for
   the bar).
2. Make sure that overlay is in OBS as a browser source (see [Overlays](../overlays.md)).
3. In OBS, open the browser source's properties and tick **Control audio via OBS**, so the sound goes to your stream.
4. In Cuebot, go to **Audio** › **Media Requests**, open the **Settings** card and tick **Taking requests**.

![The Settings card on Audio > Media Requests, with Taking requests, Subscribers only and the request commands](../../../assets/shots/overlays/card-media-requests-settings.png)

The same card has **Subscribers only**, the chat commands (**Request** `!sr`, **Take back** `!wrongsong`, **Skip
(moderators)** `!skip`), **Cost (points)**, **Requests per viewer** and **Longest play (minutes, 0: whole video)**. The
player shows whatever request command you set there.

!!! tip "Hear it in OBS"
    The sound plays inside the OBS browser source. To hear it and send it to your stream, tick **Control audio via
    OBS** in the browser source's properties, then set its volume in the OBS audio mixer.

## Every setting

Click **Edit…** on the widget's row.

![Every settings group of the media request player](../../../assets/screens/widget-media-settings.png)

### Player

| Setting | What it does | Default |
| --- | --- | --- |
| **Show the video (off: sound only, with the now playing card)** | Shows the video. Untick it for music requests: only the bar shows, and the sound still plays. | on |
| **Show what plays and who asked for it** | "Now playing", the video's title and "asked by Ann". It says "Paused" while paused. | on |
| **Show what is next** | "Next: (title)  (+3 more)". | on |
| **Show how to request when nothing plays** | "Type !sr and a YouTube link" while the queue is empty and requests are open. | on |
| **When nothing plays** | The text in the bar while the queue is empty. | `No requests right now` |

If you untick both **Show what plays and who asked for it** and **Show what is next**, the whole bar is hidden.

### Look

| Setting | What it does | Default |
| --- | --- | --- |
| **Font** | A [Google Font](https://fonts.google.com) name. | Inter |
| **Text size** | 10 to 48 pixels. | 18 |
| **Text colour** | Colour of the text. | white (`#ffffff`) |
| **Accent colour** | Colour of "Now playing" and the line on the left of the bar. | red (`#ff0033`) |
| **Bar background** | The box behind the text. | dark, see-through (`rgba(16, 18, 24, 0.85)`) |
| **Corner rounding** | How round the video and bar corners are, 0 to 40 pixels. | 14 |

## What it reacts to

The player follows Cuebot's media queue: a new request, **Pause**, **Skip**, **Volume**, **Taking requests** on or off,
and the **Control media requests** sub-action. It does not react to alerts or chat, so the **Emulate** buttons do
nothing here.

## Limits

- Only YouTube videos. A video whose owner does not allow it to play on other sites cannot play; it is skipped and
  refunded.
- Only the player in an overlay moves the queue on. The editor preview never does.
- The sound plays in the browser source, not in Cuebot. OBS must send it to your stream (**Control audio via OBS**).

## Try it

The preview shows your real queue. In the preview the player is always muted, and it never moves the queue on, so you
can try settings while a video plays on stream. With an empty queue, the preview plays a sample YouTube video.

To check it for real, paste a YouTube link in the **Queue** card on **Audio > Media Requests**, click **+ Add**, and
watch the overlay in OBS.

![The Queue card on Audio > Media Requests, with the link box and the + Add button](../../../assets/shots/overlays/card-media-requests-queue.png)

## Control it from actions

| Sub-action | What it does |
| --- | --- |
| **Add media request** | Adds a video to the queue, for example from a channel point reward. |
| **Control media requests** | **Skip**, **Pause**, **Resume**, **Clear the queue (refunds)**, **Open requests**, **Close requests** or **Set volume** (0 to 100). |

Details are in the [media requests sub-actions](../../../reference/sub-actions/media-requests.md) and the
[media requests triggers](../../../reference/triggers/media-requests.md).

## Ideas

- **Music only:** untick **Show the video**. Put the widget along the bottom of the screen, short and wide.
- **A "pause for the boss fight" button:** a Stream Deck button with **Control media requests** set to **Pause**, and
  another set to **Resume**.
- **Requests only during the "Just chatting" part:** **Control media requests** with **Open requests** when you switch
  to that scene, and **Close requests** when you leave it.

## Something wrong?

- **No sound in OBS.** Tick **Control audio via OBS** on the browser source, and check its slider in the audio mixer.
  Check the **Volume** in the **Now playing** card on **Audio > Media Requests**.
- **The queue does not move on.** The player must be open: the overlay must be in OBS (or open in a browser). Only the
  player in an overlay moves the queue, not the editor preview.
- **The sound plays twice.** The player is open twice, for example in OBS and in a browser tab, or on two overlays.
  Keep one.
- **A video was skipped right away.** YouTube does not allow that video to play in other sites, or it was removed.
  Cuebot skipped it and refunded the viewer.
- **Nobody can request.** **Taking requests** is off (it starts off), or **Subscribers only** is ticked.
