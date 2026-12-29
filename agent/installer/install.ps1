# Installs BIMja on this PC, for this Windows user only: the BIMja app (it works without the internet), the BIMja tab in Navisworks,
# Revit and AutoCAD where they are there, and the plugin bimjaagent for ChatGPT's desktop app and the other chats on this PC.
# Started by INSTALL-BIMJA.cmd. No administrator rights, nothing is downloaded.
#
#   1. copies this package to %LOCALAPPDATA%\Programs\BIMja\agent, so the extracted folder can go, and puts BIMja in the Start menu
#      and on the desktop
#   2. AutoCAD 2024 to 2027:  %APPDATA%\Autodesk\ApplicationPlugins\BIMjaAutoCAD.bundle
#   3. Revit 2025 to 2027:    %APPDATA%\Autodesk\Revit\Addins\<year>\BIMja.Bridge
#   4. Navisworks 2022 to 2027 (Manage, Simulate): the add-in is compiled here against your own Navisworks, because each year needs its
#      own build and Autodesk's files may not be shipped; then %APPDATA%\Autodesk\ApplicationPlugins\BIMjaAgent.bundle.
#      The compiler is Microsoft's (Microsoft.Net.Compilers.Toolset, MIT licence), in the tools folder of this package.
#      BIMja's other Navisworks add-in (Export BIMja, Clashes by zone) stays as it is.
#   5. pyRevit buttons (Project Standards, Revit handover), on the same BIMja tab, for Revit 2022 to 2027:  %APPDATA%\pyRevit\Extensions\Handover.extension
#   6. ChatGPT's desktop app: puts the plugin without a server into it and replaces the one that an earlier run put there, so that BIMja is
#      there once. The plugin with a local server is a question of its own, answered no unless the person says yes; one from an earlier
#      version is never brought up to date without asking. Where the PC's managed settings refuse plugins, nothing is written there.
#   7. asks, for each other chat found on this PC, whether to add BIMja's local server to it; one that has it is brought up to date
#
#   -Uninstall   takes all of it out again. Documents\BIMja (your tasks, contexts and results) stays.
param(
    [switch]$Uninstall, [switch]$Yes, [switch]$NoPause, [switch]$NoChats,
    [switch]$NoServer, # answers no wherever a local server for a chat is asked about, also with -Yes
    # For tests: stand-ins for the folders, and DLLs to compile against instead of Navisworks' own.
    [string]$AppData = $env:APPDATA, [string]$LocalAppData = $env:LOCALAPPDATA, [string[]]$ProgramFolders, [string[]]$ApiReferences, [string]$Desktop = [Environment]::GetFolderPath("Desktop")
)
$ErrorActionPreference = "Stop"
$Package = Split-Path $PSScriptRoot -Parent
$Root = Join-Path $LocalAppData "Programs\BIMja\agent"; $Data = Join-Path $LocalAppData "BIMja\agent"
$Plugins = Join-Path $AppData "Autodesk\ApplicationPlugins"; $RevitAddins = Join-Path $AppData "Autodesk\Revit\Addins"
if (-not $ProgramFolders) { $ProgramFolders = @($env:ProgramFiles, $env:ProgramW6432) | Where-Object { $_ } | Select-Object -Unique }
$Menu = Join-Path $AppData "Microsoft\Windows\Start Menu\Programs"; $Icons = @((Join-Path $Menu "BIMja.lnk"), (Join-Path $Desktop "BIMja.lnk"), (Join-Path $Menu "BIMja in ChatGPT.url"), (Join-Path $Menu "BIMja live view.lnk"))
$RoslynSha512 = "af26e52b26f1e7f03bb6d3bdbc919814e45bc2e0d337d8e163cddb82743c3fdeefb12363c14f4bad0284d0d4aa723597ea3a09c923e566ea035b92d78a9f4203"

