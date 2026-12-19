$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
$utf8 = New-Object System.Text.UTF8Encoding($false)
function Read-SourceText([string]$name) { [IO.File]::ReadAllText((Join-Path $PWD "src/$name"),$utf8) }
$page = Read-SourceText 'index.html'
$page = $page.Replace('<link rel="stylesheet" href="styles.css">',"<style>$(Read-SourceText 'styles.css')</style>")
$page = $page.Replace('<link rel="stylesheet" href="workspace.css">',"<style>$(Read-SourceText 'workspace.css')</style>")
foreach ($name in 'model.js','guard.js','inventory.js','policy.js','workspace.js','profile.js','files.js','app.js') {
 $page = $page.Replace(('<script src="{0}"></script>' -f $name),"<script>$(Read-SourceText $name)</script>")
}
New-Item -ItemType Directory -Path dist -Force | Out-Null
[IO.File]::WriteAllText((Join-Path $PWD 'dist/RouteDeck.html'),$page,$utf8)
