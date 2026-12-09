# Voice Control

Voice control lets *you* say a phrase, and Cuebot runs an action. For example, say "start the countdown" to start a
countdown, with your hands still on the game.

!!! tip "Where to find it"
    **Audio** (left rail) › **Voice Control**. The page has three tabs: **Commands**, **Settings** and **Log**. Or press
    ++ctrl+k++ and type "voice control".

![Audio > Voice Control: Start Listening and Stop Listening at the top, and the Commands, Settings and Log tabs](../../assets/shots/sound/audio-voice-control.png)

Two engines can understand you. Both listen on your own computer: nothing you say is sent to the internet. Only the
Whisper model is downloaded once, from Hugging Face.

| Engine (as the list shows it) | Works on | What you need |
| --- | --- | --- |
| **Whisper (local)** | Windows, macOS 15 or newer, and Linux | A Whisper model, downloaded once in Cuebot (about 30 MB to 575 MB). |
| **Windows Speech Recognition (Windows only)** | Windows only | A speech recognition language installed in Windows. Microsoft is replacing Windows Speech Recognition with Voice Access on Windows 11, so new PCs may have no language for it. Use Whisper if it is missing. |

## Set it up

1. Click the **Settings** tab. On the **Listening** card, pick your microphone under **Audio Input Device**.
2. On the **Recognition engine** card, pick **Whisper (local)** (or **Windows Speech Recognition (Windows only)**).
3. Using Whisper? On the **Whisper model** card, pick a model and click **Download**. If you speak English, pick an
   **(English)** model: they are better at English.
4. Click the **Commands** tab and click **Add**. Type a **Name** and, under **Command**, what to say, like
   `start the countdown`.
5. Click **Start Listening** at the top of the page.
6. Go to **Automation > Actions**, make an action, click **+ Trigger** and pick **Voice Control › Command**. Choose your
   voice command.

Say the phrase. The action runs.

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
- Steps to start and stop listening, switch a command on or off, or change the microphone:
  [Voice Control sub-actions](../../reference/sub-actions/voice-control.md).

## Something wrong?

| What you see | What to do |
| --- | --- |
| "No audio input backend is available, so voice control cannot listen." | Cuebot found no way to use a microphone on this computer. Check that a microphone is connected and allowed for apps, then restart Cuebot. |
| "The whisper.cpp native library could not be loaded." | The rest of the message says what is missing. Windows: install the Microsoft Visual C++ 2015-2022 Redistributable (x64). Mac: Whisper needs macOS 15 or newer. Linux: it needs glibc 2.34 or newer, libstdc++ and libgomp (the `libgomp1` or `gcc-libs` package). |
| "Windows Speech Recognition only exists on Windows. Use Whisper." | Pick **Whisper (local)**. |
| "No Windows speech recognition language is installed" | Add one in Windows under **Settings › Time & language › Speech**, or use **Whisper (local)**. |
| Commands you didn't say run | Raise **Confidence Threshold**, or lower **Match tolerance**. |
| Commands you said are missed | Lower **Confidence Threshold**, raise **Match tolerance**, try a bigger model, or check the **Log** tab to see what Cuebot heard. |
