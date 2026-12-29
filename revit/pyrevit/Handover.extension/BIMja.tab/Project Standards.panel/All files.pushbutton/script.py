# -*- coding: utf-8 -*-
import os

from pyrevit import forms, script

from standards import clarity, record as records, ui


def main():
    cfg = records.settings().get("clarity") or {}
    use, other = "Use it", "Enter another address"
    pick = forms.alert("Use this Clarity task?\n\n%s" % cfg["url"], title="Clarity", options=[use, other]) if cfg.get("url") else other
    if not pick:
        return
    if pick == other:
        url = forms.ask_for_string(prompt="Address that starts the BIMja task, from your Clarity administrator (see STANDARDS.md)", default=cfg.get("url") or "", title="Clarity")
        if not url:
            return
        cfg["url"] = url
        records.keep(clarity=cfg)
    token = os.environ.get("BIMJA_CLARITY_TOKEN") or forms.ask_for_string(prompt="Clarity token for this run. It is not kept", title="Clarity")
    if not token:
        return
    plain = "\n\nThis address is not encrypted (http), so the token can be read on the network." if cfg["url"].lower().startswith("http:") else ""
    if forms.alert("Start the Clarity task now?\n\n%s\n\nIt runs on every model the task is set to. If the task is set to Fix with Live Model Update on, those models are changed and synchronised.%s" % (cfg["url"], plain), title="Clarity", yes=True, no=True):
        script.get_output().print_md("Clarity answered: %s" % ui.text(clarity.launch(cfg, token)))


ui.guarded(main)
