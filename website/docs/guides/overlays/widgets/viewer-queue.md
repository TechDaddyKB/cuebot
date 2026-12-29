# Viewer queue

The **Viewer queue** widget shows who waits to play with you: the next viewer first, how many wait and how to join.

!!! tip "Where to find it"
    **On stream** (left rail) › **Overlays & Widgets** › your overlay's row › **Add Cuebot widget** › **Viewer queue**. In
    the [designer](../overlay-designer.md): **+ Add** › **Viewer queue**. The queue itself is on **Community** (left rail) ›
    **Viewer queue**.

## Set it up

1. On your overlay's row, click **Add Cuebot widget** › **Viewer queue**. It goes on the right side,
   380 × 300 pixels on a 1920 × 1080 canvas.
2. Click **Edit…** on its row, change the look if you like, and click **Save**.
3. Go to **Community › Viewer queue**, add the **!join** command and click **Open queue**. The widget appears.

See [Viewer queue](../../chat/viewer-queue.md) for the queue itself.

## Every setting

Click **Edit…** on the widget's row.

### What it shows

| Setting | What it does | Default |
| --- | --- | --- |
| **Title** | The line at the top. | `Viewer queue` |
| **How many viewers to show** | 1 to 50 names. | 5 |
| **Show the place in front of the name** | "1.", "2." and so on. | on |
| **Show how many wait next to the title** | The number of viewers in the queue. | on |
| **Show the platform** | "Twitch" or "YouTube" after the name. | off |
| **Also show it when the queue is closed and empty** | Off: the widget hides then. | off |

### Text

| Setting | What it does | Default |
| --- | --- | --- |
| **Line under the title while the queue is open** | How to join. Did you change the command? Change it here too. | `Type !join to play` |
| **Line under the title while it is closed** | Shown while viewers still wait but nobody else can join. | `The queue is closed` |
| **Line for the rest ({count} = how many)** | Shown when more viewers wait than fit in the list. | `and {count} more` |

Empty a box to leave its line out.

### Look

| Setting | What it does | Default |
| --- | --- | --- |
| **Font** | A [Google Font](https://fonts.google.com) name. | Inter |
| **Title size** | 10 to 120 pixels. | 24 |
| **Text size** | 10 to 120 pixels. | 20 |
| **Bold names** | Thicker letters for the names. | on |
| **Text position** | Left, middle or right. | Left |
| **Title colour** | Colour of the title. | yellow (`#ffcc33`) |
| **Text colour** | Colour of the names and the other lines. | white (`#ffffff`) |
| **Text shadow** | A shadow behind the letters. | none |
| **Background** | The box behind the list. | dark, a little see-through (`rgba(16, 18, 24, 0.82)`) |
| **Border** | A line around the box. | none |
| **Corner rounding** | How round the box is, 0 to 40 pixels. | 14 |

### Animation

| Setting | What it does | Default |
| --- | --- | --- |
| **When somebody joins** | Slide in, fade in, grow or no animation. | Slide in |
| **When somebody leaves** | Slide out, fade out, shrink or no animation. | Slide out |
| **Animation length (seconds)** | 0.1 to 3 seconds. | 0.5 |

## Good to know

- The widget follows the queue, not alerts. The **Emulate** buttons in the editor do not change it.
- After OBS reloads the overlay, the widget shows the queue as it is now.
- While nobody waits, the editor's preview shows made-up names, so you can set the look.
- Names that do not fit in the box are cut off. Make the widget higher, or show fewer viewers.

## Something wrong?

- **The widget is empty.** The queue is closed and nobody waits. Click **Open queue**, or tick **Also show it when the
  queue is closed and empty**.
- **It says the wrong command.** Change **Line under the title while the queue is open**.
