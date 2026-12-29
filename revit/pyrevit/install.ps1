# Copies the BIMja buttons to the folder pyRevit reads for this Windows user. Installs nothing else; needs no admin rights.
# INSTALL-BIMJA-IN-REVIT.cmd in the main folder runs it. Run it again after an update: it replaces the copy, so the tabs BIMja Standards
# and Handover of release 1.4.0 go.
$ErrorActionPreference = "Stop"
if (-not $env:APPDATA) { throw "Windows gives no APPDATA folder for this user, so there is no place to copy to." }
$from = Join-Path $PSScriptRoot "Handover.extension"
if (-not (Test-Path (Join-Path $from "lib/standards/run.py"))) { throw "Unzip the whole download first, then run this from the unzipped folder." }
$to = Join-Path $env:APPDATA "pyRevit/Extensions/Handover.extension"
if (Test-Path $to) {
  if (-not (Test-Path (Join-Path $to "lib/handover/pack.py"))) { throw "$to is there and is not from BIMja. Move it away and run this again." }
  Remove-Item -LiteralPath $to -Recurse -Force
}
New-Item -ItemType Directory -Force -Path (Split-Path $to) | Out-Null
Copy-Item -LiteralPath $from -Destination $to -Recurse
if ($env:OS -eq "Windows_NT") { Get-ChildItem -LiteralPath $to -Recurse -File | Unblock-File }
Write-Host "The BIMja buttons are in $to"
$found = @("$env:APPDATA/pyRevit-Master", "$env:PROGRAMDATA/pyRevit-Master", "$env:ProgramFiles/pyRevit-Master", "$env:APPDATA/pyRevit/pyRevit_config.ini") | Where-Object { Test-Path $_ }
if (-not $found) { Write-Host "pyRevit was not found in its usual places. If Revit has no pyRevit tab, install pyRevit first: https://github.com/pyrevitlabs/pyRevit/releases" }
Write-Host "Restart Revit, or press Reload on the pyRevit tab. The panels Project Standards and Revit handover are on the BIMja tab."
Write-Host "If they do not: pyRevit tab, Settings, Custom Extension Folders, add $(Split-Path $to), then Save Settings and Reload."
