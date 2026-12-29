# Runs the real installer on Windows with stand-ins for Program Files and the person's folders. The Navisworks add-in is compiled with the
# compiler in the package, against the make-believe Navisworks (agent/navisworks/stubs). Nothing of the PC's own is touched.
# On GitHub's machine it also opens BIMja in the browser there: from its icon, and, with $env:BIMJA_CODEX (OpenAI's Codex, the engine of the
# ChatGPT desktop app), through the installed plugin.
$ErrorActionPreference = "Stop"; $bad = 0
function Is($what, $ok) { if ($ok) { Write-Host "ok   $what" } else { Write-Host "BAD  $what" -ForegroundColor Red; $script:bad++ } }
$repo = Resolve-Path "$PSScriptRoot\..\.."; $t = Join-Path ([IO.Path]::GetTempPath()) "bimja installer $(Get-Random)"; $programs = "$t\Program Files"; $roaming = "$t\Roaming"; $local = "$t\Local"
dotnet build "$repo\agent\navisworks\stubs" -c Release -f net48 --nologo -v q; if ($LASTEXITCODE) { exit 1 }; $stub = "$repo\agent\navisworks\stubs\bin\Release\net48\Autodesk.Navisworks.Api.dll"
foreach ($f in "Navisworks Manage 2026\Autodesk.Navisworks.Api.dll", "Navisworks Simulate 2025\Autodesk.Navisworks.Api.dll", "Revit 2026\Revit.exe", "Revit 2023\Revit.exe", "AutoCAD 2025\acad.exe", "AutoCAD LT 2025\acad.exe") { New-Item -ItemType File -Force "$programs\Autodesk\$f" | Out-Null }
New-Item -ItemType File -Force "$roaming\Autodesk\ApplicationPlugins\BIMja.RenderStudio.bundle\PackageContents.xml" | Out-Null
$package = @(Get-ChildItem "$repo\dist-agent" -Directory | Where-Object { $_.Name -match "^BIMja-\d" })[0].FullName; $copy = "$t\Downloads\BIMja 1"; Copy-Item $package $copy -Recurse
New-Item -ItemType Directory -Force "$t\home\Documents", "$t\home\.bimja", "$t\Empty", "$t\codex" | Out-Null; $env:CODEX_HOME = "$t\codex"
function Run([string[]]$more, $in = $programs) {
    $was = $env:USERPROFILE; $env:USERPROFILE = "$t\home"
    try { $o = & powershell -NoProfile -ExecutionPolicy Bypass -File "$copy\install\install.ps1" -Yes -NoPause -AppData $roaming -LocalAppData $local -Desktop "$t\Desktop" -ProgramFolders $in -ApiReferences $stub @more 2>&1 | Out-String; $script:code = $LASTEXITCODE } finally { $env:USERPROFILE = $was }
    Write-Host $o; return $o
}
$menu = "$roaming\Microsoft\Windows\Start Menu\Programs"; $root = "$local\Programs\BIMja\agent"

# A PC with release 1.5.0 or earlier and none of the three programs: both servers, the plugin BIMja-agent, the separate app folder, its file at sign-in
@"
model = "x"

[mcp_servers.other]
command = 'y'

[mcp_servers.bimjaagent]
command = '$root\tools\node\node.exe'
args = ['$root\server\bimjaagent.mjs']

[mcp_servers.bimja-agent]
command = 'D:\BIMja\tools\node\node.exe'
args = ['D:\BIMja\plugin\chatgpt\gateway.mjs']

[marketplaces.bimja-local]
source_type = "local"
source = 'D:\BIMja'

