# /// script
# dependencies = ["z3-solver>=4.12"]
# ///
"""Run with uv run Tools/verify_fabric.py. Exact arithmetic except the named binary32 witness."""

from z3 import (And, Float32, FPVal, If, Implies, Ints, Not, Q, Reals, RNE, Solver,
                ToInt, fpToFP, fpToReal, sat, unsat)


def prove(name, assumptions, claim):
    solver = Solver()
    solver.set(timeout=10000)
    solver.add(assumptions)
    if solver.check() != sat:
        raise RuntimeError(f"{name}: could not establish satisfiable assumptions")
    solver.add(Not(claim))
    result = solver.check()
    if result != unsat:
        raise RuntimeError(f"{name}: {solver.model() if result == sat else solver.reason_unknown()}")
    print("PROVED", name)


def contact():
    # Orthonormal frame of a nondegenerate face, relative to the padded rest point.
    h, lateral, returning = Reals("height lateral returning")
    slope, cap = Q(8, 100), Q(2, 1000)
    target = If(slope * lateral < cap, slope * lateral, cap)

    def project(y):
        early = And(y >= 0, y * y >= slope * slope * lateral * lateral)
        return If(early, y, If(y < target, target, y))

    y = project(h)
    prove("contact: fast path, minimum correction, idempotence", lateral >= 0,
          And(y == If(h >= target, h, target), y >= 0, project(y) == y))
    prove("settling preserves the outward half-space",
          And(lateral >= 0, returning >= 0, returning <= 1), y * returning >= 0)

    # Counterexample: at a crease y=|x| the averaged normal points up. Even
    # after projection the cloth can be below the adjacent face at x=10 mm.
    prove("crease witness: local clearance does not imply mesh clearance",
          And(h == 0, lateral == Q(1, 100)), y + Q(48, 100000) < lateral)

    hand, delta, limit = Reals("hand delta limit")
    tension = If(hand < delta, hand, delta) / limit
    prove("rupture requires both hand travel and relative stretch",
          And(hand >= 0, delta >= 0, limit > 0),
          (tension >= 1) == And(hand >= limit, delta >= limit))

    a, b, c, wa, wb, wc = Reals("a b c wa wb wc")
    prove("radial half-plane culling excludes only back-facing samples",
          And(a <= 0, b <= 0, c <= 0, wa >= 0, wb >= 0, wc >= 0, wa + wb + wc == 1),
          wa * a + wb * b + wc * c <= 0)

    t, ax = Reals("t axisX")
    thigh = (57 - 23 * t) / 1000
    calf = (33 - 15 * t + 48 * t * (1 - t)) / 1000
    prove("capsules fit the expanded segment bounds", And(t >= 0, t <= 1),
          And(thigh > 0, thigh <= Q(58, 1000), calf > 0, calf <= Q(58, 1000)))
    # Squared length of the cross product with the chosen coordinate axis.
    ay, az = Reals("axisY axisZ")
    prove("centreline correction has a nonzero perpendicular",
          ax * ax + ay * ay + az * az == 1,
          If(ax * ax < Q(16, 25), ay * ay + az * az, ax * ax + az * az) >= Q(9, 25))


def schedule():
    # C# % truncates toward zero. The binary32 quotient is between 5 and 6;
    # Z3's fpRem instead rounds to the nearest integer, so use the exact residual.
    f = Float32()
    step = FPVal(1, f) / FPVal(120, f)
    frame = FPVal("0.05", f)
    residual = fpToReal(frame) - 5 * fpToReal(step)
    clock = step * 3 + fpToFP(RNE(), residual, f)
    guards = []
    for _ in range(4):
        guards.append(clock >= step)
        clock -= step
    prove("old binary32 schedule: 50 ms produces four held steps", True,
          And(frame >= step * 4, residual >= 0, residual < fpToReal(step), *guards, clock < step))

    fraction, dt = Reals("fraction dt")
    due = fraction + dt * 120
    steps = ToInt(due)
    for budget in (3, 6):
        count = If(steps < budget, steps, budget)
        prove(f"schedule: at most {budget} steps and no integer backlog",
              And(fraction >= 0, fraction < 1, dt >= 0, dt <= Q(1, 20)),
              And(count >= 0, count <= budget, due - steps >= 0, due - steps < 1,
                  Implies(count > 0, (due - steps + count - 1) / 120 <= dt)))


def folds():
    # Distances from baseY in units of MaterialFoldWidth. k = drop / width.
    x, z, k, root = Reals("x z k root")
    m = x + k * x * x
    inside = And(k > 0, x >= 0, x <= 1)
    prove("lowered hem: strictly ordered with matching endpoints",
          And(inside, x < z, z <= 1), And(m < z + k * z * z, m >= 0, z + k * z * z <= 1 + k))
    prove("lowered hem: rationalized quadratic inverse",
          And(inside, root >= 0, root * root == 1 + 4 * k * m), x * (1 + root) == 2 * m)
    span, width = Reals("span width")
    prove("raised hem: affine inverse", And(span > 0, width > 0, x >= 0, x <= span),
          ((width * x / span) * span / width) == x)


def topology():
    n, row, col = Ints("divisions row col")
    # Twice each index to avoid division in the triangular prefix sum.
    a = row * (2 * n + 3 - row) + 2 * col
    c = a + 2 * (n + 1 - row)
    size = (n + 1) * (n + 2)
    prove("subdivision: all corners within the tile",
          And(n >= 1, row >= 0, col >= 0, row + col < n),
          And(a >= 0, a + 2 < c, c < size, Implies(row + col + 1 < n, c + 2 < size)))
    # A triangle binned from its expanded y interval cannot be missed by
    # StockingGrid.Nearby for any eligible grab, even below y=0.
    lo, hi, y, radius = Reals("lo hi y radius")
    reach = Q(119, 1000)

    def band(height):
        return ToInt(height / Q(12, 100))

    prove("height bands cover the grab radius",
          And(lo <= hi, radius >= 0, radius <= reach, y >= lo - radius, y <= hi + radius),
          And(band(lo - reach) <= band(y), band(y) <= band(hi + reach)))
    # CopyUndoRegion splits each row into [x,1024) and [0,wrapped).
    start, width, i, j = Ints("start width i j")
    first = If(width < 1024 - start, width, 1024 - start)
    wrapped = width - first

    def column(offset):
        return If(offset < first, start + offset, offset - first)

    prove("undo: exactly one copy for every wrapped column",
          And(start >= 0, start < 1024, width > 0, width <= 1024, i >= 0, i < width),
          And(wrapped >= 0, wrapped <= start, column(i) == (start + i) % 1024,
              Implies(And(j > i, j < width), column(i) != column(j))))


if __name__ == "__main__":
    contact()
    schedule()
    folds()
    topology()
