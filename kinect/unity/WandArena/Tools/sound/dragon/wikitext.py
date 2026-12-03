# usage: python3 -I wikitext.py "File:Name.ogg" ...  -> the file page's wikitext (the licence and source as written)
import sys, json, urllib.request, urllib.parse, time
UA = {"User-Agent": "student-game-sound-research/1.0 (educational)"}
for t in sys.argv[1:]:
    url = "https://commons.wikimedia.org/w/api.php?" + urllib.parse.urlencode({"action": "query", "prop": "revisions", "rvprop": "content", "rvslots": "main", "titles": t, "format": "json"})
    for a in range(5):
        try:
            d = json.load(urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=30)); break
        except Exception as e:
            time.sleep(8 * (a + 1))
    for p in d["query"]["pages"].values():
        print("=" * 20, t); print(p["revisions"][0]["slots"]["main"]["*"][:1500] if "revisions" in p else "MISSING")
    time.sleep(2)
