"""MkDocs hook: fills the tables of guides/help/experimental.md from src/Cuebot.Core/Status/integrations-status.json.

The page says where each table goes with <!-- integrations-status: untested -->, partly or tested. The app's badges come
from the same file. Only Python's standard library is used. See docs/WRITING_HELP.md, "What was tried".
"""

import json
import re
from pathlib import Path

PAGE = "guides/help/experimental.md"
SOURCE = Path(__file__).resolve().parents[2] / "src" / "Cuebot.Core" / "Status" / "integrations-status.json"
MATURITIES = ("tested", "partly", "untested", "experimental")
SECTIONS = ("untested", "partly", "tested")
COLUMNS = {
    "untested": [
        ("Feature", "feature"), ("Where it is", "where"), ("What was checked", "checked"),
        ("What was not checked", "notChecked"), ("What a tester should try", "try"),
    ],
    "partly": [
        ("Feature", "feature"), ("Where it is", "where"), ("What was checked with the real thing", "checked"),
        ("What was not checked", "notChecked"),
    ],
}
MARKER = re.compile(r"^<!-- integrations-status: (\w+) -->[ \t]*$", re.MULTILINE)


def load(path=SOURCE):
    data = json.loads(Path(path).read_text(encoding="utf-8"))
    maturity = {}
    for item in data["integrations"]:
        for entry in [item, *item.get("capabilities", [])]:
            if entry["maturity"] not in MATURITIES:
                raise ValueError(f"{entry['id']}: unknown maturity {entry['maturity']!r}")
            if entry["id"] in maturity:
                raise ValueError(f"{entry['id']} is listed twice")
            maturity[entry["id"]] = entry["maturity"]
    listed = set()
    for row in data["docs"]:
        unknown = [i for i in row["covers"] if i not in maturity]
        if unknown or not row["covers"]:
            raise ValueError(f"row {row['feature']!r} covers unknown ids: {unknown}")
        listed.update(row["covers"])
        row["section"] = section({maturity[i] for i in row["covers"]})
        needed = [key for _, key in COLUMNS.get(row["section"], [("", "feature")])]
        missing = [key for key in needed if not row.get(key)]
        extra = [key for key in ("where", "checked", "notChecked", "try") if key in row and key not in needed]
        if missing or extra:
            raise ValueError(f"row {row['feature']!r} ({row['section']}): missing {missing}, not shown {extra}")
    parents = {item["id"] for item in data["integrations"]
               if any(c["id"] in listed for c in item.get("capabilities", []))}
    lost = [i for i, m in maturity.items() if m != "tested" and i not in listed and i not in parents]
    if lost:
        raise ValueError(f"not on the page: {', '.join(lost)}")
    return data


def section(maturities):
    """Nobody tried any of it; all of it was tried; or something in between."""
    if maturities <= {"untested", "experimental"}:
        return "untested"
    return "tested" if maturities == {"tested"} else "partly"


def render(data, name):
    if name not in SECTIONS:
        raise ValueError(f"unknown table {name!r}")
    rows = [row for row in data["docs"] if row["section"] == name]
    if name == "tested":
        return "\n".join("- " + row["feature"] for row in rows)
    columns = COLUMNS[name]
    lines = ["| " + " | ".join(title for title, _ in columns) + " |", "|" + " --- |" * len(columns)]
    lines += ["| " + " | ".join(row[key].replace("|", "\\|") for _, key in columns) + " |" for row in rows]
    return "\n".join(lines)


def fill(markdown, data):
    names = MARKER.findall(markdown)
    if sorted(names) != sorted(SECTIONS):
        raise ValueError(f"{PAGE} needs each table once, found {names}")
    return MARKER.sub(lambda match: render(data, match.group(1)), markdown)


def on_page_markdown(markdown, page, config, files):
    if page.file.src_uri != PAGE:
        return None
    from mkdocs.exceptions import PluginError

    try:
        return fill(markdown, load())
    except (OSError, ValueError, KeyError) as error:
        raise PluginError(f"{SOURCE.name}: {error}") from error


def on_serve(server, config, builder):
    server.watch(str(SOURCE))
    return server
