"""Writes clouds.txt: the address ranges of large cloud services, from the public routing data of RIPEstat.

The app uses a range only when the service is blocked at the user's provider. Run again now and then: python clouds.py
"""
import concurrent.futures
import datetime
import ipaddress
import json
import pathlib
import urllib.request

# The names must match src/Clouds.cs. "Other hosting" is used together with the large hosting companies.
GROUPS = {
    "Cloudflare": [13335],
    "Akamai": [20940, 16625],
    "Amazon": [16509, 14618],
    "Fastly": [54113],
    "Google Cloud": [396982],
    "Microsoft Azure": [8075],
    "CDN77, Bunny": [60068, 212238, 200325],
    "Gcore": [199524],
    "Hetzner": [24940, 213230, 212317],
    "OVH": [16276],
    "DigitalOcean": [14061],
    "Vultr": [20473],
    "Scaleway": [12876],
    "Leaseweb": [60781, 28753, 30633],
    "BuyVM": [53667],
    "Other hosting": [63949, 31898, 51167, 40021, 9009, 8849, 56630],  # Linode, Oracle, Contabo, M247, Melbicom
}


def announced(number):
    url = f"https://stat.ripe.net/data/announced-prefixes/data.json?resource=AS{number}"
    with urllib.request.urlopen(url, timeout=60) as answer:
        prefixes = [p["prefix"] for p in json.load(answer)["data"]["prefixes"]]
    networks = [ipaddress.ip_network(p) for p in prefixes if ":" not in p]
    if not networks:
        raise SystemExit(f"AS{number} announces nothing")
    return networks


numbers = [n for group in GROUPS.values() for n in group]
with concurrent.futures.ThreadPoolExecutor(6) as pool:
    found = dict(zip(numbers, pool.map(announced, numbers)))
lines = [f"# Made by clouds.py on {datetime.date.today()} from https://stat.ripe.net"]
for name, group in GROUPS.items():
    lines.append(f"[{name}]")
    lines += [str(n) for n in ipaddress.collapse_addresses(x for number in group for x in found[number])]
pathlib.Path(__file__).with_name("clouds.txt").write_text("\n".join(lines) + "\n", encoding="ascii", newline="\n")
print(len(lines), "lines")
