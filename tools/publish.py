#!/usr/bin/env python3
"""Publishes a finished package to Thunderstore. Run by .github/workflows/publish.yml.

publish.py check                    checks that the token in THUNDERSTORE_TOKEN works, and publishes nothing
publish.py publish <tag> <folder>   publishes the only zip in the folder, if it fits the tag
"""
import base64
import hashlib
import http.client
import json
import os
import re
import sys
import urllib.error
import urllib.parse
import urllib.request
import zipfile
from pathlib import Path

SITE = "https://thunderstore.io/"
TEAM, NAME, COMMUNITY = "KingpunMods", "RuneRailsMetroMap", "valheim"
# Everything up to this version was uploaded by hand.
LAST_BY_HAND = (1, 0, 1)
NEEDED = ["manifest.json", "icon.png", "README.md", "CHANGELOG.md", "LICENSE", "plugins/RuneRailsMetroMap.dll"]


def call(path, body=None, token=None):
    """Answers with the JSON of the site, or None when there is nothing at this address."""
    headers = {"Content-Type": "application/json", "User-Agent": NAME + "-publish"}
    if token:
        headers["Authorization"] = "Bearer " + token
    data = None if body is None else json.dumps(body).encode()
    try:
        with urllib.request.urlopen(urllib.request.Request(SITE + path, data, headers), timeout=120) as answer:
            return json.load(answer)
    except urllib.error.HTTPError as e:
        if e.code == 404 and body is None:
            return None
        sys.exit(f"Thunderstore answered {e.code} to {path}: {e.read().decode(errors='replace')[:2000]}")


def get_token():
    token = os.environ.get("THUNDERSTORE_TOKEN", "").strip()
    if not token:
        sys.exit("The repository secret THUNDERSTORE_TOKEN is missing. See BUILDING.md.")
    if TEAM not in call("api/experimental/current-user/", token=token)["teams"]:
        sys.exit(f"The token works, but not for the team {TEAM}.")
    return token


def read_version(text):
    match = re.fullmatch(r"v?(\d+)\.(\d+)\.(\d+)", text)
    if not match:
        sys.exit(f"The tag {text} is not a version number such as 1.0.2 or v1.0.2.")
    return tuple(int(n) for n in match.groups())


def check_zip(folder, version):
    zips = sorted(Path(folder).glob("*.zip"))
    if len(zips) != 1:
        sys.exit(f"The release needs exactly one zip, but has {len(zips)}.")
    with zipfile.ZipFile(zips[0]) as package:
        if package.testzip():
            sys.exit("The zip is damaged.")
        missing = [f for f in NEEDED if f not in package.namelist()]
        if missing:
            sys.exit("Missing in the zip: " + ", ".join(missing))
        manifest = json.loads(package.read("manifest.json").decode("utf-8-sig"))
        if manifest["name"] != NAME or manifest["version_number"] != version:
            sys.exit(f"The release is {NAME} {version}, but the zip is {manifest['name']} {manifest['version_number']}.")
        if f"## {version}\n" not in package.read("CHANGELOG.md").decode().replace("\r\n", "\n"):
            sys.exit(f"The changelog in the zip has no entry for {version}.")
    return zips[0]


def send_part(url, piece):
    """The address is signed for this upload, so the token is not sent along. Extra headers could break the signature."""
    address = urllib.parse.urlsplit(url)
    site = (http.client.HTTPSConnection if address.scheme == "https" else http.client.HTTPConnection)(address.netloc, timeout=300)
    site.request("PUT", f"{address.path}?{address.query}", piece, {"Content-MD5": base64.b64encode(hashlib.md5(piece).digest()).decode()})
    answer = site.getresponse()
    text = answer.read()
    if answer.status != 200 or not answer.getheader("ETag"):
        sys.exit(f"The upload failed with {answer.status}: {text.decode(errors='replace')[:2000]}")
    return answer.getheader("ETag")


def upload(path, token):
    data = path.read_bytes()
    start = call("api/experimental/usermedia/initiate-upload/", {"filename": path.name, "file_size_bytes": len(data)}, token)
    parts = []
    for part in start["upload_urls"]:
        piece = data[part["offset"]:part["offset"] + part["length"]]
        parts.append({"ETag": send_part(part["url"], piece), "PartNumber": part["part_number"]})
    uuid = start["user_media"]["uuid"]
    call(f"api/experimental/usermedia/{uuid}/finish-upload/", {"parts": parts}, token)
    return uuid


def publish(tag, folder):
    number = read_version(tag)
    version = ".".join(map(str, number))
    if number <= LAST_BY_HAND:
        print(f"{version} is uploaded by hand. Nothing to do.")
        return
    if call(f"api/experimental/package/{TEAM}/{NAME}/{version}/") is not None:
        print(f"{version} is already on Thunderstore. Nothing to do.")
        return
    package = check_zip(folder, version)
    # Categories are chosen on the site, so send the ones that are set there now.
    listing = call(f"api/cyberstorm/listing/{COMMUNITY}/{TEAM}/{NAME}/")
    if not listing:
        sys.exit("The mod's page was not found on Thunderstore.")
    token = get_token()
    done = call("api/experimental/submission/submit/", {
        "author_name": TEAM, "communities": [COMMUNITY],
        "community_categories": {COMMUNITY: [c["slug"] for c in listing["categories"]]},
        "has_nsfw_content": listing["is_nsfw"], "upload_uuid": upload(package, token)
    }, token)
    print("Published " + done["package_version"]["full_name"])


if __name__ == "__main__":
    if sys.argv[1:] == ["check"]:
        get_token()
        print(f"The token works for the team {TEAM}. Nothing was published.")
    elif len(sys.argv) == 4 and sys.argv[1] == "publish":
        publish(sys.argv[2], sys.argv[3])
    else:
        sys.exit(__doc__)
