# usage: python3 -I cdl.py OUTDIR "Title1" "Title2" ...  (downloads Commons files slowly, with retries; prints licence)
import sys, json, urllib.request, urllib.parse, urllib.error, time, os
UA = {"User-Agent": "student-game-sound-research/1.0 (educational project; low volume)"}
out = sys.argv[1]; titles = sys.argv[2:]
def get(url, binary=False):
    for a in range(8):
        try:
            r = urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=120).read()
            return r if binary else json.loads(r)
        except urllib.error.HTTPError as e:
            if e.code != 429: raise
            time.sleep(15 * (a + 1))
    raise SystemExit("rate limited: " + url)
url = "https://commons.wikimedia.org/w/api.php?" + urllib.parse.urlencode({"action": "query", "prop": "imageinfo", "iiprop": "url|extmetadata", "iiextmetadatafilter": "LicenseShortName|Artist", "titles": "|".join("File:" + t for t in titles), "format": "json"})
d = get(url)
for p in d["query"]["pages"].values():
    ii = p["imageinfo"][0]; name = p["title"][5:].replace(" ", "_"); path = os.path.join(out, name)
    print(ii["extmetadata"].get("LicenseShortName", {}).get("value"), "|", name, "|", ii["descriptionurl"], flush=True)
    if os.path.exists(path) and os.path.getsize(path) > 0: continue
    time.sleep(6)
    open(path, "wb").write(get(ii["url"], True))
