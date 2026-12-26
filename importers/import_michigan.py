"""Extract Michigan 2019 and 2022 plan markers from the published SAE PDF.

The plan is a drawing, with slalom spacing as a scale check. The red path
provides lap progress. Marker placement is independent of that path.
"""

import argparse
import csv
import hashlib
import json
import re
import subprocess
import tempfile
import xml.etree.ElementTree as et
from pathlib import Path

import numpy as np

# Document hashes select the drawing conventions and the two dimensioned
# slaloms. A different revision needs its own calibration.
PLANS = {
    2019: dict(
        sha="fdf5c568387931985d2eea16c65aa8f8c0839b4af9e6d0786ac1fbd76a3fb511",
        source="https://www.fsaeonline.com/cdsweb/gen/DownloadDocument.aspx?DocumentID=73d7e97f-b223-4a8e-af7d-b7143b5afec2",
        route=("rgb(100%, 16.470337%, 16.470337%)", "2.25"),
        stripe=("rgb(0%, 0%, 100%)", None),
        counts=(414, 113, 25),
        slaloms=((1490, 1620, 400, 430, 5), (720, 854, 446, 600, 7)),
    ),
    2022: dict(
        sha="903de24b8b13cb81472abc3985ac6eaeb45b6c5cdd44ebb432352bd27119927a",
        source="https://www.fsaeonline.com/CompResources/2022/1eed5fd6-ae07-4aac-a9e2-58358188140d/2022-Endurance-vPost.pdf",
        route=("rgb(90.979004%, 0%, 0%)", "4"),
        stripe=("rgb(0%, 39.99939%, 100%)", "0.8"),
        counts=(383, 58, 32),
        slaloms=((540, 630, 48, 57, 4), (1050, 1150, 127, 133, 4)),
    ),
}


def require(condition, reason):
    if not condition:
        raise ValueError("Unexpected plan geometry in pdftocairo output: " + reason)


def matrix(node):
    m = node.get("transform")
    if not m:
        return np.eye(3)
    require(m.startswith("matrix("), "transform")
    return np.vstack(
        [np.array(list(map(float, m[7:-1].split(",")))).reshape(3, 2).T, [0, 0, 1]]
    )


def points(path, mat):
    v = np.array(list(map(float, re.findall(r"-?[\d.]+", path.get("d"))))).reshape(
        -1, 2
    )
    return v @ mat[:2, :2].T + mat[:2, 2]


