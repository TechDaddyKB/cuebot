# OBS Studio

Connect Cuebot to OBS Studio and your actions can switch scenes, show and hide sources, and start or stop the stream.
OBS events, like "scene changed", can start your actions too. For example: when a raid comes in, Cuebot switches OBS
to your "Raid" scene and back again after 20 seconds.

!!! tip "Where to find it"
    **Connect** (left rail) › **OBS & Stream Apps** › sub-page **OBS & Streamlabs Desktop** › card **Connection**. Or press
    ++ctrl+k++ and type "OBS & Streamlabs".

![OBS & Streamlabs Desktop before connecting, with Connection and Scenes and sources open](../../assets/shots/apps/connect-obs-stream-apps-obs-streamlabs-desktop.png)

The sub-page names are in the list on the left, under **OBS & Stream Apps**. They are not tabs along the top.

## What you need

OBS Studio 28 or newer (it has the WebSocket server built in). A few steps need a newer OBS:

| Feature | OBS version |
| --- | --- |
| Most steps and triggers | 28 |
| Set recording folder | 30 |
| Source settings changed and filter settings changed triggers, filter kind suggestions | 30.1 |
| Split recording file, record chapters (chapters need Hybrid MP4 recording) | 30.2 |
| Set deinterlacing | 31.1 |
| Canvases (for example a vertical canvas from a plugin) | 32.1 |

## On the OBS side

OBS has the remote-control part (the "WebSocket server") built in since version 28. It is off until you switch it
on. OBS's own guide: [Remote Control Guide](https://obsproject.com/kb/remote-control-guide).

1. In OBS, open the **Tools** menu and click **WebSocket Server Settings**.
2. Tick **Enable WebSocket server**.
3. Leave **Enable Authentication** on, so OBS uses a password.
4. Click **Show Connect Info**. It shows the **Server Port** (usually `4455`) and the **Server Password**. Keep this
   window open for the next part.

## Set it up in Cuebot

1. Click **Connect** in the left rail, then **OBS & Stream Apps**, then **OBS & Streamlabs Desktop** in the list on the left.
2. Click the **Connection** card to open it.
3. Check **Host**: leave `127.0.0.1` when OBS runs on this computer.
4. Check that **Port** is the port from **Show Connect Info**.
5. Paste the password from **Show Connect Info** into **Password**. It is shown as dots.
6. Tick **Connect automatically and reconnect when OBS restarts**.
7. Click **Connect**.

**How to know it worked:** the line under the buttons says **Connected** and "Connected to 127.0.0.1:4455" (your host
and port), and **Version** shows the OBS version. The **Controls** and **Audio** cards appear, and **Scenes and
sources** fills with your scenes.

When OBS is closed, Cuebot tries again after 2 seconds, then waits a little longer each time (up to 30 seconds), so
it finds OBS again soon after you reopen it. When you quit OBS, the **OBS is closing** trigger runs first, and the
status says "OBS was closed. Reconnecting when it is back...".

