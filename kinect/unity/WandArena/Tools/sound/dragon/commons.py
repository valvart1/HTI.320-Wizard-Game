# usage: python3 -I commons.py "query" [limit]  -> audio files on Wikimedia Commons with their licence
import sys, json, urllib.request, urllib.error, urllib.parse, re
UA = {"User-Agent": "student-game-sound-research/1.0 (educational)"}
def api(params):
    params.update(format="json")
    url = "https://commons.wikimedia.org/w/api.php?" + urllib.parse.urlencode(params)
    import time
    for attempt in range(6):
        try:
            with urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=30) as r:
                return json.load(r)
        except urllib.error.HTTPError as e:
            if e.code != 429: raise
            time.sleep(10 * (attempt + 1))
    raise SystemExit("rate limited")
q = sys.argv[1]; lim = sys.argv[2] if len(sys.argv) > 2 else "40"
res = api({"action": "query", "generator": "search", "gsrsearch": q + " filetype:audio", "gsrnamespace": "6", "gsrlimit": lim,
           "prop": "imageinfo", "iiprop": "url|extmetadata|size|mediatype|mime", "iiextmetadatafilter": "LicenseShortName|Artist|UsageTerms|Credit"})
for p in sorted(res.get("query", {}).get("pages", {}).values(), key=lambda p: p.get("index", 0)):
    ii = (p.get("imageinfo") or [{}])[0]; m = ii.get("extmetadata", {})
    lic = m.get("LicenseShortName", {}).get("value", "?")
    art = re.sub("<[^>]+>", "", m.get("Artist", {}).get("value", "?"))[:60]
    dur = ii.get("duration")
    print("%-14s | %s | %s | %s | %s" % (lic[:14], p["title"][5:][:80], ("%.1fs" % dur) if dur else "", art.strip(), ii.get("url", "")))
