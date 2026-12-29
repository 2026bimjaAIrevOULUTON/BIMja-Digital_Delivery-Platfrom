# -*- coding: utf-8 -*-
"""Checks the open Revit file against a standard, fixes what may be fixed, checks again and keeps a record in the file and beside it.
It never saves and never synchronises: that stays with the person, or with Clarity."""
import json

import System
from Autodesk.Revit import DB
from Autodesk.Revit.DB import ExtensibleStorage as ES

from handover.pack import ascii_json
from handover.run import Quiet, text_of
from standards import checks, record as records
from standards.checks import ASK, AUTO, HAND, Issue
from standards.standard import StandardError

SCHEMA = System.Guid("0b6c2a52-6f0e-4f0f-9a7e-3a1f5f0c7d41")
NAME = "Project standardisation"
PASSES = 4  # a fix can uncover the next one: a new sheet needs its values, a new template its views


def allowed(doc):
    if doc is None:
        raise StandardError("Open a Revit project first.")
    if doc.IsFamilyDocument:
        raise StandardError("This is a family. Open a project file and run again.")
    if int(doc.Application.VersionNumber) < 2022:
        raise StandardError("Revit 2022 or newer is needed.")


def scan(ctx):
    out = []
    for area in checks.AREAS:
        try:
            out += area(ctx)
        except Exception as e:  # one check that fails does not hide the others
            out.append(Issue("Check", area.__name__, area.__name__.replace("_", " "), "could not be checked", "checked", HAND, text_of(e)))
    return out


def begin(doc, name):
    """A started transaction whose Revit messages are collected instead of shown."""
    t = DB.Transaction(doc, name)
    t.Start()
    quiet, options = Quiet(), t.GetFailureHandlingOptions()
    options.SetFailuresPreprocessor(quiet)
    options.SetClearAfterRollback(True)
    t.SetFailureHandlingOptions(options)
    return t, quiet


def attempt(doc, issues):
    """One Revit transaction for these fixes. A fix that fails is undone alone. When Revit refuses the whole transaction they are tried one by one."""
    t, quiet = begin(doc, NAME)
    for i in issues:
        sub = DB.SubTransaction(doc)
        sub.Start()
        try:
            i.fix()
            sub.Commit()
            i.result = "fixed"
        except Exception as e:
            sub.RollBack()
            i.result = "not fixed: " + text_of(e)
    if t.Commit() == DB.TransactionStatus.Committed:
        return quiet.notes
    if len(issues) > 1:
        return [n for i in issues for n in attempt(doc, [i])]
    issues[0].result = "not fixed: " + "; ".join(quiet.notes or ["Revit refused the change"])
    return []


def fix(ctx, chosen, say):
    """Fixes what the standard lets a run fix, and what the person ticked. Returns every issue that was tried."""
    doc, tried = ctx.doc, {}
    for turn in range(PASSES):
        todo = [i for i in scan(ctx) if i.fix and i.id not in tried and (i.how == AUTO or i.how == ASK and i.id in chosen)]
        if not todo:
            break
        if ctx.copies:
            try:
                ctx.content()  # opened here, because opening a file does not belong inside a transaction
            except Exception:  # the fixes that need it say why
                pass
        areas = []
        for i in todo:
            tried[i.id] = i
            held = checks.owner(doc, i.uid)
            if held:
                i.result = "not fixed: " + held
            elif areas and areas[-1][0].area == i.area:
                areas[-1].append(i)
            else:
                areas.append([i])
        for group in areas:
            say("%s: %d" % (group[0].area, len(group)))
            for n in attempt(doc, group):
                ctx.note(n)
    return list(tried.values())


# ---------- the record inside the file ----------
def schema():
    s = ES.Schema.Lookup(SCHEMA)
    if s is None:
        b = ES.SchemaBuilder(SCHEMA)
        b.SetSchemaName("ProjectStandardRecord")
        b.SetReadAccessLevel(ES.AccessLevel.Public)
        b.SetWriteAccessLevel(ES.AccessLevel.Public)
        b.AddSimpleField("Record", System.String)
        s = b.Finish()
    return s


def history(doc):
    """Every run that is recorded in this file, newest first."""
    out, s = [], schema()
    for el in DB.FilteredElementCollector(doc).OfClass(ES.DataStorage).WherePasses(ES.ExtensibleStorageFilter(SCHEMA)):
        e = el.GetEntity(s)
        if e.IsValid():
            out.append(json.loads(e.Get[System.String]("Record")))
    return sorted(out, key=lambda r: r["at"], reverse=True)


def keep_in_file(doc, r):
    """A new element for each run, so nobody else's elements are borrowed and no earlier record is overwritten."""
    t = begin(doc, NAME + " record")[0]
    e = ES.Entity(schema())
    e.Set[System.String]("Record", ascii_json(r).decode("ascii"))
    ES.DataStorage.Create(doc).SetEntity(e)
    if t.Commit() != DB.TransactionStatus.Committed:
        raise StandardError("the record could not be kept in the Revit file")


# ---------- check and run ----------
def start(app, doc, std, mode, task):
    r = records.new(std, doc.Title, doc.PathName or "", app.Username, "Revit %s" % app.VersionNumber, mode)
    r["clarity_task"], r["cloud"], r["workshared"], r["detached"] = task, doc.IsModelInCloud, doc.IsWorkshared, doc.IsDetached
    return r


def check(app, doc, std, task=None):
    """Changes nothing. Returns the issues and the record."""
    allowed(doc)
    ctx = checks.Context(app, doc, std)
    try:
        issues, r = scan(ctx), start(app, doc, std, "check", task)
    finally:
        ctx.close()
    r["open"], r["notes"] = [i.data() for i in issues], ctx.notes
    return issues, r


def standardise(app, doc, std, chosen=(), task=None, say=lambda s: None):
    """chosen: the ids of the issues a person ticked. One undo in Revit takes the whole run back. Returns the record."""
    allowed(doc)
    if doc.IsReadOnly:
        raise StandardError("This file is open for reading only.")
    ctx, r = checks.Context(app, doc, std), start(app, doc, std, "run", task)
    group = DB.TransactionGroup(doc, NAME)
    group.Start()
    try:
        done = fix(ctx, set(chosen), say)
        r["changes"] = [i.data() for i in done]
        r["open"] = [i.data() for i in scan(ctx)]
        r["notes"] = ctx.notes
        keep_in_file(doc, r)
        group.Assimilate()
    except Exception:
        group.RollBack()
        raise
    finally:
        ctx.close()
    return r
