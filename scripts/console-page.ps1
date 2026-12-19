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
$ops=@('console/ops.js','console/rules.js','console/profiles.js','console/journal.js','console/preferences.js','console/links.js','console/risk.js','console/gateway.js','console/watch.js','console/cloud.js','console/proxy.js','console/line-safety.js','console/line-drill.js','console/line-review.js','console/coverage.js','console/insight-engine.js','console/insights.js','console/policy-trial.js','console/trial-panel.js') | ForEach-Object {Read-DeckText $_}
$styles=@('console/ops.css','console/profiles.css','console/journal.css','console/preferences.css','console/review.css','console/gateway.css','console/watch.css','console/cloud.css','console/proxy.css','console/line-review.css','console/coverage.css','console/insights.css','console/trial-panel.css') | ForEach-Object {Read-DeckText $_}
$ui=$ui.Replace('/* OPS */',($ops -join [Environment]::NewLine)).Replace('</style>',[Environment]::NewLine+($styles -join [Environment]::NewLine)+'</style>')
$encoding=New-Object System.Text.UTF8Encoding($false)
[IO.File]::WriteAllText((Join-Path $PWD 'work/console.html'),$ui.Replace('/* FIXTURE */',''),$encoding)
$fixture=(Read-DeckText 'console/insight-fixture.js')+[Environment]::NewLine+(Read-DeckText 'console/coverage-fixture.js')+[Environment]::NewLine+(Read-DeckText 'console/proxy-fixture.js')+[Environment]::NewLine+(Read-DeckText 'console/watch-fixture.js')+[Environment]::NewLine+(Read-DeckText 'console/asset-fixture.js')+[Environment]::NewLine+(Read-DeckText 'console/fixture.js')
[IO.File]::WriteAllText((Join-Path $PWD 'dist/RouteDeck-Console.html'),$ui.Replace('/* FIXTURE */',$fixture),$encoding)
