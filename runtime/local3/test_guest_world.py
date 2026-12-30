"""Run with the bundled game, without writing saves or starting a room."""
from hashlib import sha256
from pathlib import Path
import unittest
import boss_drop
import guest_world


class WorldTests(unittest.TestCase):
    def test_reject_unknown_build(self):
        for guest in (False, True):
            with self.assertRaises(ValueError):
                guest_world.prepare(b'FWS', guest)

    def test_roles(self):
        source = Path(__file__).resolve().parents[2] / 'games/3/run/gamefile.swf'
        if not source.exists():
            self.skipTest("Install the matching game bundle to check the AVM2 layout")
        original = source.read_bytes()
        host = guest_world.prepare(original)
        guest = guest_world.prepare(original, guest=True)
        self.assertEqual(len(host), len(original))
        self.assertEqual(len(guest), len(original))
        for pos, old, new in guest_world._EDITS:
            old, new = bytes.fromhex(old), bytes.fromhex(new)
            self.assertEqual(host[pos:pos+len(old)], old)
            self.assertEqual(guest[pos:pos+len(new)], new)
        self.assertEqual(host[2182932], 0xae)
        self.assertEqual(guest[2182932], 0xae)
        self.assertEqual(sha256(source.read_bytes()).hexdigest(), boss_drop.BUILD)


if __name__ == '__main__':
    unittest.main()
