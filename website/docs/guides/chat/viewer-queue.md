# Viewer queue

Let viewers line up in chat to play with you. They type `!join`, and you pick who is next. It works in chat on
**every platform** at once, and stays closed until you open it.

!!! tip "Where to find it"
    **Community** (left rail) › **Viewer queue**. Or press ++ctrl+k++ and type "queue".

![The Viewer queue page: the buttons Close queue, Next viewer, Pick at random and Empty queue, four viewers who wait, and the chat commands to add](../../assets/screens/page-viewer-queue.png)

## Start your queue

1. Open **Community › Viewer queue**. Open the card **Chat commands** and click **Add** next to **!join**.
   Add **!leave**, **!position** and **!queue** too if you want them.
2. Click **Open queue**. Viewers can join now.
3. When you have a free spot, click **Next viewer**. The page says who plays now, with what they typed after `!join`.

Do you need a name from the game? Ask viewers to type it: `!join BenPlays#1234`. You see it next to their name.

## The chat commands

| Command | What it does |
| --- | --- |
| `!join` | Gives the viewer a place and says which number they are. If that did not work, it says why. |
| `!leave` | Takes the viewer out of the queue. |
| `!position` | Tells the viewer which number they are. |
| `!queue` | Says who is next and how many are waiting. |

These are normal [chat commands](commands.md). Change the word before you click **Add**. Change the answers, who can
use them or the wait on **Chat › Chat Commands**.

!!! warning "Is !join already taken?"
    A [giveaway](giveaways.md) also starts with `!join`. If something else uses the word, the new command stays off and
    tells you. Pick another word for one of the two, like `!play`.

### Ask points for a place

Add a **Cost in points** to your join command. See [Extra rules](commands.md#extra-rules). A viewer who does not get a
place gets the points back, for example when the queue is full or they already wait. If **Run action** calls the action
that gives the place, leave **Wait for it to finish** on. Give the action a fixed name so Cuebot can keep track of the
price if it closes during the command.

Once the viewer has a place, they have paid for it. Leaving, stopping the action or a later step failing does not
give those points back. Wait for a paid join to finish before you import a profile or undo an import.

## Pick who plays

| Button | What it does |
| --- | --- |
| **Next viewer** | Takes the first viewer. |
| **Pick at random** | Takes any viewer. Everyone has the same chance. |
| **Play now** | Takes this viewer, whatever their place. |
| **↑** and **↓** | Moves the viewer one place. |
| **Remove** | Takes the viewer out. It is not their turn. |
| **Empty queue** | Takes everyone out. Click twice: the second click within 5 seconds confirms it. |
| **Close queue** | Nobody else can join. Viewers who wait keep their place, and you can still pick them. |

Cuebot does not call the viewer in chat by itself. Want that? See [Call the next viewer in chat](#call-the-next-viewer-in-chat).

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **Who may join** | Everyone, or one group, like subscribers or [regulars](users-and-groups.md#watch-time-and-regulars). You can always join yourself. | Everyone |
| **Most viewers** | How many can wait at the same time. 0 means no limit of your own. More than 1,000 never fit. | 0 |
| **Subscribers go first** | A subscriber who joins gets a place before everyone who is not a subscriber. Viewers who already wait keep their order. | Off |
| **One place per person** | Somebody with linked accounts, like Twitch and YouTube, gets one place and not two. | On |
| **Empty the queue when a new stream starts** | Off: viewers who still wait keep their place until your next stream. | Off |

Banned viewers and known chat bots cannot join. If you ban somebody who waits, they lose their place.

The queue is still there after you restart Cuebot. With **Empty the queue when a new stream starts**, a short break or a
restart during your stream does not empty it.

## Show it on stream

Add the [Viewer queue widget](../overlays/widgets/viewer-queue.md) to an overlay. It shows who is next and changes at once.

## Call the next viewer in chat

1. Go to **Automation › Actions** and click **+ New action**.
2. Click **+ Add trigger**, pick **Viewer queue › Viewer taken from the queue** and click **Add**.
3. Add the step **Send chat message (any platform)** with the text `@%user%, it is your turn!`.

## Triggers and steps

Run an action when a viewer **joined**, **left** or was **taken**, and when the queue **opened** or **closed**. See the
[viewer queue triggers](../../reference/triggers/viewer-queue.md).

Steps can do everything the page can: join, leave, move, take the next one, read or empty the queue, and open or close
it. **Take the next from the viewer queue** can also pick from one group only. See the
[viewer queue steps](../../reference/sub-actions/viewer-queue.md).

**Example:** make an action with **Take the next from the viewer queue** and put it on a Stream Deck button.
Type `Next: %queueUser% (%queueInput%)` in a chat message after it.

## Something wrong?

- **Nobody can join.** Is the queue open? Is the `!join` command on? The page shows both.
- **A viewer cannot join.** Look at **Who may join** and **Most viewers**. Does one of their other accounts already wait?
- **`!join` enters the giveaway.** Both use the same word. Change one of them.
- **A subscriber is not first.** They go behind other subscribers and behind anyone you put at the front with a step.

What Cuebot keeps about viewers in the queue is in [Your data](../help/your-data.md#viewer-queue).
