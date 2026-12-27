# DonorDrive (Extra Life and other charities)

DonorDrive runs the fundraising pages of many charity events, like **Extra Life**. Cuebot watches your fundraising
page, and each new donation becomes a trigger. Example: Kitsune gives $25 to your Extra Life page, and Cuebot thanks
them in chat, plays a charity alert and updates the total on screen.

!!! tip "Where to find it"
    **Connect** (left rail) › **Donations** › **DonorDrive** in the **Services** list. Or press ++ctrl+k++ and type
    "donations".

![Connect > Donations with DonorDrive picked: the charity list, the participant or team id box, Check every and Currency](../../assets/shots/donations/connect-donations-donordrive.png)

!!! warning "Only for fundraisers on DonorDrive"
    Since 2026, Extra Life also runs fundraisers on **Tiltify**. If you signed up for Extra Life on Tiltify, you have
    no DonorDrive page, and this connection cannot see your donations. It works only for pages on DonorDrive (for
    Extra Life: `dd.extra-life.org`). See Extra Life's
    [announcement](https://extralife.cmn.org/extra-life-launches-fundraising-on-tiltify/).

## What you need

- A fundraising page on a DonorDrive charity site (Extra Life on `dd.extra-life.org`, or another charity that uses
  DonorDrive).
- Your **participant id** (or **team id**): the number in your fundraising page's address. It is not a password, and
  no key or sign-in is needed (see [On the DonorDrive side](#on-the-donordrive-side)).

## Set it up

1. In Cuebot, click **Connect** in the left rail, then **Donations**.
2. Click **DonorDrive** in the **Services** list.
3. Pick your charity in the list: **Extra Life**, **DonorDrive test site**, or **Other DonorDrive charity (custom
   site)**. For a custom site, type the charity's web address (like `https://www.example-charity.org`) into the box
   that appears. The line below shows the address Cuebot will read, like **API: https://dd.extra-life.org/api/**.
4. Type your number into **Participant or team id**.
5. Tick **This is a team id** if it is a team's number.
6. Click **Connect**. The status says "Watching *your page name* on dd.extra-life.org". The line below it shows your
   page, like "Sam (Extra Life 2026): 250 of 1000 USD raised, 12 donations".
7. Pick **donation** in the list and click **Send test event** to try your actions.

The first check only learns what is already there. Old donations are not replayed, so you do not get a flood of alerts
when you connect.

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| Charity list | **Extra Life**, **DonorDrive test site**, or **Other DonorDrive charity (custom site)**. | **Extra Life** |
| Charity site (custom only) | The web address of your charity's site, like `https://www.example-charity.org`. Shown only for a custom site. | empty |
| **Participant or team id** | The number of your fundraising page. Not a secret: it is shown in clear. | empty |
| **This is a team id** | Tick it if the number belongs to a team, not to one person. | off |
| **Check every (seconds)** | How often Cuebot looks for new donations. 15 is the fastest DonorDrive allows; lower values are raised to 15. | `30` |
| **Currency** | DonorDrive does not say which currency its amounts are in, so type it, like `USD`. Empty means USD. | `USD` |
| **Connect automatically on startup** | Ticked: Cuebot starts watching by itself every time it starts. | ticked |
| **Connect** / **Disconnect** | Starts or stops watching. Your settings stay. | |
| **Send test event** | A pretend event inside Cuebot: **donation**, **incentive** or **profile**. | |

## Triggers

All are under **DonorDrive** when you add a trigger. Full details:
[DonorDrive triggers](../../reference/triggers/donordrive.md).

| Trigger | When it runs | Useful variables |
| --- | --- | --- |
| **Donation** | Someone donates on your page. | `%user%` ("Anonymous" if hidden), `%amount%`, `%formattedAmount%`, `%message%`, `%formattedRaised%`, `%formattedGoal%`, `%numDonations%` |
| **Incentive** | A donation picks an incentive (a reward donors can choose on your page). | the donation's variables, plus `%incentive.description%` and `%incentive.amount%` |
| **Profile updated** | Your page's numbers change, like the total raised or the goal. | `%raised%`, `%previousRaised%`, `%goal%`, `%previousGoal%`, `%formattedRaised%`, `%numDonations%`, `%previousDonations%` |
| **Connected** / **Disconnected** | Cuebot starts or stops watching. | `%service%`, `%reason%` |

The **Donation** and **Incentive** triggers have **Minimum amount**, **Maximum amount (0 = no limit)**, **Currencies**
and **Include test events**. The **Incentive** trigger also has **Incentive description**, to run for one incentive
only: type the incentive's whole text exactly as it is on your page (capital letters do not matter). **Profile
updated** has only **Include test events**.

A donation also has these variables:

| Variable | What it holds |
| --- | --- |
| `%donorName%`, `%donorAmount%`, `%donorMessage%` | The donor's name, amount and message as DonorDrive sends them |
| `%donorAvatarUrl%` | The donor's picture (web link) |
| `%donorIsAnonymous%` | True when the donor hid their name |
| `%recipientName%` | Who the donation was for (on a team page, the team member) |
| `%profileName%`, `%profileUrl%` | Your fundraising page's name and address |
| `%eventName%` | The event, like "Extra Life 2026" |
| `%isTeam%` | True when Cuebot watches a team |
| `%donations%` | The latest donations, as a list |

A donation also shows a **Charity donation** alert in your [alert box](../overlays/alerts.md), and goes into the
activity feed, the credits and spoken events. Script functions: [donordrive.*](../../reference/script-functions/donordrive.md)
(`donordrive.getProfile` reads the page's numbers).

## Examples

**Thank donors in chat with the new total**

1. Make an action called "Extra Life thanks".
2. Add the trigger **DonorDrive > Donation**.
3. Add the sub-action **Send chat message (any platform)** with
   `Thank you %user% for %formattedAmount%! We are at %formattedRaised% of %formattedGoal%.`
4. Click **Send test event** on the DonorDrive panel to try it.

**Do the incentive**

1. On your fundraising page, make an incentive, like "Sing a song" for $20.
2. In Cuebot, make an action called "Sing incentive".
3. Add the trigger **DonorDrive > Incentive** and type `Sing a song` into **Incentive description**.
4. Add a sub-action that reminds you, like a chat message `%user% wants a song!` or a sound.

**Keep a total on screen**

1. Make an action called "Charity total".
2. Add the trigger **DonorDrive > Profile updated**.
3. Add the sub-action **OBS > Set text** for your text source, with `%formattedRaised% raised of %formattedGoal%`.

## On the DonorDrive side

You need a fundraising page on a DonorDrive site. There is no key: DonorDrive's
[public API](https://github.com/DonorDrive/PublicAPI) needs none.

**Find your id (Extra Life):**

1. Open your fundraising page. DonorDrive pages for Extra Life are on `dd.extra-life.org`.
2. Look at the address: `https://dd.extra-life.org/participants/123456`. The number after `/participants/` is your
   participant id.
3. For a team, open the team's page: its address has the team's number in the same place. Tick **This is a team id**
   in Cuebot.

Some Extra Life pages show a name instead of a number (an alias, like `/participant/your-name`). Cuebot accepts that
name in the **Participant or team id** box too.

**Other charities:** open your page on the charity's site. The address shows the participant or team number in the
same way. Type the site's address (without the page part) into Cuebot's custom site box.

Limits: DonorDrive asks for at most one request every 15 seconds, and does not say which currency amounts are in.

## Something wrong?

| You see | What to do |
| --- | --- |
| "Enter your DonorDrive participant or team id first." | Type the number into **Participant or team id**. |
| "DonorDrive has no such participant or team (check the id and the charity program)" | The number is wrong, it is a team id without **This is a team id** ticked (or the other way round), or the wrong charity is picked. If your Extra Life page is on Tiltify, this connection cannot read it. |
| "Enter the DonorDrive site of your charity program first" or "'...' is not a web address" | With **Other DonorDrive charity**, type the charity's web address. |
| "DonorDrive returned something other than JSON" | The custom site address is not a DonorDrive site. Check it with the charity. |
| **Reconnecting (rate limited)** | DonorDrive asked Cuebot to slow down. Cuebot waits longer between checks by itself (up to 5 minutes). Raise **Check every (seconds)** if it happens often. |
| A donation shows up late | Cuebot checks every 30 seconds by default, and DonorDrive sometimes updates its list a little later than the total. That is normal. |
| An **Incentive** trigger with a description never runs | Type the incentive's whole text exactly as on your page. Leave it empty to check that incentives arrive at all. |

!!! warning "Partly checked"
    Cuebot read a real Extra Life team through DonorDrive. But no real donation has come in through Cuebot yet. Use
    **Send test event** to check your actions, and please tell us if a real donation does not show up. See
    [What's experimental](../help/experimental.md).

## How it works (for the curious)

DonorDrive has no live feed, so Cuebot asks DonorDrive's public web API for your page every few seconds. It always
asks for the same version of the API (1.0), so a newer DonorDrive default cannot change what Cuebot reads. It sends a
small "has anything changed?" tag with each request, so a check where nothing changed costs almost nothing. Only when
something changed does it read the donation list (and the incentives). Settings are saved in `donations.json` in your
[profile folder](../help/your-data.md).
