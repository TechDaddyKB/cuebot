---
description: "Set up text-to-speech for your stream: free voices that run on your own computer, such as Piper and Kokoro, or cloud voices such as ElevenLabs."
---

# Text-to-speech

**Text-to-speech** (TTS) means the computer reads text out loud. Cuebot can read chat, thank people for follows, and
say anything your actions tell it to, like "CozyCass just followed! Welcome!". It is built in: you do not need
Speaker.bot or any other app.

!!! tip "Where to find it"
    **Audio** (left rail) › **Text to Speech**. Under **Speech** in the page list are its sub-pages: **Overview**, **Engines**,
    **Voice aliases**, **Users**, **Chat & commands**, **Filters**, **Events** and **VoiceGate & queue**. Or press
    ++ctrl+k++ and type "speech".

![Audio > Text to Speech > Overview: the speech queue, the Voices list, and the Behaviour and Output and routing cards](../../assets/shots/sound/audio-text-to-speech-overview.png)

This page sets up a voice and makes an action talk. To read chat or events out loud, see
[Reading chat and events aloud](reading-chat-aloud.md).

## 1. Pick an engine

An **engine** is the thing that makes the voice. Open the **Engines** sub-page. It has two groups of cards: **On this
computer** and **Cloud engines**.

![Audio > Text to Speech > Engines: Windows voices, eSpeak NG, Piper, Kokoro, Kitten, Matcha and VoxCPM2 on this computer, then the cloud engines](../../assets/shots/sound/audio-text-to-speech-engines.png)

### Engines on this computer

These are free and keep working without internet.

