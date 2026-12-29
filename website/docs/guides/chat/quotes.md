# Quotes

Something funny said on stream? Save it as a **quote**, so you and your chat can bring it back later with a `!quote`
command. **Example:** Night Owl says "I meant to do that" after falling off a cliff. You save it as quote #12, and
later `!quote 12` writes it in chat.

!!! tip "Where to find it"
    **Chat** (left rail) › **Quotes**. Or press ++ctrl+k++ and type "quotes".

![Chat > Quotes](../../assets/screens/page-quotes.png)

## Add and find quotes

1. Type the quote in **New quote text**.
2. Optional: the **User** who said it, and the game. Leave the game empty to use the game or category you are
   streaming now (the box shows it as a hint).
3. Click **+ Quote**.

- Search with the search box: text, a user, a game, or a number like `#12`.
- To change a quote, click its text in the list, type, and click somewhere else: it is saved. The user and game work
  the same way.
- **Delete** removes one quote.
- **Re-index** numbers the quotes 1, 2, 3… again, closing the gaps left by deleted quotes. Quote numbers people
  remember will change.

The list shows **ID**, **QUOTE**, **USER**, **GAME / CATEGORY**, **DATE** and **PLATFORM**. A quote moved from
another bot can have no date. The list says **unknown**, and `%quoteDate%` is empty. Once you move in numbered
quotes, new quotes use the number after the highest one still in the list.

## Move quotes in and out

- **Import…** adds quotes from a JSON or CSV file. A CSV file needs a first row with column names, and one column must
  be called `text`.
- Tick **Replace all** before you import to throw away your current quotes and keep only the file's. Unticked, the
  file's quotes are added to yours.
- **Export JSON…** and **Export CSV…** save all your quotes to a file, as a backup or for a spreadsheet.

## Quotes in chat

**`!quote`:** start from the ready-made template.

1. Go to **Chat** › **Chat Commands**. With no command selected, the templates show (the button with four squares
   brings them back).
2. Click **Use this** on **`!quote`**. It writes a random quote, or the one with the number the viewer types:
   `#12: "I meant to do that" - NightOwlNora`.
3. Click **Turn on**.

See [Start from a template](commands.md#start-from-a-template).

**`!addquote`:** make it yourself.

1. Make a command `!addquote` (see [Chat commands](commands.md)), for example for **Moderator** and up.
2. Make an action with the **Command triggered** trigger for that command.
3. Add the sub-action **Add quote**. Its boxes already hold what you need: the text is `%input%` (what was typed after
   `!addquote`), the user is `%user%`, and the platform is the viewer's. An empty game uses the current one.
4. Add **Send chat message (any platform)** with `Saved quote #%quoteId%!`.

## Triggers and sub-actions

- Sub-actions: **Add quote**, **Get quote** (by number, or a random one, also a random one that contains a word),
  **Get last quote** (the one with the highest number), **Edit quote**, **Delete quote** and **Get quote count**. See [Quotes sub-actions](../../reference/sub-actions/quotes.md).
- Triggers: **Quote added**, **Quote shown**, **Quote edited** and **Quote removed**. See
  [Quotes triggers](../../reference/triggers/quotes.md).

## Something wrong?

- **"There are no quotes yet."** The `!quote` template found no quote with that number, or you have none yet.
- **The CSV import adds nothing.** The first row must name the columns, with one called `text`.
- **Quote numbers changed.** Someone clicked **Re-index**. It cannot be undone; import a JSON export to go back.
