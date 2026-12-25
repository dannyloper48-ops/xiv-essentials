import json
import urllib.request
from pathlib import Path
from urllib.parse import urlparse

ROOT = Path(__file__).resolve().parent
sources = json.loads((ROOT / "sources.json").read_text())
manager = json.loads((ROOT / "packages/manager.json").read_text(encoding="utf-8"))
if manager["InternalName"] != "XIVEssentialsManager" or not manager["DownloadLinkInstall"].startswith("https://raw.githubusercontent.com/dannyloper48-ops/xiv-essentials/"):
    raise ValueError("Invalid manager release")
merged = {manager["InternalName"].casefold(): manager}
for source in sources:
    url = source["url"]
    if urlparse(url).scheme != "https":
        raise ValueError("HTTPS required")
    req = urllib.request.Request(url, headers={"User-Agent": "XIV-Essentials/1.0"})
    with urllib.request.urlopen(req, timeout=45) as response:
        if urlparse(response.geturl()).scheme != "https":
            raise ValueError("Insecure redirect")
        raw = response.read(10000001)
    if len(raw) > 10000000:
        raise ValueError("Manifest too large")
    entries = json.loads(raw)
    if not isinstance(entries, list) or not entries:
        raise ValueError(f"Invalid manifest: {url}")
    allowed = source.get("allow")
    for entry in entries:
        name = entry.get("InternalName")
        if not isinstance(name, str) or not name:
            raise ValueError(f"Missing InternalName: {url}")
        if allowed is not None and name not in allowed:
            continue
        if not entry.get("DownloadLinkInstall"):
            raise ValueError(f"Missing install link: {name}")
        for key in ("DownloadLinkInstall", "DownloadLinkUpdate", "DownloadLinkTesting"):
            if entry.get(key) and urlparse(entry[key]).scheme != "https":
                raise ValueError(f"Insecure download: {name}")
        # Some providers serialize API levels as decimal strings.
        for key in ("DalamudApiLevel", "TestingDalamudApiLevel"):
            level = entry.get(key)
            if isinstance(level, str) and level.isascii() and level.isdecimal():
                entry[key] = int(level)
        if name.casefold() in merged:
            print(f"Duplicate skipped: {name}")
            continue
        merged[name.casefold()] = entry
if len(merged) == 1:
    raise ValueError("Empty output")
out = ROOT / "repo.json"
tmp = out.with_suffix(".tmp")
tmp.write_text(json.dumps(list(merged.values()), indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
tmp.replace(out)
print(f"Published {len(merged)} plugin manifests")
