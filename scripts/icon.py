"""Rasterize the local SVG at Windows icon sizes using the Edge renderer."""
from pathlib import Path
from playwright.sync_api import sync_playwright
from struct import pack

sizes = (16,20,24,32,48,64,128,256)
table = pack("<HHH",0,1,len(sizes))
payload = b""
with sync_playwright() as p:
    browser = p.chromium.launch(channel="msedge",headless=True)
    page = browser.new_page()
    page.set_content("<style>body{margin:0}svg{display:block}</style>"+Path("assets/mark.svg").read_text())
    for n in sizes:
        page.set_viewport_size({"width":n,"height":n})
        image = page.screenshot(omit_background=True)
        table += pack("<BBBBHHII",n%256,n%256,0,0,1,32,len(image),6+16*len(sizes)+len(payload))
        payload += image
    browser.close()
Path("assets/preview.ico").write_bytes(table+payload)
