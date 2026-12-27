# MCP server (AI assistants)

You can use your favourite AI app, like **Claude Desktop** or **Claude Code**, and let it work on Cuebot. Ask it
"make a !lurk command that thanks the viewer" and it builds the action in Cuebot. This is the other way round from the
[setup assistant](assistant.md), which lives inside Cuebot.

It uses **MCP** (Model Context Protocol): a common way for AI apps to use other programs' tools.

!!! tip "Where to find it"
    **Connect** (left rail) › **Servers** › card **MCP server (AI assistants)**. Or press ++ctrl+k++ and type "MCP".

![Connect > Servers with the server list on the left and the MCP setup text on the right](../../assets/shots/developers/connect-servers.png)

## Set it up

The MCP server is **on from the start**. It only listens on this computer and asks for a token (a secret code).

1. Go to **Connect** › **Servers**.
2. Open the **MCP server (AI assistants)** card and check that it is **On**. You do not need to turn on the REST
   API for this. If you changed it, click **Apply and restart servers**.
3. The card has ready-made setup text. Click **Copy** next to the one for your AI app:
    - **Claude Code (terminal)**: a command. Paste it into a terminal and press ++enter++.
    - **Claude Desktop and other apps that start an MCP process (stdio)**: settings text. Paste it into the app's
      settings file (see [Claude Desktop](#claude-desktop) below).
    - **Other clients with HTTP support (.mcp.json and similar)**: settings text for apps that connect by web address.
4. Keep Cuebot running while you use it.

The Claude Code command and the HTTP text have your token in them. On screen the token is hidden until you click
**Show** on the **Phone app and REST API** card, but **Copy** always copies the whole text, token included. The Claude Desktop text
has no token at all: the small helper it starts finds the token by itself.

## Every setting

| Setting | What it does | Default |
| --- | --- | --- |
| **On / Off** | Lets AI apps connect after you click **Apply and restart servers**. Off also stops the AI apps you pick on the [Assistant](assistant.md) page (Codex, Claude Code, Grok CLI, Antigravity CLI). | On |
| **Confirm destructive tools (delete, import, send chat): the AI has to ask you and pass back a confirmation token** | Before the AI deletes, imports or sends a chat message, it has to ask you first. | Ticked |
| **MCP URL** + **Copy** | The web address AI apps connect to. | `http://127.0.0.1:7475/mcp` |
| **Claude Code (terminal)** + **Copy** | A command that adds Cuebot to Claude Code. | |
| **Claude Desktop and other apps that start an MCP process (stdio)** + **Copy** | Settings text for apps that start a program. | |
| **Other clients with HTTP support (.mcp.json and similar)** + **Copy** | Settings text for apps that connect by web address. | |

The door number (port) and the address are set on the **Phone app and REST API** card: **Port (shared with MCP)**.

## The address and the token

- The **MCP URL** is `http://127.0.0.1:7475/mcp`. It shares its door number (port) with the
  [REST API](../developers/rest-api.md), but has its own switch.
- The token is the REST API's token. Open the **Phone app and REST API** card: **Show** shows it, **Copy** copies it and
  **Regenerate** makes a new one (then update your AI app too).
- Apps that start programs themselves (like Claude Desktop) run a small helper, `Cuebot --mcp-stdio`, which connects
  to the Cuebot that is already running. So Cuebot must be open, with MCP turned on. The helper reads the address and
  token from Cuebot's data folder.

!!! warning "Keep the token secret"
    Anyone with the token can change your Cuebot. Never show it on stream. If it leaks, click **Regenerate**.

## It asks before big changes

Keep **Confirm destructive tools** ticked on the MCP card. Then the AI must ask you before it deletes something,
imports something, or sends a chat message. Leave it ticked.

## What the AI can do

The AI sees a list of tools: it can list and build actions, look up triggers and sub-actions, create commands and
timers, and run and fix actions. You can read the same list, with what each tool needs, in
[MCP tools](../../reference/mcp-tools.md).

The MCP server has no triggers or variables of its own.

## On the AI app's side

### Claude Code

Paste the **Claude Code (terminal)** command into a terminal. It looks like this:

```bash
claude mcp add --transport http --scope user cuebot http://127.0.0.1:7475/mcp --header "Authorization: Bearer YOUR_TOKEN"
```

`--scope user` makes Cuebot's tools work in every folder you open Claude Code in, not only the one you typed the
command in. See [Claude Code and MCP](https://code.claude.com/docs/en/mcp).

### Claude Desktop

1. Open Claude Desktop's **Claude** menu (in the menu bar of your computer, not the settings inside the chat window)
   and choose **Settings…**.
2. Click **Developer** on the left, then **Edit Config**. This opens the file `claude_desktop_config.json`.
3. Paste the text you copied from the **Claude Desktop…** part of the card. If the file already has an `mcpServers`
   part, add only the `"cuebot": { … }` entry to it.
4. Save the file, then **quit Claude Desktop completely and start it again**.

The file is in `%APPDATA%\Claude\` on Windows, `~/Library/Application Support/Claude/` on macOS and
`~/.config/Claude/` on Linux. See [Connect local MCP servers](https://modelcontextprotocol.io/docs/develop/connect-local-servers).

**Cuebot as a Flatpak:** the text starts the helper with `flatpak run --command=cuebot io.github.cuebot.Cuebot
--mcp-stdio`, because Claude Desktop cannot see inside the Flatpak. Copy it fresh from the card.

### Other apps

Apps that connect by web address (a `.mcp.json` file and similar) use the **Other clients with HTTP support** text: an
entry with `"type": "http"`, the `url` and an `Authorization` header with your token.

### Two Cuebots, or a data folder of your own

The helper normally finds the running Cuebot by itself. If you start Cuebot with its own data folder
([`--data` or `CUEBOT_DATA`](../help/command-line-options.md)), the card's text already adds `--data` and the folder. You can also point the helper at a Cuebot with two environment variables (settings
a program reads when it starts): `CUEBOT_MCP_URL` (the **MCP URL**) and `CUEBOT_API_TOKEN` (the token).

## Something wrong?

| What you see | What to do |
| --- | --- |
| The AI app says it cannot connect, or finds no Cuebot tools | Start Cuebot, and check that the **MCP server (AI assistants)** card is **On** and that you clicked **Apply and restart servers**. |
| Claude Code has Cuebot in one folder only | Your command was added without `--scope user`. Copy the command from the card again and run it once more. |
| Claude Desktop shows no Cuebot tools | Quit Claude Desktop completely and start it again. Check that the config file is valid (every `{` has its `}`). |
| It worked, then stopped after Cuebot updated itself | The connection ends during an update. Quit Claude Desktop completely and start it again. |
| It worked, then stopped after you clicked **Regenerate** | The token changed. Copy the setup text again and paste it into your AI app. |
| Your AI app's helper says it cannot find Cuebot | Cuebot must be running, with MCP on. Two Cuebots? See [Two Cuebots](#two-cuebots-or-a-data-folder-of-your-own). |

Want more of the servers' details, like the port or letting other computers in? See
[Cuebot's servers](../developers/servers.md).
