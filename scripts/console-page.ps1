$ErrorActionPreference='Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
New-Item -ItemType Directory -Path work,dist -Force | Out-Null
function Read-DeckText([string]$File){
    return [IO.File]::ReadAllText((Join-Path $PWD $File),[Text.Encoding]::UTF8)
}
$mark=(Read-DeckText 'assets/mark.svg').Replace(' xmlns="http://www.w3.org/2000/svg"','')
$ui=(Read-DeckText 'console/index.html').Replace('<!-- LOGO -->',$mark).Replace('/* STYLES */',(Read-DeckText 'console/styles.css')).Replace('/* ICONS */',(Read-DeckText 'console/icons.js')).Replace('/* APP */',(Read-DeckText 'console/app.js'))
$ui=$ui.Replace('/* DRILL */',(Read-DeckText 'console/drill.js'))
$ui=$ui.Replace('/* ASSETS */',(Read-DeckText 'console/assets.js')).Replace('</style>',[Environment]::NewLine+(Read-DeckText 'console/assets.css')+'</style>')
$ui=$ui.Replace('/* OPS */',(Read-DeckText 'console/ops.js')+[Environment]::NewLine+(Read-DeckText 'console/rules.js')).Replace('</style>',[Environment]::NewLine+(Read-DeckText 'console/ops.css')+'</style>')
$encoding=New-Object System.Text.UTF8Encoding($false)
[IO.File]::WriteAllText((Join-Path $PWD 'work/console.html'),$ui.Replace('/* FIXTURE */',''),$encoding)
$fixture=(Read-DeckText 'console/asset-fixture.js')+[Environment]::NewLine+(Read-DeckText 'console/fixture.js')
[IO.File]::WriteAllText((Join-Path $PWD 'dist/RouteDeck-Console.html'),$ui.Replace('/* FIXTURE */',$fixture),$encoding)
