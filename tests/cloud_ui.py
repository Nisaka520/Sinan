"""Exercise the cloud status UI with packaged mock data and offline browser networking."""
from pathlib import Path
from playwright.sync_api import sync_playwright

PAGE = Path("dist/RouteDeck-Console.html").resolve().as_uri()
BOUND = str(80).zfill(32)
UNBOUND = str(81).zfill(32)

with sync_playwright() as engine:
    browser = engine.chromium.launch(channel="msedge", headless=True)
    for width, height in [(1280, 800), (800, 560)]:
        tab = browser.new_page(viewport={"width": width, "height": height}, offline=True)
        errors = []
        tab.on("pageerror", lambda error: errors.append(str(error)))
        tab.on("request", lambda request: errors.append(request.url) if not request.url.startswith("file:") else None)

        def action(key):
            return tab.locator(f'[data-act="{key}"]:visible').first

        tab.goto(PAGE)
        action("page7").click()
        action(f"asset:select:{UNBOUND}").click()
        assert action(f"cloud:query:{UNBOUND}").is_disabled()
        action(f"asset:select:{BOUND}").click()
        query = action(f"cloud:query:{BOUND}")
        query.click()
        dialog = tab.locator("dialog[open]")
        assert "确认云状态演练" in dialog.inner_text()
        assert "6.8.0-52-generic" not in dialog.inner_text()
        tab.keyboard.press("Escape")
        assert dialog.count() == 0
        query.click()
        action(f"cloud:confirm:{BOUND}").click()
        result = dialog.inner_text()
        for text in ["离线演练", "6.8.0-52-generic", "0.18", "GiB", "根文件系统"]:
            assert text in result
        assert not tab.evaluate("document.querySelector('dialog').scrollWidth > document.querySelector('dialog').clientWidth + 2")
        if width == 1280:
            tab.screenshot(path="work/cloud-status.png")
        tab.keyboard.press("Escape")
        action("hide").click()
        assert query.is_disabled() and "192.0.2." not in tab.inner_text("main")
        action("hide").click()
        tab.evaluate("reference=['gateway','match','match']; draw()")
        assert query.is_disabled()
        assert not errors, errors
        tab.close()
    browser.close()
print("PASS offline cloud status confirmation, eligibility, masking and layout")
