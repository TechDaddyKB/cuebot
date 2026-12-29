---
title: Free streaming bot for Windows, Mac and Linux
description: "The guide to Cuebot, a free stream bot for Windows, Mac and Linux: chat commands, alerts, OBS and text-to-speech for Twitch, YouTube, Kick and Rumble."
---

# Cuebot

Cuebot is a free app for your computer that does jobs on your stream for you. When something happens, like a new
follower or someone typing `!hello` in chat, Cuebot does what you told it to: post a message, switch an OBS scene,
play a sound or read a message out loud.

![Cuebot's Dashboard: what is connected and what just happened](assets/shots/start/home-dashboard.png)

It works with **Twitch, YouTube, Kick and Rumble**, and runs on **Windows, Linux and macOS**.

![Building an action in Cuebot: the Big entrance action, with three lanes that run at the same time](assets/shots/start/automation-actions.png)

!!! tip "Cuebot 1.1.1 is here: say “Hey Cuebot!”"
    Call Cuebot by its name and ask, and give it a voice of your own. See [What's new](guides/start/whats-new.md). If
    something doesn't work the way these pages say, please
    [tell us about it](https://github.com/TechDaddyKB/cuebot/issues/new/choose).

    **Coming next:** a menu that is easier to find your way in, and phone apps made for every phone and tablet. See
    [Next version](guides/start/whats-new.md#next-version).

## Who it is for

- **Streamers** who want chat commands, alerts and thank-you messages without writing code.
- **Streamers on more than one platform**, who want one app for every chat.
- **Streamer.bot users** who want the same way of working, also on Linux and Mac. Cuebot can bring your whole Streamer.bot
  setup across. See [how the two compare](https://techdaddydigital.com/cuebot/vs-streamer-bot/).

In short, on one page: [Cuebot on Linux](https://techdaddydigital.com/cuebot/linux/), [Cuebot on a Mac](https://techdaddydigital.com/cuebot/mac/) and
[text-to-speech for Kick chat](https://techdaddydigital.com/cuebot/kick-text-to-speech/).

You do not need to be good with computers. Every page here explains one thing at a time, with a stream example.

## Start here

1. [Get Cuebot](guides/start/get-cuebot.md) and [install it](guides/start/installing.md) on Windows, Linux or a Mac.
2. [Finding your way around](guides/start/finding-your-way.md): the parts of the window, and how to jump to any page.
3. [Your first five minutes](guides/start/first-five-minutes.md): sign in, connect OBS and make a `!hello` command.
4. [Connect your platforms](guides/platforms/index.md): Twitch, YouTube, Kick and Rumble.
5. [How actions work](guides/actions/how-actions-work.md): the idea behind everything in Cuebot. Like pictures? See
   [the flowchart editor](guides/actions/flowchart.md).
6. [Variables, the %words%](guides/actions/variables.md): put the viewer's name and other values into your messages.
7. [Words you will see](guides/start/glossary.md): a small dictionary for when a word is new.

Updating from an earlier version? See [What's new](guides/start/whats-new.md).

## Download

Get Cuebot from the [releases page on GitHub](https://github.com/TechDaddyKB/cuebot/releases). The newest full release
is marked **Latest**. [Where to get Cuebot](guides/start/get-cuebot.md) tells you which file to pick, and where to get the
phone app.

## What else is here

- **[Guides](guides/index.md)**: one page for each job, grouped by topic, from [chat commands](guides/chat/commands.md)
  to [overlays](guides/overlays/overlays.md), [text-to-speech](guides/sound/text-to-speech.md) and the
  [Stream Deck](guides/apps/stream-deck.md).
- **[Every page in Cuebot](guides/start/every-page.md)**: a map of the whole app, with a picture and a link to the guide
  for each page.
- **[The mod portal](guides/mods/mod-portal.md)**: let your mods help from their own browser, and approve their changes
  from your [phone](guides/mods/phone-app.md).
- **Writing code**: [C# and Python](guides/developers/writing-code.md), [Python in detail](guides/developers/python.md),
  and [using your own code editor](guides/developers/code-editors.md) (Visual Studio Code, Visual Studio, Rider,
  PyCharm…).
- **[What's experimental](guides/help/experimental.md)**: the features that have not been tried with the real app or
  service yet, or could not be confirmed.
- **[Reference](reference/index.md)**: every trigger and sub-action, with what each setting does.

## Your data stays with you

Cuebot keeps your settings and sign-ins on your own computer. It has no tracking. It only talks to a service (like
Twitch or OBS) when you connect it. When it starts, it checks for a new Cuebot version; that check sends nothing about
you, and you can turn it off (see [Updating Cuebot](guides/start/updating.md)). See [Your data and privacy](guides/help/your-data.md).

Cuebot is free and open source. It is made by [Tech Daddy Digital](https://techdaddydigital.com/cuebot/) and is not
made by, or part of, Streamer.bot, Twitch, YouTube, Kick, Rumble or OBS.
