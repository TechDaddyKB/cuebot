# Chat and community

These features give your viewers something to do: type commands, collect points, spend them, win giveaways, vote in
polls and save funny quotes. They work on **every platform** at once.

!!! tip "Where to find it"
    **Chat** (left rail). Or press ++ctrl+k++ and type
    the page name, like "points".

## What's in here

- [Chat](chat-page.md): the chat of every platform in one list, the send box, Activity, the side tabs and **Chat
  options** (display, highlights, quick actions, emotes).
- [Chat commands](commands.md): make `!words` your viewers type to start an action.
- [Points](points.md): your own channel money that viewers earn by watching and chatting.
- [Games and commands](games-and-commands.md): `!points`, leaderboards, linking accounts for points, and games like
  `!gamble`, all answered by Cuebot itself.
- [Viewer queue](viewer-queue.md): let viewers line up to play with you.
- [Giveaways](giveaways.md): let viewers enter in chat and draw a winner.
- [The store](store.md): let viewers spend points on things you offer.
- [Polls and predictions](polls-and-predictions.md): let chat vote, or bet points on what happens.
- [Quotes](quotes.md): save funny things said on stream and bring them back.
- [Credits](credits.md): a thank-you list that scrolls at the end of your stream.
- [Top spenders](top-spenders.md): see and show who supported you the most.
- [Stream data](stream-data.md): the latest follower, sub and tip and the totals your overlays show, and how to fix them.
- [Users and groups](users-and-groups.md): the viewers Cuebot knows, and groups that get special rights.
- [Moderating your chat](moderation.md): delete, time out, ban, warn and chat modes on every platform, and the mod log.
- [Auto-moderation](auto-moderation.md): rules that keep bad words, links and spam out by themselves, with strikes.
- [Linked accounts and linked bans](identity-links.md): mark that one viewer's accounts on several platforms are one
  person, for moderation (off by default).

!!! note "Two kinds of linking: they do different things"
    Cuebot has two features that are both called "linked accounts". They share nothing.

    | | Linking for points | Identity links for moderation |
    | --- | --- | --- |
    | What it does | Puts a viewer's accounts in **one points wallet** | Records that accounts are **one person**, so a ban can cover all of them |
    | Who starts it | The viewer, with `!linktwitch`, `!linkkick`, `!linkyt` or `!linkrumble` | You or a mod, or the viewer with `!link CODE` |
    | On at first? | Yes | No |
    | Where in the app | **Community** › **Games & Commands** › sub-page **Linked accounts** | **Chat** › **Chat** › tab **Chatter**, part **LINKED ACCOUNTS** |
    | Read more | [Linking accounts for points](games-and-commands.md#linking-accounts) | [Linked accounts and linked bans](identity-links.md) |

    Linking for points does nothing for bans. Identity links do nothing for points.

## What answers in chat, and what stays quiet

Some features write in your chat by themselves. Others never do, and viewers may think they are broken:

| Feature | Answers in chat? |
| --- | --- |
| [Games and commands](games-and-commands.md) (`!points`, `!gamble`…) | Yes, with the replies you set |
| [Chat commands](commands.md) with a **Reply** | Yes |
| [Giveaways](giveaways.md) | Only **Announce winners in chat**. Nobody is told "you're in". |
| [The store](store.md) | **Never**, not for a purchase and not for a refusal |
| [Polls and predictions](polls-and-predictions.md) (Cuebot's own) | **Never**: not the start, not a vote, not the result |

To make a quiet feature talk, make an action with its trigger (like **Store item redeemed**) and a **Send chat
message (any platform)** step. Each page shows how.