function Say($t) { Write-Host $t }
function Step($t) { Write-Host ""; Write-Host "== $t" -ForegroundColor Cyan }
function End($code) { if (-not $NoPause -and [Environment]::UserInteractive) { Write-Host ""; Read-Host "Press Enter to close" | Out-Null }; exit $code }
function AskServer($q) { if ($NoServer) { return $false }; return Ask $q }
function ChatGptOpen { return @(Get-Process -Name ChatGPT, Codex -ErrorAction SilentlyContinue).Count -gt 0 }
function Ask($q) { if ($Yes) { return $true }; if (-not [Environment]::UserInteractive) { return $false }; return (Read-Host "$q [y/N]") -match '^(y|yes)$' }
trap { Write-Host ""; Write-Host "STOPPED: $($_.Exception.Message)" -ForegroundColor Red; Write-Host "What was installed before this step stays. Nothing was changed in Navisworks, Revit or AutoCAD themselves."; End 1 }

function Find-App($pattern, $file) {
    $l = @(); foreach ($b in $ProgramFolders) { $l += @(Get-ChildItem -LiteralPath (Join-Path $b "Autodesk") -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -match $pattern -and (Test-Path -LiteralPath (Join-Path $_.FullName $file)) }) }
    return @($l | Sort-Object Name -Unique)
}
function Remove-Own($path) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Recurse -Force; Say "Removed $path" } }
function Node { $n = Join-Path $Root "tools\node\node.exe"; if (Test-Path -LiteralPath $n) { return $n }; $c = Get-Command node -ErrorAction SilentlyContinue; if ($c) { return $c.Source }; return $null }
function Chats([string[]]$arguments) {
    $n = Node; $tool = Join-Path $Root "server\clients.mjs"; if (-not $n -or -not (Test-Path -LiteralPath $tool)) { return $null }
    $env:BIMJA_AGENT_NODE = $n; $text = (& $n $tool @arguments | Out-String); try { return $text | ConvertFrom-Json } catch { return $null }
}

$open = @(@{ P = "Roamer"; N = "Navisworks" }, @{ P = "Revit"; N = "Revit" }, @{ P = "acad"; N = "AutoCAD" } | Where-Object { Get-Process -Name $_.P -ErrorAction SilentlyContinue } | ForEach-Object { $_.N })
if ($open.Count -gt 0) { throw "$($open -join ' and ') is open. Save your work, close it, and run this again." }
# ChatGPT reads its plugins when it starts, and may write its settings while it runs.
if (-not $NoChats) { for ($i = 0; $i -lt 3 -and (ChatGptOpen); $i++) { Write-Host "ChatGPT is open. Close it completely, also its icon near the clock (right-click, Quit)." -ForegroundColor Yellow; if ($Yes -or -not [Environment]::UserInteractive) { break }; Read-Host "Then press Enter" | Out-Null } }

