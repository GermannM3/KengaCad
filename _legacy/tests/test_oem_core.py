"""Tests for OEM Core Python mirror."""
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))

from cad.oem_core import check_reach, check_singularity, plan_move_l_via, trajectory_vs_obstacles


class TestOemCore(unittest.TestCase):
    def test_reach_far(self):
        r = check_reach((5000, 0, 0), 800, [-180] * 6, [180] * 6)
        self.assertFalse(r["reachable"])

    def test_singularity(self):
        s = check_singularity([0, -40, 50, 0, 0.2, 0])
        self.assertTrue(s["singular"])

    def test_collision_and_via(self):
        table = [("table", 400, 0, 0, 800, 600, 40)]
        traj = [(400, 0, 20), (400, 0, 30)]
        hits = trajectory_vs_obstacles(traj, table)
        self.assertGreater(len(hits), 0)
        plan = plan_move_l_via((200, 0, 200), (600, 0, 200), table)
        self.assertTrue(plan["ok"])
        self.assertGreaterEqual(len(plan["waypoints"]), 2)


if __name__ == "__main__":
    unittest.main()
