"""Refreshes the Sprite tracker data: data/sprites.json + data/img/<id>.png.

Run it after each weekly Sprite drop (new Sprites, the release calendar changes):

    python -I tools/update_sprites.py            # from the repo root
    python -I tools/update_sprites.py --offline  # rebuild from the cached page in data/.cache

Then commit data/ and push: installed apps pick the new data up from GitHub within a few hours,
no app update needed.

Source: the public Sprite index on spritetrading.com (catalog, what's in the game now, the
release calendar and the mastery track). Ability text comes from data/sprite-notes.json, which
is hand-written; Sprites that aren't in it yet get an automatic entry marked "auto" to review.
Needs Pillow (pip install pillow) to turn the WebP art into PNG (WPF can't read WebP).
"""

import datetime as dt
import html
import io
import json
import os
import re
import sys
import time
import urllib.request

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DATA = os.path.join(ROOT, "data")
IMG = os.path.join(DATA, "img")
CACHE = os.path.join(DATA, ".cache")
NOTES = os.path.join(DATA, "sprite-notes.json")
OUT = os.path.join(DATA, "sprites.json")

SITE = "https://spritetrading.com"
ART = "https://api.spritetrading.com/sprites/{id}.webp?w=384&v={v}"
UA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36"
ART_SIZE = 160

# Card backgrounds: base Sprites by rarity, variants by their own colour (the index's tierBg).
RARITY_BG = {"rare": "#104172", "epic": "#4d1565", "legendary": "#733d0a", "mythic": "#8f7e3a"}
RARITY_ORDER = ["rare", "epic", "legendary", "mythic"]


def fetch(url, binary=False, tries=3):
    for attempt in range(tries):
        try:
            req = urllib.request.Request(url, headers={"User-Agent": UA, "Accept-Language": "en"})
            with urllib.request.urlopen(req, timeout=40) as r:
                body = r.read()
            return body if binary else body.decode("utf-8", "replace")
        except Exception as e:  # network hiccup: retry a couple of times
            if attempt == tries - 1:
                raise RuntimeError(f"{url}: {e}")
            time.sleep(2)


def text_of(fragment):
    return re.sub(r"\s+", " ", html.unescape(re.sub(r"<[^>]+>", " ", fragment))).strip()


def parse_export(page):
    m = re.search(r'<script type="application/json" data-export-data>(.*?)</script>', page, re.S)
    if not m:
        raise SystemExit("The index page changed: no data-export-data block. Update the parser.")
    return json.loads(m.group(1))


def parse_now_groups(page):
    """'In the game now' block: which Sprites stay all season and which leave (and when)."""
    start = page.find(">In the game now<")
    end = page.find(">Coming up<", start)
    leaving = []
    if start < 0 or end < 0:
        return leaving
    block = page[start:end]
    for g in re.finditer(r'<div class="group"[^>]*>(.*?)</ul>', block, re.S):
        head = text_of(re.search(r'<p class="group-head"[^>]*>(.*?)</p>', g.group(1), re.S).group(1))
        ids = re.findall(r'href="/index/([^"]+)"', g.group(1))
        lm = re.match(r"Leaves (\w{3}) (\d{1,2})", head)
        if lm:
            leaving.append({"month": lm.group(1), "day": int(lm.group(2)), "species": ids})
    return leaving


def parse_calendar(page):
    start = page.find(">Coming up<")
    end = page.find(">Mastery rewards<", start)
    if start < 0 or end < 0:
        raise SystemExit("The index page changed: no 'Coming up' calendar. Update the parser.")
    block = page[start:end]
    stops = []
    times = list(re.finditer(r'<time class="date" datetime="([^"]+)"', block))
    for i, t in enumerate(times):
        body = block[t.end(): times[i + 1].start() if i + 1 < len(times) else len(block)]
        parts = []
        for p in re.finditer(r'<p class="part-t"[^>]*>(.*?)</p>(.*?)(?=<p class="part-t"|$)', body, re.S):
            text = text_of(p.group(1))
            faces = p.group(2)
            species = re.findall(r'href="/index/([^"]+)"', faces)
            mystery = len(re.findall(r'face mystery', faces))
            parts.append({"text": text, "species": species, "mystery": mystery})
        stops.append({"date": t.group(1), "parts": parts})
    return stops


