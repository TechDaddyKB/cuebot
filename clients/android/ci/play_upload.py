#!/usr/bin/env python3
"""Publish a Cuebot Companion bundle to Google Play's production track through the Play Developer API.

Safe to re-run: a version code that is already in production is left alone, and one that Google already holds is not
uploaded again. Everything happens in one edit, so a failure publishes nothing.

    play_upload.py --aab <file> --version 1.2.3 --code 145 [--notes <file>]
    play_upload.py --check          asks Google to validate a re-send of the current release, and discards it

Reads PLAY_SERVICE_ACCOUNT_JSON (the service account's key) from the environment. Standard library plus the openssl
command, so the job installs nothing. Prints no secrets.
"""
import argparse
import base64
import json
import os
import subprocess
import sys
import tempfile
import time
import urllib.error
import urllib.parse
import urllib.request

PACKAGE = "digital.techdaddy.cuebot.companion"
API = "https://androidpublisher.googleapis.com"
SCOPE = "https://www.googleapis.com/auth/androidpublisher"
TRACK = "production"
LANGUAGE = "en-US"
MAX_NOTES = 500


class PlayError(Exception):
    pass


def b64url(data):
    return base64.urlsafe_b64encode(data).rstrip(b"=")


def read_notes(path):
    with open(path, encoding="utf-8") as f:
        notes = f.read().strip()
    if not notes:
        raise PlayError(f"{path} is empty")
    if len(notes) > MAX_NOTES:
        raise PlayError(f"{path} has {len(notes)} characters; Google Play allows {MAX_NOTES}")
    return notes


def access_token(account):
    now = int(time.time())
    claims = {"iss": account["client_email"], "scope": SCOPE, "aud": account["token_uri"], "iat": now, "exp": now + 3000}
    unsigned = b64url(json.dumps({"alg": "RS256", "typ": "JWT"}).encode()) + b"." + b64url(json.dumps(claims).encode())
    fd, key = tempfile.mkstemp()   # only this user can read it
    try:
        with os.fdopen(fd, "w") as f:
            f.write(account["private_key"])
        signed = subprocess.run(["openssl", "dgst", "-sha256", "-sign", key], input=unsigned, capture_output=True)
    finally:
        os.remove(key)
    if signed.returncode != 0:
        raise PlayError("openssl could not sign with the service account's key")
    body = urllib.parse.urlencode({"grant_type": "urn:ietf:params:oauth:grant-type:jwt-bearer",
                                   "assertion": (unsigned + b"." + b64url(signed.stdout)).decode()}).encode()
    return send(urllib.request.Request(account["token_uri"], data=body), "sign in")["access_token"]


def send(request, what):
    try:
        with urllib.request.urlopen(request, timeout=600) as response:
            raw = response.read()
    except urllib.error.HTTPError as e:
        raise PlayError(f"Google Play: {what} failed with HTTP {e.code}: {e.read().decode(errors='replace')[:1500]}") from None
    except urllib.error.URLError as e:
        raise PlayError(f"Google Play: {what} failed: {e.reason}") from None
    return json.loads(raw) if raw else {}


class Edit:
    """One edit: nothing in it reaches anyone until commit()."""

    def __init__(self, token):
        self.token, self.committed = token, False
        self.id = self.call("POST", "", "open an edit", {}, root=True)["id"]

    def call(self, method, path, what, body=None, data=None, root=False, upload=False):
        base = f"{API}{'/upload' if upload else ''}/androidpublisher/v3/applications/{PACKAGE}/edits"
        headers = {"Authorization": "Bearer " + self.token,
                   "Content-Type": "application/octet-stream" if data is not None else "application/json"}
        payload = data if data is not None else None if body is None else json.dumps(body).encode()
        url = base if root else f"{base}/{self.id}{path}"
        return send(urllib.request.Request(url, data=payload, method=method, headers=headers), what)

    def releases(self):
        return self.call("GET", f"/tracks/{TRACK}", "read the production track").get("releases", [])

    def codes(self):
        return {str(b["versionCode"]) for b in self.call("GET", "/bundles", "list the bundles").get("bundles", [])}

    def upload(self, aab):
        with open(aab, "rb") as f:
            return str(self.call("POST", "/bundles?uploadType=media", "upload the bundle", data=f.read(), upload=True)["versionCode"])

    def set_production(self, releases):
        self.call("PUT", f"/tracks/{TRACK}", "set the production release", {"track": TRACK, "releases": releases})

    def validate(self):
        self.call("POST", ":validate", "validate the release")

    def commit(self):
        # An earlier version that Google is still reviewing is replaced by this one; without this the commit is refused.
        self.call("POST", ":commit?changesInReviewBehavior=CANCEL_IN_REVIEW_AND_SUBMIT", "send the release")
        self.committed = True

    def discard(self):
        if not self.committed:
            try:
                self.call("DELETE", "", "discard the edit")
            except PlayError as e:
                print(f"::warning::{e} (it expires by itself)")


def publish(edit, aab, version, code, notes):
    current = edit.releases()
    if any(code in r.get("versionCodes", []) for r in current):
        print(f"{version} ({code}) is already on the production track: nothing to do.")
        return
    newer = [c for r in current for c in r.get("versionCodes", []) if int(c) > int(code)]
    if newer:
        raise PlayError(f"production already has version code {max(newer, key=int)}, which is newer than {code}")
    if code in edit.codes():
        print(f"Google Play already holds {code}: not uploading it again.")
    else:
        uploaded = edit.upload(aab)
        if uploaded != code:
            raise PlayError(f"the bundle has version code {uploaded}, not {code}")
        print(f"Uploaded {version} ({code}).")
    release = {"name": f"{version} ({code})", "versionCodes": [code], "status": "completed"}
    if notes:
        release["releaseNotes"] = [{"language": LANGUAGE, "text": notes}]
    edit.set_production([release])
    edit.validate()
    edit.commit()
    print(f"Sent {version} ({code}) to Google for production, for everyone. It goes live when Google's review passes.")


def check(edit):
    current = edit.releases()
    if not current:
        raise PlayError("the production track has no release")
    edit.set_production(current)
    edit.validate()
    print("The key works and may release to production. Nothing was changed. In production: "
          + ", ".join(f"{r.get('name', '?')} [{r.get('status', '?')}]" for r in current))


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--check", action="store_true")
    parser.add_argument("--aab")
    parser.add_argument("--version")
    parser.add_argument("--code")
    parser.add_argument("--notes")
    args = parser.parse_args(argv)
    if not args.check and not (args.aab and args.version and args.code):
        parser.error("--aab, --version and --code are needed, or --check")
    try:
        notes = None
        if args.notes and os.path.exists(args.notes):
            notes = read_notes(args.notes)
        elif not args.check:
            print(f"::warning::No Google Play release notes ({args.notes or '--notes'}): this version goes out without a \"What's new\".")
        try:
            account = json.loads(os.environ.get("PLAY_SERVICE_ACCOUNT_JSON", ""))
        except ValueError:
            raise PlayError("PLAY_SERVICE_ACCOUNT_JSON is not set or is not JSON") from None
        edit = Edit(access_token(account))
        try:
            check(edit) if args.check else publish(edit, args.aab, args.version, args.code, notes)
        finally:
            edit.discard()
    except PlayError as e:
        print(f"::error::{e}")
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
