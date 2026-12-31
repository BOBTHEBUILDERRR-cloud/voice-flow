#!/usr/bin/env python3
"""Offers a released version to everyone:  ./publish.py windows 0.4.0   or   ./publish.py mac 1.2.0

Run it once GitHub has put the release up. It downloads the release, then changes docs/updates.json, which the
apps read, and the website's download link. Commit and push docs/ to make it live."""
import hashlib, json, pathlib, plistlib, re, sys, tempfile, urllib.request, zipfile

system, version = sys.argv[1:]
file = {"mac": "Voice-Flow-Mac.zip", "windows": "Voice-Flow-Setup.exe"}[system]
url = f"https://github.com/BOBTHEBUILDERRR-cloud/voice-flow/releases/download/{system}-v{version}/{file}"
docs = pathlib.Path(__file__).parent / "docs"

with tempfile.TemporaryFile() as f:
    digest = hashlib.sha256()
    with urllib.request.urlopen(url, timeout=60) as r:
        while part := r.read(1 << 20):
            f.write(part)
            digest.update(part)
    size = f.tell()
    f.seek(0)
    entry = {"version": version, "url": url, "sha256": digest.hexdigest(), "size": size}
    if system == "mac":
        with zipfile.ZipFile(f) as z:
            info = plistlib.loads(z.read("Voice Flow.app/Contents/Info.plist"))
        assert info["CFBundleShortVersionString"] == version, "The release holds a different version"
        entry["build"] = info["CFBundleVersion"]

path = docs / "updates.json"
versions = json.loads(path.read_text()) if path.exists() else {}
versions[system] = entry
path.write_text(json.dumps(versions, indent=2) + "\n")
page = docs / "index.html"
text, changed = re.subn(rf"releases/download/{system}-v[^/]+/[^\"]+", f"releases/download/{system}-v{version}/{file}", page.read_text())
assert changed, "No download link on the website"
page.write_text(text)
print(json.dumps(entry, indent=2))
