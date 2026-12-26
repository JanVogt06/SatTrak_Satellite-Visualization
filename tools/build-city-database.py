#!/usr/bin/env python3
"""Build the compact city database the city search reads from the free GeoNames dumps (CC BY 4.0).

Download these into one folder from https://download.geonames.org/export/dump/ and pass the folder:

    cities5000.zip, alternateNamesV2.zip (both unpacked)
    admin1CodesASCII.txt, admin2Codes.txt, countryInfo.txt

Layout, little endian, strings are a uint16 UTF-8 byte length followed by the bytes:

    magic        4 bytes  "SCTY"
    version      int32    2
    regions      int32    count, then per region: German name, English name
    cities       int32    count, then the columns below, one array per column
    lat, lon     float32
    population   int32
    elevation    int16    metres above sea level
    region       int32    index into regions, "Thuringia, Germany"
    strings      per city: name, German name or empty, English name or empty, search key

Cities are sorted by descending population. The search key holds every spelling, lower case and
without accents, as "|munich|munchen|muenchen".
"""

import argparse
import math
import struct
import unicodedata
from collections import defaultdict
from pathlib import Path

VERSION = 2

EXCLUDED_CODES = {"PPLX", "PPLQ", "PPLH", "PPLW", "PPLCH", "STLMT"}

LANGUAGES = {"de", "en", "fr", "es", "it", "pt", "nl", "pl"}

MERGE_DISTANCE_KM = 12.0

SPECIAL = str.maketrans({
    "ß": "ss", "ø": "o", "đ": "d", "ð": "d", "ł": "l", "ħ": "h", "ı": "i", "æ": "ae", "œ": "oe",
    "þ": "th", "ə": "a", "ŋ": "n", "’": "'", "‘": "'", "ʻ": "'", "ʼ": "'", "`": "'", "–": "-",
})


def fold(text):
    text = unicodedata.normalize("NFD", text.lower()).translate(SPECIAL)
    return "".join(c for c in text if not unicodedata.combining(c)).strip()


def clean(text):
    """Keep precomposed accents, drop combining marks and stray characters no font here can draw."""
    text = unicodedata.normalize("NFC", text)
    return "".join(c for c in text if not unicodedata.combining(c) and is_latin(c)).strip()


def is_latin(text):
    return all(ord(c) < 0x250 or 0x1E00 <= ord(c) < 0x1F00 or c in "’‘ʻʼ–" for c in text)


def read_cities(path):
    cities = []
    with open(path, encoding="utf-8") as handle:
        for line in handle:
            p = line.rstrip("\n").split("\t")
            if p[7] in EXCLUDED_CODES:
                continue
            elevation = p[15] or p[16]
            elevation = int(elevation) if elevation else 0
            cities.append({
                "id": int(p[0]), "name": clean(p[1]) or p[2], "ascii": p[2],
                "lat": float(p[4]), "lon": float(p[5]),
                "country": p[8], "admin1": f"{p[8]}.{p[10]}", "admin2": f"{p[8]}.{p[10]}.{p[11]}",
                "population": int(p[14] or 0),
                "elevation": max(-500, min(elevation, 9000)) if elevation > -9999 else 0,
            })
    cities.sort(key=lambda c: (-c["population"], c["id"]))
    return cities


def distance_km(a, b):
    dlat = a["lat"] - b["lat"]
    dlon = (a["lon"] - b["lon"] + 180.0) % 360.0 - 180.0
    return 111.2 * math.hypot(dlat, dlon * math.cos(math.radians(a["lat"])))


def merge_duplicates(cities, field):
    kept = []
    by_name = defaultdict(list)
    for city in cities:
        key = (city["country"], fold(city[field]))
        if any(distance_km(city, other) < MERGE_DISTANCE_KM for other in by_name[key]):
            continue
        by_name[key].append(city)
        kept.append(city)
    return kept


def read_admin(path):
    result = {}
    with open(path, encoding="utf-8") as handle:
        for line in handle:
            p = line.rstrip("\n").split("\t")
            result[p[0]] = (p[1], int(p[3]))
    return result


def read_countries(path):
    result = {}
    with open(path, encoding="utf-8") as handle:
        for line in handle:
            if line.startswith("#"):
                continue
            p = line.rstrip("\n").split("\t")
            if len(p) > 16 and p[16]:
                result[p[0]] = (p[4], int(p[16]))
    return result


def read_alternate_names(path, wanted):
    names = defaultdict(lambda: defaultdict(list))
    with open(path, encoding="utf-8") as handle:
        for line in handle:
            p = line.rstrip("\n").split("\t")
            if p[2] not in LANGUAGES or int(p[1]) not in wanted:
                continue
            preferred, short, colloquial, historic = (p[i] == "1" for i in range(4, 8))
            if colloquial or historic or not is_latin(p[3]):
                continue
            names[int(p[1])][p[2]].append((p[3], preferred, short))
    return names