[plugins."bimja-agent@bimja-local"]
enabled = true
"@ | Set-Content "$t\codex\config.toml" -Encoding ASCII
foreach ($f in "$root\server\old.mjs", "$t\Old\BIMja\INSTALL-BIMJA-IN-CHATGPT.cmd", "$menu\Startup\BIMja ChatGPT connection.cmd") { New-Item -ItemType File -Force $f | Out-Null }; @{ platform = "$t\Old\BIMja" } | ConvertTo-Json | Set-Content "$t\home\.bimja\chatgpt.json" -Encoding ASCII
$o = Run @() "$t\Empty"; Is "without the three programs: the BIMja app is installed, and it says so" ($code -eq 0 -and $o -match "Installed for: the BIMja app" -and $o -match "only the BIMja app was installed")
$toml = Get-Content "$t\codex\config.toml" -Raw; Is "from 1.5.0: one plugin with the one server in it, the rest of the settings stays" ($toml -notmatch "mcp_servers\.bimja" -and $toml -notmatch "bimja-local" -and ([regex]::Matches($toml, '(?m)^\[plugins\."bimjaagent@bimja"\]')).Count -eq 1 -and $toml.Contains("[mcp_servers.other]") -and $toml.Contains('model = "x"')); Write-Host $toml
Is "the earlier files are gone, the earlier app folder is named and left to the person" (-not (Test-Path "$root\server\old.mjs") -and -not (Test-Path "$menu\Startup\BIMja ChatGPT connection.cmd") -and $o.Replace("`r", "").Replace("`n", "") -match "The earlier BIMja folder" -and (Test-Path "$t\Old\BIMja"))
$sh = New-Object -ComObject WScript.Shell; foreach ($f in "$menu\BIMja.lnk", "$t\Desktop\BIMja.lnk") { $l = $sh.CreateShortcut($f); Is "icon $(Split-Path $f)" ((Test-Path $f) -and (Test-Path $l.TargetPath) -and $l.TargetPath -like "*\tools\node\node.exe" -and (Test-Path $l.Arguments.Trim('"')) -and (Test-Path ($l.IconLocation -replace ",\d+$"))) }
Is "Start menu, BIMja in ChatGPT" ((Get-Content "$menu\BIMja in ChatGPT.url" -Raw) -match "URL=codex://new\?prompt=%5B%40bimjaagent")

