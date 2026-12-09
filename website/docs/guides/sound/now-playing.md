# Now playing

Cuebot can see which song you are playing and show it on stream, like "Now playing: Night Owl - Lo-fi Rain". It can
also answer a `!song` command, and run an action every time the song changes.

!!! tip "Where to find it"
    **Audio** (left rail) › **Music**, cards **Now playing**, **Show it in OBS** and **Spotify song requests**. Or press
    ++ctrl+k++ and type "now playing".

![Audio > Music: the Now playing, Show it in OBS and Spotify song requests cards](../../assets/shots/sound/audio-music.png)

There are two ways Cuebot finds your music:

| Way | Works with | Needs |
| --- | --- | --- |
| **Players on this computer** | Spotify, VLC, foobar2000, Firefox, Chrome, YouTube Music and most other players, on **Windows** and **Linux** | Nothing. No account, no password. |
| **Your Spotify account** | Spotify on any device: a PC, a Mac, a phone or a speaker | A free "Spotify app" you make once (about two minutes, see [Spotify](spotify.md)). Since 2026 your Spotify account needs **Spotify Premium** for this. |

!!! note "Mac"
    On a Mac, Cuebot cannot see the players on your computer yet ("Cuebot cannot see music players on macOS yet").
    [Sign in to your Spotify account](spotify.md) to show the songs you play in Spotify.

!!! warning "Experimental"
    **Now playing on Windows** is built and tested by Cuebot's own tests, but not yet on a real Windows computer. Now
    playing on **Linux** was tried with real players (mpv and VLC). See [What's experimental](../help/experimental.md).

Want viewers to pick the songs? See [Song requests](song-requests.md) (Spotify) or
[Media requests](media-requests.md) (YouTube videos).

## Show the song you are playing

1. Open **Audio > Music**, and open the **Now playing** card.
2. Tick **Watch what plays**.
3. Start a song in your music player. Its name, artist and player show up at the top of the card within a second or
   two.
4. Leave **Show songs from** on **Automatic (whatever plays)**. If you have several players open (say Spotify and a
   YouTube tab) and Cuebot shows the wrong one, pick **One player on this computer** and type part of its name into
   **Player**, like `spotify`. The names Cuebot sees are listed under **Open players**.

The **Previous**, **Play / pause** and **Next** buttons press the media keys of the player that plays now. Handy to
test. **Check now** looks again straight away.

### Every setting (Now playing card)

| Setting | What it does | Default |
| --- | --- | --- |
| **Watch what plays** | Cuebot keeps watching, so the **Song changed** trigger and the OBS text file work. Without it, Cuebot only looks when an action asks. | unticked |
| **Show songs from** | **Automatic (whatever plays)**: the player that plays now, including your Spotify account if you are signed in. **One player on this computer**: only the player named in **Player**. **Spotify (signed-in account)**: only your Spotify account. | Automatic (whatever plays) |
| **Player** | Only for **One player on this computer**: part of the player's name, like `spotify` or `vlc`. | empty |

### Put it on stream (OBS)

1. On the Music page, open the **Show it in OBS** card and tick **Write the song to a text file**.
2. Click **Copy file path**.
3. In OBS, click **+** under **Sources**, choose **Text** (on Linux: **Text (FreeType 2)**) and click **OK**.
4. Tick **Read from file**, click **Browse** and paste the path you copied. Click **OK**.

That is it: the text in OBS changes with every song.

| Setting (Show it in OBS card) | What it does | Default |
| --- | --- | --- |
| **Write the song to a text file** | Keeps the file up to date. | unticked |
| **File** | Where the file is. Leave it empty for `now-playing.txt` in Cuebot's data folder. | empty |
| **Text** | What the file says while a song plays. You can use `%title%`, `%artist%`, `%album%`, `%player%` and `%duration%` (like `3:45`), for example `Now playing: %title% by %artist%`. When a part is missing, leftover dashes at the ends are trimmed. | `%artist% - %title%` |
| **When nothing plays** | What the file says while the music is paused or stopped. Empty makes the OBS text disappear. | empty |

## A !song command

Viewers type `!song` and Cuebot answers with the song.

1. Go to **Automation > Commands**, click **+**, name it `song` and type `!song` under **Commands**.
2. Go to **Automation > Actions** and make an action called `Song`.
3. On **Triggers**, click **+ Trigger**, pick **Commands › Command triggered** and choose `song`.
4. On **Sub-actions**, click **+ Sub-action** and pick **Now playing › Get now playing**.
5. Add **Chat (all platforms) › Send chat message (any platform)** with this message:

    ```text
    Now playing: %nowPlaying.title% by %nowPlaying.artist%
    ```

    Tick **Reply on the platform the trigger came from**.

You do not even need **Watch what plays** for this: **Get now playing** looks when it runs.

## Say every new song in chat

1. On the Music page, open the **Now playing** card and tick **Watch what plays**.
2. Make an action with the trigger **Now playing › Song changed**. Its **Player** box can limit it to one player
   (part of its name, like `spotify`); leave it empty for any.
3. Add **Send chat message (any platform)** with `🎵 %title% by %artist%`.

The trigger runs once per song, not when you pause and play again. It gives you:

| Variable | What it is |
| --- | --- |
| `%title%`, `%artist%`, `%album%` | The song. |
| `%player%` | The player's name. |
| `%duration%` | How long the song is, in seconds. |
| `%durationText%` | The same, like `3:45`. |
| `%artUrl%` | The cover picture, when the player has one. |
| `%link%`, `%uri%` | The Spotify link and Spotify id (Spotify songs only). |
| `%source%` | `spotify` (your Spotify account) or `system` (a player on this computer). |
| `%playing%` | `True` while it plays. |

Every variable is also there as `%nowPlaying.<name>%` (like `%nowPlaying.title%`), so one message works everywhere.

The **Now playing › Media control** step presses **Button** (PlayPause, Play, Pause, Next or Previous) on any player,
including players on this computer. Its **Player** box picks one player by part of its name; empty means the one
playing now. See [Now playing sub-actions](../../reference/sub-actions/now-playing.md) and
[Now playing triggers](../../reference/triggers/now-playing.md).

## Something wrong?

| What you see | What to do |
| --- | --- |
| **Nothing is playing**, but music plays | Tick **Watch what plays** and click **Check now**. Cuebot sees players that show up in the Windows volume pop-up (Windows) or in your desktop's media controls (Linux). Some players do not share what they play: on Linux, mpv needs the `mpv-mpris` plug-in; older VLC versions on Windows do not share it at all. Browser tabs show up while they play. |
| **The wrong player shows** | Pick **One player on this computer** and type part of its name. |
| "Cuebot cannot read music players on this version of Windows (it needs Windows 10 1809 or newer)." | 1809 is the October 2018 update. Update Windows, or [sign in to Spotify](spotify.md) instead. |
| "Cuebot cannot see music players on macOS yet." | [Sign in to Spotify](spotify.md) to show your Spotify songs. |

## How it works (for the curious)

- On **Linux**, Cuebot reads players through MPRIS, the shared "media player" language of the Linux desktop (the same
  thing your desktop's media controls use).
- On **Windows**, Cuebot reads the same list as the volume pop-up (the Windows media controls). It starts a small
  helper for this, `powershell.exe`, which closes when Cuebot closes.
- **Spotify** is asked every 5 seconds what plays, while you are signed in. Your Spotify sign-in is stored encrypted on
  your computer, like your other sign-ins.
