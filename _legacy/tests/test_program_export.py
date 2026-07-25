"""Smoke tests for shop-floor program export (Linux parity with C# ProgramExporter)."""
import tempfile
import unittest
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))

from cad.program_export import export_program


class TestProgramExport(unittest.TestCase):
    def _sample(self):
        wps = [
            {"index": 1, "x": 100.0, "y": 0.0, "z": 200.0, "rx": 0, "ry": 0, "rz": 0},
            {"index": 2, "x": 100.0, "y": 0.0, "z": 50.0, "rx": 0, "ry": 0, "rz": 0},
        ]
        ops = [
            {"type": "MoveL", "waypoint_index": 1, "speed": 80},
            {"type": "IO", "waypoint_index": 2, "io_channel": "DO3", "io_value": True},
            {"type": "MoveL", "waypoint_index": 2, "speed": 60},
            {"type": "IO", "waypoint_index": 2, "io_channel": "DO3", "io_value": False},
        ]
        return wps, ops

    def test_kuka_spray_io(self):
        wps, ops = self._sample()
        with tempfile.NamedTemporaryFile(suffix=".src", delete=False) as f:
            path = f.name
        self.assertTrue(export_program("kuka", wps, ops, path))
        text = Path(path).read_text(encoding="utf-8")
        self.assertIn("$OUT[3] = TRUE", text)
        self.assertIn("100.000", text)
        self.assertNotRegex(text, r"\d,\d{3}")

    def test_yaskawa_inform(self):
        wps, ops = self._sample()
        with tempfile.NamedTemporaryFile(suffix=".jbi", delete=False) as f:
            path = f.name
        self.assertTrue(export_program("yaskawa", wps, ops, path))
        text = Path(path).read_text(encoding="utf-8")
        self.assertIn("///POSTYPE ROBOT", text)
        self.assertIn("DOUT OT#(3) ON", text)


if __name__ == "__main__":
    unittest.main()
