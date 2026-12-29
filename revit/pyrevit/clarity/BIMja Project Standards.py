# -*- coding: utf-8 -*-
"""IMAGINiT Clarity, PyRevit script task: checks or fixes one model against the project standard. Set-up: STANDARDS.md, "All files through Clarity".
Clarity hands each setting of the XML file beside this script over as an environment variable."""
import os
import sys

lib = os.path.join(os.environ.get("BIMjaFolder") or r"C:\ProgramData\BIMja\Handover.extension", "lib")
if not os.path.isdir(lib):
    raise Exception("BIMja is not on this task server: there is no folder %s. Set BIMjaFolder in the Clarity task." % lib)
if lib not in sys.path:
    sys.path.insert(0, lib)

from standards import clarity  # noqa: E402

clarity.task(__revit__, os.environ)  # noqa: F821
