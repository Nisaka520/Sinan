$ErrorActionPreference='Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
& .\scripts\bundle.ps1
New-Item -ItemType Directory -Force -Path dist/Windows | Out-Null
$sdk='vendor/webview2'
Copy-Item "$sdk/*.dll","$sdk/*.txt" -Destination dist/Windows
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:x64 /codepage:65001 /win32icon:assets\preview.ico /resource:dist\RouteDeck.html,preview.html /out:dist\Windows\RouteDeck.exe /reference:dist\Windows\Microsoft.Web.WebView2.Core.dll /reference:dist\Windows\Microsoft.Web.WebView2.WinForms.dll .\desktop\RouteDeck.cs .\desktop\Guard.cs
if ($LASTEXITCODE -ne 0) {throw 'Desktop build failed'}
Compress-Archive -Path dist/Windows/* -DestinationPath dist/RouteDeck-Windows-x64.zip -Force
