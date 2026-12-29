# -*- coding: utf-8 -*-
"""The same run in IMAGINiT Clarity: task() is what Clarity's PyRevit script task calls for each model, launch() asks Clarity's
REST service to start that task from Revit. Clarity opens, synchronises and closes the models; nothing here does."""
import json
import os
import sys

from standards import record as records, run, standard
from standards.standard import StandardError


def document(ui):
    """The model Clarity has opened. ui is what pyRevit calls __revit__: the application with or without a user interface."""
    active = getattr(ui, "ActiveUIDocument", None)
    if active is not None:
        return active.Document
    app = getattr(ui, "Application", ui)
    docs = [d for d in app.Documents if not d.IsLinked and not d.IsFamilyDocument]
    if len(docs) != 1:
        raise StandardError("%d models are open, so it is not clear which one to check." % len(docs))
    return docs[0]


def task(ui, env):
    """Runs without any window. An error stops the Clarity task, and Clarity then does not synchronise the model."""
    path = (env.get("BIMjaStandard") or "").strip()
    if not path:
        raise StandardError("Fill in BIMjaStandard in the Clarity task: the full path of the standards file.")
    doc, std = document(ui), standard.load(path)
    app, wanted = doc.Application, (env.get("BIMjaMode") or "Check only").strip().lower() == "fix"
    tid = env.get("CLARITYTASKID")
    if wanted and not doc.IsDetached:
        r = run.standardise(app, doc, std, task=tid, say=lambda s: sys.stdout.write("%s\n" % s))
        r["notes"].append("Clarity keeps these changes only when Live Model Update is Yes on the task.")
    else:
        issues, r = run.check(app, doc, std, task=tid)
        if wanted:
            r["notes"].append("Nothing was fixed: Clarity opened a detached copy. Set Live Model Update to Yes on the task.")
    s = std.section("Record")
    folder = (env.get("BIMjaRecords") or "").strip() or (s.get("folder") if s is not None else None) or os.path.join(std.folder, "records")
    where, n = records.write(r, folder), records.summary(r)
    sys.stdout.write("%s: %d fixed, %d not fixed, %d open. Record: %s\n" % (r["file"], n["fixed"], n["failed"], n["open"], where))
    return r


# ---------- starting the Clarity task from Revit ----------
def request(cfg, token):
    """The one call that starts a Clarity task. The address is the one your Clarity server shows for launching a task (Task, POST)."""
    url = (cfg.get("url") or "").strip()
    if not url.lower().startswith(("https://", "http://")) or "{" in url or "<" in url:
        raise StandardError("The Clarity address must be the full one from your Clarity server's API page, with the task's number filled in.")
    if not token:
        raise StandardError("Clarity needs a token. Get one from your Clarity server's API page or your Clarity administrator.")
    return url, {"Authorization": (cfg.get("scheme") or "Bearer") + " " + token, "Content-Type": "application/json"}, cfg.get("body") or "{}"


def post(url, headers, body):
    if sys.platform == "cli":
        import clr
        for name in ("System", "System.Net.WebClient", "System.Net.WebHeaderCollection"):
            try:
                clr.AddReference(name)
            except Exception:  # the name depends on the .NET version Revit runs on
                pass
        from System.Net import WebClient
        c = WebClient()
        for k, v in headers.items():
            c.Headers.Add(k, v)
        return c.UploadString(url, "POST", body)
    from urllib.request import Request, urlopen
    with urlopen(Request(url, body.encode("utf-8"), headers, method="POST"), timeout=60) as answer:
        return answer.read().decode("utf-8")


def launch(cfg, token, send=post):
    json.loads(cfg.get("body") or "{}")
    try:
        return send(*request(cfg, token))
    except StandardError:
        raise
    except Exception as e:
        raise StandardError("Clarity did not start the task: %s" % (u"%s" % e).split("\n")[0].replace(token, "***"))
