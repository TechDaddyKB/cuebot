# Product showcase

The **Product showcase** is a little shop window on your stream. It shows one product at a time (a picture, the name
and the price) with a line like "Shop: cozycass.shop", and changes to the next product every few seconds. When someone
buys merch, a banner says something like "Ann just bought Hoodie ($45.00)!".

!!! tip "Where to find it"
    **On stream** (left rail) › **Overlays & Widgets** › your overlay's row › **Add Cuebot widget** › **Product
    showcase**. In the [designer](../overlay-designer.md): **+ Add** › **Product showcase**. To change it, click
    **Edit…** on its row.

![The product showcase in the widget editor](../../../assets/screens/widget-products.png)

## Where the products come from

You pick in **Products**:

- **The products entered below**: up to 6 products you type in yourself. Works for any shop.
- **My Fourthwall shop (connect the Fourthwall API on the Webhooks page)**: the products Cuebot reads from your
  Fourthwall shop, with "Sold out" where they are. You need the Fourthwall API connected on **Connect** › **Webhooks**
  (see [Fourthwall](../../services/fourthwall.md#products-widget)).
- **My Shopify store (connect the Shopify API on the Webhooks page)**: the products Cuebot reads from your Shopify
  store, the same way (see [Shopify](../../services/shopify.md#products-widget)).

Cuebot reads the shop's products again every 30 minutes, after a product change, and when you click **Refresh
products** in the Fourthwall or Shopify section of **Connect** › **Webhooks**.

The purchase banner shows every merch sale Cuebot hears about: StreamElements and Streamlabs merch, Fourthwall,
Shopify and Ko-fi shop orders.

!!! warning "Experimental"
    Reading products from Fourthwall and Shopify has not been tried with a real shop yet. See
    [What's experimental](../../help/experimental.md). Typing your products in yourself works without it.

## Set it up

1. On your overlay's row, click **Add Cuebot widget** › **Product showcase**. It goes in the bottom left, 560 × 180
   pixels on a 1920 × 1080 canvas. The picture is square and as tall as the widget, so a taller widget means a bigger
   picture.
2. Click **Edit…** on the widget's row. The widget editor opens in your browser.
3. Open the **Showcase** group and change **Shop line (where to buy)** to your own shop's address. It starts as the
   example `Shop: mystore.com`.
4. Open **Product 1** and **Product 2**. They come filled in with two examples, **Cuebot hoodie** (`$45`) and **Sticker
   pack** (`$5`). Replace them with your products, or empty their **Name** boxes. Fill in more products in **Product 3**
   to **Product 6** if you like.
5. Click **Save**.

## Every setting

![Every settings group of the product showcase](../../../assets/screens/widget-products-settings.png)

### Showcase

| Setting | What it does | Default |
| --- | --- | --- |
| **Products** | Where the products come from (see above). | The products entered below |
| **Shop line (where to buy)** | The small line under the price. Empty: no line. | `Shop: mystore.com` |
| **Seconds per product** | How long each product shows before the next, 2 to 120. | 8 |
| **Change with** | **Slide**, **Fade** or **No animation**. | Slide |
| **Show who just bought merch (any shop Cuebot hears from)** | The purchase banner. | on |
| **Seconds a purchase shows** | How long the banner stays, 2 to 60. | 8 |

### Product 1 to Product 6

Only used when **Products** is **The products entered below**.

| Setting | What it does | Default |
| --- | --- | --- |
| **Name** | The product's name. A product with no name is left out. | Product 1: `Cuebot hoodie`, Product 2: `Sticker pack`, the others empty |
| **Price** | Any text, like `$45` or `From €20`. Shown as you type it. | Product 1: `$45`, Product 2: `$5`, the others empty |
| **Image** | A picture: paste a web address, or click **Upload…** to pick a file from your computer. | none |

### Look

| Setting | What it does | Default |
| --- | --- | --- |
| **Font** | A [Google Font](https://fonts.google.com) name. | Inter |
| **Name size** | Size of the name, 10 to 80 pixels. The price and shop line scale with it. | 26 |
| **Text colour** | Colour of the name and shop line. | white (`#ffffff`) |
| **Price colour** | Colour of the price. | yellow (`#ffcc33`) |
| **Background** | The box behind the product. | dark, see-through (`rgba(16, 18, 24, 0.85)`) |
| **Corner rounding** | How round the box and picture are, 0 to 40 pixels. | 16 |

## What it reacts to

- **Merch alerts**: each purchase shows the banner, "Ann just bought (what they bought) ($45.00)!". The middle part is
  the list of items the shop sent, or "merch" when it sent none. The amount is left out when there is none, and uses the
  purchase's own currency.
- **Your shop's products** (Fourthwall or Shopify): when Cuebot reads new products, the widget follows straight away.
- Products you type in only change when you save the widget.

## Limits

- Up to 6 products you type in yourself. A shop can have more: all its products take turns.
- With only one product, it stays on screen and does not change.
- Fourthwall and Shopify products need their API connected on **Connect** › **Webhooks**. Other shops: type the products in.

## Try it

Fill in a product or two and watch the preview change. For the purchase banner, pick **Donations** next to **Emulate**
and click **Merch**, or pick **Shopify** and click **Order**.

## Ideas

- **Your three best sellers:** type them into Product 1 to 3, with pictures, and set **Seconds per product** to `10`.
- **Only the purchase banner:** empty the **Name** of the two example products (and any others), so no product has a
  name. Only the banner shows, when someone buys.
- **A merch goal next to it:** add a [Goal bar](goal-bar.md) with **Counts** set to **Merch** or **Shopify merch goal**.

## Something wrong?

- **It shows a hoodie and a sticker pack I do not sell.** Those are the two example products. Change or empty
  **Product 1** and **Product 2**.
- **It says "Shop: mystore.com".** That is the example. Change **Shop line (where to buy)**.
- **Nothing shows.** No product has a name, or the shop has no products Cuebot could read. For Fourthwall and Shopify,
  check the API is connected on **Connect** › **Webhooks**, and click **Refresh products** there.
- **No picture.** The image address is wrong or not public. Use **Upload…**.
- **No purchase banner.** **Show who just bought merch** is unticked, or the shop is not connected to Cuebot.
