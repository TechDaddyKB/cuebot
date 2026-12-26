---
description: "Control your stream with your voice: say your own phrases or “Hey Cuebot” to switch scenes, make a clip or run an action, on Windows, Mac and Linux."
---

# Voice Control

Voice control lets you *talk* to Cuebot, with your hands still on the game. There are two ways:

- **Say the wake word and ask.** "Hey Cuebot, start recording." "Hey Cuebot, how many viewers do I have?" Cuebot does
  it, or answers you out loud.
- **Say a phrase of your own.** "Start the countdown" runs the action you made for it. No wake word needed.

!!! tip "Where to find it"
    **Audio** (left rail) › **Voice Control**. The page has four tabs: **Wake word**, **Commands**, **Settings** and **Log**. Or press
    ++ctrl+k++ and type "voice control".

![Audio > Voice Control: Start Listening and Stop Listening at the top, and the Wake word tab with its first two cards](../../assets/shots/sound/audio-voice-control.png)

## Hey Cuebot: the wake word

A wake word is a name you call, so Cuebot knows you are talking to it and not to your viewers. Like calling a dog: it
only comes when it hears its name.

1. On the **Wake word** tab, click the **Wake word** card to open it, and switch it on.
2. If it says one thing is missing, click **Download**. That gets the file that lets Cuebot understand speech, once.
3. Click **Start Listening** at the top of the page.
4. Say: **"Hey Cuebot, what time is it?"**

Cuebot tells you the time. You can also say only "Hey Cuebot", wait for its "Yes?", and then ask.

No microphone at hand? Open the card **Try it**, type what you would say and click **Ask**. It does the same thing, for real:
"start recording" starts recording.

![The Try it card: two questions that were asked, and what Cuebot answered](../../assets/shots/sound/audio-voice-control-try.png)

### Who answers

Cuebot goes down this list and stops at the first that fits:

1. **Your own voice commands** (the **Commands** tab).
2. **What it can do already**: the things in the list below.
3. **Your actions**, by name. An action called "Hug"? Say "Hey Cuebot, hug" or "Hey Cuebot, run hug".
4. **The assistant**, if you have [set up an AI](../ai/assistant.md). It gets everything else, like "who has the most
   points?" or "what is a good name for a cat?".

No AI? Then the first three still work, and Cuebot says so when it does not know something.

### What it can do already

No AI needed. Every one can be switched off, and you can change the words, on the card **What it can do already**.

| Say "Hey Cuebot" and… | What happens |
| --- | --- |
| "what time is it", "what day is it" | It tells you. |
| "how long have I been live" | It asks OBS, or Twitch. |
| "how many viewers do I have" | It adds up your platforms. |
| "clip that", "set a marker" | Makes a Twitch clip or a stream marker. |
| "start recording", "stop recording", "save the replay" | OBS does it. |
| "go live", "end the stream" | It asks "yes or no" first. Say yes, and OBS does it. |
| "switch to gaming" | Changes the OBS scene. You say the name of your scene. |
| "mute my mic", "unmute my mic" | Mutes a sound in OBS. You can say the name of any sound. |
| "run hug" | Runs your action called "Hug". |
| "stop talking" | Cuebot goes quiet, even in the middle of a sentence. |
| "stop listening" | Turns the microphone off for Cuebot until you click **Start Listening** again. |
| "what can you do" | It names a few examples. |

### Your own functions

Want "Hey Cuebot, party time" to do something? Make an [action](../actions/index.md) and call it "Party time". That
is all. If you want to say something else than its name, make a command on the **Commands** tab and use the trigger
**Voice Control › Command**.

### The settings

**Wake word** card:

| Setting | What it does | Default |
| --- | --- | --- |
| **Wake word** | On: Cuebot does what you say after the wake word. | off |
| **What you say first** | Your wake word. Put a comma between several. Two words or more are best: one short word is easily said by accident. | `Hey Cuebot, OK Cuebot` |
| **Start listening when Cuebot starts** | No need to click **Start Listening** every time. | unticked |
| **My voice commands need the wake word too** | Ticked: the commands on the **Commands** tab only run after the wake word. | unticked |
| **Do not listen for it while Cuebot talks** | A viewer's message that is read out could say "Hey Cuebot". This stops that. "Stop talking" still works. With headphones you can untick it. | ticked |
| **After the wake word alone, wait … seconds, and say …** | How long you have to ask, and what Cuebot says so you know it heard you. | 8, "Yes?" |

