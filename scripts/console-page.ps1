$ErrorActionPreference='Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
New-Item -ItemType Directory -Path work,dist -Force | Out-Null
function Read-DeckText([string]$File){
    return [IO.File]::ReadAllText((Join-Path $PWD $File),[Text.Encoding]::UTF8)
}
$mark=(Read-DeckText 'assets/mark.svg').Replace(' xmlns="http://www.w3.org/2000/svg"','')
$ui=(Read-DeckText 'console/index.html').Replace('<!-- LOGO -->',$mark).Replace('/* STYLES */',(Read-DeckText 'console/styles.css')).Replace('/* ICONS */',(Read-DeckText 'console/icons.js')).Replace('/* APP */',(Read-DeckText 'console/app.js'))
$ui=$ui.Replace('/* DRILL */',(Read-DeckText 'console/drill.js'))
$encoding=New-Object System.Text.UTF8Encoding($false)
[IO.File]::WriteAllText((Join-Path $PWD 'work/console.html'),$ui.Replace('/* FIXTURE */',''),$encoding)
[IO.File]::WriteAllText((Join-Path $PWD 'dist/RouteDeck-Console.html'),$ui.Replace('/* FIXTURE */',(Read-DeckText 'console/fixture.js')),$encoding)