$plugins = "$roaming\Autodesk\ApplicationPlugins"; $buttons = "$roaming\pyRevit\Extensions\Handover.extension"
# What release 1.4.0 left: its two tabs of their own
foreach ($f in "lib\handover\pack.py", "BIMja Standards.tab\Project Standards.panel\bundle.yaml", "Handover.tab\Revit handover.panel\bundle.yaml") { New-Item -ItemType File -Force "$buttons\$f" | Out-Null }
foreach ($round in 1, 2) {
    $o = Run @(); Is "round ${round}: finishes" ($code -eq 0); Is "finds the four programs, not LT" ($o -match "Navisworks Manage 2026" -and $o -match "Navisworks Simulate 2025" -and $o -match "Revit 2026" -and $o -match "AutoCAD 2025" -and $o -notmatch "AutoCAD LT 2025")
    foreach ($f in "BIMjaAgent.bundle\Contents\v23\BIMja.Agent.Navisworks.dll", "BIMjaAgent.bundle\Contents\v22\BIMja.Agent.Navisworks.dll", "BIMjaAgent.bundle\Contents\v23\en-US\BIMjaAgentRibbon.xaml", "BIMjaAgent.bundle\Contents\v23\Images\BIMjaAgent_run_32.ico", "BIMjaAutoCAD.bundle\Contents\2025\BIMja.Agent.AutoCAD.dll", "BIMjaAutoCAD.bundle\PackageContents.xml", "BIMja.RenderStudio.bundle\PackageContents.xml") { Is $f (Test-Path "$plugins\$f") }
    if (Test-Path "$local\BIMja\agent\navisworks-build.txt") { Get-Content "$local\BIMja\agent\navisworks-build.txt" -TotalCount 15 | Write-Host; exit 1 }
}
Is "built with every part" ($o -notmatch "Built without"); $x = [xml](Get-Content "$plugins\BIMjaAgent.bundle\PackageContents.xml" -Raw); Is "Navisworks 2025 and 2026 each load their own" (@($x.ApplicationPackage.Components).Count -eq 2)
$dll = [IO.File]::ReadAllBytes("$plugins\BIMjaAgent.bundle\Contents\v23\BIMja.Agent.Navisworks.dll"); Is "the DLL holds the list of actions" ([Text.Encoding]::ASCII.GetString($dll).Contains("sets.create_by"))
Is "Revit" ((Test-Path "$roaming\Autodesk\Revit\Addins\2026\BIMja.Bridge\BIMja.Bridge.dll") -and (Test-Path "$roaming\Autodesk\Revit\Addins\2026\BIMja.Bridge.addin") -and -not (Test-Path "$roaming\Autodesk\Revit\Addins\2025"))
Is "the pyRevit buttons, as they are in the repository" (-not (Compare-Object @(Get-ChildItem "$repo\revit\pyrevit\Handover.extension" -Recurse -File | Get-FileHash | ForEach-Object Hash | Sort-Object) @(Get-ChildItem "$roaming\pyRevit\Extensions\Handover.extension" -Recurse -File | Get-FileHash | ForEach-Object Hash | Sort-Object))); Is "says that pyRevit is not there, and what an older Revit gets" ($o -match "pyRevit itself was not found" -and $o -match "Revit 2023: the BIMja tab has only Project Standards and Revit handover"); Is "one BIMja tab for them, and the two of 1.4.0 are gone" ("$(Get-ChildItem $buttons -Directory -Filter *.tab | ForEach-Object Name)" -eq "BIMja.tab")
New-Item -ItemType File -Force "$roaming\pyRevit\Extensions\Other.extension\mine.txt" | Out-Null
$note = Get-Content "$local\BIMja\agent\install.json" -Raw | ConvertFrom-Json; Is "says where it is" ((Test-Path "$($note.root)\server\bimjaagent.mjs") -and (Test-Path $note.node) -and $note.node -like "*tools\node\node.exe"); Is "and where this person's Documents are" ($note.files -eq "$t\home\Documents\BIMja" -or $note.files -eq (Join-Path ([Environment]::GetFolderPath("MyDocuments")) "BIMja")); Is "the plugin files are there" (Test-Path "$($note.root)\chat\bimjaagent.zip")
$toml = Get-Content "$t\codex\config.toml" -Raw; Is "added to the ChatGPT app's settings, which stay" ($toml.Contains('[plugins."bimjaagent@bimja"]') -and $toml.Contains('model = "x"')); $answer = & $note.node "$($note.root)\server\bimjaagent.mjs" call bimja_apps "{}" | Out-String; Is "the installed server answers" ($answer -match "not_connected"); Write-Host $answer
Is "what a script in Revit needs is where the add-in looks for it" (-not (@("BIMja.Script.dll", "Microsoft.CodeAnalysis.dll", "Microsoft.CodeAnalysis.CSharp.dll", "LICENSE-compiler.txt") | Where-Object { -not (Test-Path "$local\Programs\BIMja\agent\tools\script\$_") -and -not (Test-Path "$($note.root)\tools\script\$_") }))
Is "the ChatGPT web start is there" ((Test-Path "$($note.root)\CONNECT-CHATGPT-WEB.cmd") -and (Test-Path "$($note.root)\web\win-proxy.mjs"))
if ($env:CI) {
    function Unseen { @(Get-CimInstance Win32_Process -Filter "Name = 'node.exe'" | Where-Object { $_.CommandLine -match 'connect\.mjs' -and $_.ExecutablePath -like "$root\*" }) }
    function Press-Icon { $w = [Diagnostics.Stopwatch]::StartNew(); Start-Process "$t\Desktop\BIMja.lnk"; $script:page = ""; while ($script:page -notmatch "data-package" -and $w.Elapsed.TotalSeconds -lt 30) { $script:page = (curl.exe -4 -s --max-time 2 http://localhost:5173/ | Out-String); Start-Sleep -Milliseconds 50 }; return [Math]::Round($w.Elapsed.TotalSeconds, 1) }
    # Through the plugin first, while nothing of BIMja runs: the time that a chat waits for "open BIMja" on a fresh installation.
    if ($env:BIMJA_CODEX) { $was = $env:LOCALAPPDATA; $env:LOCALAPPDATA = $local; node "$repo\tests\agent\codex.mjs" --work; Is "the plugin works in OpenAI's own program" ($LASTEXITCODE -eq 0); $env:LOCALAPPDATA = $was }
    $o = Run @(); Is "an update ends BIMja's unseen server by itself" ($code -eq 0 -and (Unseen).Count -eq 0); $o | Out-Null
    $s = Press-Icon; Is "the icon opens BIMja's page ($s s on a fresh installation), with nothing but its own files" ($page -match 'data-package="windows"' -and (Unseen).Count -eq 1)
    Unseen | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }; Start-Sleep 1; $s = Press-Icon; Is "and the next time ($s s)" ($page -match 'data-package="windows"')
}
$busy = Start-Process $note.node -ArgumentList '-e "setTimeout(()=>{},60000)"' -PassThru -WindowStyle Hidden; Start-Sleep 1; $o = Run @(); Is "stops with a plain reason while a chat uses it" ($code -eq 1 -and $o -match "is using BIMja" -and (Test-Path $note.node)); $busy.Kill(); $busy.WaitForExit()
$o = Run @("-Uninstall"); Is "taken out" ($code -eq 0 -and -not (Test-Path "$plugins\BIMjaAgent.bundle") -and -not (Test-Path "$plugins\BIMjaAutoCAD.bundle") -and -not (Test-Path "$roaming\Autodesk\Revit\Addins\2026\BIMja.Bridge") -and -not (Test-Path $note.root)); Is "and the pyRevit buttons, not the person's own" (-not (Test-Path "$roaming\pyRevit\Extensions\Handover.extension") -and (Test-Path "$roaming\pyRevit\Extensions\Other.extension\mine.txt")); Is "the other BIMja add-in stays" (Test-Path "$plugins\BIMja.RenderStudio.bundle\PackageContents.xml")
$toml = Get-Content "$t\codex\config.toml" -Raw; Is "and out of the chat's settings" ($toml -notmatch "bimja" -and $toml.Contains("[mcp_servers.other]") -and $toml.Contains('model = "x"')); Is "the icons are gone" (-not (Get-ChildItem $menu, "$t\Desktop" -Filter "BIMja*"))
if ($env:CI -and $env:BIMJA_CODEX) { node "$repo\tests\agent\codex.mjs" --gone; Is "nothing of BIMja is left in OpenAI's program" ($LASTEXITCODE -eq 0) }
# Without a server: the installer puts that plugin into ChatGPT's desktop app by itself, and the next run replaces it
$inside = "$root\chatgpt-inside\plugins\bimjaagent"; $other = "model = `"x`"`r`n`r`n[mcp_servers.other]`r`ncommand = 'y'`r`n"; function Toml { Get-Content "$t\codex\config.toml" -Raw }
function One { $x = Toml; return (@([regex]::Matches($x, '(?m)^\[marketplaces\.bimja[\w-]*\]|^\[plugins\."bimja[^\]]*\]') | ForEach-Object Value) -join ",") -eq '[marketplaces.bimja-inside],[plugins."bimjaagent@bimja-inside"]' -and $x -notmatch "mcp_servers\.bimja" -and $x.Contains("[mcp_servers.other]") }
Set-Content "$t\codex\config.toml" $other -Encoding ASCII; $o = Run @("-NoServer") "$t\Empty"; $flat = $o -replace "\s+", " "
Is "without a server: one plugin, no server, the other settings stay" ($code -eq 0 -and (One)); Write-Host (Toml); Is "it says so, asks for the restart last, and says what it cannot change" ($flat -match "plugin without a server is in ChatGPT" -and $flat -match "Upload new version" -and $flat.TrimEnd() -match "Now start ChatGPT again\.[^=]*open BIMja\.$")
Is "its folder has no server" (-not (Get-ChildItem "$root\chatgpt-inside" -Recurse -File | Where-Object { $_.Name -match "mcp" -or ($_.Length -lt 100000 -and (Get-Content $_.FullName -Raw) -match "mcpServers") })); Is "Start menu, BIMja in ChatGPT, for that plugin" ((Get-Content "$menu\BIMja in ChatGPT.url" -Raw) -match "bimjaagent%40bimja-inside")
$l = $sh.CreateShortcut("$menu\BIMja live view.lnk"); Is "Start menu, BIMja live view" ((Test-Path "$menu\BIMja live view.lnk") -and (Test-Path $l.TargetPath) -and $l.TargetPath -like "*live.html" -and (Test-Path "$inside\skills\bimja-app\assets\BIMja.html"))
$v = (Get-Content "$repo\agent\version.txt" -Raw).Trim(); foreach ($f in "$inside\plugin.json", "$inside\.codex-plugin\plugin.json") { [IO.File]::WriteAllText($f, [IO.File]::ReadAllText($f).Replace("`"version`": `"$v`"", "`"version`": `"1.0.0`"")) } # as if an older BIMja had put it there
if ($env:CI -and $env:BIMJA_CODEX) { node "$repo\tests\agent\codex-inside.mjs" --installed --version 1.0.0; Is "an older one is in OpenAI's program" ($LASTEXITCODE -eq 0) }
New-Item -ItemType File -Force "$t\codex\plugins\cache\bimja-inside\bimjaagent\0.9.0\old.txt" | Out-Null; $before = Toml; $o = Run @("-NoServer") "$t\Empty"; Is "the next run replaces it: the same settings, new files, nothing of the old copy" ($code -eq 0 -and (Toml) -eq $before -and (Get-Content "$inside\plugin.json" -Raw).Contains("`"$v`"") -and -not (Test-Path "$t\codex\plugins\cache\bimja-inside"))
if ($env:CI -and $env:BIMJA_CODEX) { $was = $env:LOCALAPPDATA; $env:LOCALAPPDATA = $local; node "$repo\tests\agent\codex-inside.mjs" --installed; Is "and OpenAI's program has the new one, once, and runs BIMja with it" ($LASTEXITCODE -eq 0); $env:LOCALAPPDATA = $was }
$chrome = "$env:ProgramFiles\Google\Chrome\Application\chrome.exe"; if ($env:CI -and (Test-Path $chrome)) { $env:BIMJA_CHROMIUM = $chrome; $was = $env:LOCALAPPDATA; $env:LOCALAPPDATA = $local; node "$repo\tests\agent\live.mjs" "$root\chatgpt-inside"; Is "the live view follows a chat's work on this PC" ($LASTEXITCODE -eq 0); $env:LOCALAPPDATA = $was; Remove-Item Env:BIMJA_CHROMIUM }
# From the plugin with a server, when the person says no to it: that one goes
Set-Content "$t\codex\config.toml" ($other + "`r`n[marketplaces.bimja]`r`nsource_type = `"local`"`r`nsource = '$root\chatgpt'`r`n`r`n[plugins.`"bimjaagent@bimja`"]`r`nenabled = true`r`n") -Encoding ASCII; $o = Run @("-NoServer") "$t\Empty"; Is "a server that is there is not kept without a yes" ($code -eq 0 -and (One))
# Managed settings that refuse plugins from the PC: said, nothing written, the app is installed all the same
$o = Run @("-Uninstall"); Is "taken out of ChatGPT too" ((Toml) -notmatch "bimja" -and -not (Get-ChildItem $menu, "$t\Desktop" -Filter "BIMja*")); $env:BIMJA_CODEX_POLICY = "$t\requirements.toml"; Set-Content $env:BIMJA_CODEX_POLICY "[marketplaces]`r`nrestrict_to_allowed_sources = true" -Encoding ASCII; $before = Toml
$o = Run @() "$t\Empty"; $flat = $o -replace "\s+", " "; Is "managed settings refuse: said in plain words, ChatGPT is left as it is, the app is installed" ($code -eq 0 -and $flat -match "Nothing was changed in ChatGPT: the managed settings of this PC" -and $flat -match "Installed for: the BIMja app" -and $flat -notmatch "Now start ChatGPT again" -and (Toml) -eq $before -and -not (Test-Path "$menu\BIMja in ChatGPT.url")); Remove-Item Env:BIMJA_CODEX_POLICY
$o = Run @("-Uninstall"); Is "and out again" ($code -eq 0 -and (Toml) -eq $before)
# The plugin alone, on a PC with nothing of BIMja: it has the whole web app and Node.js inside. ChatGPT's desktop app takes it from an upload; here a marketplace names it.
if ($env:CI -and $env:BIMJA_CODEX) {
    $alone = Get-ChildItem "$repo\dist-agent" -Directory -Filter "BIMja-plugin-*" | Select-Object -First 1; $shop = "$t\plugin alone"; New-Item -ItemType Directory -Force "$shop\.agents\plugins", "$shop\plugins", "$t\codex2", "$t\Empty\Local" | Out-Null
    Copy-Item $alone.FullName "$shop\plugins\bimjaagent" -Recurse; Copy-Item (Get-ChildItem "$copy\chatgpt\.agents\plugins\marketplace.json" -Force).FullName "$shop\.agents\plugins"
    "[marketplaces.bimja]`nsource_type = `"local`"`nsource = '$shop'`n`n[plugins.`"bimjaagent@bimja`"]`nenabled = true`n" | Set-Content "$t\codex2\config.toml" -Encoding ASCII
    $was = $env:LOCALAPPDATA, $env:CODEX_HOME; $env:LOCALAPPDATA = "$t\Empty\Local"; $env:CODEX_HOME = "$t\codex2"; node "$repo\tests\agent\codex.mjs" --work; Is "the plugin alone, with nothing of BIMja installed, opens the web app and works in it" ($LASTEXITCODE -eq 0); $env:LOCALAPPDATA, $env:CODEX_HOME = $was
}
Remove-Item $t -Recurse -Force -ErrorAction SilentlyContinue; if ($bad) { Write-Host "$bad BAD"; exit 1 }; Write-Host "agent installer OK"; exit 0
