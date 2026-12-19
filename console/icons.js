'use strict'
const glyphs={
  paths:'M3 6a3 3 0 1 0 6 0 3 3 0 0 0-6 0M9 6h9a3 3 0 0 1 0 6H6a3 3 0 0 0 0 6h9m0 0a3 3 0 1 0 6 0 3 3 0 0 0-6 0',
  pulse:'M3 10a5.5 5.5 0 0 1 9-5 5.5 5.5 0 0 1 9 5m-17 5 8 7 8-7M2 12h6l2-4 4 8 2-4h6',
  bell:'M6 9a6 6 0 0 1 12 0c0 4 1 6 2 8H4c1-2 2-4 2-8m4 11q2 2 4 0M12 2v1',
  quiet:'M8 5q2-2 4-2a6 6 0 0 1 6 6v3M6 9c0 4-1 6-2 8h12m-6 3q2 2 4 0M3 3l18 18',
  branch:'M4 5h4c5 0 4 14 9 14h3m-4-4 4 4-4 4M4 19h3l3-4m4-6 3-4h3m-4-4 4 4-4 4',
  overview:'M3 3h7v8H3zM14 3h7v5h-7zM3 15h7v6H3zM14 12h7v9h-7z',
  topo:'M9 3h6v5H9zM3 16h6v5H3zM15 16h6v5h-6zM12 8v4m-6 4v-4h12v4',
  traffic:'M2 12h4l4-9 4 18 3-9h5',
  log:'M5 3h14v18H5zM9 8h6m-6 4h6m-6 4h3',
  linux:'M3 4h18v6H3zM3 14h18v6H3zM6 7h1m-1 10h1m8 0h3m-3-10h3',
  shield:'M12 2 3.5 5v6c0 5.5 4 9 8.5 11 4.5-2 8.5-5.5 8.5-11V5zM8.5 12l2.5 2.5 5-5',
  lock:'M6 10h12a1 1 0 0 1 1 1v9H5v-9a1 1 0 0 1 1-1zm2 0V7a4 4 0 1 1 8 0v3m-4 4v2',
  settings:'M10 2h4l.6 2.6 2 .9 2.4-1.2 2 3.4-2 1.9.4 2.4-.4 2.4 2 1.9-2 3.4-2.4-1.2-2 .9L14 22h-4l-.6-2.6-2-.9L5 19.7l-2-3.4 2-1.9-.4-2.4.4-2.4-2-1.9 2-3.4 2.4 1.2 2-.9zM15.5 12a3.5 3.5 0 1 1-7 0 3.5 3.5 0 1 1 7 0',
  reload:'M4 10a8 8 0 0 1 14-3l2 2m0-5v5h-5m5 5A8 8 0 0 1 6 17l-2-2m0 5v-5h5',
  radar:'M21 12a9 9 0 1 1-9-9m5 9a5 5 0 1 1-5-5m0 5L21 3m-3 0h3v3',
  eye:'M2 12q10-15 20 0-10 15-20 0zm13 0a3 3 0 1 0-6 0 3 3 0 1 0 6 0',
  hidden:'M3 3l18 18M4 9l-2 3q6 9 14 5m4-2 2-3q-6-9-14-5',
  min:'M4 12h16',max:'M5 5h14v14H5z',close:'M5 5l14 14M5 19 19 5',
  arrow:'M4 12h16m-6-6 6 6-6 6',right:'m9 6 6 6-6 6',down:'M12 4v16m-6-6 6 6 6-6',up:'M12 20V4m-6 6 6-6 6 6',
  router:'M3 12h18v7H3zM5 12V5m14 7V5M6 16h1m3 0h1m4 0h3',
  pc:'M3 4h18v13H3zM12 17v4m-5 0h10',
  dns:'M12 3 2 8l10 5 10-5zM2 12l10 5 10-5M2 16l10 5 10-5',
  port:'M3 4h18v12h-4v4H7v-4H3zM7 8v3m3-3v3m4-3v3m3-3v3',
  globe:'M21 12a9 9 0 1 0-18 0 9 9 0 1 0 18 0M12 3q-9 9 0 18 9-9 0-18M3 12h18',
  info:'M21 12a9 9 0 1 0-18 0 9 9 0 1 0 18 0M12 11v5m0-9v.4',
  check:'M5 12l5 5L20 7',edit:'m4 16 12-12 4 4L8 20H4zM14 6l4 4',
  rescue:'M21 12a9 9 0 1 0-18 0 9 9 0 1 0 18 0M16 12a4 4 0 1 0-8 0 4 4 0 1 0 8 0M6 6l3 3m6 6 3 3M6 18l3-3m6-6 3-3',
  clock:'M21 12a9 9 0 1 0-18 0 9 9 0 1 0 18 0M12 7v5l4 2',
  pause:'M8 5v14m8-14v14',play:'M7 4v16l12-8z',files:'M3 20V5h7l2 3h9v12H3z',
  expand:'M14 4h6v6m0-6-8 8M10 20H4v-6m0 6 8-8',chart:'M4 3v17h17M8 16v-5m5 5V6m5 10V9',
  back:'M20 12H4m6-6-6 6 6 6',history:'M4 11a8 8 0 1 1 2 6M4 6v5h5m3-4v5l3 2',
  alert:'m12 3 10 17H2zM12 9v4m0 3v.1',save:'M4 4h13l3 3v13H4zM9 4v6h6V4M8 20v-6h8v6',
  plus:'M4 12h16M12 4v16',search:'M17 10a7 7 0 1 0-14 0 7 7 0 1 0 14 0m-2 5 6 6'
}
function icon(key,size=18){
 return `<svg class="icon" width="${size}" height="${size}" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-linecap="round" stroke-linejoin="round" stroke-width="1.7" aria-hidden="true"><path d="${glyphs[key]||glyphs.info}"/></svg>`
}
