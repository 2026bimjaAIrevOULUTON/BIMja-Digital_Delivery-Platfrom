#!/usr/bin/env python3
"""python3 check.py <task file>: checks a BIMja task the way the add-in does, before anyone opens it. No packages.

The same rules and the same words as tasks.mjs beside it (tests/agent/rules.mjs runs both), for chats that run Python only."""
import json
import os
import re
import sys

APPS = {"navisworks": "Navisworks", "revit": "Revit", "autocad": "AutoCAD"}
LEVELS = {"read": "reads", "write": "changes the file", "delete": "deletes", "file": "opens or writes a file", "command": "runs an app command", "code": "runs a script"}
MAX_STEPS, MAX_REPEATS = 500, 2000
FOLDERS = [os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "actions")]
PART = r"((?:\.[A-Za-z0-9_ \-]+)*)"
REF, INSIDE = re.compile(r"\$([A-Za-z][A-Za-z0-9_]*)" + PART), re.compile(r"\$\{([A-Za-z][A-Za-z0-9_]*)" + PART + r"\}")
ID = re.compile(r"[A-Za-z][A-Za-z0-9_]{0,40}")


def app_name(a):
    return APPS.get(a) if isinstance(a, str) and a in APPS else (a or "no app")


def catalogue(app):
    for folder in FOLDERS:
        path = os.path.join(folder, app + ".json")
        if os.path.exists(path):
            with open(path, encoding="utf-8-sig") as f:
                c = json.load(f)
            for a in c["actions"].values():
                a["args"] = [argument(n, t) for n, t in (a.get("args") or {}).items()]
            return c
    raise ValueError('There is no list of actions for "%s".' % app)


def argument(name, text):
    t = text.split(" ", 1)[0]
    a = {"name": name, "required": t.endswith("!"), "choices": None}
    t = t[:-1] if a["required"] else t
    m = re.fullmatch(r"one\((.*)\)", t)
    a["type"] = "one" if m else t
    if m:
        a["choices"] = m.group(1).split("|")
    return a


def is_num(v):
    return isinstance(v, (int, float)) and not isinstance(v, bool)


def is_whole(v):
    return is_num(v) and float(v).is_integer()


def is_ref(v):
    return isinstance(v, str) and v.startswith("$")


def is_point(v):
    return is_ref(v) or (isinstance(v, list) and len(v) in (2, 3) and all(is_num(x) or is_ref(x) for x in v))


def wrong(p, v):
    t = p["type"]
    rules = {
        "string": (lambda: isinstance(v, str), "should be a text"),
        "code": (lambda: isinstance(v, str) or (isinstance(v, list) and len(v) > 0 and all(isinstance(x, str) for x in v)), "should be a text, or a list of its lines"),
        "number": (lambda: is_num(v), "should be a number"),
        "int": (lambda: is_whole(v), "should be a whole number"),
        "bool": (lambda: isinstance(v, bool), "should be true or false"),
        "object": (lambda: isinstance(v, dict), "should be an object in { }"),
        "list": (lambda: isinstance(v, list), "should be a list in [ ]"),
        "strings": (lambda: isinstance(v, str) or (isinstance(v, list) and all(isinstance(x, str) for x in v)), "should be a text or a list of texts"),
        "point": (lambda: is_point(v), "should be a point [x, y] or [x, y, z]"),
        "points": (lambda: isinstance(v, list) and len(v) > 0 and all(is_point(x) for x in v), "should be a list of points"),
        "one": (lambda: isinstance(v, str) and v in p["choices"], "should be one of: " + ", ".join(p["choices"] or [])),
    }
    return None if t not in rules or rules[t][0]() else rules[t][1]


def names(v):
    if isinstance(v, str):
        if v.startswith("$$"):
            return
        m = REF.fullmatch(v)
        if m:
            yield m.group(1)
            return
        for x in INSIDE.finditer(v):
            yield x.group(1)
    elif isinstance(v, (list, dict)):
        for x in v if isinstance(v, list) else v.values():
            yield from names(x)


def distance(a, b):
    p = list(range(len(b) + 1))
    for i, x in enumerate(a, 1):
        q = [i]
        for j, y in enumerate(b, 1):
            q.append(min(q[j - 1] + 1, p[j] + 1, p[j - 1] + (x != y)))
        p = q
    return p[-1]


