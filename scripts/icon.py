"""Refresh the offline page's icon symbol and render Windows icon sizes."""
from pathlib import Path
from playwright.sync_api import sync_playwright
from struct import pack
from xml.etree import ElementTree

mark = Path("assets/mark.svg").read_text(encoding="utf-8-sig")
offline = Path("src/index.html")
html = offline.read_bytes().decode("utf-8")
start = html.index('<symbol id="sinanMark"')
end = html.index("</symbol>", start)
view_box = ElementTree.fromstring(mark).attrib["viewBox"]
symbol = f'<symbol id="sinanMark" viewBox="{view_box}" fill="none">'
body = mark.split(">", 1)[1].rsplit("</svg>", 1)[0]
offline.write_bytes((html[:start] + symbol + body + html[end:]).encode("utf-8"))

sizes = (16,20,24,32,48,64,128,256)
table = pack("<HHH",0,1,len(sizes))
payload = b""
with sync_playwright() as p:
    browser = p.chromium.launch(channel="msedge",headless=True)
    page = browser.new_page()
    page.set_content("<style>body{margin:0}svg{display:block}</style>"+mark)
    for n in sizes:
        page.set_viewport_size({"width":n,"height":n})
        image = page.screenshot(omit_background=True)
        table += pack("<BBBBHHII",n%256,n%256,0,0,1,32,len(image),6+16*len(sizes)+len(payload))
        payload += image
    browser.close()
Path("assets/preview.ico").write_bytes(table+payload)
