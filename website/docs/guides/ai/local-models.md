# The assistant on your own computer

The [setup assistant](assistant.md) normally borrows a big AI from a company (ChatGPT, Claude, Grok, Gemini). It can
also use a **local model**: a small AI that runs on your own computer, through a free program called **Ollama** (or
**LM Studio**). It is free and private, but slower and makes more mistakes. This page helps you decide, and sets it up.

!!! tip "Where to find it"
    **Home** (left rail) › **Assistant**, card **AI, model and approvals** › **AI** = **Local model (Ollama, LM Studio)**.
    Or press ++ctrl+k++ and type "assistant".

![Home > Assistant: the AI, model and approvals card, where you pick Local model in the AI list](../../assets/shots/ai/home-assistant.png)

| | Big AI (AI app or API key) | Local model |
| --- | --- | --- |
| Cost | A subscription or pay per use | Free |
| Privacy | Your messages go to the AI company | Nothing leaves your computer |
| Gets it right | Almost always | **Often, but not always** |
| Speed | A few seconds | Seconds with a graphics card, **minutes without one** |
| Needs | An account | A few GB of disk space; ideally a graphics card |

!!! warning "Be honest with yourself about what to expect"
    A local model is a small brain. It is good at questions ("what does my Raid alert do?") and simple builds ("make a
    !lurk command"). It gets bigger jobs wrong much more often: it may make the command but forget to connect the
    action, pick the wrong step, or say "done" when it is not. **Always check what it made** on the Actions and
    Chat Commands pages. For big setup jobs, a big AI is the better tool.

## Which model to use

Cuebot was tested with these. "Memory" is the graphics card memory (VRAM) the model needs.

| Your computer | Model | Download | Memory | How it did in Cuebot's tests |
| --- | --- | --- | --- | --- |
| Graphics card with **8 GB or more** | **Qwen3.5 9B** (`qwen3.5:9b`) | 6.6 GB or more | about 6.2 GB | Right 14 times out of 15 |
| Graphics card with **4 to 6 GB**, or **no graphics card** | **Qwen3.5 4B** (`qwen3.5:4b`) | 3.3 GB or more | about 3.8 GB | Right 8 times out of 15: fine for questions and simple builds, often wrong on bigger ones |

Other models also work if they can "call tools" (Ollama marks them with **tools**). Gemma 4 E4B (`ollama pull
gemma4:e4b`, 6.6 GB or more) came third in the tests. Very small models (3B and below) were not reliable enough to
recommend. Download sizes are from the [Qwen3.5](https://ollama.com/library/qwen3.5) and
[Gemma 4](https://ollama.com/library/gemma4) pages on ollama.com.

**No graphics card?** It works, but slowly: a simple build took about half a minute to several minutes on a fast
desktop processor, and longer on a laptop. Use the 4B model, and be patient.

## Set it up

1. **Install Ollama** from [ollama.com](https://ollama.com) (Windows, Linux and Mac). It starts by itself and runs in
   the background.
2. **Download a model.** Open a terminal (on Windows: PowerShell) and type one of these, then wait for it to finish:

    ```
    ollama pull qwen3.5:9b
    ```

    ```
    ollama pull qwen3.5:4b
    ```

3. In Cuebot, go to **Home** › **Assistant** and pick **Local model (Ollama, LM Studio)** in **AI**. The dot turns
   green when Cuebot finds Ollama and a model, and the line says, for example, "Ollama ready (2 models). Small models
   make more mistakes: check what it builds."
4. Leave **Model** empty to let Cuebot pick, or pick one from the list. Empty picks the first of these you have:
   `qwen3.5:9b`, `qwen3.5:4b`, any other Qwen3.5, any Qwen3, any Gemma 4; otherwise the first model in the list.

### LM Studio or another model server

Cuebot also works with **LM Studio**, llama.cpp's `llama-server` and other servers that speak the OpenAI way of
chatting (`/v1/chat/completions`).

1. In LM Studio, start its server: the **Developer** tab, or `lms server start` in a terminal. See
   [LM Studio's server docs](https://lmstudio.ai/docs/developer/core/server).
2. Load a model there, and set its context length (how much it can keep in mind) to at least **16384**.
3. In Cuebot, type the server's address in **Server**: `http://127.0.0.1:1234` for LM Studio.

**Memory (tokens)** in Cuebot only works with Ollama. With LM Studio and other servers, set the context length in the
server itself; Cuebot's box does nothing there.

## The options

| Setting | What it does | Default |
| --- | --- | --- |
| **Server** | Where Ollama or LM Studio listens. Leave it empty for Ollama on this computer. You can leave out `http://`, and a `/v1` at the end is fine too. | Empty (`http://127.0.0.1:11434`, Ollama) |
| **Memory (tokens)** | How much of the conversation the model can keep in mind (Ollama only). 4096 to 262144, in steps of 4096. | 32768 |
| **Let it think first** | The model thinks before it answers. | Off |
| **Give it every tool** | The model gets all of Cuebot's tools at once. | Off |

- **Memory (tokens)**: how much of the conversation the model can keep in mind (its "context"). **32768** is right for
  most people. Lower it only if your graphics card runs out of memory; below 16384, Cuebot's tools no longer fit.
  Cuebot never sends less than 4096. It only works with Ollama (see [LM Studio](#lm-studio-or-another-model-server)).
- **Let it think first**: off by default. Thinking made the models much slower (a simple build went from about half a
  minute to five minutes without a graphics card) and did not make them more accurate in Cuebot's tests.
- **Give it every tool**: off by default. Small models get Cuebot's tools for actions, commands and timers, plus a way
  to find the others (overlays, polls, points and so on) when they need them. With all of Cuebot's tools (over a hundred) at once, small models
  got confused and failed about twice as often. Tick it only for big models (30B and up).

Changes apply from the next **New chat**.

Good to know: models made only for search ("embedding" models) are left out of the list, because they cannot chat.
What a tool gives back to the model is cut to 12,000 characters, so a small model's memory does not fill up at once.

## Problems you may see

| What happens | Why | What to do |
| --- | --- | --- |
| It says "done" but the command does nothing | It made the command but did not connect an action to it, or used the wrong trigger | Check the action's **Triggers**; tell it what is missing ("the !lurk command has no action, add one") |
| It asks you to type "yes" before deleting | Small models sometimes ask in words instead of using the **Approve** button | Answer "yes"; Cuebot still shows **Approve** before anything is deleted |
| It changes something you did not ask for | It misread the request | Click **Undo these changes** under its answer, and ask again more simply. Before a big job, a [backup](../help/backups.md) (**Settings > Backups**) is a good idea |
| An empty answer, or a message starting with "Local model:" | Small models sometimes stop or write a broken request. Cuebot already retries once and nudges once | Send the message again, or press **New chat** |
| "The conversation has filled this model's memory" | Long conversations do not fit | Press **New chat**, or raise **Memory** if your graphics card has room |
| Very slow answers | No graphics card, or the model does not fit in its memory | Use the 4B model, close games and other heavy programs, keep **Let it think first** off |
| "Ollama is not running on this computer…" | Ollama is closed | Start Ollama (on Windows, from the Start menu) and press **Refresh** |
| "Ollama is running but has no models yet…" | No model downloaded | Run `ollama pull qwen3.5:4b` and press **Refresh** |
| "The model server is running but has no model loaded…" | LM Studio (or your server) has no model loaded | Load a model in LM Studio and press **Refresh** |
| "Cannot reach the model server at …" | The address in **Server** is wrong, or the server is not started | Start the server, check the address, press **Refresh** |
| "'…' is not a server address…" | **Server** has something that is not a web address | Type something like `http://127.0.0.1:11434` |

**Tips for better results**

- Ask for **one thing at a time**: "make a !pausealerts command for moderators", then "make it pause the alerts and
  the speech".
- Use the **exact names** you see in Cuebot ("the action called Raid alert").
- Start a **New chat** for each new job, so the model's memory stays clear.

## How Cuebot tested these models

Cuebot sent typical requests to each model through the real assistant, five times each, and checked what was actually
built instead of trusting the answer (October 2026, Ollama 0.40.13, RTX 4090):

| Request | Qwen3.5 9B | Qwen3.5 4B |
| --- | --- | --- |
| "Make a !lurk command that thanks the viewer by name" | 5 of 5 | 3 of 5 |
| "Moderator-only !pausealerts and !resumealerts that pause and resume alerts and text-to-speech" | 4 of 5 | 1 of 5 |
| "Every 15 minutes, post my socials in chat" | 5 of 5 | 4 of 5 |

Each took a few seconds with a graphics card. Questions about your setup ("which actions use a chat command?") and
deleting something (with **Approve**) also worked in Cuebot's tests. New models come out often; if you try another
one, check its results the same way. The tests are part of Cuebot's source code (docs/ASSISTANT.md explains how to
run them).
