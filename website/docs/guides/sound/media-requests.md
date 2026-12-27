# Media Requests

**Media Requests** lets viewers ask for YouTube videos in chat, like `!sr https://youtu.be/dQw4w9WgXcQ`. The videos
play on your stream, one after another, in an overlay. Want Spotify songs instead? See
[Song requests](song-requests.md).

!!! tip "Where to find it"
    **Audio** (left rail) › **Media Requests**, cards **Now playing**, **Queue** and **Settings**. Or press ++ctrl+k++
    and type "media requests".

![Audio > Media Requests: the Now playing, Queue and Settings cards](../../assets/shots/sound/audio-media-requests.png)

## Set it up

1. Go to **On stream > Overlays & Widgets**, open your overlay (or make one) and add the **Media request player**
   widget. See [Media request player](../overlays/widgets/media-player.md). The overlay must be in OBS as a browser
   source. Make the browser source at least 200 × 200 pixels: YouTube's player does not play smaller than that.
2. Go to **Audio > Media Requests**. Open the **Settings** card and tick **Taking requests**. It starts switched off, so
   chat can't fill a queue before your player is set up.
3. Viewers type `!sr` and a YouTube link. The video goes into the **Queue**.

Links that work: `youtube.com/watch?v=…`, `youtu.be/…`, `youtube.com/shorts/…`, `youtube.com/embed/…` and
`youtube.com/live/…`, or just the 11-letter video id at the end of a link. Searching by name doesn't work here:
anything that isn't a YouTube link gets the answer "that is not a YouTube link".

Some videos can't be played outside YouTube, because their owner does not allow it (or they are private or removed).
Cuebot checks each video before it is added, and if a video still fails to play, Cuebot skips it, gives the points
back and moves on.

!!! warning "Spotify song requests can also use `!sr`"
    If you also made a `!sr` command for [Spotify song requests](song-requests.md), one `!sr` does both. Change one of
    the two words, for example the **Request** word here to `!video`.

## The commands

You can change these words on the **Settings** card:

| Viewers type | What happens | Default word |
| --- | --- | --- |
| The **Request** word and a YouTube link | Adds a video to the queue. | `!sr` |
| The **Take back** word | Takes back their latest waiting request (points back). | `!wrongsong` |
| The **Skip (moderators)** word | Skips the video that plays. Only you and your moderators. | `!skip` |

## Every setting (Settings card)

| Setting | What it does | Default |
| --- | --- | --- |
| **Taking requests** | Ticked: viewers can request videos. Unticked: new requests are turned down. | unticked |
| **Subscribers only** | Only your subscribers can request videos. | unticked |
| **Answer in chat** | Cuebot says in chat where a request is in the queue, or why it was turned down. | ticked |
| **Request** / **Take back** / **Skip (moderators)** | The chat words above. | `!sr` / `!wrongsong` / `!skip` |
| **Cost (points)** | What a request costs in [points](../chat/points.md). `0` means free. | 0 |
| **Requests per viewer** | How many videos one viewer may have waiting or playing at once. | 2 |
| **Longest play (minutes, 0: whole video)** | Longer videos are cut off after this many minutes. | 10 |

The queue holds at most 50 videos.

**Points back.** A viewer gets their points back when their waiting request is removed (**Remove**), taken back,
cleared (**Clear**), or when the video can't be played. **Skipping the video that plays does not give points back.**

## Running the queue

| Card | What you can do |
| --- | --- |
| **Now playing** | **Pause** (press again to carry on), **Skip**, and **Volume** (0 to 100, default 50). |
| **Queue** | Move a video up (**↑**) or down (**↓**), **Remove** one, **Clear** all waiting ones, or paste a YouTube link yourself into the box and click **+ Add** (free for you). **Played** lists what already played. |

## Triggers and steps

- Triggers: **Media requested**, **Media request started playing** and **Media request skipped**. See
  [Media requests triggers](../../reference/triggers/media-requests.md).
- **Add media request** adds a video from an action (**YouTube link or video id**, **Requested by**, **Platform**, and
  **Free (no points, no per-viewer limit)**, ticked by default). **Control media requests** can **Do** Skip, Pause,
  Resume, Clear, Open, Close or Volume. See [Media requests sub-actions](../../reference/sub-actions/media-requests.md).

## Something wrong?

These are the answers viewers can get in chat (with **Answer in chat** ticked):

| Answer | Why |
| --- | --- |
| "that is not a YouTube link" | They typed a name or another link. Only YouTube links work. |
| "requests are closed right now" | **Taking requests** is unticked. |
| "requests are for subscribers" | **Subscribers only** is ticked. |
| "you already have N in the queue" | They reached **Requests per viewer**. |
| "the queue is full" | 50 videos are waiting. |
| "that one is already in the queue" | The same video is waiting or playing. |
| "that video cannot be played here (private, removed or not embeddable)" | The video is private, removed, or its owner does not allow it outside YouTube. |
| "YouTube could not be reached, try again" | Cuebot could not check the video. Try again in a moment. |
| "it costs …" | They don't have enough points. |

Nothing plays on stream? Check that the overlay with the **Media request player** is in OBS as a browser source, is
at least 200 × 200 pixels, and is visible.