def parse_mastery(page):
    start = page.find(">Mastery rewards<")
    if start < 0:
        return None
    block = page[start: start + 12000]
    end = block.find("</section>")
    block = block[: end if end > 0 else len(block)]
    txt = text_of(block)
    rewards = [text_of(m.group(1)) for m in re.finditer(r'<span class="step-r"[^>]*>(.*?)</span>', block, re.S)]
    total = re.search(r"(\d+) rewards in total", txt)
    ends = re.search(r"track ends (\w{3}) (\d{1,2})", txt)
    return {"total": int(total.group(1)) if total else len(rewards), "rewards": rewards,
            "endsMonth": ends.group(1) if ends else None, "endsDay": int(ends.group(2)) if ends else None}


def parse_infinite_levels(page):
    """'Infinite sprites' block: each Infinite variant drops from Infinite Sprite Chests from some Infinite Level."""
    levels = {}
    for m in re.finditer(r'<a class="level" href="/index/([^"]+)"[^>]*?aria-label="[^"]*?from Infinite Level (\d+)"', page):
        levels[m.group(1)] = int(m.group(2))
    return levels


MONTHS = {m: i for i, m in enumerate(["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"], 1)}


def resolve_date(month, day, after):
    """'Mar 4' -> the first such date on or after `after` (the season start)."""
    y = after.year
    d = dt.date(y, MONTHS[month], day)
    if d < after:
        d = dt.date(y + 1, MONTHS[month], day)
    return d


def clean_perk(raw, species_name):
    """Perk text from a Sprite's page, minus internal names that leak into it."""
    raw = re.sub(r"^Stub PAID Sprite Boons\s+", "", raw)
    return raw.strip()


def fetch_perk(sid):
    page = fetch(f"{SITE}/index/{sid}")
    main = page[page.find("<main"):]
    main = re.sub(r"<(script|style|svg)[^>]*>.*?</\1>", "", main, flags=re.S)
    flat = text_of(re.sub(r"<(dt|dd|h\d|p|li)[^>]*>", " | ", main))
    m = re.search(r"Perk \| (.*?) \| (?:Other forms|More details)", flat)
    return m.group(1).strip() if m else ""


def to_png(webp_bytes, path):
    from PIL import Image
    im = Image.open(io.BytesIO(webp_bytes)).convert("RGBA").resize((ART_SIZE, ART_SIZE), Image.LANCZOS)
    im.save(path, "PNG", optimize=True)


