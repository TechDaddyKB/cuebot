---
description: "Which parts of Cuebot were tried with the real app, device or service, which only passed its own tests, and how you can help test them."
---

# What's experimental

Not every part of Cuebot has been tried with the real app, device or service it talks to. This page lists those parts,
so you know what to check before you rely on it on stream. For example: a VTuber app nobody has connected to yet may
work fine, or it may need a fix.

## Untested, partly tested and experimental

Cuebot uses three words for this, both here and on the small badges in the app:

- **Untested**: built, and checked by Cuebot's own tests with a pretend copy of the other app or service, but nobody has
  tried it with the real one yet. It may work fine, or it may not work at all, because the real app does something the
  pretend copy did not.
- **Partly tested**: tried with the real thing, but only some of it.
- **Experimental**: it relies on something unofficial or undocumented, or a real try could not confirm that it works.

Use these features, but check that they work before you rely on them on stream.

!!! tip "You can help"
    Tried one of these? Please tell us how it went, good or bad. Go to **Settings** › **Support** › tab **Report a
    problem**, write what you tried and what happened, and click **Send report**. You do not need a GitHub account.
    Tokens, passwords and keys are removed from the report before it is sent. See
    [Asking for help](troubleshooting.md#asking-for-help).

In the other guides, these features have a yellow **Experimental** box like this:

!!! warning "Experimental"
    Not tried with the real app yet. See [What's experimental](experimental.md).

In Cuebot itself, a small badge (**Untested**, **Partly tested** or **Experimental**) sits next to the page, card or
step. Point at it to read why, or click it to open this page.

## Not tried with the real thing yet

This table holds the **untested** parts, and the **experimental** ones (some of those were tried, but could not be
confirmed).

<!-- integrations-status: untested -->

## Partly checked

These were tried with the real thing, but only some of it.

<!-- integrations-status: partly -->

## Tried with the real thing

For comparison: these were tried with the real app, device or service. They can still have bugs, so please report
anything odd.

<!-- integrations-status: tested -->