**Does it work for going live?** [Ready to stream?](../start/dashboard.md#ready-to-stream) on the Dashboard asks OBS which
scene it shows. If OBS does not answer, it says what that stops and has a **Reconnect** button. Only streaming with
chat? The [setup checklist](../start/dashboard.md#the-setup-checklist) lets you skip OBS.

## The cards on this sub-page

**Quick test after connecting:** open **Scenes and sources**, click a scene, then click its **▶** button. OBS switches
to that scene.

- **Connection**: where OBS is and how to log in (see "Every setting" below). The line at the bottom shows the
  **Profile**, **Scene collection** and **Transition** OBS uses now.
- **Controls** (only while connected): buttons **Start / stop stream**, **Start / stop recording**, **Save replay**,
  **Studio mode on / off**, **Transition preview → program** (only while studio mode is on) and **Refresh** (asks OBS
  again for its scenes, sources and sound). Below them: "Program: ... Preview: ..." (the live scene and the scene
  waiting in studio mode), then whether the stream, recording, replay buffer and virtual camera are on or off.
  Your viewers see the stream start or stop right away, so **Start / stop stream** asks first: click it, then click
  **Click again to start / stop stream** within 5 seconds.
- **Scenes and sources**: click a scene to see what is in it. The live scene is marked **live**, the studio-mode
  preview scene **preview**. Tick a source to show it, untick it to hide it. The **▶** button makes that scene live.
- **Audio** (only while connected): one **Muted: <name>** box per sound source. Tick it to mute that sound in OBS.

![The Controls card while connected: Start / stop stream, Start / stop recording, Save replay, Studio mode on / off and Refresh, then Program: Ending Soon and the stream, recording, replay buffer and virtual camera all off](../../assets/shots/apps/card-obs-controls.png)

![The Audio card while connected: one Muted box per sound source, 12 sources](../../assets/shots/apps/card-obs-audio.png)

- **Streamlabs Desktop**: a separate app; see [Streamlabs Desktop](streamlabs-desktop.md).

## Every setting

These are on the **Connection** card. Each OBS connection has its own set.

| Setting | What it does | Default |
| --- | --- | --- |
| **Name** | A name to tell your OBS connections apart. Steps and triggers pick an OBS by this name. Two connections cannot have the same name. | `OBS` |
| **Host** | The computer where OBS runs. `127.0.0.1` (or `localhost`) is this computer; otherwise type the other computer's address. | `127.0.0.1` |
| **Port** | The door number from OBS's **Show Connect Info**. | `4455` |
| **Password** | The password from **Show Connect Info**. Leave it empty if you switched authentication off in OBS. | empty |
| **Connect automatically and reconnect when OBS restarts** | Ticked: Cuebot connects when it starts, and again by itself whenever OBS is closed and reopened. | off |
| **Follow renames in my actions** | Ticked: when you rename a scene, source or filter in OBS, Cuebot changes the name in your OBS steps and triggers for this connection too. | on |

Buttons: **Connect** (connect now), **Disconnect** (stop, and do not reconnect until you click **Connect**) and
**Remove connection** (only on extra connections; deletes it from Cuebot, OBS is not changed).

## What you can do

Your actions can switch scenes (**Set scene**), show and hide sources (**Set source visibility**), change text and
filters, and much more. OBS events, like "scene changed" or "stream started", become triggers.

Some ideas:

- **Talking (input level)** runs when your microphone gets loud and again when you go quiet: swap a PNG-tuber image,
  or show a "talking" frame.
- **Source went live / left the live output** runs when a camera or a scene item really appears on stream, for example
  to start a timer when the BRB scene shows.
- **Hide all scene sources**, **Show random scene source** and **Set all filters state** change everything in the
  same video frame, so viewers never see the sources flip one by one.

More steps for things OBS can do:

- **Sources and scenes**: create, rename, duplicate and delete sources and scenes, add a source to a scene or take it
  out, move it in front or behind (**Set source order**), lock it, change its blend mode, and check whether it is live
  (**Is source live**).
- **Audio**: monitoring (hear an alert only in your headphones), balance, sync offset, and **Get audio settings**.
- **Filters**: add, rename, reorder and remove filters.
- **Recording**: **Split recording file** for one file per segment and **Set recording folder** per episode.
- **Transitions**: a fixed transition per scene (**Set scene transition override**), transition settings, the T-bar.
- **More**: **Take screenshot into variable** (no file needed, e.g. to post to Discord), **Send stream caption**,
  projectors, the properties / filters / interact window of a source, hotkeys by key, values kept inside OBS
  (**Save value in OBS**), profiles, video settings, the stream destination and other outputs by name.

**Get stream destination** and **Get output settings** hide the stream key. **Set stream destination** contains your
key in the step itself, so treat actions with that step like a password and never share them.

**A second canvas** (OBS 32.1+, from a plugin such as a vertical canvas): steps that work with scenes and sources have a
**Canvas** field. Leave it empty for your main canvas. With a canvas chosen, a screenshot needs its **Source** filled in,
because only the main canvas has a live scene.

### Renaming in OBS

Steps and triggers find scenes, sources and filters by name. With **Follow renames in my actions** ticked (it is by
default), Cuebot changes the name in your OBS steps and triggers for that connection when you rename something in OBS
while Cuebot is connected. Names that use `%variables%` are left alone. If you rename while Cuebot is not connected,
fix the steps by hand.

**The same source twice in one scene?** **Set source visibility** has **Which copy**: Bottom (the lowest one in the
OBS sources list, as before), Top, or All.

### Talk to overlays and plugins through OBS

- **Send custom OBS event (JSON)** sends a message to every program connected to the OBS WebSocket server, such as
  browser-source overlays that use obs-websocket-js. Messages they send come back as the **Custom OBS event (from
  overlays and other tools)** trigger, which can filter on a field such as `type` or `user.name`.
- **Call OBS plugin request (advanced)** asks a plugin that offers WebSocket requests (some scene switcher,
  transition and recording plugins do) to do something. Check the plugin's own help for its name and requests;
  **Plugin message (advanced)** is the trigger for the messages plugins send.

## Triggers and variables

Every OBS step, with all its settings, is on the [OBS sub-actions](../../reference/sub-actions/obs.md) page. Every OBS
trigger and the `%variables%` it gives your action are on the [OBS triggers](../../reference/triggers/obs.md) page.
Scripts can use the [obs functions](../../reference/script-functions/obs.md).

## More than one OBS

**Two computers, or two copies of OBS?** Click **+ Connection** to add another, and give it a **Name**, like
`Night Owl PC`. The chips next to **+ Connection** switch between your connections; the first one is marked
**(default)**. OBS sub-actions and triggers have a **Connection** field: type the name there, or leave it empty for
the default one.

**OBS on another computer?** Put that computer's address in **Host** instead of `127.0.0.1`, and make sure its firewall
lets the port through. The OBS WebSocket server is not encrypted: keep its password on, only use it on your own
network, and never forward its port on your router.

## Something wrong?

These are the texts Cuebot shows under the **Connect** button.

| Cuebot says | What to do |
| --- | --- |
| Could not reach OBS at ... Is OBS running with its WebSocket server enabled? | Start OBS and tick **Enable WebSocket server** in **Tools > WebSocket Server Settings**. Check the host and port. |
| OBS rejected the password | Copy the password again from **Show Connect Info**. With auto-connect on, Cuebot stops retrying until you change the password, host or port, or click **Connect**. |
| OBS ended the session (someone disconnected Cuebot under ... Connected clients). Click Connect to reconnect. | Someone kicked Cuebot in OBS's **WebSocket Server Settings** (the **Connected clients** list). OBS's rules say a kicked program must not come back by itself, so Cuebot waits, even with auto-connect on. Click **Connect** when you want it back. |
| OBS and Cuebot do not speak the same obs-websocket version | Update OBS to 28 or newer (and Cuebot). |
| Another OBS connection is already named '...' | Each connection needs its own **Name**. Pick another one. |
| ... Waiting for OBS to finish loading... | Nothing: OBS is still starting. Cuebot asks again for up to a minute, and only then runs your **OBS connected** actions. |
| ... but OBS is still not ready ... | OBS took more than a minute to load. When it is done, click **Disconnect** and then **Connect**. |
| ... Reconnecting... | The link to OBS dropped (for example OBS crashed). With auto-connect on, Cuebot keeps trying. |

**Good to know about OBS**

- **Set audio monitoring** with **MonitorOnly** (only you hear it): OBS 33 and newer no longer has this choice and would
  send the sound to your stream. There, Cuebot switches off all **audio tracks** of the source first, so your stream and
  recording do not get it. Choose **None** or **MonitorAndOutput** with the same step to get the tracks back. If you
  changed the tracks yourself in the meantime, Cuebot leaves them as they are. Is a source silent on stream? Look at
  **Advanced Audio Properties** in OBS and tick its tracks.
  On OBS 33 and newer, the **Audio monitoring changed** trigger does not run when you switch between **MonitorOnly** and
  **MonitorAndOutput**: OBS does not report that change.
- **Pausing a recording** does not work in OBS while the recording quality is **Same as stream**. The step then says so.
  Choose another quality in OBS under **Settings > Output > Recording**.
- The **filter settings changed** trigger does not run for changes that Cuebot or another connected program made: OBS
  does not report those.
- A source you deleted can stay in Cuebot's lists until OBS shows a scene that had it.

**Screenshots** are saved by OBS, on the OBS computer, so the file needs a full path like `C:\Shots\shot.png`.
