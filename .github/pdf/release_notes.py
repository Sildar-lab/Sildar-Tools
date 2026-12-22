#!/usr/bin/env python3
"""Prints the text of a GitHub Release: the CHANGELOG entry of one version and a link to the whole file.
Usage: python3 .github/pdf/release_notes.py <tag, like st-1.0.0> <owner/repo>
"""
import os
import re
import sys

CHANGELOG = "com.sildar.tools/CHANGELOG.md"


def entry(text, version):
    """The lines under "## <version> ..." up to the next "## " heading; "" when there is no such entry."""
    m = re.search(r"^## %s(?![\w.])[^\n]*\n(.*?)(?=^## |\Z)" % re.escape(version), text, re.M | re.S)
    return m.group(1).strip() if m else ""


def main(argv):
    tag, repo = argv
    root = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..")
    with open(os.path.join(root, CHANGELOG), encoding="utf-8") as f:
        what = entry(f.read(), tag.split("-", 1)[-1])
    link = "[All changes](https://github.com/%s/blob/%s/%s)" % (repo, tag, CHANGELOG)
    sys.stdout.reconfigure(encoding="utf-8")
    print("## What changed\n\n%s\n\n%s" % (what, link) if what else link)


if __name__ == "__main__":
    main(sys.argv[1:])
