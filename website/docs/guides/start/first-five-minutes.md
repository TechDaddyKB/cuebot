# Your first five minutes

This page walks you through your first steps after [installing Cuebot](installing.md). By the end of it, Cuebot will
be signed in to Twitch, connected to OBS, and answering `!hello` in your chat.

## 1. Find your way around

![The Dashboard, the first page you see on a new profile](../../assets/shots/start/home-dashboard-first-run.png)

!!! tip "The checklist does most of this page"
    A new Cuebot starts with **Get ready for your first stream** on the Dashboard. It opens the right page for each step
    below, and makes the first command for you. See [the setup checklist](dashboard.md#the-setup-checklist).

On the far left is the **left rail**: a column of icons with short names. **Home**, **Connect**, **Chat**,
**Automation**, **On stream**, **Audio**, **Community**, **Buttons** and, at the bottom, **Settings**. Click one, and its
pages are listed next to it. If that list is gone, click the panel button at the top of the rail to show it again.

!!! tip "A new Cuebot keeps it simple"
    Pages and cards that most people do not need are put away behind **Show … more**. Want to see them all? Tick **Show
    everything** at the bottom of the page list. See [The simple view](finding-your-way.md#the-simple-view).

!!! tip "How to read the paths on this site"
    When a page says **Automation › Actions** (or **Automation > Actions**), it means: click **Automation** in the
    left rail, then **Actions** in the list next to it.

    Some pages have parts listed under their name in that list, like **Settings › Backups**: click the part you want.
    Other pages have **tabs**, a row of names on the page itself, like **Accounts** on the Twitch page.
    [Finding your way around](finding-your-way.md) explains every part of the window, with pictures.

Handy things:

- Press ++ctrl+k++ (or click "Find a page or setting…" at the top) and type a page name, like "timers", or the name of
  a card, like "VNyan". Cuebot goes there and opens the card.
- The top bar shows a small chip for each thing you use, like Twitch or OBS, and whether it is connected. With more than four, the chips
  shrink to a coloured letter and a dot; hover one to see its name and status.

### Cards

![The VTuber apps sub-page: every card is one line, and VNyan is open](../../assets/shots/start/cards-one-open.png)

Pages with several cards start with the cards folded, so you see all of them at once. Each line has the card's name and
how it is doing, like *Connected* or *Off*. A problem shows in **red**.

- **Click a card's title** to open it, and click it again to fold it. A card you open stays open the next time.
- **Expand all** and **Collapse all**, at the top right, open or fold every card on the page.
- Folding only hides. What you typed stays, and a sign-in that is running goes on.

More in [Finding your way around](finding-your-way.md#cards-that-fold).

On **Home > Assistant**, the settings card folds by itself once an AI works, so the conversation gets the space.

Cuebot saves your changes by itself, a moment after you make them. ++ctrl+s++ saves everything right away.

## 2. Sign in to Twitch

![Connect › Twitch › Accounts: the Sign in card, open until you are signed in](../../assets/shots/start/platforms-twitch-accounts.png)

1. Go to **Connect › Twitch** and click the **Accounts** tab.
2. The **Sign in** card is the first one, and it is open. Click **Sign in with Twitch**.
3. Your browser opens Twitch, and Cuebot shows a short code. Check that you are logged in to Twitch as **your
   streaming account**, then confirm the code on Twitch.
4. Back in Cuebot, the page now shows your account. Cuebot connects by itself.
5. Open the **Broadcaster account** card and tick **Connect automatically on startup**, so you never have
   to do this again.

On YouTube, Kick or Rumble instead? Pick it in step 1 of the Dashboard's checklist and click its **Sign in** button,
or see [Connecting your platforms](../platforms/index.md). The rest of this page
works the same on every platform.

## 3. Connect OBS

![Connect › OBS & Stream Apps › OBS & Streamlabs Desktop, with the Connection card](../../assets/shots/start/apps-stream-apps-obs-streamlabs-desktop.png)

First, in **OBS**:

1. Open **Tools > WebSocket Server Settings**.
2. Tick **Enable WebSocket server**.
3. Click **Show Connect Info**. Keep this window open: you need the port and the password.

Then, in **Cuebot**:

1. Go to **Connect › OBS & Stream Apps** and click **OBS & Streamlabs Desktop** under it in the page list.
2. Open the **Connection** card. **Host** `127.0.0.1` and **Port** `4455` are right when OBS runs on the
   same computer. Copy the **Password** from OBS into the **Password** box.
3. Click **Connect**. Open the **Scenes and sources** card: the scenes from OBS are listed there.
4. Tick **Connect automatically and reconnect when OBS restarts**.

## 4. Your first chat command: `!hello`

### The quick way

![The checklist on the Dashboard, with the first command and its preview](../../assets/shots/start/home-dashboard-first-run.png)

1. Go to **Home > Dashboard**. In **Get ready for your first stream**, find **Make your first command**. (No list? Click
   **Setup checklist** below the right column.)
2. Change the word and the answer if you like. The preview shows what Cuebot would write to a made-up viewer. Nothing
   is sent.
3. Click **Make it, off for now**. Cuebot makes the command and its action together, both switched off.
4. Click **Turn on**. Now type `!hello` in your chat.

You can do the same on **Chat › Chat Commands**: while you have no commands yet, that page asks for the word and the
answer, and **Make it and turn it on** makes one that works right away.

**Edit the command** and **Edit the action** open what was made. The rest of this part shows how to make the same thing
yourself, so you know how it works. If you already used the quick way, pick another word, like `!hi`.

### By hand

![The Chat Commands page](../../assets/shots/start/automation-commands.png)

You will make three small things:

- a **command**: the word viewers type, `!hello`;
- an **action**: what Cuebot does, here "write a message in chat";
- a **trigger**: the link that says "when the command is used, run the action".

!!! note "Did you install Cuebot before version 1.1?"
    Then an example action in the **Examples** group also answers `!hello` on Twitch. Turn it off first, or your chat gets
    two answers: go to **Automation > Actions**, click the **!hello** action and flip the switch at the top so it says
    **Off**. In a new Cuebot it is off already.

### Make the command

1. Go to **Chat > Chat Commands**.
2. Click the **+** button (its tip says "Creates a new chat command, like !hello.").
3. In **Name**, type `hello`. This name is just for you.
4. In the big box under **Commands**, replace `!newcommand` with `!hello`.
5. Make sure its switch says **On**.

### Make the action

1. Go to **Automation > Actions**.
2. Click **+ New** at the top of the list. A new action called "New action" appears.
3. Click its name at the top and type a better one, like `Say hello`.

### Add the trigger

1. Find the list **When this happens**. On a wide window it is the middle column. On a smaller window it is a
   **Triggers** tab next to **Steps**.
2. Click **+ Add trigger**.
3. In the search box type `command triggered`. Pick **Commands › Command triggered** and click **Add**.
4. The trigger's settings appear under the list. In **Command**, pick `hello`.

!!! warning "Do not leave Command empty"
    An empty **Command** box means "run for every command". That is handy later, but not now.

### Add what Cuebot should do

1. Open the **Steps** tab and click the **+ Add step** button.
2. Type `send chat message`. Pick **Chat (all platforms) › Send chat message (any platform)** and click **Add**.
3. In **Message**, type:

    ```text
    Hello %user%, welcome in!
    ```

    `%user%` is a [variable](../actions/variables.md): Cuebot swaps it for the name of the person who typed the command.

4. Tick **Reply on the platform the trigger came from**, so a Twitch viewer gets the answer on Twitch.

### Try it

- **In your chat:** type `!hello`. Cuebot answers "Hello YourName, welcome in!".
- **Without chat:** click **Test…** (or press ++f5++). The box **Arguments (one name=value per line)**
  already has two lines, `user=TestUser` and `message=Hello from a test`. Change the first to `user=CozyCass` if you
  like, and click **Run for real with test values**. Cuebot runs the action as if CozyCass had typed the command.

!!! note "A test is real"
    **Run** and **Run for real with test values** really do what the action says. Here, that means a real message in
    your chat.

## 5. It did not answer?

Check these, in order:

1. Is the platform connected? **Ready to stream?** on **Home > Dashboard** says so, and whether chat arrives.
2. Is the **command's** switch on, on the Chat Commands page?
3. Is the **action** **On**, and is the trigger's switch on?
4. Does the trigger's **Command** say `hello`?
5. Open **Home > History** (see [History](../actions/history.md)). Every run is listed there. If your action is missing, the trigger did not fire. If it is
   there, click it to see what happened.
6. On **Home > Dashboard**, click **Why?** beside the chat message: it says which actions ran, and why the others did not.
7. Open the **Log** tab there (or click the warnings count at the bottom right of the window). Warnings show up
   there, like a missing Twitch permission.

## What next?

- [How actions work](../actions/how-actions-work.md): add more steps, like switching a scene or playing a sound.
- [Chat commands](../chat/commands.md): cooldowns, who may use a command, and `!so cozycass`-style commands.
- [Overlays and alerts](../overlays/overlays.md): show alerts on your stream.
- [Music and now playing](../sound/now-playing.md): show your song on stream, and take song requests.
- [VTuber apps](../apps/vtuber/index.md), [Stream Deck](../apps/stream-deck.md) and [Discord bot](../services/discord-bot.md): connect the rest of
  your setup.
- [Finding your way around](finding-your-way.md): every part of the window, the jump box and keyboard shortcuts.
- [Every page in Cuebot](every-page.md): a map of every page, with a link to its guide.
- [The phone app](../mods/phone-app.md): use your decks and watch your stream from your phone.
- Stuck? The [setup assistant](../ai/assistant.md) can do the clicking for you.

!!! note "Some parts are not tried yet"
    A few features have not been tried with the real app or service yet, or could not be confirmed. In the app they
    have a small **Untested**, **Partly tested** or **Experimental** badge, and these guides have a yellow box about
    it. See [What's experimental](../help/experimental.md).
