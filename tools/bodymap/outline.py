"""Generates the body outline of the pain map (src/Neapnote.Ui/Components/BodyMapGeometry.cs).

The outline is a smooth Catmull-Rom spline through anatomical key points of the left half of the image; the app
mirrors it for the right half. The arm follows its axis from the shoulder joint with the widths of deltoid,
biceps/triceps, elbow, forearm muscles and wrist; the hand (anatomical position, palm forward) is built from a
thumb and four fingers.

Usage (Python 3, standard library only):

    python3 tools/bodymap/outline.py

prints the rows of HalfOutline and the anatomical lines that depend on the arm axis, ready to paste into
BodyMapGeometry.cs. Change the key points here, never the generated numbers in the C# file. If the arm or the
wrist moves, check the arm zones, anchors and hit areas there too (the tests in BodyMapTests do).
"""
import math

# Arm axis: from the shoulder joint S, THETA outward from vertical. t runs down the axis, w is the half-width.
S = (75.0, 94.0)
THETA = math.radians(12)
DOWN = (-math.sin(THETA), math.cos(THETA))
LATERAL_DIR = (-math.cos(THETA), -math.sin(THETA))
MEDIAL_DIR = (-LATERAL_DIR[0], -LATERAL_DIR[1])

# Outer side of the arm from the deltoid down to the wrist: (t, half-width).
LATERAL = [(4, 9.0), (12, 9.5), (21, 9.1), (30, 8.4), (40, 8.8), (52, 8.4), (62, 7.4), (69, 6.9),
           (76, 7.7), (86, 8.0), (98, 7.1), (110, 5.7), (121, 4.8), (129, 4.7)]
# Inner side of the arm from the wrist up towards the armpit.
MEDIAL = [(129, 4.4), (121, 4.6), (110, 5.4), (96, 7.0), (84, 8.0), (76, 7.4), (70, 6.0), (63, 6.6),
          (52, 8.4), (40, 8.4), (30, 7.4), (22, 6.8)]
WRIST_T = 130

HEAD = [(120, 5), (111, 6.5), (104.5, 12), (101.5, 21), (101.5, 27), (99, 29), (98.6, 34), (100.6, 39),
        (102, 44.5), (105.5, 50), (109.5, 54), (111, 60), (110.4, 66), (107, 70.5)]
# Neck, trapezius and deltoid run into the arm as one curve, so the shoulder slopes softly.
SHOULDER = [(98, 74.2), (89.5, 77.6), (82, 81.4), (75.6, 85.6), (70.2, 90.4)]
# The armpit is a narrow V: the inner arm runs up into the chest wall and meets it at a point.
ARMPIT = (83.8, 112.6)
TORSO_AND_LEG = [(87.2, 119), (88.6, 131), (90, 145), (91.8, 158), (92.2, 170), (90.6, 182), (87.6, 194),
                 (84.6, 206), (83.6, 219), (84.2, 233), (85.8, 248), (88, 262), (90.6, 276), (92.2, 287),
                 (92.4, 296), (91.2, 306), (90.8, 314), (91.4, 325), (93, 337), (95.6, 351), (97, 361),
                 (97.6, 367), (96.8, 373)]
FOOT = [(96.8, 373), (93.6, 379), (89.8, 385), (88.2, 390), (89.4, 394.6), (93.5, 396.6), (100, 397.4),
        (106.5, 397.6), (110.6, 396.8), (112.6, 394), (112.4, 388), (111.6, 381), (111.4, 374)]
LEG_INNER = [(111.4, 374), (110.8, 366), (110.8, 356), (111.6, 342), (113.6, 324), (111.8, 306),
             (110.6, 297), (111.4, 287), (113.6, 270), (115.6, 250), (117.4, 232), (118.8, 221), (120, 214)]

# Hand in local coordinates: u down from the wrist, v towards the thumb (lateral).
THUMB = [(2.5, 5.6), (7, 8.4), (12, 10.6), (16.4, 11.8), (19.0, 11.2), (19.2, 9.6), (17.0, 8.4), (15.0, 7.9)]
PALM_OUTER = [(20, 8.1), (25.5, 7.7)]
# (lateral base, medial base, length, spread in degrees) from the index to the little finger.
FINGERS = [
    ((25.5, 7.7), (26.2, 3.9), 12.5, 4),
    ((26.2, 3.9), (26.5, 0.0), 14.0, 1),
    ((26.5, 0.0), (26.1, -3.8), 13.2, -2),
    ((26.1, -3.8), (24.8, -7.1), 10.5, -7),
]
PALM_INNER = [(17, -7.6), (8, -6.4), (1.0, -4.6)]