**Questions and answers** card:

| Setting | What it does | Default |
| --- | --- | --- |
| **Let the assistant answer questions** | Things Cuebot can't do by itself go to your AI. The dot shows whether one is ready. | ticked |
| **Let it do things too, not only answer** | Unticked, the AI can only look things up. Ticked, it can also run actions, start polls and more. Before something risky, like writing in chat, it asks you out loud and waits for your "yes". Once it has read something from your viewers, like chat, it asks before *everything* it does, because a viewer could try to give it orders. | unticked |
| **Read answers out loud** | Uses the voices of the [Text to Speech page](text-to-speech.md). Unticked, answers only show under **Try it**. | ticked |
| **Also say so when something is done** | "Recording." after "start recording". | ticked |
| **Voice** | Which of your voices answers. | Default voice |

!!! warning "Your viewers may hear the answers"
    Answers are read aloud like any other speech. If your stream picks up your computer's sound, your viewers hear them.

!!! note "What leaves your computer"
    Your voice never does. Cuebot turns it into words on your own computer. Only when you ask something Cuebot can't do by
    itself, *and* you have set up an AI, do the **words** of that one question go to that AI. Untick **Let the assistant
    answer questions** and nothing goes out at all.

## The two engines

Two engines can understand you. Both listen on your own computer: the sound is never sent to the internet. Only the
Whisper model is downloaded once, from Hugging Face.

| Engine (as the list shows it) | Works on | What you need |
| --- | --- | --- |
| **Whisper (local)** | Windows, macOS 15 or newer, and Linux | A Whisper model, downloaded once in Cuebot (about 30 MB to 575 MB). |
| **Windows Speech Recognition (Windows only)** | Windows only | A speech recognition language installed in Windows. Microsoft is replacing Windows Speech Recognition with Voice Access on Windows 11, so new PCs may have no language for it. Use Whisper if it is missing. It has never heard the word "Cuebot", so the wake word works best with Whisper. |

## Your own voice commands

1. Click the **Settings** tab. On the **Listening** card, pick your microphone under **Audio Input Device**.
2. On the **Recognition engine** card, pick **Whisper (local)** (or **Windows Speech Recognition (Windows only)**).
3. Using Whisper? On the **Whisper model** card, pick a model and click **Download**. If you speak English, pick an
   **(English)** model: they are better at English.
4. Click the **Commands** tab and click **Add**. Type a **Name** and, under **Command**, what to say, like
   `start the countdown`.
5. Click **Start Listening** at the top of the page.
6. Go to **Automation > Actions**, make an action, click **+ Add trigger** and pick **Voice Control › Command**. Choose your
   voice command.

Say the phrase. The action runs.

![Audio > Voice Control > Commands: one command, called Countdown](../../assets/shots/sound/audio-voice-control-commands.png)

![Audio > Voice Control > Settings: the Listening, Recognition engine and Whisper model cards](../../assets/shots/sound/audio-voice-control-settings.png)

## The Commands tab

The list has **Add**, **Duplicate**, **Delete**, and **↑** / **↓** to change the order. Each command has:

| Setting | What it does | Default |
| --- | --- | --- |
| **Name** | A name to find it by in the trigger. | empty |
| **Command** | What to say, like `start the countdown`. | empty |
| **Location** | **Exact**: the phrase on its own, with a pause before and after. **Start**: what you say begins with it, and the rest becomes `%spokenTextInput%` (say "shout out Night Owl" and the action gets "Night Owl"). **Anywhere**: the phrase can be anywhere in a sentence. | Exact |
| **Stop After** | Runs the command the moment the phrase is heard, even while you are still talking, and does not check the other commands. | unticked |
| **Override Global confidence** | Gives this command its own **Confidence Threshold** (how sure Cuebot must be that it heard right). | unticked |

## The Settings tab

**Listening** card:

| Setting | What it does | Default |
| --- | --- | --- |
| **Auto Start Listen (when Cuebot starts)** | No need to click **Start Listening** every time. | unticked |
| **Audio Input Device** | Your microphone. You can change it while listening. **Refresh** looks for new ones. The same list is used by Speech › VoiceGate. | Default |
| **Confidence Threshold** | Phrases Cuebot is less sure of than this are ignored. Raise it if Cuebot hears commands you didn't say. | 50 % |
| **Match tolerance** | How many letters may differ (0 = exact words). Raise it if Cuebot misses commands you did say. | 20 % |
| **Log Speech to Text Dictation** | Writes everything it understood into the log file. | unticked |

