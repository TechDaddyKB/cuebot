# Blank custom widget

The **Blank custom widget** is a widget you make yourself, with a little HTML (what is on the page), CSS (how it
looks) and JavaScript (what it does). It is for when none of the ready-made widgets does what you want. You do not
start from nothing: it comes with a small example that shows your latest follower, so you can change it bit by bit.

!!! tip "Where to find it"
    **On stream** (left rail) › **Overlays & Widgets** › your overlay's row › **Add Cuebot widget** › **Blank custom
    widget (write your own code)**. It is only in this desktop menu: the designer's **+ Add** menu does not have it.
    To change it, click **Edit…** on its row.

![A new custom widget in the widget editor, showing the latest follower](../../../assets/screens/widget-editor-settings.png)

## Set it up

1. Go to **On stream > Overlays & Widgets**.
2. On your overlay's row, click **Add Cuebot widget** › **Blank custom widget (write your own code)**.
3. A widget called **My widget** appears in the top left, 700 × 80 pixels. Change **X**, **Y**, **W** and **H** on its
   row, or drag it in the [designer](../overlay-designer.md).
4. Click **Edit…** on its row to open it in the [widget editor](../widget-editor.md).

## Every setting

Out of the box, the widget shows "Latest follower:" and the name of your newest follower ("nobody yet" until there is
one), and it changes when someone new follows. These are the settings of the example; you can add your own in the
**Fields** tab.

### Settings

| Setting | What it does | Default |
| --- | --- | --- |
| **Title** | The words before the name. | `Latest follower:` |

### Look

| Setting | What it does | Default |
| --- | --- | --- |
| **Title colour** | Colour of the title. | white (`#ffffff`) |
| **Name colour** | Colour of the follower's name. | yellow (`#ffcc33`) |
| **Text size** | Size of the text, 12 to 120 pixels. | 40 |

The example has no font setting: it uses your computer's normal font. Add a font in the **Fields** tab if you want one
(see [Writing your own overlay widgets](../widget-code.md)).

## What it reacts to

The example reacts to:

- **Follow alerts**: each new follow shows the new name. Pick a platform next to **Emulate** and click **Follow** to
  see it change.
- **Stream totals**: when the latest follower in your totals changes, the name follows. This still comes while alerts
  are paused.

Your own code can react to anything a widget gets: chat, every alert, stream totals and more.

## Make it your own

The editor has a tab for each part of your widget:

| Tab | What is in it |
| --- | --- |
| **HTML** | The page: the boxes and text your widget shows. |
| **CSS** | The look: colours, sizes, fonts, animations. |
| **JS** | What it does: the code that reacts to chat, follows, tips and more. The first lines have a link to the widget code guide. |
| **Fields** | The list of settings the **Settings** tab shows. Add one here and it appears as a box, a colour picker or a slider. A field with no group shows under **Settings**. |
| **Data** | The values saved for those settings. |
| **My CSS** | Extra CSS that goes on top, for small changes. |

![The JS tab of the widget editor](../../../assets/screens/widget-editor-js.png)

Change something, look at the preview, and click **Save** (or press Ctrl+S). The guide
[Writing your own overlay widgets](../widget-code.md) explains everything step by step: the events your code gets,
stream totals, settings, saving values, and a complete example.

## Limits

- Widgets use the same code style as StreamElements custom widgets. Many StreamElements widgets work as they are; you
  can also import one as a `.zip` with **Add widget…**. Not every StreamElements feature exists in Cuebot: see
  [Writing your own overlay widgets](../widget-code.md).
- Your code gets your currency in `obj.detail.currency` (its code, name and sign), as set on **Chat** › **Top
  Spenders**, section **Currency** (US dollars until you change it). Stream totals add amounts up without converting.

## Good to know

- Your code is yours. Mods using the [mod portal](../../mods/mod-portal.md) can change the settings, but never see or
  change the code.
- To share your widget, use **Share** › **Export with its code (I own the rights to share it)…** on its row.

## Something wrong?

- **It says "nobody yet".** Nobody has followed since Cuebot started keeping totals. Click **Follow** next to
  **Emulate** to try it in the preview.
- **My change does not show.** Click **Save**. If the **Fields** or **Data** tab shows a red message, fix that text
  first: the editor only saves text it can read.
- **I cannot find it in the designer.** Add it from the desktop menu (see the box at the top), then it shows in the
  designer like any other widget.