def arm(t, w, side):
    """A point t down the arm axis, w to the outer ('l') or inner ('m') side."""
    n = LATERAL_DIR if side == "l" else MEDIAL_DIR
    return (S[0] + t * DOWN[0] + w * n[0], S[1] + t * DOWN[1] + w * n[1])


def hand(u, v):
    t = WRIST_T + u
    return (S[0] + t * DOWN[0] + v * LATERAL_DIR[0], S[1] + t * DOWN[1] + v * LATERAL_DIR[1])


def finger(base_l, base_m, length, spread):
    """One finger from its lateral to its medial base: straight sides and a round tip."""
    (ul, vl), (um, vm) = base_l, base_m
    a = math.radians(spread)
    du, dv = math.cos(a), math.sin(a)
    pu, pv = -dv, du
    cu, cv = (ul + um) / 2, (vl + vm) / 2
    r = ((ul - um) ** 2 + (vl - vm) ** 2) ** 0.5 / 2 * 0.94
    tip = (cu + du * (length - r), cv + dv * (length - r))
    points = [(ul + du * length * 0.45, vl + dv * length * 0.45 - 0.05)]
    for angle in (0, 45, 90, 135, 180):
        t = math.radians(angle)
        points.append((tip[0] + du * r * math.sin(t) + pu * r * math.cos(t),
                       tip[1] + dv * r * math.sin(t) + pv * r * math.cos(t)))
    points.append((um + du * length * 0.45, vm + dv * length * 0.45 + 0.05))
    return points


def hand_points():
    points = THUMB + PALM_OUTER
    for base_l, base_m, length, spread in FINGERS:
        points += finger(base_l, base_m, length, spread) + [base_m]
    points += PALM_INNER
    return [hand(u, v) for u, v in points]


def catmull_rom(points):
    """Cubic segments (control 1, control 2, end) through the points; the chain starts at points[0]."""
    segments = []
    for i in range(len(points) - 1):
        p0 = points[max(i - 1, 0)]
        p1, p2 = points[i], points[i + 1]
        p3 = points[min(i + 2, len(points) - 1)]
        c1 = (p1[0] + (p2[0] - p0[0]) / 6, p1[1] + (p2[1] - p0[1]) / 6)
        c2 = (p2[0] - (p3[0] - p1[0]) / 6, p2[1] - (p3[1] - p1[1]) / 6)
        segments.append((c1, c2, p2))
    return segments


def chains():
    """The chains of the outline with their labels. Each chain is smooth; corners sit between chains."""
    return [
        ("head, neck, trapezius and deltoid as one curve; outer side of the arm",
         HEAD + SHOULDER + [arm(t, w, "l") for t, w in LATERAL]),
        ("hand: thumb, four fingers, palm (anatomical position)",
         [arm(129, 4.7, "l")] + hand_points() + [arm(129, 4.4, "m")]),
        ("inner side of the arm up to the armpit, which ends in a point",
         [arm(t, w, "m") for t, w in MEDIAL] + [ARMPIT]),
        ("flank, waist, hip and outer side of the leg", [ARMPIT] + TORSO_AND_LEG),
        ("foot", FOOT),
        ("inner side of the leg up to the crotch", LEG_INNER),
    ]


def number(v):
    return f"{round(v, 1):g}"


def point(p):
    return f"{number(p[0])} {number(p[1])}"


def main():
    print("// HalfOutline")
    for label, points in chains():
        print(f"        // {label}")
        for c1, c2, end in catmull_rom(points):
            print(f"        (new({number(c1[0])}, {number(c1[1])}), new({number(c2[0])}, {number(c2[1])}), "
                  f"new({number(end[0])}, {number(end[1])})),")
    print()
    print("// Anatomical lines along the arm")
    print(f"elbow crease: M{point(arm(67.5, 1.0, 'm'))}Q{point(arm(68.8, 3.6, 'm'))} {point(arm(71.5, 5.0, 'm'))}")
    print(f"wrist crease: M{point(arm(129.5, 4.4, 'l'))}Q{point(arm(131.2, 0, 'l'))} {point(arm(129.5, 4.1, 'm'))}")
    print(f"olecranon:    M{point(arm(69, 3.2, 'l'))}Q{point(arm(72.5, 0, 'l'))} {point(arm(69, 3.2, 'm'))}")


if __name__ == "__main__":
    main()
