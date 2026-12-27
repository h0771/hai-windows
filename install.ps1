# Builds Hai with the compiler Windows already has and downloads the speech engine once. No administrator rights.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'   # the progress bar makes Windows PowerShell downloads very slow
[Net.ServicePointManager]::SecurityProtocol = 'Tls12'
if (-not [Environment]::Is64BitOperatingSystem) { throw 'Hai needs 64-bit Windows.' }
if (-not $PSScriptRoot) {
    # started from the web with "irm ... | iex": fetch the files first, then run the copy on disk
    $to = Join-Path $HOME 'Hai'
    $tmp = Join-Path ([IO.Path]::GetTempPath()) ('hai-' + [guid]::NewGuid())
    New-Item -ItemType Directory $tmp | Out-Null
    Invoke-WebRequest -UseBasicParsing 'https://github.com/h0771/hai-windows/archive/refs/heads/main.zip' -OutFile "$tmp\hai.zip"
    Expand-Archive "$tmp\hai.zip" $tmp
    New-Item -ItemType Directory -Force $to | Out-Null
    Copy-Item -Recurse -Force "$tmp\hai-windows-main\*" $to
    Remove-Item -Recurse -Force $tmp
    powershell -NoProfile -ExecutionPolicy Bypass -File "$to\install.ps1"
    return
}
$here = $PSScriptRoot
$engine = Join-Path $here 'engine'
New-Item -ItemType Directory -Force $engine | Out-Null

function Get-Checked($url, $path, $sha) {
    if ((Test-Path $path) -and (Get-FileHash $path -Algorithm SHA256).Hash -eq $sha) { return }
    Invoke-WebRequest -UseBasicParsing $url -OutFile "$path.part"
    if ((Get-FileHash "$path.part" -Algorithm SHA256).Hash -ne $sha) { Remove-Item "$path.part"; throw "The download is damaged: $url" }
    Move-Item -Force "$path.part" $path
}

# only the copy in this folder, so its files can be replaced
Get-Process Hai, whisper-server -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$here\*" } | Stop-Process -Force
Start-Sleep -Milliseconds 500

Write-Host '1/3 Speech engine (9 MB)'
$zip = Join-Path $engine 'whisper.zip'
Get-Checked 'https://github.com/ggml-org/whisper.cpp/releases/download/b5907/whisper-bin-x64.zip' $zip 'ecca07b277d943e9b9f4712856a144b857271a6b333104e511e1988e80db582b'
$out = Join-Path $engine 'unzipped'
Expand-Archive -Force $zip $out
Copy-Item -Force "$out\Release\whisper-server.exe", "$out\Release\*.dll" $engine
Remove-Item -Recurse -Force $out

Write-Host '2/3 Speech model (190 MB, only the first time)'
Get-Checked 'https://huggingface.co/ggerganov/whisper.cpp/resolve/5359861c739e955e79d9a303bcbc70fb988958b1/ggml-small-q5_1.bin' (Join-Path $engine 'model.bin') 'ae85e4a935d7a567bd102fe55afc16bb595bdb618e11b2fc7591bc08120411bb'

Write-Host '3/3 Building Hai'
$net = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
& "$net\csc.exe" /nologo /codepage:65001 /target:winexe /platform:x64 /optimize "/lib:$net\WPF" /r:WindowsBase.dll /r:PresentationCore.dll /r:PresentationFramework.dll /r:System.Xaml.dll /r:System.Runtime.dll /r:System.Runtime.InteropServices.WindowsRuntime.dll "/r:$env:WINDIR\System32\WinMetadata\Windows.Foundation.winmd" "/r:$env:WINDIR\System32\WinMetadata\Windows.Media.winmd" "/out:$here\Hai.exe" "$here\Hai.cs"
if ($LASTEXITCODE) { throw 'Building failed.' }
$test = Start-Process "$here\Hai.exe" '--test' -Wait -PassThru -WindowStyle Hidden
if ($test.ExitCode) { throw 'The self-test failed.' }

$link = (New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path ([Environment]::GetFolderPath('Desktop')) 'Hai.lnk'))
$link.TargetPath = "$here\Hai.exe"
$link.WorkingDirectory = $here
$link.Save()
Write-Host 'Done. Open Hai from the desktop, then press its face or Ctrl+Alt+H and speak.'
