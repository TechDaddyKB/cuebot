"""MkDocs hook: gives every page its own description for search engines and link previews.

It is the page's first paragraph, cut to what a search result shows. A page that needs a better one says so itself, with
"description: ..." between two --- lines at its top. Only Python's standard library is used. See docs/WRITING_HELP.md.
"""

import html
import re

LONGEST = 160
SAME_TEXT = ("reference/script-functions/", "reference/csharp/")   # generated pages that all start with the same sentence
SKIP = re.compile(r"^(#|!!!|\?\?\?|===|\||<|>|!\[|```|~~~|[-*+] |\d+[.)] |    |\t|---)")


def first_paragraph(markdown):
    for block in re.split(r"\n\s*\n", re.sub(r"<!--.*?-->", "", markdown, flags=re.DOTALL).replace("\r", "")):
        block = re.sub(r"^#[^\n]*\n", "", block.strip("\n"))   # a heading right above its text
        if block.strip() and not SKIP.match(block):
            return block
    return ""


def plain(text):
    text = re.sub(r"!\[[^\]]*\]\([^)]*\)", "", text)
    text = re.sub(r"\[([^\]]*)\](\([^)]*\)|\[[^\]]*\])(\{[^}]*\})?", r"\1", text)
    text = re.sub(r"\+\+([^+]+)\+\+", lambda m: m[0].strip("+").title(), text)
    text = re.sub(r"<[^>]+>", "", text)
    text = re.sub(r"(\*\*|`)", "", text)
    text = re.sub(r"(?<![\w*])\*([^*\n]+)\*(?![\w*])", r"\1", text)
    return " ".join(html.unescape(re.sub(r"\\([*_`\[\]<>])", r"\1", text)).split())


def shorten(text):
    if text.endswith(":"):   # it leads into a list: only what comes before that sentence
        text = re.sub(r"(?<=[.!?]) [^.!?]*:$", "", text).rstrip(":")
    if len(text) <= LONGEST:
        return text
    sentences = re.match(r"(.{60,%d}[.!?])\s" % (LONGEST - 1), text)   # as many whole sentences as fit
    return sentences[1] if sentences else text[:LONGEST - 1].rsplit(" ", 1)[0].rstrip(" ,;:(") + "…"


def describe(markdown, path=""):
    text = plain(first_paragraph(markdown))
    title = re.search(r"^# (.+)$", markdown, re.MULTILINE)
    if title and path.startswith(SAME_TEXT):
        text = f"{plain(title[1])}: {text}"
    return shorten(text)


def on_page_markdown(markdown, page, **_):
    if not page.meta.get("description") and (text := describe(markdown, page.file.src_uri)):
        page.meta["description"] = html.escape(text)   # the theme puts it into an attribute as it is
