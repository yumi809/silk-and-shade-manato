param([string]$UnityExe=$env:UNITY_EDITOR,[switch]$SkipPlayer)
$ErrorActionPreference='Stop'
$Project=(Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$Work=Join-Path $Project 'Build\WallpaperWork'
$Stage=Join-Path $Work 'UnityProject'
$Player=Join-Path $Work 'Player'
$Package=Join-Path $Work 'Package'
$Output=Join-Path $Project 'Build\Wallpaper'
$Csc="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$Python=if(Get-Command python -ErrorAction SilentlyContinue){'python'}else{'py'}
$Icon=Join-Path $PSScriptRoot 'SilkAndShade.ico'
function Copy-Tree($src,$dst){
    New-Item -ItemType Directory -Force $dst | Out-Null
    robocopy $src $dst /E /XJ /MT:12 /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null
    if($LASTEXITCODE -ge 8){throw "Copy failed: $src"}
}
foreach($path in @($Work,$Package,$Output)){New-Item -ItemType Directory -Force $path | Out-Null}
if(-not $SkipPlayer){
    if(!$UnityExe -or !(Test-Path -LiteralPath $UnityExe -PathType Leaf)){throw 'Specify Unity.exe with -UnityExe or UNITY_EDITOR.'}
    foreach($n in @('Assets','Packages','ProjectSettings')){Copy-Tree (Join-Path $Project $n) (Join-Path $Stage $n)}
    Copy-Item -LiteralPath "$PSScriptRoot\SilkAndShade.png" -Destination "$Stage\Assets\Editor\SilkAndShade.png" -Force
    $manifest="$Stage\Packages\manifest.json"
    $json=Get-Content $manifest -Raw | ConvertFrom-Json
    $json.dependencies.PSObject.Properties.Remove('com.coplaydev.unity-mcp')
    [IO.File]::WriteAllText($manifest,($json | ConvertTo-Json -Depth 50),[Text.UTF8Encoding]::new($false))
    $env:SILK_WALLPAPER_BUILD=$Player
    $log=Join-Path $Project 'Logs\wallpaper-windows-rebuild.log'
    $arguments="-batchmode -quit -projectPath `"$Stage`" -buildTarget Win64 -executeMethod WallpaperBuild.BuildWindows -logFile `"$log`""
    $editor=Start-Process -FilePath $UnityExe -ArgumentList $arguments -WindowStyle Hidden -PassThru
    $editor.WaitForExit()
    if($editor.ExitCode -ne 0 -or !(Select-String -SimpleMatch 'WALLPAPER_WINDOWS_BUILD PASS' -Path $log -Quiet)){throw "Windows player build failed. See $log"}
}
if(-not (Test-Path "$Player\SilkWallpaperPlayer.exe")){throw 'Player executable is missing'}
Copy-Tree $Player "$Package\Player"
$common=@('/nologo','/target:winexe','/platform:x64','/optimize+','/codepage:65001','/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/r:System.Core.dll','/r:Accessibility.dll',"/win32manifest:$PSScriptRoot\host.manifest","/win32icon:$Icon")
& $Csc @common "/out:$Package\SilkWallpaper.exe" "$PSScriptRoot\NativeDesktop.cs" "$PSScriptRoot\DesktopPointerBridge.cs" "$PSScriptRoot\SilkWallpaperHost.cs"
if($LASTEXITCODE -ne 0){throw 'Host compilation failed'}
$installRefs=@('/r:System.IO.Compression.dll','/r:System.IO.Compression.FileSystem.dll')
& $Csc @common @installRefs /define:UNINSTALLER "/out:$Package\Uninstall.exe" "$PSScriptRoot\Installer.cs"
if($LASTEXITCODE -ne 0){throw 'Uninstaller compilation failed'}
Copy-Item "$PSScriptRoot\README.md" "$Package\README.txt" -Force
if(Test-Path "$Project\Assets\StreamingAssets\KeqingUI-OFL.txt"){Copy-Item "$Project\Assets\StreamingAssets\KeqingUI-OFL.txt" "$Package\KeqingUI-OFL.txt" -Force}
$zip=Join-Path $Work 'payload.zip'
@'
import json, sys
from pathlib import Path
from zipfile import ZipFile, ZIP_DEFLATED

root, output = map(Path, sys.argv[1:])
data = root / "Player" / "SilkWallpaperPlayer_Data"
assemblies = set(json.loads((data / "ScriptingAssemblies.json").read_text("utf-8-sig"))["names"])
with ZipFile(output, "w", ZIP_DEFLATED, compresslevel=6) as archive:
    for path in sorted(root.rglob("*")):
        if not path.is_file() or "DoNotShip" in path.parts or any(part.endswith("_DoNotShip") for part in path.parts):
            continue
        if path.suffix.lower() in (".pdb", ".log", ".mdb"):
            continue
        # Only ship game assemblies from this build. Mono framework DLLs are separate.
        if path.parent == data / "Managed" and path.name.startswith("Unity.") and path.name not in assemblies:
            raise RuntimeError("Unexpected managed assembly in staging: " + path.name)
        archive.write(path, path.relative_to(root).as_posix())
print("payload bytes:", output.stat().st_size)
'@ | & $Python - $Package $zip
if($LASTEXITCODE -ne 0){throw 'Packaging failed'}
$setup=Join-Path $Output 'SilkAndShadeWallpaper-Setup-x64.exe'
& $Csc @common @installRefs "/resource:$zip,SilkWallpaper.payload" "/out:$setup" "$PSScriptRoot\Installer.cs"
if($LASTEXITCODE -ne 0){throw 'Installer compilation failed'}
Get-Item $setup | Select-Object FullName,Length
Get-FileHash $setup -Algorithm SHA256 | Format-List Hash