def main():
    offline = "--offline" in sys.argv
    os.makedirs(IMG, exist_ok=True)
    os.makedirs(CACHE, exist_ok=True)
    cached = os.path.join(CACHE, "index.html")
    if offline:
        page = open(cached, encoding="utf-8").read()
    else:
        page = fetch(f"{SITE}/index")
        open(cached, "w", encoding="utf-8").write(page)

    ex = parse_export(page)
    notes = json.load(open(NOTES, encoding="utf-8"))
    previous = json.load(open(OUT, encoding="utf-8")) if os.path.exists(OUT) else {}
    prev_v = {s["id"]: s.get("v") for s in previous.get("sprites", [])}

    catalog = ex["catalog"]
    live_season = next((s["slug"] for s in ex["seasons"] if s.get("live")), ex["seasons"][0]["slug"])
    tiers = {t["slug"]: t for t in ex["tiers"]}
    tier_bg = ex.get("tierBg", {})

    # Season start: the earliest calendar stop is after it; Infinite S1 launched Dec 5 2026.
    stops = parse_calendar(page)
    first = min((dt.datetime.fromisoformat(s["date"].replace("Z", "+00:00")) for s in stops), default=dt.datetime.now(dt.timezone.utc))
    season_start = (first - dt.timedelta(days=30)).date()

    # Species (one entry per base Sprite)
    species, seen = [], set()
    notes_changed = False
    for c in sorted(catalog, key=lambda c: (c["dex"], c["tier"] != "base")):
        sid = c["base"]
        if sid in seen:
            continue
        seen.add(sid)
        note = notes["species"].get(sid)
        if note is None:
            perk = ""
            if not offline:
                try:
                    perk = clean_perk(fetch_perk(sid), c["name"])
                except Exception as e:
                    print("  perk text failed for", sid, e)
            note = {"perk": c["name"], "ability": perk, "auto": True}
            notes["species"][sid] = note
            notes_changed = True
            print(f"  new Sprite: {c['name']} ({sid}) - check its text in data/sprite-notes.json")
        base = next((x for x in catalog if x["base"] == sid and x["tier"] == "base"), c)
        species.append({
            "id": sid, "name": base["name"], "season": c["season"], "dex": c["dex"], "rarity": base["rarity"],
            "perk": note.get("perk", ""), "ability": note.get("ability", ""),
        })

    # Every collectible (base + variants)
    variant_order = [t["slug"] for t in ex["tiers"]]
    inf_levels = parse_infinite_levels(page)
    sprites = []
    for c in sorted(catalog, key=lambda c: (c["dex"], variant_order.index(c["tier"]) if c["tier"] in variant_order else 99)):
        bg = RARITY_BG.get(c["rarity"], "#104172") if c["tier"] == "base" else tier_bg.get(c["tier"], RARITY_BG.get(c["rarity"], "#104172"))
        name = notes.get("nameFixes", {}).get(c["slug"], c["variant"])  # typos in the source
        entry = {"id": c["slug"], "species": c["base"], "variant": c["tier"], "name": name,
                 "rarity": c["rarity"], "bg": bg, "v": c["version"]}
        if c["slug"] in inf_levels:
            entry["how"] = f"Drops from Infinite Sprite Chests once you reach Infinite Level {inf_levels[c['slug']]}."
        sprites.append(entry)

    variants = [{"id": t["slug"], "name": t["label"], "color": t["hex"], "bg": tier_bg.get(t["slug"], "")} for t in ex["tiers"]]

    # Calendar: stops + the "leaves" groups, turned into dated parts
    calendar = [{"date": s["date"], "parts": s["parts"]} for s in stops]
    for lv in parse_now_groups(page):
        d = resolve_date(lv["month"], lv["day"], season_start)
        names = [next((x["name"] for x in species if x["id"] == i), i) for i in lv["species"]]
        part = {"text": f"{join_names(names)} leave the game", "species": lv["species"], "mystery": 0, "leave": True}
        stop = next((s for s in calendar if s["date"][:10] == d.isoformat()), None)
        if stop is None:
            stop = {"date": d.isoformat() + "T07:00:00.000Z", "parts": []}
            calendar.append(stop)
        stop["parts"].append(part)
    calendar.sort(key=lambda s: s["date"])

    mastery = parse_mastery(page)
    if mastery and mastery.get("endsMonth"):
        mastery["ends"] = resolve_date(mastery.pop("endsMonth"), mastery.pop("endsDay"), season_start).isoformat()

    seasons = []
    for s in ex["seasons"]:
        n = notes["seasons"].get(s["slug"], {})
        seasons.append({"id": s["slug"], "name": n.get("name", s["label"]), "sub": n.get("sub", s["label"]), "live": bool(s.get("live"))})

    now = dt.datetime.now(dt.timezone.utc)
    out = {
        "version": int(now.strftime("%Y%m%d%H")),
        "updated": now.strftime("%Y-%m-%dT%H:%M:%SZ"),
        "source": "spritetrading.com",
        "current": live_season,
        "seasons": seasons,
        "variants": variants,
        "variantBonus": notes["variantBonus"],
        "species": species,
        "sprites": sprites,
        "inGame": ex["released"],
        "calendar": calendar,
        "mastery": mastery,
    }

    # Art: download what's new or changed
    fetched = 0
    for s in sprites:
        path = os.path.join(IMG, s["id"] + ".png")
        if os.path.exists(path) and prev_v.get(s["id"]) in (None, s["v"]):
            continue
        if offline:
            print("  missing art (offline):", s["id"])
            continue
        to_png(fetch(ART.format(id=s["id"], v=s["v"]), binary=True), path)
        fetched += 1
        time.sleep(0.12)
    known = {s["id"] + ".png" for s in sprites}
    for f in os.listdir(IMG):
        if f.endswith(".png") and f not in known:
            print("  art no longer in the catalog (kept):", f)

    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        json.dump(out, f, ensure_ascii=False, indent=1)
        f.write("\n")
    if notes_changed:
        with open(NOTES, "w", encoding="utf-8", newline="\n") as f:
            json.dump(notes, f, ensure_ascii=False, indent=2)
            f.write("\n")

    live = len(ex["released"])
    print(f"OK: {len(species)} Sprites, {len(sprites)} with variants, {live} in the game now, "
          f"{len(calendar)} calendar dates, {fetched} images downloaded -> data/sprites.json (version {out['version']})")


def join_names(names):
    return names[0] if len(names) == 1 else ", ".join(names[:-1]) + " and " + names[-1]


if __name__ == "__main__":
    main()