def pick(names, geoname_id, language, fallback):
    options = names[geoname_id][language] if geoname_id in names else []
    if not options:
        return fallback
    for match in (lambda o: o[1] and o[2], lambda o: o[1]):
        found = [o[0] for o in options if match(o)]
        if found:
            return found[0]
    if any(o[0] == fallback for o in options):
        return fallback
    short = [o[0] for o in options if o[2]]
    return short[0] if short else options[0][0]


def search_key(city, names):
    spellings = [city["name"], city["ascii"]]
    for language in sorted(LANGUAGES):
        if city["id"] in names:
            spellings += [o[0] for o in names[city["id"]][language]]
    folded = list(dict.fromkeys(fold(s).replace("|", " ") for s in spellings if s))
    return "|" + "|".join(folded)


def assign_regions(cities, admin1, admin2, countries, names):
    def label(city, language, detailed):
        parts = []
        if detailed and city["admin2"] in admin2:
            parts.append(pick(names, admin2[city["admin2"]][1], language, admin2[city["admin2"]][0]))
        if city["admin1"] in admin1:
            parts.append(pick(names, admin1[city["admin1"]][1], language, admin1[city["admin1"]][0]))
        country = countries.get(city["country"])
        parts.append(pick(names, country[1], language, country[0]) if country else city["country"])
        parts = [clean(p).removeprefix("Bundesstaat ").removeprefix("Land ") for p in parts]
        return ", ".join(p for p in dict.fromkeys(parts) if p)

    for city in cities:
        city["region"] = (label(city, "de", False), label(city, "en", False))

    for city in ambiguous(cities):
        city["region"] = (label(city, "de", True), label(city, "en", True))
    for city in ambiguous(cities):
        city["region"] = tuple(f"{region} ({coordinates(city)})" for region in city["region"])


def ambiguous(cities):
    groups = defaultdict(list)
    for city in cities:
        for language, region in zip(("de", "en"), city["region"]):
            groups[(city[language], region, language)].append(city)
    found = {id(city): city for group in groups.values() if len(group) > 1 for city in group}
    return list(found.values())


def coordinates(city):
    return (f"{abs(city['lat']):.2f}° {'N' if city['lat'] >= 0 else 'S'} "
            f"{abs(city['lon']):.2f}° {'E' if city['lon'] >= 0 else 'W'}")


def string(text):
    data = text.encode("utf-8")
    return struct.pack("<H", len(data)) + data


def write_binary(cities, path):
    regions = {}
    for city in cities:
        regions.setdefault(city["region"], len(regions))

    out = bytearray(b"SCTY")
    out += struct.pack("<ii", VERSION, len(regions))
    for german, english in regions:
        out += string(german) + string(english)

    count = len(cities)
    out += struct.pack("<i", count)
    out += struct.pack(f"<{count}f", *[c["lat"] for c in cities])
    out += struct.pack(f"<{count}f", *[c["lon"] for c in cities])
    out += struct.pack(f"<{count}i", *[c["population"] for c in cities])
    out += struct.pack(f"<{count}h", *[c["elevation"] for c in cities])
    out += struct.pack(f"<{count}i", *[regions[c["region"]] for c in cities])
    for c in cities:
        out += string(c["name"])
        out += string(c["de"] if c["de"] != c["name"] else "")
        out += string(c["en"] if c["en"] != c["name"] else "")
        out += string(c["key"])

    path.write_bytes(out)
    return len(out)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("source", type=Path, help="folder with the GeoNames dumps")
    parser.add_argument("target", type=Path, help="binary output written for Unity")
    args = parser.parse_args()

    cities = merge_duplicates(read_cities(args.source / "cities5000.txt"), "name")
    admin1 = read_admin(args.source / "admin1CodesASCII.txt")
    admin2 = read_admin(args.source / "admin2Codes.txt")
    countries = read_countries(args.source / "countryInfo.txt")

    wanted = {c["id"] for c in cities}
    wanted |= {v[1] for table in (admin1, admin2, countries) for v in table.values()}
    names = read_alternate_names(args.source / "alternateNamesV2.txt", wanted)

    for city in cities:
        city["de"] = clean(pick(names, city["id"], "de", city["name"]))
        city["en"] = clean(pick(names, city["id"], "en", city["name"]))
        city["key"] = search_key(city, names)
    cities = merge_duplicates(merge_duplicates(cities, "de"), "en")
    assign_regions(cities, admin1, admin2, countries, names)

    size = write_binary(cities, args.target)

    print(f"wrote {args.target} with {len(cities)} cities, {size / 1_048_576:.2f} MB, "
          f"{len(ambiguous(cities))} still share name and region")


if __name__ == "__main__":
    main()