def extract(pdf, here, year):
    plan = PLANS[year]
    source = plan["source"]
    pdf_hash = hashlib.sha256(pdf.read_bytes()).hexdigest()
    if pdf_hash != plan["sha"]:
        raise ValueError(
            f"Expected the original {year} SAE Endurance plan from " + source
        )
    here.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory() as tmp:
        svg = Path(tmp) / "plan.svg"
        subprocess.run(["pdftocairo", "-svg", str(pdf.resolve()), str(svg)], check=True)
        tree = et.parse(svg)
    root = tree.getroot()
    # Poppler writes the colored polygons as reusable groups, applying
    # one local transform and a separate page translation for each use.
    groups = {
        g.get("id"): g for g in root.iter() if g.get("id", "").startswith("source-")
    }
    symbols = {}
    for u in root.iter():
        name = u.get("{http://www.w3.org/1999/xlink}href", "")[1:]
        if name not in groups:
            continue
        for path in groups[name].iter():
            if path.get("fill") == "rgb(100%, 39.99939%, 0%)":
                q = points(path, matrix(u) @ matrix(path))
                require(np.allclose(q[0], q[-1]), "marker polygon")
                symbols[name] = q[:-1]
    require(len(symbols) == sum(plan["counts"]), "marker count")

    def length(d):
        return np.linalg.norm(d, axis=-1)

    curve = None
    for p in root.iter():
        if (p.get("stroke"), p.get("stroke-width")) == plan["route"] and "Z" in p.get(
            "d", ""
        ):
            require(curve is None, "multiple guide curves")
            cmd = re.findall("[A-Z]", p.get("d"))
            nodes = points(p, matrix(p))
            require(cmd[0] == "M" and cmd[-2:] == ["Z", "M"], "guide commands")
            curve = [nodes[0]]
            j = 1
            for code in cmd[1:-2]:
                if code == "L":
                    curve.append(nodes[j])
                    j += 1
                else:
                    require(code == "C", "Bezier segment")
                    a = curve[-1]
                    b, c, d = nodes[j : j + 3]
                    j += 3
                    for t in np.linspace(0.0, 1.0, 101)[1:]:
                        curve.append(
                            a * (1 - t) ** 3
                            + 3 * b * t * (1 - t) ** 2
                            + 3 * c * t * t * (1 - t)
                            + d * t**3
                        )
            require(np.allclose(curve[0], curve[-1]), "guide closure")
            curve = np.array(curve)
            dist = np.r_[0, length(np.diff(curve, axis=0)).cumsum()]
    require(curve is not None, "missing closed guide")
    # Fit a single isotropic drawing scale to the two annotated slaloms.
    # Use geographic selections in PDF points, independent of object ordering.
    uprights = []
    pointers = []
    bars = []
    for name, q in symbols.items():
        if len(q) == 3:
            require(length(q[1] - q[2]) < min(length(q[1:] - q[0])), "pointer axis")
            pointers.append((name, q))
        elif max(length(np.roll(q, -1, axis=0) - q)) < 2:
            uprights.append((name, q))
        else:
            bars.append((name, q))
    if (len(uprights), len(pointers), len(bars)) != plan["counts"]:
        raise ValueError(
            "Unexpected symbol counts. Check pdftocairo output before using this asset."
        )
    U = np.array([q.mean(0) for _, q in uprights])

    def spacing(xmin, xmax, ymin, ymax, n):
        p = U[(U[:, 0] > xmin) & (U[:, 0] < xmax) & (U[:, 1] > ymin) & (U[:, 1] < ymax)]
        require(len(p) == n, "slalom spacing")
        return length(np.diff(p[np.argsort(p[:, 0])], axis=0))

    a, b = (spacing(*box) for box in plan["slaloms"])
    intervals = np.r_[a, b]
    target = 0.3048 * np.repeat([30, 35], [len(a), len(b)])
    scale = (target @ intervals) / (intervals @ intervals)
    print("scale", scale, "slalom spacing ft", np.round(intervals * scale / 0.3048, 3))
    color, width = plan["stripe"]
    [line] = [
        p
        for p in tree.iter()
        if p.get("stroke") == color
        and (width is None or p.get("stroke-width") == width)
    ]
    stripe = points(line, matrix(line))
    if year == 2022:
        stripe = stripe[::-1]

    def cross(a, b):
        return a[..., 0] * b[..., 1] - a[..., 1] * b[..., 0]

    v = np.diff(curve, axis=0)
    d = stripe[1] - stripe[0]
    off = stripe[0] - curve[:-1]
    with np.errstate(divide="ignore", invalid="ignore"):
        alpha = cross(off, d) / cross(v, d)
        beta = cross(off, v) / cross(v, d)
    [i] = np.flatnonzero((alpha >= 0) & (alpha <= 1) & (beta >= 0) & (beta <= 1))
    require(cross(v[i], d) > 0, "timing direction")
    origin = curve[i] + alpha[i] * v[i]
    s0 = dist[i] + alpha[i] * length(v[i])

    def world(q):
        return (q - origin) * [scale, -scale]

    def vec(p):
        return dict(x=round(p[0], 7), y=round(p[1], 7))

    def route(step):
        ss = (
            np.linspace(
                0, dist[-1], int(np.ceil(dist[-1] * scale / step)), endpoint=False
            )
            + s0
        ) % dist[-1]
        return world(np.column_stack([np.interp(ss, dist, axis) for axis in curve.T]))

    def shape(item):
        name, q = item
        pos = q.mean(axis=0)
        axis = q[0] - q[1:].mean(0) if len(q) == 3 else q[1] - q[0]
        return name, pos, axis * [1, -1] / length(axis)

    out = here / f"michigan-{year}-sae.json"
    obj = dict(
        schema="bobdil.markers.v1",
        name=f"Michigan {year} · SAE plan",
        environment="michigan",
        coordinate_system="bobsim_xy_metres",
        closed=True,
        source_path=source,
        source_sha256=pdf_hash,
        metersPerPoint=scale,
        guide=list(map(vec, route(0.8))),
        timing=list(map(vec, world(stripe))),
        markers=[],
    )
    with (here / "cones.csv").open("w", newline="") as f:
        w = csv.writer(f)
        w.writerow(
            [
                "symbol",
                "kind",
                "pdf_x_pt",
                "pdf_y_down_pt",
                "x_m",
                "y_m",
                "axis_x",
                "axis_y",
            ]
        )
        for kind, items in [("upright", uprights), ("pointer", pointers)]:
            for name, p, axis in map(shape, items):
                w.writerow([name, kind, *p, *world(p), *axis])
                obj["markers"].append(
                    dict(
                        position=vec(world(p)),
                        axis=vec(axis),
                        pointer=kind == "pointer",
                    )
                )
    with (here / "other-marks.csv").open("w", newline="") as f:
        w = csv.writer(f)
        w.writerow(
            ["symbol", "pdf_x_pt", "pdf_y_down_pt", "x_m", "y_m", "axis_x", "axis_y"]
        )
        for name, p, axis in map(shape, bars):
            w.writerow([name, *p, *world(p), *axis])
    out.write_text(json.dumps(obj, indent=1, allow_nan=False) + "\n")
    print(
        "start",
        origin,
        "timing",
        world(stripe),
        "length",
        dist[-1] * scale,
        "unity length",
        sum(length(np.diff(np.vstack([route(0.8), [0, 0]]), axis=0))),
    )
    print("min upright clearance start", min(length(world(U))))

    return obj


def main(default_year=None):
    parser = argparse.ArgumentParser(description=__doc__)
    if default_year is None:
        parser.add_argument("--year", type=int, choices=PLANS, required=True)
    parser.add_argument("pdf", type=Path)
    parser.add_argument(
        "--output",
        type=Path,
        required=True,
        help="Directory for JSON and coordinate tables",
    )
    args = parser.parse_args()
    extract(args.pdf, args.output, default_year or args.year)


if __name__ == "__main__":
    main()
