"""Smooth 1D profiles built from control polygons."""
import numpy as np


def bspline(ctrl, samples=4000):
    """Clamped uniform cubic B-spline. Fair (C2) and never overshoots its control polygon."""
    points = np.asarray(ctrl, dtype=float)
    count, degree = len(points), 3
    if count <= degree:
        raise ValueError("a profile needs at least 4 control points")
    knots = np.concatenate([np.zeros(degree), np.linspace(0, 1, count - degree + 1), np.ones(degree)])
    t = np.linspace(0, 1, samples)
    basis = np.zeros((samples, len(knots) - 1))
    for i in range(len(knots) - 1):
        basis[:, i] = (t >= knots[i]) & (t < knots[i + 1])
    basis[-1, :] = 0
    basis[-1, count - 1] = 1
    for d in range(1, degree + 1):
        nxt = np.zeros((samples, len(knots) - 1 - d))
        for i in range(len(knots) - 1 - d):
            left = knots[i + d] - knots[i]
            right = knots[i + d + 1] - knots[i + 1]
            if left > 0:
                nxt[:, i] += (t - knots[i]) / left * basis[:, i]
            if right > 0:
                nxt[:, i] += (knots[i + d + 1] - t) / right * basis[:, i + 1]
        basis = nxt
    return basis[:, :count] @ points


class Profile:
    """value(position), where control points are [position, value] with increasing position."""

    def __init__(self, ctrl):
        positions = [c[0] for c in ctrl]
        if any(b <= a for a, b in zip(positions, positions[1:])):
            raise ValueError("profile positions must increase")
        curve = bspline(ctrl)
        self.pos, self.val = curve[:, 0], curve[:, 1]

    def __call__(self, x):
        return float(np.interp(x, self.pos, self.val))


def smoothstep(t):
    t = min(max(t, 0.0), 1.0)
    return t * t * (3 - 2 * t)


def smooth_max(a, b, k):
    h = min(max(0.5 + 0.5 * (a - b) / k, 0.0), 1.0)
    return b + (a - b) * h + k * h * (1 - h)
