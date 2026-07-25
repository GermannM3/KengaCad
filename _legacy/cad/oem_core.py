"""
OEM Core mirror: reach / singularity / AABB collision / simple RRT (Linux PyQt).
Паритет с KengaCAD.Core RobotKinematics + CoreCollision + MotionPlanner (упрощённо).
"""
from __future__ import annotations

import math
import random
from typing import Any, Dict, List, Optional, Sequence, Tuple

Vec3 = Tuple[float, float, float]


def check_reach(
    target: Vec3,
    max_reach_mm: float,
    joint_min: Sequence[float],
    joint_max: Sequence[float],
) -> Dict[str, Any]:
    radial = math.sqrt(target[0] ** 2 + target[1] ** 2 + target[2] ** 2)
    if max_reach_mm > 0 and radial > max_reach_mm * 1.02:
        return {"reachable": False, "reason": f"outside reach {radial:.0f}>{max_reach_mm:.0f}"}
    return {"reachable": True, "reason": "OK (radial)"}


def check_singularity(joints_deg: Sequence[float], j5_thresh_deg: float = 3.0) -> Dict[str, Any]:
    wrist = abs(joints_deg[4]) < j5_thresh_deg if len(joints_deg) > 4 else False
    return {
        "singular": wrist,
        "reason": "Wrist singularity (J5≈0)" if wrist else "OK",
    }


def aabb_overlap(a: Tuple[float, ...], b: Tuple[float, ...], margin: float = 0.0) -> bool:
    return (
        a[0] - margin <= b[3]
        and a[3] + margin >= b[0]
        and a[1] - margin <= b[4]
        and a[4] + margin >= b[1]
        and a[2] - margin <= b[5]
        and a[5] + margin >= b[2]
    )


def sphere_aabb(c: Vec3, r: float) -> Tuple[float, float, float, float, float, float]:
    return (c[0] - r, c[1] - r, c[2] - r, c[0] + r, c[1] + r, c[2] + r)


def trajectory_vs_obstacles(
    traj: Sequence[Vec3],
    obstacles: Sequence[Tuple[str, float, float, float, float, float, float]],
    margin: float = 8.0,
) -> List[Dict[str, Any]]:
    """obstacles: (name, x, y, z, sx, sy, sz)"""
    hits = []
    for i, pt in enumerate(traj):
        sa = sphere_aabb(pt, margin)
        for name, x, y, z, sx, sy, sz in obstacles:
            hx, hy = sx * 0.5, sy * 0.5
            ob = (x - hx, y - hy, z, x + hx, y + hy, z + sz)
            if aabb_overlap(sa, ob):
                hits.append({"kind": "collision", "message": f"trajectory x {name}", "step": i, "point": pt})
    return hits


def plan_move_l_via(
    start: Vec3,
    goal: Vec3,
    obstacles: Sequence[Tuple[str, float, float, float, float, float, float]],
) -> Dict[str, Any]:
    """Если прямая MoveL конфликтует — предложить via выше."""
    samples = [
        (
            start[0] + (goal[0] - start[0]) * t / 20,
            start[1] + (goal[1] - start[1]) * t / 20,
            start[2] + (goal[2] - start[2]) * t / 20,
        )
        for t in range(21)
    ]
    if not trajectory_vs_obstacles(samples, obstacles):
        return {"ok": True, "message": "MoveL direct", "waypoints": [start, goal]}
    for lift in (100, 200, 300, 400):
        mid = ((start[0] + goal[0]) * 0.5, (start[1] + goal[1]) * 0.5, max(start[2], goal[2]) + lift)
        path = [start, mid, goal]
        # crude segment checks
        ok = True
        for a, b in zip(path, path[1:]):
            seg = [
                (a[0] + (b[0] - a[0]) * t / 10, a[1] + (b[1] - a[1]) * t / 10, a[2] + (b[2] - a[2]) * t / 10)
                for t in range(11)
            ]
            if trajectory_vs_obstacles(seg, obstacles):
                ok = False
                break
        if ok:
            return {"ok": True, "message": f"via Z+{lift}", "waypoints": path}
    return {"ok": False, "message": "no via found", "waypoints": []}


def rrt_joint_space(
    start: List[float],
    goal: List[float],
    joint_min: Sequence[float],
    joint_max: Sequence[float],
    is_free,
    max_nodes: int = 400,
    step: float = 12.0,
    seed: int = 42,
) -> Optional[List[List[float]]]:
    """Простой RRT; is_free(q)->bool."""
    rng = random.Random(seed)
    tree = [(start[:], -1)]

    def dist(a, b):
        return math.sqrt(sum((a[i] - b[i]) ** 2 for i in range(6)))

    for _ in range(max_nodes):
        sample = goal if rng.random() < 0.2 else [
            joint_min[i] + rng.random() * (joint_max[i] - joint_min[i]) for i in range(6)
        ]
        nearest_i = min(range(len(tree)), key=lambda i: dist(tree[i][0], sample))
        frm = tree[nearest_i][0]
        length = dist(frm, sample) or 1e-9
        scale = min(1.0, step / length)
        nxt = [
            max(joint_min[i], min(joint_max[i], frm[i] + (sample[i] - frm[i]) * scale))
            for i in range(6)
        ]
        if not is_free(nxt):
            continue
        tree.append((nxt, nearest_i))
        if dist(nxt, goal) < step and is_free(goal):
            tree.append((goal[:], len(tree) - 1))
            path = []
            i = len(tree) - 1
            while i >= 0:
                path.append(tree[i][0])
                i = tree[i][1]
            path.reverse()
            return path
    if is_free(goal):
        return [start[:], goal[:]]
    return None
