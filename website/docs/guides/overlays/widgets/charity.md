# Charity campaign

The **Charity campaign** widget shows how much you raised for a charity: the charity's name and logo, a bar, "$1,250 /
$5,000 (25%)", and the latest donation. Use it for a charity stream or a fundraiser like Extra Life.

!!! tip "Where to find it"
    **On stream** (left rail) › **Overlays & Widgets** › your overlay's row › **Add Cuebot widget** › **Charity
    campaign**. In the [designer](../overlay-designer.md): **+ Add** › **Charity campaign**. To change it, click
    **Edit…** on its row.

![The charity campaign widget in the widget editor](../../../assets/screens/widget-charity.png)

## Where the money comes from

The widget works in two ways, and picks by itself:

1. **A Twitch charity campaign is running.** You started a charity campaign in your Twitch Creator Dashboard. The
   widget shows that campaign: the charity's name, its logo, what was raised and the campaign's target, straight from
   Twitch, in the campaign's own currency. Twitch must be connected in Cuebot (see [Twitch](../../platforms/twitch.md)).
2. **No Twitch campaign.** The widget adds up the charity donations Cuebot counted, against your own **Goal**. Those
   come from [Streamlabs](../../services/streamlabs.md) and [StreamElements](../../services/streamelements.md) charity
   donations, [DonorDrive](../../services/donordrive.md) (Extra Life and other DonorDrive charities), and Twitch charity
   donations.

The **Latest** line shows the newest charity donation, in both cases, in that donation's own currency.

## Set it up

1. On your overlay's row, click **Add Cuebot widget** › **Charity campaign**. It goes at the top in the middle,
   700 × 150 pixels on a 1920 × 1080 canvas.
2. Click **Edit…** on the widget's row. The widget editor opens in your browser.
3. Open the **Campaign** group. If you do not use a Twitch campaign, type your target in **Goal when no Twitch charity
   campaign runs** and pick the period in **Counting donations (without a Twitch campaign)**.
4. Click **Save**.

## Every setting

![Every settings group of the charity campaign widget](../../../assets/screens/widget-charity-settings.png)

### Campaign

| Setting | What it does | Default |
| --- | --- | --- |
| **Title (empty: the charity's name)** | The heading. Empty shows the Twitch campaign's charity name, or "Charity" without a campaign. | empty |
| **Goal when no Twitch charity campaign runs** | Your target, like `500`. Whole number, at least 1. A Twitch campaign uses its own target instead. | 500 |
| **Counting donations (without a Twitch campaign)** | Which donations count: **This stream**, **This week**, **This month** or **All time**. See [Stream totals and test events](index.md#stream-totals-and-test-events). | This stream |
| **Show the charity's logo** | The logo of the Twitch campaign's charity. Without a Twitch campaign there is no logo. | on |
| **Show the latest donation** | "Latest: Ann $25.00" under the bar. | on |
| **When the goal is reached** | The text on the bar once the target is reached. Empty keeps the numbers. | `Goal reached, thank you!` |

### Look

| Setting | What it does | Default |
| --- | --- | --- |
| **Font** | A [Google Font](https://fonts.google.com) name. | Inter |
| **Title size** | 10 to 80 pixels. | 26 |
| **Text size** | 8 to 60 pixels. | 18 |
| **Text colour** | Colour of the text. | white (`#ffffff`) |
| **Bar colour** | The filled part of the bar. | green (`#2bd576`) |
| **Track colour** | The empty part of the bar. | dark, see-through (`rgba(0, 0, 0, 0.55)`) |
| **Background** | The box behind the widget. | dark, see-through (`rgba(16, 18, 24, 0.82)`) |
| **Corner rounding** | How round the box is, 0 to 40 pixels. | 14 |

## What it reacts to

- **Twitch charity campaign events**: when a campaign starts, makes progress or stops, Twitch tells Cuebot and the
  widget switches to that campaign or back to your own goal. Cuebot also asks Twitch for the running campaign each
  time Twitch connects. The last campaign is saved, so it shows at once after a reload.
- **Stream totals** of charity donations, without a Twitch campaign. These change the bar.
- **Charity donation alerts**: each one updates the **Latest** line.

## Limits

- **Money shows in your currency.** Without a Twitch campaign, your goal and total use the currency you set on
  **On stream** › **Top Spenders**, section **Currency** (US dollars until you change it). Cuebot does not convert: a $5 and
  a €5 donation make 10. A Twitch campaign shows in its own currency.
- **The Twitch campaign is read when Twitch connects.** When Cuebot connects to Twitch, it asks Twitch for the campaign
  that is running and sends it to the widget, or tells the widget that none runs. So a campaign you started before
  Cuebot shows as soon as Twitch connects, and a campaign that ended while Cuebot was closed is dropped then. After
  that, Twitch's news of each start, donation and stop keeps it up to date. This needs the `channel:read:charity`
  permission (see [On the Twitch side](#on-the-twitch-side)).

## On the Twitch side

Twitch's charity tool is for **Partners and Affiliates** (see Twitch's
[charity tool announcement](https://blog.twitch.com/en/2022/12/07/a-new-charity-tool-making-charity-streams-easier-and-more-charitable/)).

1. On Twitch, open your **Creator Dashboard** and go to the **Charity** section.
2. Pick a charity and set a fundraising goal.
3. Start the campaign. Viewers now see a "Donate to Charity" button.

Cuebot reads the campaign with the `channel:read:charity` permission (Twitch's
[charity events](https://dev.twitch.tv/docs/eventsub/reference/charity)). If you connected Twitch to Cuebot before
this permission was added, go to **Connect** › **Twitch**, click **Disconnect**, then **Connect**, so Twitch asks you to allow it.

## Try it

Pick **Donations** next to **Emulate** and click **Charity**: a pretend charity donation shows in the **Latest** line.
It does not move the bar, because emulated events do not change your totals. The preview shows your real total.

## Ideas

- **An all-weekend charity stream:** **Counting donations** This week, **Goal** `2000`, **Title** `For the animal
  shelter`.
- **Extra Life:** connect [DonorDrive](../../services/donordrive.md), then add this widget. Donations to your Extra Life
  page fill the bar.
- **Thank each donor on stream:** the alert box has a charity design too. See [Alerts](../alerts.md).

## Something wrong?

- **The bar stays empty.** No charity donations were counted in that period. Check that the service is connected on
  **Connect > Donations**, and that Cuebot ran when the donations came in.
- **The Twitch campaign does not show.** Twitch must be connected with the charity permission (see
  [On the Twitch side](#on-the-twitch-side)), and the campaign must be running. A campaign that was already running
  shows once Cuebot has connected to Twitch.
- **It still shows a campaign that ended.** Cuebot has not connected to Twitch since the campaign ended, or Twitch is
  connected without the charity permission. Connect Twitch again (see [On the Twitch side](#on-the-twitch-side)).
- **The bar shows a different target.** While a Twitch campaign runs, its own target wins over **Goal**.
- **It shows $ but I raise in euros.** Set your currency on **On stream** › **Top Spenders**, section **Currency**. See
  [Limits](#limits).