**Recognition engine** card:

| Setting | What it does | Default |
| --- | --- | --- |
| Engine | **Whisper (local)** or **Windows Speech Recognition (Windows only)**. | Whisper (local) |
| **Locale** | The language you speak, like `en-US`. Empty uses your computer's language. With Whisper you can type `auto` to let it detect the language. | empty |

**Whisper model** card (only for Whisper):

| Setting | What it does | Default |
| --- | --- | --- |
| Model | **Tiny**, **Base**, **Small** or **Medium**, each as **(English)** or **(multilingual)**, or **Large v3 Turbo (multilingual)**. Bigger models understand better but are slower; Small and up want a fast processor or a graphics card. | **Base (English)** if your computer's language is English, otherwise **Base (multilingual)** |
| **Download** / **Cancel download** / **Delete model** | Gets the model once (Cuebot checks the file is not damaged), stops a download, or frees the disk space again. | |
| **Use a GPU runtime when one is installed** | Makes Whisper faster on a graphics card (CUDA or Vulkan). Otherwise the processor is used. | unticked |
| **Interim results** | Lets **Stop After** commands react while you are still talking. Uses more processor. | ticked |
| **Hint the command phrases to Whisper** | Helps Whisper spell your phrases the way you wrote them. | ticked |

## The Log tab

The **Log** tab shows live what the engine understood (kept in memory only). **Clear** empties it.

## Triggers and steps

- **Voice Control › Command** runs when you say one of your commands. **Voice Control › Dictation** runs for
  everything Cuebot understands, for actions that listen to all you say. See
  [Voice Control triggers](../../reference/triggers/voice-control.md).
- **Voice Control › Wake Word** runs when you say the wake word: play a small sound, or show on your overlay that
  Cuebot is listening. **Voice Control › Answer** runs when Cuebot has answered: show `%voiceAnswer%` on your overlay.
- **Listen for a Request** is a step that lets you ask without the wake word. Put it in an action with a
  [hotkey](../actions/hotkeys.md) or a Stream Deck button: press, then talk.
- Steps to start and stop listening, switch a command on or off, or change the microphone:
  [Voice Control sub-actions](../../reference/sub-actions/voice-control.md).

## Something wrong?

| What you see | What to do |
| --- | --- |
| Cuebot does not react to "Hey Cuebot" | Is the page saying **Listening** at the top? Look at the **Log** tab: it shows what Cuebot heard. If it writes your wake word in a strange way, add that after a comma under **What you say first**, or pick a bigger Whisper model. |
| It reacts when you did not call it | Choose a longer wake word, or raise **Confidence Threshold** on the **Settings** tab. |
| You say "yes", but it does not count | Something was being read out at that moment. Cuebot can't tell your "yes" from one in a viewer's message, so it ignores it. Say it again when it is quiet, or click **Yes** on the card **Try it**. |
| "I don't know that one." | Cuebot has nothing with those words, and no AI is ready. Say "what can you do" for examples, or [set up an AI](../ai/assistant.md). |
| It answers, but you hear nothing | Is **Read answers out loud** ticked? Then check your voice on the [Text to Speech page](text-to-speech.md). |
| "I can't see any scenes. Is OBS connected?" | Connect [OBS](../apps/obs.md) first. |
| "No audio input backend is available, so voice control cannot listen." | Cuebot found no way to use a microphone on this computer. Check that a microphone is connected and allowed for apps, then restart Cuebot. |
| "The whisper.cpp native library could not be loaded." | The rest of the message says what is missing. Windows: install the Microsoft Visual C++ 2015-2022 Redistributable (x64). Mac: Whisper needs macOS 15 or newer. Linux: it needs glibc 2.34 or newer, libstdc++ and libgomp (the `libgomp1` or `gcc-libs` package). |
| "Windows Speech Recognition only exists on Windows. Use Whisper." | Pick **Whisper (local)**. |
| "No Windows speech recognition language is installed" | Add one in Windows under **Settings › Time & language › Speech**, or use **Whisper (local)**. |
| Commands you didn't say run | Raise **Confidence Threshold**, or lower **Match tolerance**. |
| Commands you said are missed | Lower **Confidence Threshold**, raise **Match tolerance**, try a bigger model, or check the **Log** tab to see what Cuebot heard. |