| Engine (card name) | Works on | What you need |
| --- | --- | --- |
| **Windows voices** | Windows only | Nothing. These are the voices already in Windows (the old SAPI ones and the newer OneCore ones). |
| **eSpeak NG** | Windows, macOS and Linux | Install eSpeak NG first. Windows: the installer from [eSpeak NG's GitHub page](https://github.com/espeak-ng/espeak-ng/releases) (Cuebot looks in `Program Files\eSpeak NG`). macOS: `brew install espeak-ng`. Linux: the `espeak-ng` package (for example `sudo apt install espeak-ng`; the Flatpak already has it). It sounds robotic, but it is tiny and fast. |
| **Piper** | Windows, macOS and Linux | Pick a voice and click **Download**. Quick on any computer, with the most voices and languages. |
| **Kokoro** | Windows, macOS and Linux | Click **Download**. Sounds more like a real person, but needs a faster computer. |
| **Kitten** | Windows, macOS and Linux | Click **Download**. English only. Tiny and quick, good for an older computer. |
| **Matcha** | Windows, macOS and Linux | Click **Download**. One calm English voice. |
| **VoxCPM2** | Windows, Linux and Macs with Apple silicon (M1 or newer) | Click **Install**, then make your own voice from a recording, or describe one. The most lifelike of them all, but a huge download, and it wants a strong computer. See [VoxCPM2](#voxcpm2-your-own-voice-or-a-made-up-one) below. |

Not sure? Start with **Piper**. You can have as many of them as you like, and delete the ones you don't.
See [Piper, Kokoro, Kitten and Matcha](#the-voice-library-free-voices-on-your-computer) below.

### Hear a voice before you use it

Every card can say something out loud, so you can pick with your ears.

1. Open the card of an engine. For **Piper**, **Kokoro**, **Kitten**, **Matcha** and **VoxCPM2** your voices are already
   there. For the others, click **Check** first: Cuebot asks the engine which voices it has.
2. Under **Hear a voice**, pick a voice.
3. Click **Play test**. It says "This is a test of the currently selected voice." Type something else in the box if you
   want to hear that instead. **Stop** makes it quiet.

You hear it from the same speakers, and just as loud, as when Cuebot speaks on stream, so do this before you go live.
A test with a cloud engine counts as normal use of your account with that company.

### Cloud engines

These run on the internet. They often sound nicer, but you need an account with the company, and many charge for
each letter spoken. Cuebot only sends them the text to say. They work on Windows, macOS and Linux. Your keys and
passwords are saved in Cuebot's data folder, hidden on screen (click **Show** to see one) and never written to the
log.

| Engine (card name) | What the card asks for | Where to get it |
| --- | --- | --- |
| **ElevenLabs** | **API key** | Your [ElevenLabs](https://elevenlabs.io) profile. Free accounts get a monthly number of letters. |
| **Microsoft Azure** | **Speech resource key** (`KEY 1`) and **Region** (like `eastus`) | [Azure portal](https://portal.azure.com) › your Speech service › **Keys and Endpoint**. |
| **Amazon Polly** | **Access key ID**, **Secret access key**, **Region** (default `us-east-1`) and **Default engine** (`standard`, `neural` (default), `long-form` or `generative`) | An AWS IAM user with the `AmazonPollyReadOnlyAccess` policy ([Amazon Polly](https://aws.amazon.com/polly/)). |
| **Google Cloud** | **API key**, or a **Service account JSON file** (used when no API key is set) | [Google Cloud Text-to-Speech](https://cloud.google.com/text-to-speech). Limit the API key to the Cloud Text-to-Speech API. |
| **IBM Watson** | **API key** and **Service URL** (`https://api.….text-to-speech.watson.cloud.ibm.com/instances/…`), or the **ibm-credentials.env file** IBM lets you download | [IBM Cloud](https://cloud.ibm.com) › **Text to Speech** › **Manage** › **Credentials**. |
| **Acapela Cloud** | **Account email** and **Password** | Your [Acapela Cloud](https://www.acapela-cloud.com) login. |
| **CereProc (CereVoice Cloud)** | **CereVoice Cloud email** and **Password** | Your CereVoice Cloud login. |
| **OpenAI** | **API key** (starts with `sk-`), **Model**, and optionally **How the voices should sound (optional)** | [platform.openai.com](https://platform.openai.com) › **API keys**. See [OpenAI](#openai-voices-you-can-describe) below. |
| **TTS Monster** | **API key or overlay URL** | The [TTS Monster](https://tts.monster) console: copy the API key, or paste the overlay link that contains it. |
| **UberDuck** | **API key** and **API secret** (paid plan) | [UberDuck](https://uberduck.ai) › **Account** › **API keys**. |

Paste what the card asks for, then click **Check**. Cuebot checks the engine works and lists its voices. When something
is missing, the card says what, for example "Enter the Azure Speech region (e.g. eastus)."

Acapela's own voice tags and sound codes, such as `\pau=500\` or `#LAUGH01#`, are not applied. Cuebot removes their
markers so chat can't change the voice or play sounds.

!!! note "UberDuck"
    Cuebot signs in to UberDuck with an API key **and** an API secret. UberDuck's current
    [API documentation](https://docs.uberduck.ai) only mentions a single API key, so a new UberDuck account may not
    give you a secret to paste.

!!! warning "Experimental"
    Of the engines, Piper, Kokoro, Kitten, Matcha, eSpeak NG and TTS Monster have been tried for real. **VoxCPM2** is **partly tested**: it
    spoke on Linux and on a Mac. On Windows only an old processor was tried, not an NVIDIA graphics card. **OpenAI**, **ElevenLabs**,
    **Microsoft Azure**, **Google Cloud**, **Amazon Polly**, **IBM Watson**, **Acapela Cloud**, **CereProc** and
    **UberDuck** are built and tested with pretend services, but not yet with a real account. OpenAI's
    old voices were tried for real before OpenAI replaced them; the new model was not tried with a real key yet. See
    [What's experimental](../help/experimental.md).

### Piper, Kokoro, Kitten and Matcha: free voices on your computer { #the-voice-library-free-voices-on-your-computer }

These four engines make voices on your own computer. They need no account, cost nothing, and keep working without
internet. Each one has its own card on the **Engines** sub-page, so you only get the ones you want:

- **Piper** has the most voices, from [Piper's voice collection](https://huggingface.co/rhasspy/piper-voices). It also
  speaks Piper voices from other places, such as GLaDOS.
- **Kokoro** is one download with many voices inside. The six-language ones speak English, Spanish, French, Hindi,
  Italian and Brazilian Portuguese; each voice uses its own language.
- **Kitten** has small English voices in three sizes.
- **Matcha** has one English voice.

To get a voice:

1. Open the card you want, for example **Kokoro**.
2. Pick a voice under **Download a voice**. On the **Piper** card, click **Show voices** first, and type your language
   in the small box (for example `English` or `Spanish`) to make the list shorter.
3. Click **Download**. The first time, Cuebot also gets the **voice engine**: the small program that does the speaking
   (about 50 to 65 MB). All four cards share it, so you only wait for it once.
4. Click **Test** next to your new voice to hear it. It is now in every voice picker, so you can use it in a
   [voice alias](#2-make-a-voice-alias).

Bigger voices sound a little better; smaller ones are quicker. If the voice engine ever breaks, click **Repair voice
engine** on any of the four cards.

!!! note "Languages"
    For Kokoro's languages other than English, Cuebot turns the text into sounds with espeak-ng, so how good they sound
    varies. Kokoro's Japanese and Mandarin voices are left out, and so are Matcha voices that read from a word list (the
    Chinese ones), because Cuebot cannot turn text into their sounds.

**Voices you already have.** Click **Import voice...** on any of the four cards and pick one of these. Cuebot works out
which kind it is and puts it on the right card:

- a Piper voice: its `.onnx` file together with its `.onnx.json` file (picking the `.onnx` is enough when the
  `.json` is next to it), or
- a voice package from [sherpa-onnx](https://k2-fsa.github.io/sherpa/onnx/tts/all/index.html): a `.tar.bz2` or `.tar.gz` file, such as `vits-piper-en_US-glados-high.tar.bz2`,
  `kokoro-int8-multi-lang-v1_0.tar.bz2`, `kitten-nano-en-v0_8-int8.tar.bz2` or `matcha-icefall-en_US-ljspeech.tar.bz2`.
  Matcha voices also need a *vocoder*, which sherpa-onnx publishes separately: Cuebot downloads it
  (`hifigan_v2.onnx`, 4 MB) and puts it with the voice.

Cuebot unpacks the voice, checks it, and puts it in a folder of its own inside the voices folder. Tick **Move the files
instead of copying them** to delete the originals afterwards; they are only deleted once the voice is in the voices
folder, so a refused import never loses them. Cuebot refuses packages that hold no voice, or that try to write outside
their folder.

**The voices folder.** Click **Open voices folder** to see it: one folder per voice. You can also copy a voice folder
in, or delete one, by hand. Cuebot notices within a second or two, without a restart.

Each voice under **Your voices** shows what it is and what speaks it. If a voice can't speak, a red line under it says
why, for example **needs Cuebot's voice engine** or **uses a phonemizer Cuebot does not have**. Some voices contain
many speakers, such as `en_GB-vctk-medium` or Kokoro's; each speaker shows up as its own voice. To remove a voice,
click **Delete** next to it.

!!! note "Where the voice engine and the voices come from"
    The voice engine is [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx), running in its own copy of Python inside
    your Cuebot data folder. It turns text into sounds with espeak-ng, through
    [piper-phonemize](https://github.com/csukuangfj/piper-phonemize), so you do not need to install eSpeak NG for it.
    Cuebot checks every file after downloading it and throws away anything that doesn't match. Each voice has its own
    licence, listed in its model card; most allow streaming.

!!! tip "Coming from Cuebot 1.1.0"
    These voices used to share one card, called **Voice library**. Your voices are all still there, each on the card of
    its own kind, and your voice aliases follow them by themselves.

!!! tip "Coming from Cuebot 1.0.6 or earlier"
    Your Piper voices move to the **Piper** card by themselves, so you don't download them again. The Piper program
    you got then keeps speaking them until you click **Get voice engine**. Voices rebuilt in November 2026 for a newer
    Piper (most medium English voices, for example `en_US-amy-medium`) need the voice engine: without it, they say so
    instead of crashing Piper.

Cuebot changes the pitch of these voices itself. The speed stays the same.

### VoxCPM2: your own voice, or a made-up one

[VoxCPM2](https://github.com/OpenBMB/VoxCPM) can do two tricks. Play it a few seconds of someone talking, and it
talks like them. Or tell it "a cheerful old man with a deep voice", and it makes that voice up. It can also change
its mood, like whispering or being very excited. It is free, needs no account, and everything happens on your own
computer: your recordings and texts are never sent anywhere.

![The VoxCPM2 card once it is installed: Make a voice, Your voices, Runs on, and Hear a voice](../../assets/shots/sound/card-speech-voxcpm2.png)

The catch: it is **big**. Nothing of it is on your computer until you ask for it.

| Your computer | Download | How quick |
| --- | --- | --- |
| Windows or Linux with an **NVIDIA graphics card** | 8 to 9 GB | Quick. It uses about 6 GB of the card's memory, and your game wants some too. |
| A Mac with an M chip | about 5 GB | Slow: with an M chip and 16 GB of memory, a normal line takes 9 to 15 seconds. It uses about 10 GB of memory, so there is little left for a game. |
| Windows or Linux **without** one | about 5 GB | Slow: on a strong computer it thinks about 8 seconds before a short sentence. One from 2015 needs a minute or two, so it is no good for a stream. Cuebot gives up on a line after 5 minutes. It uses 5 to 9 GB of memory. |

Keep about twice the download free on your disk while it installs. Not sure your computer is strong enough? Use
**Piper** or **Kokoro**. They are small and quick.

**Install it**

1. Open the **VoxCPM2** card.
2. Under **Install VoxCPM2**, leave the first choice. Cuebot puts the one that fits your computer best on top.
3. Click **Install** and go make a snack. If your internet stops halfway, click **Install** again: it goes on where it
   was.

**Copy a voice from a recording**

1. Make a clear recording of one person talking, 5 to 15 seconds long. No music, no noise, no second person. It copies
   *how* you talk too, so talk the way the voice should sound.
2. Type a **Name**, like `My voice`.
3. Tick **It is my own voice, or I have permission to use it**.
4. Click **From a recording...** and pick the file.

!!! warning "Only copy a voice when that person said yes"
    Copying someone's voice without asking is not okay, and it is against the law in many places. That goes for friends,
    other streamers and famous people. Is the voice not yours? Tell your viewers it is a computer.

**Make up a voice**

1. Type a **Name**.
2. In the box below it, say how the voice should sound, like `A cheerful old man with a deep voice`.
3. Click **From this description**.

This voice belongs to nobody. Every try sounds different: if you don't like it, click **Delete** and try again.

Your voices are listed under **Your voices**. Click **Test** to hear one. They are in every voice picker too, so you
can use them in a [voice alias](#2-make-a-voice-alias).

**Styles.** A style is a mood: `neutral`, `grateful`, `hype`, `playful`, `whisper`, `deadpan` or `laugh`.

- The list next to your voice is its usual style.
- **Speaking style** in a voice alias changes it for that alias, and **Style** in a
  [Speak step](#3-make-an-action-talk) changes it for just that line. So a raid can be `hype` and a tip `grateful`.
- For an even better mood, record it. When you pick the files for **From a recording...**, pick more than one and name
  them after the style: `neutral.wav`, `hype.wav`, `whisper.wav`.

Viewers can't change the style. Words in (round brackets) are simply read out.

**When it can't speak.** A game can use all the memory of your graphics card. Pick a voice alias under **If it cannot
speak, use**, and that one reads the line instead. Only its voices on your own computer are used, never a cloud voice,
so your viewers' words stay with you.

**Quick or light?** Normally VoxCPM2 loads with the first line, which takes from ten seconds to a minute, and gives the
memory back after 10 quiet minutes.

- **Load now** gets it ready before you go live. **Free memory** gives the memory back, for example before a game.
- **Keep it ready: load VoxCPM2 when Cuebot starts** makes every line quick, but keeps the memory in use.
- **Runs on** picks the part of your computer that does the work, for example your second graphics card.

**Remove it.** Click **Remove** to get the disk space back. Your voices stay for when you install it again. They are in
your [backups](../help/backups.md) too; VoxCPM2 itself is not, since Cuebot can download it again.

??? note "For people who train their own voices"
    Did you train VoxCPM2 on a voice yourself? Click **Add adapter...** next to the voice, and pick the
    `lora_config.json` and `lora_weights.safetensors` that came out. Cuebot copies both and checks that they work.
    **Remove adapter** goes back to copying the voice from its recording. Most people don't need this.

    VoxCPM2 runs in its own copy of Python, in the `voxcpm` folder of your data folder. Cuebot checks every file after
    downloading it. Your voices are in the `voxcpm-voices` folder.

### OpenAI: voices you can describe

OpenAI's voices are natural and you can tell them *how* to talk, like "cheerful and a bit fast" or "whisper like a
secret". It costs a little money: reading a normal chat message out loud costs a fraction of a cent.

1. Go to [platform.openai.com](https://platform.openai.com), sign in, open **API keys** and make a new key. You need
   to add a little credit (billing) to your OpenAI account first.
2. In Cuebot, on the **OpenAI** card, paste the key into **API key**.
3. Leave **Model** on `gpt-realtime-2.1-mini`. It is the only choice.
4. Optional: type how the voices should sound into **How the voices should sound (optional)**. In a voice alias, pick
   a **Speaking style** to change it for just that alias: Cheerful, Calm, Excited, Sad, Serious, Whispering, Spooky,
   Like a sports announcer or Like a pirate.
5. Click **Check** to see the 10 voices: Alloy, Ash, Ballad, Cedar, Coral, Echo, Marin, Sage, Shimmer and Verse.

!!! note "Why the model changed"
    OpenAI retired its old voice models (`gpt-4o-mini-tts`, `tts-1` and `tts-1-hd`) on 6 January 2027, so Cuebot now
    uses `gpt-realtime-2.1-mini`, the model OpenAI names as the replacement. You don't need to change anything: a
    saved old model is read as the new one. The old voices Fable, Nova and Onyx don't exist in the new model, so an
    alias that used one of them speaks with Alloy. Pick another voice for it if you like. The fastest **Rate** is now
    1.5 times normal speed.

If OpenAI says no, Cuebot tells you why: "the API key is wrong or was revoked" (a 401 answer), "this key's project may
not use the Realtime API" (403), or "too many requests or no credit left" (429).

## 2. Make a voice alias

A **voice alias** is a nickname for a voice and its settings, like "Narrator" or "Robot". Your actions use the alias,
not the voice itself. Later you can change the voice behind "Narrator", and every action that uses it changes too.

![Audio > Text to Speech > Voice aliases, with Default alias, Highlighted messages alias and the + Alias button](../../assets/shots/sound/audio-text-to-speech-voice-aliases.png)

1. Open the **Voice aliases** sub-page and click **+ Alias**.
2. Give it a **Name**, like `Narrator`.
3. Under **Voices**, click **+ Voice** and pick a voice. (Add more than one and Cuebot picks between them by
   **Weight**.)
4. Choose an **Output device** (speaker) if you do not want your normal one.
5. Click **Test voice**.

At the top, **Default alias** is used whenever an action does not name an alias (or names one that does not exist).
**Highlighted messages alias** speaks Twitch channel-point "highlight my message" messages.
With no **Default alias** chosen, Cuebot takes the first alias you made yourself.

| Setting | What it does | Default |
| --- | --- | --- |
| **Volume** | How loud the voice is, 0 to 100 percent. | 100 |
| **Rate** | How fast it talks. 0 is normal, below 0 is slower, above 0 is faster. | 0 |
| **Pitch** | How high or deep it sounds, like a chipmunk or a giant. | 0 |
| **Speaking style** | The mood, like cheerful or sad. Only some voices offer this (VoxCPM2, OpenAI, and some Azure voices). | none |

Who changes the pitch:

- For Windows voices, Piper, Kokoro, Kitten, Matcha, VoxCPM2 and OpenAI, Cuebot changes the pitch itself. So it works
  with every one of them, including the newer Windows voices such as "Microsoft Ana Online".
- eSpeak NG, Azure, Google, Watson and CereProc change it themselves. Amazon Polly only does it for `standard` voices.
  ElevenLabs has no pitch: the slider changes its *stability* instead.
- UberDuck and TTS Monster can't change pitch. For those voices the slider is switched off, and a note says so.

## 3. Make an action talk

Add the **Speak** sub-action to any action (**+ Add step** › **Speech** › **Speak**).

| Setting | What it does | Default |
| --- | --- | --- |
| **Voice alias** | Which alias to use. | empty (the default alias) |
| **Text** | What to say, like `%user% just followed! Welcome!` It can have several lines. | empty |
| **Style** | The mood for just this line, like `hype`. Only for voices that have styles. | empty (the alias's own) |
| **Speed**, **Pitch**, **Volume** | Use whole numbers or variables. Speed and pitch go from -10 to 10, volume from 0 to 100. | empty (the alias's own) |
| **Wait until spoken** | Ticked: the next step waits until the voice is done. | unticked |
| **Silent (render to a file only)** | Ticked: nothing is played; the speech is only made into a sound file. The step then gives `%speechFile%` (where the file is) and `%duration%` (how long it is, in milliseconds), for example to play it later or send it elsewhere. | unticked |
| **Apply filters (bad words, links, length)** | Ticked: the text goes through a [filter profile](#filters) first. | unticked |
| **Filter profile** | Which filter profile to use when filters are on. | empty (the Default profile) |
| **Priority** | Higher numbers are spoken before lower ones in the queue. | 0 |

!!! warning "Viewers' text in a Speak step is not filtered unless you tick it"
    If your **Text** has something a viewer wrote (like `%message%` or `%rawInput%`), tick **Apply filters (bad words,
    links, length)**. Otherwise bad words and links are read out as written.

The **Thank new followers** example action already uses **Speak**.

### More speech steps

| Sub-action | What it does |
| --- | --- |
| **Stop current speech** | Stops the text being read now. |
| **Speak next in queue** | Reads the next waiting text (handy while speech is paused). |
| **Clear speech queue** | Throws away every waiting text. |
| **Pause or resume text-to-speech** | **Mode**: Pause, Resume or Toggle. |
| **Set speech enabled** | Turns all speech on or off. |
| **Set event speech** | Turns reading events (follows, subs, raids...) on or off. |
| **Set voice alias** | Changes which alias is used for chat, events, the default or highlighted messages. |
| **Set user voice** | Gives one viewer their own alias (empty resets it). |
| **Stop user's speech** | Throws away one viewer's waiting texts and stops the one being read. **Speak** steps in actions that viewer started count too. |
| **Activate VoiceGate profile** | Switches to another VoiceGate profile. |

All of them, with their settings: [Speech sub-actions](../../reference/sub-actions/speech.md). The triggers **Speech
started**, **Speech finished** and **Speech state changed** are in [Speech triggers](../../reference/triggers/speech.md).

## Voices from another bot

The [report about another bot](../start/moving-from-mix-it-up.md) says which voice will
speak for each of your old voices.

- Steps that used the same voice share one voice alias, named **Imported ...**. Change the alias, and they all change.
- Renaming an imported alias keeps its steps linked. If you delete it, those steps stop speaking until you choose another voice. They never switch to your default voice on their own.
- Cuebot looks for a voice on your computer with the same language first, then a woman's or man's voice. **Listen** plays a sample on your computer. Your stream may pick up the sound.
- It never downloads a voice by itself. If a better one exists, it says how big the download is.
- Online voices need your own key on the **Engines** page. Cuebot never copies keys. When you approve and enable the action, the service receives the text and may charge you.
- If you agree to use a local voice while a key is missing, the online voice takes over when you add the key.
- Without any voice on the computer, the step stays off until you add one.

## Filters

![Audio > Text to Speech > Filters: which profile applies, and a filter profile with bad words, links, emotes and ignore rules](../../assets/shots/sound/audio-text-to-speech-filters.png)

**Filters** clean up what viewers write before it is spoken: swap or skip bad words, links and emotes, and limit very
long messages and "loooooool". Open the **Filters** sub-page. You can make different filter profiles (**+ Profile**)
and, on the **Which profile applies** card, pick one for **Chat messages** and one for **Events (viewer-written
parts)**. A **Speak** step can pick its own. The **Replacements** card swaps a piece of text for another in everything
that is spoken. **Voice ignore profiles** lists voices and languages that are never picked as a random voice.

## The queue and VoiceGate

Texts are spoken one after another, like a line at a shop. The **Overview** sub-page shows what is speaking now
(**NOW SPEAKING**), and below it two tabs: **Queue** (what is waiting) and **Spoken** (what was read this session).

| You want | Do this |
| --- | --- |
| A break from the voice | Click **Pause**. The text being read finishes first, then the rest waits. |
| The voice to carry on | Click **Play**. |
| To skip the text being read | Click **Skip**. |
| To throw away everything waiting | Click **Clear**. |
| To go through the line one text at a time | Click **Pause**, then **Speak next** for each text. |
| To throw away one waiting text | Click **Skip** under that text. |
| To throw away all of one viewer's waiting texts | Click **Stop user** under one of them. What they write later is read again. |
| To never hear a viewer's chat again | Click **Mute user** under one of their chat texts. It also throws away what they have waiting. |

**Mute user** ticks **Ignored** for that viewer on the **Users** sub-page. Untick it there to hear them again. Events,
like their follow or raid, are still announced.

The label beside **Speech queue** says what speech is doing: **Idle** (nothing to read), **Speaking**, **Paused**,
**Held while you talk** (VoiceGate waits for you), or **Speech is off**.

On the same sub-page, the **Behaviour** card has **Speech enabled** (turning it off stops the current text and clears
the queue) and **Speak events (follows, subs, raids...)**. The **Output and routing** card sets the master volume and
the **Output device** every alias without its own device plays through.

![Audio > Text to Speech > VoiceGate & queue: the VoiceGate and Queue cards](../../assets/shots/sound/audio-text-to-speech-voicegate-queue.png)

**VoiceGate** (on the **VoiceGate & queue** sub-page, card **VoiceGate**) waits while *you* are talking into your
microphone, so the computer voice does not talk over you. Click **+ Profile**, pick your **Microphone**, then choose
the profile under **Active profile** (**Off** turns VoiceGate off). The **Queue** card sets **Most texts waiting (0:
unlimited)**, what happens **When the queue is full** (drop the newest or the oldest message), and an optional folder
where every spoken text is saved as a sound file.

## Something wrong?

| What you see | What to do |
| --- | --- |
| **eSpeak NG** says "espeak-ng is not installed or not on PATH." | Install eSpeak NG (see the table above) and restart Cuebot. |
| **Windows voices** says "Windows voices are only available on Windows." | Use Piper, Kokoro or eSpeak NG on macOS and Linux. |
| **VoxCPM2** says there is not enough memory | Close the game or app that uses your graphics card, pick something else under **Runs on**, or pick a voice under **If it cannot speak, use**. |
| **VoxCPM2** is slow | It is using your processor. That is normal without an NVIDIA card or a new Mac; use **Piper** or **Kokoro** for quick lines. |
| A cloud card says "Enter … in the speech settings." | Fill in every box the card asks for, then click **Check**. |
| A voice under **Your voices** has a red line, like **needs Cuebot's voice engine** | Click **Get voice engine** (or **Repair voice engine**). |
| The **Pitch** slider is greyed out | The alias uses UberDuck or TTS Monster, which can't change pitch. |
| Viewers' bad words are read out by a **Speak** step | Tick **Apply filters (bad words, links, length)** in that step. |
| An old OpenAI alias sounds different | OpenAI replaced its voices; Fable, Nova and Onyx became Alloy. Pick another voice in the alias. |

### Silent on Linux?

Install `espeak-ng` for the free voice. If there is still no sound, see [Linux](../help/linux.md#sound-and-speech).
