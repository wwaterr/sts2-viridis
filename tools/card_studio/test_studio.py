"""Exercise the real studio against a temporary checkout, never the user's drafts."""
import base64
import json
import shutil
import threading
from http.client import HTTPConnection
import sys
import tempfile
import unittest
from datetime import datetime
from pathlib import Path
from unittest.mock import patch

from PIL import Image


class StudioTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        temp = tempfile.TemporaryDirectory()
        cls.addClassCleanup(temp.cleanup)
        base = Path(temp.name)
        repo = Path(__file__).resolve().parents[2]
        studio = base / "tools/card_studio"
        shutil.copytree(repo / "tools/card_studio", studio)
        shutil.copy(repo / "tools/png_to_ctex.py", base / "tools")
        for mod in ("Viridis", "Viridis.Main", "Viridis.B"):
            shutil.copytree(repo / "mods" / mod, base / "mods" / mod,
                            ignore=shutil.ignore_patterns("art_source", "bin", "obj"))
        sys.path.insert(0, str(studio))
        global catalog, server, apply_batch
        import catalog, server, apply_batch
        assert catalog.REPO_ROOT == base

    def setUp(self):
        self.key = "ChlorophyllStrike"
        for version in ("main", "b"):
            catalog.set_mode(version)
            server._save_drafts_store({}, {})
        self.switch("main")

    def switch(self, mode):
        catalog.set_mode(mode)
        return server.get_catalog(force_refresh=True)[1]

    def submit(self, draft):
        server.save_drafts({self.key: draft})
        return server.create_submission_batch("test", "", author="test")["batch"]

    def test_mode_isolation(self):
        server.save_drafts({self.key: {"notes": "main"}})
        old = server._staged_paths("foo", "set1")
        self.switch("b")
        self.assertFalse(server.load_drafts())
        self.assertNotEqual(old, server._staged_paths("foo", "set1"))
        batch = self.submit({"notes": "B"})
        self.switch("main")
        self.assertEqual(server.load_drafts()[self.key]["notes"], "main")
        with self.assertRaises(ValueError):
            apply_batch.cmd_apply_art(batch["batch_id"])

    def test_same_second(self):
        with patch.object(server, "datetime") as clock:
            clock.now.return_value = datetime(2026, 1, 1)
            a, b = [self.submit({"notes": note}) for note in ("a", "b")]
        self.assertNotEqual(a["batch_id"], b["batch_id"])
        self.assertEqual(apply_batch.load_batch(a["batch_id"])[1]["items"][0]["notes"], "a")

    def test_missing_staging(self):
        with self.assertRaises(ValueError):
            self.submit({"art_action": "set"})
        self.assertIn(self.key, server.load_drafts())

    def test_art_preflight(self):
        card = self.switch("b")[self.key]
        raw, _ = server._staged_paths(card["snake_name"], "set1")
        raw.parent.mkdir(parents=True, exist_ok=True)
        Image.new("RGB", (40, 30)).save(raw)
        batch = self.submit({"art_set1_action": "set"})
        path = catalog.REPO_ROOT / batch["items"][0]["art_set1_file"]
        path.rename(path.with_suffix(".missing"))
        with self.assertRaises(ValueError):
            apply_batch.cmd_apply_art(batch["batch_id"])

    def test_b_apply_does_not_touch_main(self):
        snake = server.get_catalog()[1][self.key]["snake_name"]
        main = catalog.ASSETS_CARDS_SET2 / (snake + ".ctex")
        before = main.read_bytes() if main.exists() else None
        self.switch("b")
        raw, _ = server._staged_paths(snake, "set2")
        raw.parent.mkdir(parents=True, exist_ok=True)
        Image.new("RGB", (40, 30)).save(raw)
        batch = self.submit({"art_action": "set"})
        with self.assertRaises(ValueError):
            apply_batch.cmd_complete(batch["batch_id"], "test", "", [], "applied")
        self.assertEqual(apply_batch.cmd_apply_art(batch["batch_id"]), 0)
        self.assertTrue((catalog.ASSETS_CARDS_SET2 / (snake + ".ctex")).is_file())
        self.assertEqual(main.read_bytes() if main.exists() else None, before)

    def test_b_art(self):
        for card in self.switch("b").values():
            path = catalog.REPO_ROOT / card["art"]["set1_ctex"]
            self.assertTrue(path.is_relative_to(catalog.ASSETS_DIR) and path.is_file(), path)

    def test_http_switch_and_stale_tab(self):
        httpd = server.CardStudioHTTPServer(("127.0.0.1", 0), server.CardStudioHandler)
        self.addCleanup(httpd.server_close)
        threading.Thread(target=httpd.serve_forever, daemon=True).start()
        self.addCleanup(httpd.shutdown)

        def request(method, url, mode, data=None, expected=200):
            client = HTTPConnection(*httpd.server_address, timeout=10)
            try:
                client.request(method, url, json.dumps(data) if data else None,
                               {"X-Studio-Mode": mode, "Content-Type": "application/json"})
                response = client.getresponse()
                raw = response.read()
                self.assertEqual(response.status, expected, raw[:160])
                return raw
            finally:
                client.close()

        request("POST", "/api/mode", "main", {"mode": "b"})
        request("PUT", "/api/drafts/" + self.key, "main", {"notes": "wrong"}, 409)
        self.assertNotIn(self.key, server.load_drafts())
        for name in ("ToiletPaper", "CultivationMastery", "FarmerForm"):
            self.assertTrue(request("GET", "/api/art/set1/" + name, "b"))
        request("PUT", "/api/drafts/" + self.key, "b", {"notes": "ok"})
        # Small PCM WAV header and a single silent sample.
        import io
        import wave
        audio = io.BytesIO()
        with wave.open(audio, "wb") as out:
            out.setparams((1, 2, 8000, 1, "NONE", ""))
            out.writeframes(bytes(2))
        request("POST", "/api/drafts/" + self.key + "/sfx", "b", {
            "data_url": "data:audio/wav;base64," + base64.b64encode(audio.getvalue()).decode(),
            "filename": "test.wav",
        })
        result = json.loads(request("POST", "/api/submissions", "b", {"author": "test"}))
        url = "/api/submissions/" + result["batch"]["batch_id"] + "/apply-art-now"
        applied = json.loads(request("POST", url, "b"))
        self.assertEqual(applied["applied_count"], 1)
        self.assertTrue(applied["results"][0]["asset_path"].startswith("mods/Viridis.B/"))
        request("POST", "/api/mode", "b", {"mode": "main"})
        request("POST", url, "main", expected=400)

    def test_missing_sfx_and_new_card(self):
        with self.assertRaises(ValueError):
            self.submit({"sfx_action": "set"})
        server._save_drafts_store({}, {"new_test": {"has_art_set2": True}})
        with self.assertRaises(ValueError):
            server.create_submission_batch("test", "", author="test")
        self.assertIn("new_test", server.load_new_cards())

    def test_legacy_and_missing_sources(self):
        batch = self.submit({"notes": "test"})
        cards = server.get_catalog()[1]
        batch.pop("mode")
        with self.assertRaises(ValueError):
            apply_batch.validate_batch(batch, cards)
        batch["mode"] = "b"
        with self.assertRaises(ValueError):
            apply_batch.validate_batch(batch, self.switch("b"))

    def test_pool_controls(self):
        with self.assertRaises(ValueError):
            catalog.plan_pool_changes([{"class_name": self.key, "pool2_target": True}])
        self.switch("b")
        with self.assertRaises(ValueError):
            catalog.plan_pool_changes([{"class_name": self.key, "pool1_target": True}])
        old = catalog.CARD_POOLS_PATH.read_bytes()
        try:
            catalog.CARD_POOLS_PATH.write_text(json.dumps({"pool2": [self.key], "other": 5}))
            with self.assertRaises(ValueError):
                catalog.plan_pool_changes([{"class_name": self.key, "pool2_target": False}])
            plan = catalog.plan_pool_changes([{"class_name": "PineNeedle", "pool2_target": True}])
            self.assertEqual(plan["other"], 5)
            self.assertIn("PineNeedle", plan["pool2"])
        finally:
            catalog.CARD_POOLS_PATH.write_bytes(old)


if __name__ == "__main__":
    unittest.main()
