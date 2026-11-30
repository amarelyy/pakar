"""Hourly zone occupancy: download from the PAKAR history API and turn rows into model features."""
import csv
import json
import math
import urllib.parse
import urllib.request
from datetime import datetime, timedelta, timezone

# Yogyakarta time (WIB); it has no daylight saving.
LOCAL = timezone(timedelta(hours=7))
DAY_TYPES = ("weekday", "saturday", "sunday")
# The history API returns at most seven days of hourly buckets per request.
REQUEST_SPAN = timedelta(days=7)


def day_type(local_time):
    return DAY_TYPES[max(0, local_time.weekday() - 4)]


def features(zone_ids, zone_id, local_time):
    """One-hot zone, hour of day on a circle, one-hot day type."""
    if zone_id not in zone_ids:
        raise ValueError(f"Unknown zone: {zone_id}")
    angle = 2 * math.pi * local_time.hour / 24
    return ([float(zone_id == known) for known in zone_ids]
            + [math.sin(angle), math.cos(angle)]
            + [float(day_type(local_time) == known) for known in DAY_TYPES])


def _get(url):
    with urllib.request.urlopen(url, timeout=60) as response:
        return json.load(response)


def download(api, until, days):
    """Rows of {zone_id, zone_name, time, occupancy} for the days before 'until' (a WIB datetime)."""
    api = api.rstrip("/")
    start = until - timedelta(days=days)
    rows = []
    for zone in _get(f"{api}/api/parking/zones"):
        begin = start
        while begin < until:
            end = min(begin + REQUEST_SPAN, until)
            query = urllib.parse.urlencode({
                "bucket": "hour",
                "from": begin.astimezone(timezone.utc).isoformat(),
                "to": end.astimezone(timezone.utc).isoformat(),
            })
            for point in _get(f"{api}/api/history/zones/{zone['id']}?{query}")["points"]:
                time = datetime.fromisoformat(point["time"].replace("Z", "+00:00")).astimezone(LOCAL)
                rows.append({"zone_id": zone["id"], "zone_name": zone["name"],
                             "time": time, "occupancy": float(point["occupancyRate"])})
            begin = end
    return sorted(rows, key=lambda row: (row["time"], row["zone_id"]))


def save_csv(path, rows):
    with open(path, "w", newline="", encoding="utf-8") as file:
        writer = csv.DictWriter(file, fieldnames=["zone_id", "zone_name", "time", "occupancy"])
        writer.writeheader()
        writer.writerows({**row, "time": row["time"].isoformat()} for row in rows)


def load_csv(path):
    with open(path, newline="", encoding="utf-8") as file:
        return [{**row, "time": datetime.fromisoformat(row["time"]), "occupancy": float(row["occupancy"])}
                for row in csv.DictReader(file)]