def problems(task, app):
    """What is wrong with a task, in words. Empty: it can run."""
    cat, out = catalogue(app), []

    def bad(m):
        if len(out) < 50:
            out.append(m)

    if not isinstance(task, dict):
        return ["A task should be a JSON object in { }."]
    if task.get("format") != "bimjatask":
        return ["This is a context file (what is open), not a task. Give it to the chat and ask for a task." if task.get("format") == "bimjacontext" else '"format" should be "bimjatask".']
    ver = task.get("version")
    if not (is_num(ver) and ver == 1):
        return ["This task needs a newer BIMja (task version %d, this add-in reads 1)." % ver if is_whole(ver) and ver > 1 else '"version" should be 1.']
    if task.get("app") != cat["app"]:
        return ["This task is for %s, not for %s." % (app_name(task.get("app")), app_name(cat["app"]))]
    if not isinstance(task.get("title"), str) or not task["title"].strip():
        bad('"title" is needed.')
    for k in task:
        if k not in ("format", "version", "app", "title", "about", "for_document", "for_state", "steps", "made_by"):
            bad('"%s" is not part of a task.' % k)
    steps = task.get("steps")
    if not isinstance(steps, list) or not steps:
        bad('"steps" should be a list with one or more steps.')
        return out
    if len(steps) > MAX_STEPS:
        bad("A task has at most %d steps; this one has %d." % (MAX_STEPS, len(steps)))
        return out
    ids = set()
    for i, s in enumerate(steps, 1):
        at = "Step %d" % i
        if not isinstance(s, dict):
            bad(at + " should be an object in { }.")
            continue
        sid = s["id"] if isinstance(s.get("id"), str) else "step%d" % i
        for k in s:
            if k not in ("id", "do", "with", "each", "note", "on_error"):
                bad('%s: "%s" is not part of a step.' % (at, k))
        fine = bool(ID.fullmatch(sid)) and sid not in ("item", "index")
        if not fine:
            bad('%s: "id" should be letters, digits and _, starting with a letter, and not item or index.' % at)
        elif sid in ids:
            bad('%s: the id "%s" is used twice.' % (at, sid))
        known = ids - {sid}
        if fine:
            ids.add(sid)
        if "on_error" in s and s["on_error"] not in ("stop", "continue"):
            bad('%s: "on_error" should be stop or continue.' % at)
        do = s.get("do")
        act = cat["actions"].get(do) if isinstance(do, str) else None
        if act is None:
            if not isinstance(do, str):
                bad('%s: "do" is needed.' % at)
            else:
                close = sorted((distance(k, do), k) for k in cat["actions"])[:3]
                bad('%s: there is no action "%s" in %s. Close to it: %s.' % (at, do, app_name(cat["app"]), ", ".join(k for _, k in close)))
            continue
        if "with" in s and not isinstance(s["with"], dict):
            bad('%s: "with" should be an object in { }.' % at)
            continue
        w, at, takes = s.get("with") or {}, "%s (%s)" % (at, do), [p["name"] for p in act["args"]]
        for k in w:
            if k not in takes:
                bad('%s: "%s" is not known. It takes: %s.' % (at, k, ", ".join(takes) if takes else "nothing"))
        for p in act["args"]:
            v = w.get(p["name"])
            if v is None:
                if p["required"]:
                    bad('%s: "%s" is needed.' % (at, p["name"]))
                continue
            if isinstance(v, str) and REF.fullmatch(v):
                continue
            m = wrong(p, v)
            if m:
                bad('%s: "%s" %s.' % (at, p["name"], m))
        each = "each" in s
        if each:
            e = s["each"]
            if not isinstance(e, list) and not (isinstance(e, str) and REF.fullmatch(e)):
                bad('%s: "each" should be a list, or a reference to a list such as "$rooms.items".' % at)
            elif isinstance(e, list) and len(e) > MAX_REPEATS:
                bad('%s: "each" has more than %d entries.' % (at, MAX_REPEATS))
            for n in names(e):
                if n not in known:
                    bad('%s: "each" uses $%s, but no earlier step has that id.' % (at, n))
        script = [p["name"] for p in act["args"] if p["type"] == "code"]  # "$" in a script is the language's own
        for n in dict.fromkeys(names({k: v for k, v in w.items() if k not in script})):
            if n in known or (each and n in ("item", "index")):
                continue
            bad('%s: $%s works only in a step with "each".' % (at, n) if n in ("item", "index") else "%s: $%s is used, but no earlier step has that id." % (at, n))
    return out


def effect(task, app):
    """What a task does, for the person: how many steps of each level."""
    cat, n = catalogue(app), {}
    for s in task["steps"]:
        level = cat["actions"][s["do"]]["level"]
        n[level] = n.get(level, 0) + 1
    return ", ".join("%d step%s %s" % (k, "s" if k > 1 else "", re.sub(r"^(\w+?)s\b", r"\1", LEVELS[l]) if k > 1 else LEVELS[l]) for l, k in n.items())


def main():
    if len(sys.argv) < 2:
        sys.exit("python3 check.py <task file>")

    def no(x):
        raise ValueError("%s is not a JSON number" % x)

    try:
        with open(sys.argv[1], encoding="utf-8-sig") as f:
            task = json.load(f, parse_constant=no)
    except ValueError as e:
        sys.exit("Not valid JSON: %s" % e)
    app = task.get("app") if isinstance(task, dict) else None
    if not isinstance(app, str) or app not in APPS:
        sys.exit('"app" should be one of: %s.' % ", ".join(APPS))
    bad = problems(task, app)
    if bad:
        sys.exit("\n".join(bad))
    print("OK. In %s it has %s. Whether the names in it exist in the model shows with Check only in Task Run." % (APPS[app], effect(task, app)))
    if app == "revit":
        print("Not looked at here: names of the Revit API, scripts, ids and the drawing of a title block. For that, with Node.js: node ../revit/scripts/revit.mjs check <task file> --context <context file>")


if __name__ == "__main__":
    main()
