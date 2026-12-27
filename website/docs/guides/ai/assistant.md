# Assistant

Cuebot has a built-in **assistant**: a chat window where you type what you want, in plain words, and an AI (a computer
program that understands text) sets it up for you. It saves you clicking through the pages yourself.

> "Make a !discord command that posts my Discord link, with a 30 second cooldown."

The assistant then makes the command and the action, just as if you had clicked through the pages yourself.

!!! note "The assistant is only for setting things up"
    It helps *you* build things in Cuebot. It never talks to your viewers, and your actions cannot use it. The one
    exception is when [you ask it something out loud](#ask-it-out-loud): your viewers may hear the answer.

!!! tip "Where to find it"
    **Home** (left rail) › **Assistant**, card **AI, model and approvals**. Or press ++ctrl+k++ and type "assistant".

![Home > Assistant before any AI is set up: the AI, model and approvals card is open and says no AI is ready yet](../../assets/shots/ai/home-assistant.png)

## What you need

The assistant does not have its own AI. It borrows one you already use. Pick **one** of these:

| | What it is | Costs | Good to know |
| --- | --- | --- | --- |
| **An AI app** | An AI program on this computer that you are already signed in to: **Codex**, **Claude Code**, **Grok CLI** or **Antigravity CLI** | Your plan with that company | No key to paste. The app gets only Cuebot's tools: it cannot run commands, read your files or use the web. |
| **An API key** | A secret code from an AI company that lets programs use its AI: **Claude (Anthropic)**, **OpenAI**, **Grok (xAI)** or **Gemini (Google)** | The company charges you for what you use | Works everywhere, the Flatpak included. |
| **A model on your own computer** | A small AI that runs on this computer, through the free program **Ollama** (or LM Studio) | Free | Nothing leaves your computer, but it makes many more mistakes and can be slow. Read [The assistant on your own computer](local-models.md) first. |

!!! warning "Partly checked"
    The AI apps (Codex, Claude Code, Grok CLI, Antigravity CLI) were tried for real on Linux, and so were an OpenAI key
    and Ollama. Keys for **Claude (Anthropic)**, **Grok (xAI)** and **Gemini (Google)** were only checked with pretend
    services, and **LM Studio** is not confirmed. See [What's experimental](../help/experimental.md).

!!! note "The AI apps need Cuebot's MCP server"
    Codex, Claude Code, Grok CLI and Antigravity CLI reach Cuebot through its **MCP server** (MCP is a common way for AI
    apps to use another program's tools). It is on from the start. If you turned it off, turn it on again: **Connect** ›
    **Servers** › card **MCP server (AI assistants)**, switch it **On**, then click **Apply and restart servers**. API
    keys and local models do not need it.

!!! note "Flatpak on Linux"
    The Flatpak version of Cuebot cannot start other apps on your computer, so the AI apps do not work there. Use an API
    key or a local model (Ollama) instead.

## Set it up

1. Go to **Home** › **Assistant**. The **AI, model and approvals** card is open while no AI is ready; click its title
   line to open it later.
2. Open the **AI** list and pick your AI. **Automatic (first one ready)** tries them in the order of the list and uses
   the first one that works.
3. Now do what your choice needs:
    - **Codex**: click **Sign in**. Your browser opens Codex's sign-in page. Sign in, come back, and click **Refresh**.
    - **Claude Code**, **Grok CLI** or **Antigravity CLI**: open the app once in a terminal and sign in there (the
      commands are `claude`, `grok` and `agy`). Then click **Refresh** in Cuebot. Cuebot has no **Sign in** button
      for these.
    - **An API key**: paste it into **API key**. It is hidden on screen and saved in `assistant.json` in Cuebot's data
      folder. [Where to get a key](#on-the-ai-companys-side) is below.
    - **Local model**: see [The assistant on your own computer](local-models.md).
4. The dot next to **AI** turns green, and the line next to it says what Cuebot uses, like "Signed in with ChatGPT" or
   "API key set".
5. Optional: pick a **Model** (the AI's "brain" size). Leave it empty if you are unsure. Once the AI is ready, the list
   next to **List models** fills by itself; pick one there, or type a model name.

Once an AI works, the card folds into one line, **AI, model and approvals**, so the conversation gets the space. The
line shows the AI and model in use. While something is wrong with the AI, it says what, in red.

Each AI remembers its own **Model**, **Program** and **API key**, so you can switch between them without typing them
again.

## Every setting

All of these are in the **AI, model and approvals** card. Some rows only show for one kind of AI.

| Setting | What it does | Default |
| --- | --- | --- |
| **AI** | Which AI answers you: **Automatic (first one ready)**, **Codex (ChatGPT sign-in)**, **Claude Code**, **Grok CLI**, **Antigravity CLI**, **Claude (Anthropic API key)**, **OpenAI (API key)**, **Grok (xAI API key)**, **Gemini (Google API key)** or **Local model (Ollama, LM Studio)**. | Automatic (first one ready) |
| **Sign in** (Codex only) | Opens Codex's sign-in page in your browser. | |
| **Refresh** | Checks again whether the AI is ready, for example after you signed in. | |
| **Model** | Which version of the AI to use. Empty: an AI app uses its own default; an API key uses the newest suitable model the company lists (for Claude, `claude-opus-5-5`); a local model picks one you downloaded (see [Which model to use](local-models.md#which-model-to-use)). | Empty |
| **List models** | Asks the AI which models you can pick and fills the list next to it. | |
| **Program** (AI apps only) | Where the AI app is on your computer. Leave it empty and Cuebot looks for it by itself. | Empty (found automatically) |
| **API key** (API keys only) | Your secret code from the AI company. Hidden on screen, stored in `assistant.json` in Cuebot's data folder. | Empty |
| **Server**, **Memory (tokens)**, **Let it think first**, **Give it every tool** (local model only) | See [The options](local-models.md#the-options). | Empty (Ollama on this computer), 32768, off, off |
| **Approvals** | How often the assistant waits for your **Approve**: **Ask every time**, **Allow everything in this chat** or **Always allow (trusted)**. See [Asking less often](#asking-less-often). | Ask every time |
| **Allowed** | Shows only when you clicked **Always allow ...** on a card. Lists those steps after **Allowed without asking:**. **✕** makes the assistant ask about one again; **Forget all** clears the list. | Empty |

## Using it

Type what you want and click **Send** (or press ++enter++; ++shift+enter++ starts a new line). Some ideas:

- "Make a !lurk command that says thanks for lurking, %user%."
- "Post my socials in chat every 20 minutes, but only if people are chatting."
- "What does my 'Raid alert' action do?"
- "Add a giveaway for a Steam key that costs 100 points."
- "Set up OBS so it hears the text-to-speech." It adds an audio capture source to the scene you're on. On Linux that
  captures everything you hear; to capture only Cuebot, install OBS's Application Audio Capture (PipeWire) plugin first.

While the assistant works, a bar above the message box shows:

- what it is doing, such as **Thinking...**, **Using list actions...** or **Waiting for you to Approve or Deny...**;
- how long it has been working.

Long questions can take a few minutes. **Assistant** in the page list shows **…** until it is done, so you can use
other pages meanwhile.

**Stop** stops an answer, **New chat** starts fresh: the AI forgets what you talked about.

The last conversation is saved, so it is still there after a restart (the newest 200 lines). Cuebot then shows
"Earlier conversation: the AI does not remember it. New chat clears it." The AI only remembers the current chat.

### Sending it files

Click **Attach…** to pick pictures, videos or sounds, or drop them on the message box. They show above the box; click
**✕** to take one off. When you send, the assistant gets where each file is on your computer. Nothing is uploaded
anywhere by Cuebot, but an online AI gets the file's path in your message.

![Two files attached to a message on the Assistant page](../../assets/screens/assistant-attachments.png)

### Fixing pictures and videos

The assistant can make an edited copy of a picture or video, so it fits where it goes:

- **Pictures:** resize, crop, trim empty edges, make it square or round, turn or flip it, make a background colour
  see-through, or fill see-through parts with a colour. Saves as PNG, JPG or WebP. Example: "Make this logo a VTube
  Studio throwable" gives a trimmed, square, 512-pixel PNG with a see-through background.
- **Videos:** cut a part out, shrink, crop, turn or flip it, change the frame rate, mute it, or turn it into a WebM
  (for OBS and overlays), an animated WebP, one picture (PNG) or just the sound (MP3).

It also works with a web address, like a logo from a brand page. The original is never changed: the copy is saved
next to it with `-edited` in the name, or in the `media` folder in Cuebot's data folder for files from the web. If a
file with that name is already there, the assistant asks before replacing it. SVG pictures can't be edited yet: save
them as PNG first. Videos need ffmpeg, which comes with Cuebot's downloads.

### It asks before big changes

Before the assistant deletes something, imports something, runs steps, or writes in your chat, it shows **The
assistant wants to:** and waits. Click **Approve** to let it, or **Deny** to stop it.

### Asking less often

When the assistant does a big job, all those cards can get in the way. You can choose how often it asks:

- **Approvals** (the last row of the **AI, model and approvals** card):
    - **Ask every time** (the normal setting): a card every time.
    - **Allow everything in this chat**: no cards until you click **New chat** or restart Cuebot. Then it goes back
      to **Ask every time** by itself.
    - **Always allow (trusted)**: no cards at all, until you change it back.
- **Always allow ...** on a card, such as **Always allow delete action**: approves this one, and from then on that
  kind of step runs without a card. Good for things you say yes to every time.

The steps you always allow are listed in the same card, in the **Allowed** row, after **Allowed without asking:**.
Click **✕** next to one to make the assistant ask about it again, or **Forget all** to clear the list.

When a step runs without a card, the conversation still shows a line like *Allowed without asking: Delete the action
'Hello'*, and **Undo these changes** still works after the answer.

It **always** asks before anything is posted publicly, like a feature request (see below), whatever you pick here.
These settings are only for this Assistant page: other AI apps you connect to Cuebot's MCP server keep asking you as
before (see **Confirm destructive tools** in [Using your own AI app](ai-apps.md#it-asks-before-big-changes)), and so do
your mods' conversations in the mod portal.

Always check what it made. It can make mistakes, just like a person.

### Undo what it did

When an answer created, changed or deleted actions, commands or timers, Cuebot adds a card at the end of the answer:
"The assistant created the action 'Lurk', created the command 'Lurk'." Click **Undo these changes** to put them all
back the way they were. If you changed one of them yourself after the answer, Cuebot keeps your version and says so.
The button works until you close Cuebot. Other things the assistant can change (overlays, points, quotes...) are not
covered: check those yourself.

### When Cuebot can't do it yet

If you ask for something Cuebot has no way to do, the assistant says so and offers to send Cuebot's developers a
**feature request**. Say yes and it writes one up: a short title and what you wanted to do. Before anything is sent,
Cuebot shows you the whole text under **The assistant wants to:**. Click **Approve** to send it, or **Deny** to drop it.
It asks even when you turned off **Confirm destructive tools** or chose to allow everything under **Approvals**.

The request becomes a **public issue** on Cuebot's GitHub page, labelled `enhancement`, so read it before you approve
it. The assistant is told to leave out names, channels and anything private, and Cuebot removes keys and tokens it
recognises. You don't need a GitHub account. Afterwards the assistant gives you the link so you can follow it. If the
request can't be sent (no internet, or too many sent from your PC recently), it gives you a GitHub link with the text
filled in instead. That one needs a GitHub account.

### What it can and cannot touch

- **Can:** actions, triggers, sub-actions, commands, timers, variables, overlays, polls, quotes, points, giveaways,
  decks and more.
- **Files:** it can read the pictures, videos and sounds you point it to and save edited copies. It cannot open or
  change other files.
- **Cannot:** your sign-ins, API keys, passwords, and the server settings. Those stay out of its reach.

Cuebot logs only the *names* of what the assistant did, not the details. When something goes wrong, the error
message goes in the log too, so a [problem report](../help/troubleshooting.md#asking-for-help) shows it.

The assistant has no triggers or variables of its own: it builds things, and your actions never call it.

## On the AI company's side

### AI apps

Install the app, then open it once in a terminal and sign in. The line next to **AI** tells you what is missing, for
example "Codex is not installed (npm install -g @openai/codex), or set its path".

| App | How to install it | What you need | Vendor page |
| --- | --- | --- | --- |
| **Codex** | `npm install -g @openai/codex` | A paid ChatGPT plan (Plus, Pro, Business, Edu or Enterprise) or an OpenAI API key. OpenAI calls Codex on Windows experimental. | [Codex CLI](https://developers.openai.com/codex/cli/) |
| **Claude Code** | From [claude.com/code](https://claude.com/code) | A Claude account that can use Claude Code | [Claude Code](https://claude.com/code) |
| **Grok CLI** | With the one-line installer from [x.ai/cli](https://x.ai/cli) (below) | SuperGrok or X Premium+ (xAI calls it a beta) | [Grok CLI](https://x.ai/cli) |
| **Antigravity CLI** | From [antigravity.google](https://antigravity.google/docs/cli/install). The program is called `agy`. | A Google account (it asks you to sign in the first time) | [Antigravity CLI](https://antigravity.google/docs/cli/install) |

The Grok CLI installer, on Linux and macOS:

```bash
curl -fsSL https://x.ai/cli/install.sh | bash
```

and on Windows (PowerShell):

```powershell
irm https://x.ai/cli/install.ps1 | iex
```

Codex signed in with an OpenAI key works too: Cuebot then says "Signed in to Codex with an API key".

### API keys

Make a key on the company's website, then paste it into **API key**. Keep it secret: anyone with it can use your account
and you pay for it.

| In the AI list | Where to make the key | Docs |
| --- | --- | --- |
| **Claude (Anthropic API key)** | The Claude Console: [platform.claude.com/settings/keys](https://platform.claude.com/settings/keys) | [Get an API key](https://platform.claude.com/docs/en/get-started) |
| **OpenAI (API key)** | [platform.openai.com/api-keys](https://platform.openai.com/api-keys) | [Quickstart](https://developers.openai.com/api/docs/quickstart) |
| **Grok (xAI API key)** | The **API Keys** page in the [xAI Console](https://console.x.ai) | [xAI tutorial](https://docs.grok.com/docs/tutorial) |
| **Gemini (Google API key)** | Google AI Studio: [aistudio.google.com/apikey](https://aistudio.google.com/apikey), then **Create API key** | [Gemini API keys](https://aistudio.google.com/docs/api-key) |

Each company bills you for what the assistant uses. A big setup job uses more than a short question.

## Ask it out loud

Say "Hey Cuebot, who has the most points?" and the AI you chose here answers with a voice. Click **Use your voice…** on
this page, or go to **Audio** › **Voice Control**, and switch **Wake word** on. See
[Hey Cuebot](../sound/voice-control.md#hey-cuebot-the-wake-word).

It is careful: it can only look things up, until you tick **Let it do things too, not only answer**. Spoken questions are a
conversation of their own, apart from the chat on this page.

## Letting your mods use it

Your mods can use the Assistant too, from the [mod portal](../mods/mod-portal.md#the-assistant-for-mods). Their
conversations run on the AI you chose here, with only the tools their role allows, and each mod has a daily number
of messages you set.

![A mod using the Assistant in the mod portal](../../assets/screens/portal-assistant.png)

## The other way round

Rather use your favourite AI app outside Cuebot, and let it work on Cuebot? See
[Using your own AI app with Cuebot (MCP)](ai-apps.md).

## Something wrong?

| What you see | What to do |
| --- | --- |
| "No AI is ready yet. Choose one in the AI list, then sign in to it or add its API key." | Pick an AI in **AI** and follow [Set it up](#set-it-up). |
| "… is not installed (…), or set its path" | Install the app (see [AI apps](#ai-apps)), or type where it is in **Program**, then click **Refresh**. |
| "Not signed in: use Sign in (Sign in with ChatGPT)" | Codex: click **Sign in**, then **Refresh**. |
| "Not signed in: run claude in a terminal and sign in" (or `grok`) | Open the app in a terminal, sign in, then click **Refresh**. |
| "Grok's sign-in needs refreshing: open grok in a terminal once, then press Refresh" | Do what it says. |
| "Turn on the MCP server (Servers page): … reaches Cuebot through it." | **Connect** › **Servers** › card **MCP server (AI assistants)**: switch it **On** and click **Apply and restart servers**. |
| "Add an Anthropic API key (platform.claude.com)" or "Add an API key (…)" | Paste your key into **API key**. The address in brackets is where to make one. |
| "This provider did not list any models; type a model name instead." | Type the model's name into **Model** yourself. |
| "Stopped after too many tool calls in one answer." | One answer may use up to 30 tool steps. Ask for a smaller part of the job, then the next part. |
| It made something you did not want | Click **Undo these changes** under the answer. |