# BIMja's own local server runs unseen while a BIMja window is open and a minute after: it is ended here. Nothing is lost, the projects are in the browser.
Get-CimInstance Win32_Process -Filter "Name = 'node.exe'" -ErrorAction SilentlyContinue | Where-Object { $_.ExecutablePath -and $_.ExecutablePath.StartsWith("$Root\", [StringComparison]::OrdinalIgnoreCase) -and $_.CommandLine -match 'connect\.mjs"?\s+--no-open\s+--(unseen|keeper)' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue; Wait-Process -Id $_.ProcessId -Timeout 5 -ErrorAction SilentlyContinue }
# A chat or the ChatGPT web connection that runs from the installed folder would keep its files in use.
$using = @(Get-Process -Name node, tunnel-client -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith("$Root\", [StringComparison]::OrdinalIgnoreCase) })
if ($using.Count -gt 0) { throw "A chat on this PC is using BIMja. Close the chat app completely (also its icon near the clock) and the window BIMja for ChatGPT on the web, then run this again." }

if ($Uninstall) {
    Step "Taking BIMja out"
    if (-not $NoChats) { $st = Chats @("status"); if ($st) { foreach ($c in $st.clients) { if ($c.added) { $r = Chats @("remove", $c.id); if ($r -and -not $r.error) { Say "Taken out of $($c.name)" } else { Say "Could not take it out of $($c.name): $($r.error)" } } } } }
    Remove-Own (Join-Path $Plugins "BIMjaAgent.bundle"); Remove-Own (Join-Path $Plugins "BIMjaAutoCAD.bundle")
    foreach ($y in 2025..2027) { Remove-Own (Join-Path $RevitAddins "$y\BIMja.Bridge"); Remove-Own (Join-Path $RevitAddins "$y\BIMja.Bridge.addin") }
    $buttons = Join-Path $AppData "pyRevit\Extensions\Handover.extension"; if (Test-Path -LiteralPath (Join-Path $buttons "lib\handover\pack.py")) { Remove-Own $buttons }
    foreach ($f in $Icons) { Remove-Own $f }
    Remove-Own $Root; if (Test-Path -LiteralPath (Join-Path $Data "install.json")) { Remove-Item -LiteralPath (Join-Path $Data "install.json") -Force }; if (Test-Path -LiteralPath (Join-Path $Data "files.txt")) { Remove-Item -LiteralPath (Join-Path $Data "files.txt") -Force }
    Say ""; Say "Done. Your files in Documents\BIMja are still there, and the projects of the BIMja app are still in your browser."; End 0
}

$version = (Get-Content -LiteralPath (Join-Path $Package "version.txt") -Raw).Trim()
Step "BIMja $version"
Get-ChildItem -LiteralPath $Package -Recurse -File | Unblock-File -ErrorAction SilentlyContinue
$acad = @(Find-App '^AutoCAD( [A-Za-z0-9 ]+)? (2024|2025|2026|2027)$' "acad.exe" | Where-Object { $_.Name -notmatch ' LT ' })
$revit = @(Find-App '^Revit (2025|2026|2027)$' "Revit.exe")
$revitOld = @(Find-App '^Revit (2022|2023|2024)$' "Revit.exe")
$nw = @(Find-App '^Navisworks (Manage|Simulate) (2022|2023|2024|2025|2026|2027)$' "Autodesk.Navisworks.Api.dll")
foreach ($x in $nw + $revitOld + $revit + $acad) { Say "Found $($x.Name)" }
$done = @(); $not = @()
if (($nw.Count + $revitOld.Count + $revit.Count + $acad.Count) -eq 0) { $not += "No Navisworks (2022 to 2027), Revit (2022 to 2027) or AutoCAD (2024 to 2027) was found, so only the BIMja app was installed. Run this again after installing one of them" }

# 1. BIMja's own files
Step "Copying BIMja to $Root"
if ((Resolve-Path -LiteralPath $Package).Path -ne $Root) {
    if (Test-Path -LiteralPath $Root) { Remove-Item -LiteralPath $Root -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $Root | Out-Null; Copy-Item -Path (Join-Path $Package "*") -Destination $Root -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $Data | Out-Null
$note = [ordered]@{ root = $Root; node = (Node); version = $version; files = (Join-Path ([Environment]::GetFolderPath("MyDocuments")) "BIMja"); installed = (Get-Date).ToString("s") } | ConvertTo-Json
[IO.File]::WriteAllText((Join-Path $Data "install.json"), $note, (New-Object Text.UTF8Encoding $false))
if (-not (Node)) { $not += "The BIMja app and the chat server: this package has no Node.js, and none is installed" }
else {
    # The icon starts Node.js minimised for a moment: it starts BIMja's local server unseen, opens the window and ends.
    $sh = New-Object -ComObject WScript.Shell
    foreach ($f in $Icons[0..1]) { $dir = Split-Path $f; if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }; $l = $sh.CreateShortcut($f); $l.TargetPath = (Node); $l.Arguments = "`"$(Join-Path $Root 'app\plugin\chatgpt\open.mjs')`""; $l.WorkingDirectory = $Root; $l.WindowStyle = 7; $l.IconLocation = (Join-Path $Root "install\bimja.ico"); $l.Description = "BIMja, on this PC, also without the internet"; $l.Save() }
    Say "BIMja is in the Start menu and on the desktop."; $done += "the BIMja app"
}
# The separate app folder of 1.5.0 and earlier (BIMja-windows.zip) is not used any more; it can be anywhere, so it is named and left to the person.
$earlier = $null; try { $earlier = (Get-Content -LiteralPath (Join-Path $env:USERPROFILE ".bimja\chatgpt.json") -Raw | ConvertFrom-Json).platform } catch { }
if ($earlier -and (Test-Path -LiteralPath (Join-Path $earlier "INSTALL-BIMJA-IN-CHATGPT.cmd")) -and -not (Test-Path -LiteralPath (Join-Path $earlier ".git"))) { $not += "The earlier BIMja folder $earlier is not needed any more. Close BIMja there and delete it. Your projects are in the browser, not in it" }
$start = Join-Path $Menu "Startup\BIMja ChatGPT connection.cmd"; if (Test-Path -LiteralPath $start) { Remove-Own $start; Say "(it started the earlier BIMja folder at sign-in)" }

# 2. AutoCAD
if ($acad.Count -gt 0) {
    Step "AutoCAD"
    $b = Join-Path $Plugins "BIMjaAutoCAD.bundle"; if (Test-Path -LiteralPath $b) { Remove-Item -LiteralPath $b -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $b | Out-Null; Copy-Item -Path (Join-Path $Root "addins\autocad\*") -Destination $b -Recurse -Force; Say "Installed in $b"; $done += $acad | ForEach-Object { $_.Name }
}

# 3. Revit
foreach ($r in $revit) {
    $y = $r.Name.Substring(6); $from = Join-Path $Root "addins\revit\$y"; Step "Revit $y"
    $to = Join-Path $RevitAddins $y; $own = Join-Path $to "BIMja.Bridge"; if (Test-Path -LiteralPath $own) { Remove-Item -LiteralPath $own -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $own | Out-Null; Copy-Item -Path (Join-Path $from "BIMja.Bridge\*") -Destination $own -Recurse -Force; Copy-Item -LiteralPath (Join-Path $from "BIMja.Bridge.addin") -Destination $to -Force; Say "Installed in $own"; $done += $r.Name
}

# 4. Navisworks
function Compiler {
    $dir = Join-Path $Root "tools\compiler"; $csc = Join-Path $dir "tasks\net472\csc.exe"; if (Test-Path -LiteralPath $csc) { return $csc }
    $pkg = Get-ChildItem -LiteralPath (Join-Path $Root "tools") -Filter "microsoft.net.compilers.toolset.*.nupkg" | Select-Object -First 1; if (-not $pkg) { throw "The compiler package is missing from the tools folder. Download the BIMja package again." }
    if ((Get-FileHash -LiteralPath $pkg.FullName -Algorithm SHA512).Hash -ne $RoslynSha512) { throw "The compiler package in the tools folder is damaged. Download the BIMja package again." }
    Add-Type -AssemblyName System.IO.Compression.FileSystem; [IO.Compression.ZipFile]::ExtractToDirectory($pkg.FullName, $dir); return $csc
}
function Build-Navisworks($dir, $out) {
    $fw = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319"; $src = Join-Path $Root "addins\navisworks"; $dll = Join-Path $out "BIMja.Agent.Navisworks.dll"; New-Item -ItemType Directory -Force -Path $out | Out-Null
    $api = if ($ApiReferences) { $ApiReferences } else { "Autodesk.Navisworks.Api.dll", "Autodesk.Navisworks.ComApi.dll", "Autodesk.Navisworks.Interop.ComApi.dll" | ForEach-Object { Join-Path $dir $_ } | Where-Object { Test-Path -LiteralPath $_ } }
    $info = Join-Path $out "info.cs"; Set-Content -LiteralPath $info -Encoding UTF8 -Value "[assembly: System.Reflection.AssemblyVersion(`"$version.0`")] [assembly: System.Reflection.AssemblyFileVersion(`"$version.0`")] [assembly: System.Reflection.AssemblyTitle(`"BIMja for Navisworks`")] [assembly: System.Reflection.AssemblyCompany(`"BIMja`")]"
    $line = @("/nologo", "/target:library", "/platform:x64", "/langversion:9.0", "/optimize+", "/nowarn:1701,1702", "/nostdlib+", "/lib:`"$fw`"", "/out:`"$dll`"", "/resource:`"$(Join-Path $src 'actions.navisworks.json')`",actions.navisworks.json")
    $line += "mscorlib.dll", "System.dll", "System.Core.dll", "System.Drawing.dll", "System.Windows.Forms.dll", "Microsoft.CSharp.dll" | ForEach-Object { "/r:$_" }
    $line += $api | ForEach-Object { "/r:`"$_`"" }; $line += "`"$info`""; $line += Get-ChildItem -LiteralPath $src -Recurse -Filter "*.cs" | ForEach-Object { "`"$($_.FullName)`"" }
    # What a Navisworks release may name differently is tried first and left out if it does not compile: own properties (COM), then the tab.
    foreach ($t in @(@{ D = "BIMJA_RIBBON;BIMJA_HIDE;BIMJA_COM"; W = "" }, @{ D = "BIMJA_RIBBON;BIMJA_HIDE"; W = "without writing own properties (properties.set)" }, @{ D = "BIMJA_RIBBON"; W = "without writing own properties; the buttons are also on the Tool add-ins tab" }, @{ D = ""; W = "without its own tab: the buttons are on the Tool add-ins tab" })) {
        $rsp = Join-Path $out "build.rsp"; Set-Content -LiteralPath $rsp -Encoding UTF8 -Value ($line + "/define:NETFRAMEWORK;$($t.D)"); if (Test-Path -LiteralPath $dll) { Remove-Item -LiteralPath $dll -Force }
        $said = & $script:Csc /noconfig "@$rsp" 2>&1 | Out-String; if ($LASTEXITCODE -eq 0 -and (Test-Path -LiteralPath $dll)) { if ($t.W) { Say "Built $($t.W)."; $script:not += "Navisworks: built $($t.W)" }; return $dll }
        Set-Content -LiteralPath (Join-Path $Data "navisworks-build.txt") -Encoding UTF8 -Value $said; if ($t.D) { Say "That did not compile on this Navisworks; trying a simpler build." }
    }
    throw "the add-in did not compile. The messages are in $(Join-Path $Data 'navisworks-build.txt'); give that file to the chat."
}
if ($nw.Count -gt 0) {
    Step "Navisworks"
    $bundle = Join-Path $Plugins "BIMjaAgent.bundle"; $new = Join-Path $Root "build\BIMjaAgent.bundle"; $script:Csc = Compiler; $blocks = @(); $made = @{}
    foreach ($n in $nw) {
        $year = [int]$n.Name.Substring($n.Name.Length - 4); $v = $year - 2003; Say "Building for $($n.Name)"
        try {
            if (-not $made.ContainsKey($v)) {
                $dll = Build-Navisworks $n.FullName (Join-Path $Root "build\v$v"); $to = Join-Path $new "Contents\v$v"; foreach ($d in $to, (Join-Path $to "en-US"), (Join-Path $to "Images")) { New-Item -ItemType Directory -Force -Path $d | Out-Null }
                Copy-Item -LiteralPath $dll -Destination $to -Force; $rb = Join-Path $Root "addins\navisworks\ribbon"; foreach ($d in $to, (Join-Path $to "en-US")) { Copy-Item -LiteralPath (Join-Path $rb "BIMjaAgentRibbon.xaml") -Destination $d -Force }; foreach ($d in $to, (Join-Path $to "Images")) { Copy-Item -Path (Join-Path $rb "*.ico") -Destination $d -Force }
                $made[$v] = $true; $blocks += "  <Components Description=`"Navisworks $year`">", "    <RuntimeRequirements OS=`"Win64`" Platform=`"NAVMAN|NAVSIM`" SeriesMin=`"Nw$v`" SeriesMax=`"Nw$v`" />", "    <ComponentEntry AppName=`"BIMja.Agent.Navisworks`" AppType=`"ManagedPlugin`" ModuleName=`"./Contents/v$v/BIMja.Agent.Navisworks.dll`" />", "  </Components>"
            }
            $done += $n.Name
        } catch { Say "Not installed for $($n.Name): $($_.Exception.Message)"; $not += "$($n.Name): $($_.Exception.Message)" }
    }
    if ($made.Count -gt 0) {
        $xml = @('<?xml version="1.0" encoding="utf-8"?>', "<ApplicationPackage SchemaVersion=`"1.0`" AutodeskProduct=`"Navisworks`" ProductType=`"Application`" Name=`"BIMja agent`" Description=`"The BIMja tab: Task Context, Task Run, Agent Control and MCP Control Centre`" AppVersion=`"$version`" ProductCode=`"{8E1B7A52-0C94-4B1D-9C35-6A7D2F4E1B90}`" UpgradeCode=`"{D3A5C6F1-7B28-4E0F-8A46-15C9E2B7D084}`">", '  <CompanyDetails Name="BIMja" />') + $blocks + '</ApplicationPackage>'
        [IO.File]::WriteAllText((Join-Path $new "PackageContents.xml"), ($xml -join "`r`n"), (New-Object Text.UTF8Encoding $false))
        if (Test-Path -LiteralPath $bundle) { Remove-Item -LiteralPath $bundle -Recurse -Force }; New-Item -ItemType Directory -Force -Path $Plugins | Out-Null; Copy-Item -LiteralPath $new -Destination $bundle -Recurse -Force; Say "Installed in $bundle"
    }
    Remove-Item -LiteralPath (Join-Path $Root "build") -Recurse -Force -ErrorAction SilentlyContinue
}

# 5. pyRevit buttons: Project Standards and Revit handover
if (($revit.Count + $revitOld.Count) -gt 0) {
    Step "pyRevit buttons for Revit"
    $old = $env:APPDATA
    try {
        $env:APPDATA = $AppData; & (Join-Path $Root "addins\pyrevit\install.ps1"); $done += "pyRevit"
        if (-not (@("$AppData\pyRevit-Master", "$env:ProgramData\pyRevit-Master", "$env:ProgramFiles\pyRevit-Master", "$AppData\pyRevit\pyRevit_config.ini") | Where-Object { Test-Path -LiteralPath $_ })) { $not += "pyRevit itself was not found. Project Standards and Revit handover appear on the BIMja tab in Revit once pyRevit is installed; the other BIMja buttons do not need it" }
    } catch { Say "Not installed: $($_.Exception.Message)"; $not += "pyRevit buttons: $($_.Exception.Message)" } finally { $env:APPDATA = $old }
    foreach ($r in $revitOld) { $not += "$($r.Name): the BIMja tab has only Project Standards and Revit handover (pyRevit). The other BIMja buttons need Revit 2025 or later" }
}

# 6. ChatGPT's desktop app
$gpt = $null; $gptKind = ""
if (-not $NoChats) {
    $st = Chats @("status"); if ($st -and $st.clients) { $gpt = $st.clients | Where-Object { $_.id -eq "chatgpt" } }
    if ($gpt -and $gpt.found) {
        Step "ChatGPT on this PC"
        if ($gpt.refused) { Say "Nothing was changed in ChatGPT: $($gpt.refused). That is for the administrator to allow."; $not += "ChatGPT's desktop app did not get the plugin: $($gpt.refused). The BIMja app and the BIMja tab work without it" }
        else {
            $server = $false; $why = "It starts a local server for the chat on this PC, so that the chat works directly in the BIMja window and, while you have Agent Control on, in Navisworks, Revit and AutoCAD. If your workspace does not allow local servers, answer n"
            if ($gpt.server) { $server = AskServer "ChatGPT has the BIMja plugin with a local server from an earlier installation. Keep that kind and bring it up to date? $why`: the plugin without a server takes its place" }
            else { $r = Chats @("add", "chatgpt", "--no-server"); if ($r -and -not $r.error) { $gptKind = "inside"; Say $r.in_words } else { Say "Not added: $($r.error)"; $not += "ChatGPT: $($r.error)" }; $server = AskServer "Use the plugin with a local server instead? $why" }
            if ($server) { $r = Chats @("add", "chatgpt"); $gptKind = "server" } elseif ($gpt.server) { $r = Chats @("add", "chatgpt", "--no-server"); $gptKind = "inside" }
            if ($server -or $gpt.server) { if ($r -and -not $r.error) { Say $r.in_words } else { Say "Not changed: $($r.error)"; $not += "ChatGPT: $($r.error)"; $gptKind = "" } }
            if ($gptKind) { $done += "ChatGPT's desktop app" }
        }
        # OpenAI's own kind of link: the desktop app opens a new chat on this PC with the plugin and the words filled in; the person presses Enter.
        if ($gptKind) { $id = if ($gptKind -eq "server") { "bimjaagent@bimja" } else { "bimjaagent@bimja-inside" }; [IO.File]::WriteAllText($Icons[2], "[InternetShortcut]`r`nURL=codex://new?prompt=$([Uri]::EscapeDataString("[@bimjaagent](plugin://$id) Open BIMja"))`r`nIconFile=$(Join-Path $Root 'install\bimja.ico')`r`nIconIndex=0`r`n"); Say "Start menu, BIMja in ChatGPT: opens a new chat on this PC with bimjaagent, ready to send." }
        if ($gptKind -eq "inside") { $l = (New-Object -ComObject WScript.Shell).CreateShortcut($Icons[3]); $l.TargetPath = (Join-Path $Root "chatgpt-inside\live.html"); $l.IconLocation = (Join-Path $Root "install\bimja.ico"); $l.Description = "Watch BIMja work while a chat on this PC builds"; $l.Save(); Say "Start menu, BIMja live view: shows the model while such a chat builds it. Press Follow the chat there and pick project.bimja.json." } elseif ($gptKind) { Remove-Own $Icons[3] }
    } else { $not += "ChatGPT's desktop app was not found for this Windows user. If you use it, start it once, close it and run this again" }

    # 7. the other chats
    $others = @(if ($st) { $st.clients | Where-Object { $_.found -and $_.id -ne "chatgpt" } })
    if ($others.Count -gt 0) {
        Step "Other chats on this PC"; Say "With BIMja in a chat, that chat can open and use the BIMja app. In Navisworks, Revit and AutoCAD it can work only while you have Agent Control turned on."
        foreach ($c in $others) { if ($c.added -and $c.words -eq "added") { Say "$($c.name): added already"; continue }; if ($c.added) { Say "$($c.name) has BIMja from an earlier version: bringing it up to date" }; if ($c.added -or (AskServer "Add BIMja to $($c.name)? It starts a local server for the chat on this PC; if your workspace does not allow local servers, answer n")) { $r = Chats @("add", $c.id); if ($r -and -not $r.error) { Say $r.in_words } else { Say "Not added: $($r.error)"; $not += "$($c.name): $($r.error)" } } }
    }
}

Step "Finished"
if ($done.Count -gt 0) { Say "Installed for: $($done -join ', ')" }
foreach ($n in $not) { Write-Host "Note: $n" -ForegroundColor Yellow }
Say ""; Say "BIMja itself: the BIMja icon in the Start menu or on the desktop."
if (($nw.Count + $revitOld.Count + $revit.Count + $acad.Count) -gt 0) { Say "Navisworks, Revit, AutoCAD: open a file and look for the BIMja tab. Revit asks once about an add-in without a signature: choose Always Load." }
Say "Chats on the web and on a phone, and ordinary chats that do not run on this PC, use the copy that you uploaded to your ChatGPT account. This installer cannot change that one: in ChatGPT, Plugins, bimjaagent, Upload new version, and choose $(Join-Path $Root 'chat\bimjaagent.zip')"
Say "ChatGPT on the web, directly on this PC, with a local server: $(Join-Path $Root 'CONNECT-CHATGPT-WEB.cmd')"
Say "START-HERE.md in this folder has the first steps."
if ($gptKind) {
    Say ""; if (ChatGptOpen) { Write-Host "ChatGPT is still open: it takes the new plugin only after you close it completely." -ForegroundColor Yellow }
    Say "If @ shows bimjaagent twice in a chat on this PC, choose `"$(if ($gptKind -eq 'inside') { 'bimjaagent on this PC' } else { 'bimjaagent' })`"; keep the uploaded one for your other chats. If @ does not show it at all, your workspace does not allow plugins from a PC: that is for its administrator."
    Write-Host "Now start ChatGPT again. Open a new chat that runs on this PC, type @, choose bimjaagent and write: open BIMja." -ForegroundColor Green
}
End $(if ($done.Count -gt 0) { 0 } else { 1 })
