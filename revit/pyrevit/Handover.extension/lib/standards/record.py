# -*- coding: utf-8 -*-
"""The record of a check or a run. No Revit here. Runs in IronPython 2.7 and in Python 3."""
import datetime
import io
import json
import os
import re

from handover.pack import ascii_json

FORMAT = "bimja-standards-record"


def settings_path():
    return os.path.join(os.environ.get("APPDATA") or os.path.expanduser("~"), "BIMja", "project-standards.json")


def settings():
    try:
        with io.open(settings_path(), "rb") as f:
            return json.loads(f.read().decode("utf-8"))
    except (IOError, OSError, ValueError):
        return {}


def keep(**changes):
    s, path = settings(), settings_path()
    s.update(changes)
    if not os.path.isdir(os.path.dirname(path)):
        os.makedirs(os.path.dirname(path))
    with io.open(path, "wb") as f:
        f.write(ascii_json(s, 1))
    return s


def default_folder():
    return os.path.join(os.path.expanduser("~"), "Documents", "BIMja standards records")


def new(std, doc_title, where, user, revit, mode):
    return {"format": FORMAT, "version": 1, "file": doc_title, "path": where, "standard": std.name, "revision": std.revision, "standard_hash": std.hash,
            "at": datetime.datetime.utcnow().strftime("%Y-%m-%dT%H:%M:%S.%fZ"), "by": user, "revit": revit, "mode": mode, "clarity_task": None,
            "changes": [], "open": [], "notes": [], "kept": True}


def summary(r):
    fixed = sum(1 for c in r["changes"] if c["result"] == "fixed")
    return {"fixed": fixed, "failed": len(r["changes"]) - fixed, "open": len(r["open"])}


def cell(x):
    x = (u"%s" % ("" if x is None else x)).replace('"', '""')
    return u'"%s%s"' % (u"'" if x[:1] in ("=", "+", "-", "@", "\t") else u"", x)  # Excel would run a text that starts like a formula


def table(r):
    rows = [("Area", "Item", "Before", "Standard", "Result", "Why")]
    rows += [(c["area"], c["item"], c["found"], c["expected"], c["result"], c["why"]) for c in r["changes"]]
    rows += [(c["area"], c["item"], c["found"], c["expected"], "open, " + c["how"], c["why"]) for c in r["open"]]
    return u"\r\n".join(u",".join(cell(x) for x in row) for row in rows) + u"\r\n"


def write(r, folder):
    """Two files that never replace an earlier record: JSON for programs, CSV for Excel."""
    if not os.path.isdir(folder):
        os.makedirs(folder)
    stem = "%s-%s-%s" % (re.sub(r"[^\w.-]+", "_", re.sub(r"(?i)\.rvt$", "", r["file"]), flags=re.UNICODE)[:80], re.sub(r"\D", "", r["at"])[:14], r["mode"])
    path, n = os.path.join(folder, stem), 1
    while os.path.exists(path + ".json"):
        n += 1
        path = os.path.join(folder, "%s-%d" % (stem, n))
    with io.open(path + ".csv", "wb") as f:
        f.write(b"\xef\xbb\xbf" + table(r).encode("utf-8"))
    with io.open(path + ".json", "wb") as f:
        f.write(ascii_json(r, 1))
    return path + ".json"


def read_folder(folder):
    """The newest record of every Revit file in a folder of records."""
    newest = {}
    for name in os.listdir(folder):
        if name.lower().endswith(".json"):
            try:
                with io.open(os.path.join(folder, name), "rb") as f:
                    r = json.loads(f.read().decode("utf-8"))
            except (IOError, OSError, ValueError):
                continue
            if isinstance(r, dict) and r.get("format") == FORMAT:
                key = r.get("path") or r["file"]
                if key not in newest or newest[key]["at"] <= r["at"]:
                    newest[key] = r
    return sorted(newest.values(), key=lambda r: r["file"].lower())
