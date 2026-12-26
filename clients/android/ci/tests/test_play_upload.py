#!/usr/bin/env python3
"""Tests for play_upload.py against a fake Google Play. Standard library and openssl only."""
import contextlib
import io
import json
import os
import subprocess
import sys
import tempfile
import threading
import unittest
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))

import play_upload  # noqa: E402


class FakePlay(BaseHTTPRequestHandler):
    def handle_one(self):
        s = self.server
        body = self.rfile.read(int(self.headers.get("Content-Length") or 0))
        path = self.path.split("/edits", 1)[-1]
        s.calls.append(f"{self.command} {path}")
        status, answer = 200, {}
        if self.path == "/token":
            answer = {"access_token": "t"}
        elif any(f"{self.command} {path}".startswith(f) for f in s.fail):
            status, answer = 403, {"error": "The caller does not have permission"}
        elif self.command == "POST" and path == "":
            answer = {"id": "e1"}
        elif self.command == "GET" and path == "/e1/tracks/production":
            answer = {"track": "production", "releases": s.releases}
        elif self.command == "GET" and path == "/e1/bundles":
            answer = {"bundles": [{"versionCode": c} for c in s.bundles]}
        elif self.command == "POST" and path.startswith("/e1/bundles?"):
            answer = {"versionCode": s.uploads_as}
        elif self.command == "PUT":
            s.sent = json.loads(body)
        self.send_response(status)
        self.end_headers()
        self.wfile.write(json.dumps(answer).encode())

    do_GET = do_POST = do_PUT = do_DELETE = handle_one

    def log_message(self, *args):
        pass


class PlayUploadTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.key = subprocess.run(["openssl", "genpkey", "-algorithm", "RSA", "-pkeyopt", "rsa_keygen_bits:2048"],
                                 capture_output=True, check=True, text=True).stdout

    def setUp(self):
        s = self.server = ThreadingHTTPServer(("127.0.0.1", 0), FakePlay)
        s.calls, s.fail, s.sent, s.uploads_as = [], [], None, 140
        s.releases = [{"name": "1.1.0 (137)", "versionCodes": ["137"], "status": "completed"}]
        s.bundles = [136, 137]
        threading.Thread(target=s.serve_forever, daemon=True).start()
        self.addCleanup(s.server_close)
        self.addCleanup(s.shutdown)
        url = f"http://127.0.0.1:{s.server_port}"
        self.addCleanup(setattr, play_upload, "API", play_upload.API)
        play_upload.API = url
        account = {"client_email": "ci@example.com", "private_key": self.key, "token_uri": url + "/token"}
        os.environ["PLAY_SERVICE_ACCOUNT_JSON"] = json.dumps(account)
        self.addCleanup(os.environ.pop, "PLAY_SERVICE_ACCOUNT_JSON", None)
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.aab, self.notes = os.path.join(folder.name, "a.aab"), os.path.join(folder.name, "notes.txt")
        with open(self.aab, "wb") as f:
            f.write(b"bundle")

    def write_notes(self, text):
        with open(self.notes, "w", encoding="utf-8") as f:
            f.write(text)

    def run_tool(self, *args):
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            status = play_upload.main(list(args))
        self.assertNotIn("PRIVATE KEY", out.getvalue())
        return status, out.getvalue()

    def publish(self):
        return self.run_tool("--aab", self.aab, "--version", "1.2.0", "--code", "140", "--notes", self.notes)

    def called(self, start):
        return [c for c in self.server.calls if c.startswith(start)]

    def committed(self):
        return bool(self.called("POST /e1:commit"))

    def test_publishes_to_production_for_everyone(self):
        self.write_notes("New things.\n")
        status, out = self.publish()
        self.assertEqual(0, status, out)
        self.assertEqual({"track": "production", "releases": [{
            "name": "1.2.0 (140)", "versionCodes": ["140"], "status": "completed",
            "releaseNotes": [{"language": "en-US", "text": "New things."}]}]}, self.server.sent)
        self.assertLess(self.server.calls.index("POST /e1:validate"), self.server.calls.index(self.called("POST /e1:commit")[0]))
        self.assertFalse(self.called("DELETE"))

    def test_missing_notes_only_warn(self):
        status, out = self.publish()
        self.assertEqual(0, status)
        self.assertIn("::warning::No Google Play release notes", out)
        self.assertNotIn("releaseNotes", self.server.sent["releases"][0])

    def test_long_notes_stop_before_google_is_asked(self):
        self.write_notes("x" * 501)
        status, out = self.publish()
        self.assertEqual(1, status)
        self.assertIn("501 characters", out)
        self.assertEqual([], self.server.calls)

    def test_rerun_after_success_changes_nothing(self):
        self.server.releases = [{"versionCodes": ["140"], "status": "completed"}]
        status, out = self.publish()
        self.assertEqual(0, status)
        self.assertIn("already on the production track", out)
        self.assertIsNone(self.server.sent)
        self.assertFalse(self.committed())
        self.assertTrue(self.called("DELETE /e1"))

    def test_bundle_google_already_holds_is_not_uploaded_again(self):
        self.server.bundles.append(140)
        self.assertEqual(0, self.publish()[0])
        self.assertFalse(self.called("POST /e1/bundles"))
        self.assertTrue(self.committed())

    def test_never_replaces_a_newer_version(self):
        self.server.releases = [{"versionCodes": ["141"], "status": "completed"}]
        status, out = self.publish()
        self.assertEqual(1, status)
        self.assertIn("newer than 140", out)
        self.assertFalse(self.committed())

    def test_wrong_version_code_is_not_published(self):
        self.server.uploads_as = 99
        self.assertEqual(1, self.publish()[0])
        self.assertFalse(self.committed())

    def test_failure_discards_the_edit(self):
        self.server.fail = ["POST /e1:validate"]
        status, out = self.publish()
        self.assertEqual(1, status)
        self.assertIn("does not have permission", out)
        self.assertFalse(self.committed())
        self.assertTrue(self.called("DELETE /e1"))

    def test_check_validates_the_current_release_and_never_commits(self):
        status, out = self.run_tool("--check")
        self.assertEqual(0, status, out)
        self.assertEqual(self.server.releases, self.server.sent["releases"])
        self.assertTrue(self.called("POST /e1:validate"))
        self.assertFalse(self.committed())
        self.assertTrue(self.called("DELETE /e1"))

    def test_missing_key_is_an_error(self):
        os.environ["PLAY_SERVICE_ACCOUNT_JSON"] = ""
        status, out = self.run_tool("--check")
        self.assertEqual(1, status)
        self.assertIn("PLAY_SERVICE_ACCOUNT_JSON is not set", out)


if __name__ == "__main__":
    unittest.main()
