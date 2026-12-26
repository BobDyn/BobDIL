"""Export a verified local BobSim driver study as a BobDIL replay and offline telemetry viewer."""

import argparse
import hashlib
import json
from pathlib import Path
import struct
import xml.etree.ElementTree as ET
from zipfile import ZipFile

import numpy as np
from scipy.spatial.transform import Rotation

COURSE = (
    Path(__file__).resolve().parents[1]
    / "Assets/BobDIL/Config/Tracks/michigan-2019-sae.json"
)


COURSES = {2019: COURSE, 2022: COURSE.with_name("michigan-2022-sae.json")}


def course_year(result):
    for year, course in COURSES.items():
        if hashlib.sha256(course.read_bytes()).hexdigest() == result["course_sha256"]:
            return year
    raise ValueError("Wrong course for the recorded lap")


def dot(a, b):
    return (a * b).sum(-1)


def peaks(loads, archive):
    """Pure force peaks at the recorded normal loads using the FMU start parameters."""
    with ZipFile(archive) as f:
        root = ET.fromstring(f.read("modelDescription.xml"))
    fields = {
        v.get("name"): v[0].get("start")
        for v in root.findall("./ModelVariables/ScalarVariable")
        if len(v)
    }

    def axle(location, load, axis):
        def get(name):
            return float(
                fields["pVehicle.chassis." + location + "Axle.tire.force." + name]
            )

        def coef(s):
            return get("f" + axis.lower() + "Pure." + s)

        delta = (
            np.maximum(load, get("setup.FZMIN")) / (get("setup.FNOMIN") * coef("LFZO"))
            - 1
        )
        return np.where(
            load > 0.001,
            load
            * abs(
                coef("LMU" + axis)
                * (coef("PD" + axis + "1") + delta * coef("PD" + axis + "2"))
            ),
            0.0,
        )

    return [
        np.c_[axle("front", loads[:, :2], a), axle("rear", loads[:, 2:], a)]
        for a in "XY"
    ]


def packet(frames, start, duration, year=2019):
    """Little endian header followed by 44 floats per frame at 120 Hz."""
    if year not in COURSES:
        raise ValueError("Unknown recording course")
    if (
        frames.ndim != 2
        or frames.shape[1] != 44
        or not np.isfinite(frames).all()
        or np.any(abs(frames) > np.finfo(np.float32).max)
    ):
        raise ValueError("Expected 44 finite fields per frame")
    if not (
        2 <= len(frames) <= 120 * 600
        and 0 <= start < 1 / 120 + 1.0e-9
        and 0 < duration
        and len(frames) - 2 - 1.0e-6
        <= (duration + start) * 120
        <= len(frames) - 1 + 1.0e-6
    ):
        raise ValueError("Invalid timing bounds")
    return (
        struct.pack("<iidd", year * 1000 + 120, len(frames), start, duration)
        + frames.astype("<f4").tobytes()
    )


def validate(study, archive):
    result = json.loads((study / "timing.json").read_text())
    if result.get("clean") is not True:
        raise ValueError("Expected a clean timed lap")
    course_year(result)
    for field, path in [
        ("trace", study / "lap.npz"),
        ("fmu", archive),
        ("telemetry", study / "telemetry.csv"),
    ]:
        if hashlib.sha256(path.read_bytes()).hexdigest() != result[field + "_sha256"]:
            raise ValueError(f"Wrong {field} for the recorded lap")
    return result


def interval(times, result):
    """Locate the selected lap in the original continuous recording."""
    lap = result.get("lap", 1)
    if (
        times.ndim != 1
        or not np.isfinite(times).all()
        or np.any(np.diff(times) <= 0)
        or type(lap) is not int
        or not 1 <= lap < len(times)
    ):
        raise ValueError("Invalid lap selection or timing crossings")
    if "laps" in result or len(times) > 2:
        laps = result.get("laps", [])
        if len(laps) != len(times) - 1 or any(
            item.get("clean") is not True
            or not np.isclose(item["lap_s"], seconds, rtol=0, atol=1e-8)
            for item, seconds in zip(laps, np.diff(times))
        ):
            raise ValueError("Incomplete or unclean stint")
        if any(result.get(k) != v for k, v in laps[lap - 1].items()):
            raise ValueError("Selected lap does not match the telemetry summary")
    return times[lap - 1 : lap + 1]


def frames_for(z, archive, result):
    crosses = interval(z["cross"], result)
    i, j = int(np.floor(crosses[0] * 120)), int(np.ceil(crosses[1] * 120))
    start = crosses[0] - i / 120
    duration = float(np.diff(crosses)[0])
    clip = slice(i, j + 1)
    full = z["raw"]
    r = full[clip]
    u = z["commands"][i - 1 : j]
    if (
        i < 1
        or j >= len(full)
        or len(u) != len(r)
        or not np.isfinite(result["lap_s"])
        or len(r) != result["frames"]
        or abs(duration - result["lap_s"]) > 1.0e-8
        or not np.isfinite(r).all()
    ):
        raise ValueError("Invalid recorded lap frames")
    offset = np.array([-0.7747, 0, 0.3]) - r[0, 32:35]
    xy = (r[:, :2] + offset[0] * r[:, 3:5] + offset[2] * r[:, 6:8] - z["origin"]) @ z[
        "R"
    ].T + z["anchor"]

    def unity(q):
        plan = q[..., :2] @ z["R"].T
        return np.stack([-plan[..., 1], q[..., 2], plan[..., 0]], -1)

    f = unity(r[:, 3:6])
    up = unity(r[:, 6:9])
    right = np.cross(up, f)
    q = Rotation.from_matrix(np.stack([right, up, f], axis=2)).as_quat()
    pos = np.c_[
        -xy[:, 1], r[:, 2] + offset[0] * r[:, 5] + offset[2] * r[:, 8], xy[:, 0]
    ]
    w = full[:, 14:18]
    spin = np.cumsum(np.vstack([np.zeros(4), (w[1:] + w[:-1]) / 240]), 0)[clip]
    headings = unity(r[:, 18:30].reshape(-1, 4, 3))
    wheel = np.arctan2(dot(headings, right[:, None]), dot(headings, f[:, None]))
    w0 = unity(full[0, 18:30].reshape(4, 3))
    f0 = unity(full[0, 3:6])
    wheel -= np.arctan2(w0 @ np.cross(unity(full[0, 6:9]), f0), w0 @ f0)
    loads = r[:, 62:78:4]
    px, py = peaks(loads, archive)
    frames = np.c_[
        pos,
        q,
        r[:, 9],
        -r[:, 12],
        np.diff(full[i - 1 : j + 1, 9]) * 120,
        -r[:, 30],
        r[:, 13],
        abs(r[:, 31]),
        spin,
        wheel,
        r[:, 63:78:4],
        r[:, 64:78:4],
        loads,
        px,
        py,
        u[:, :2],
        -u[:, 2] / (np.pi / 2),
    ].astype("<f4")

    return packet(frames, start, duration, course_year(result))


def dashboard(study, s):
    year = course_year(s)
    course = json.loads(COURSES[year].read_text())
    cones = [[m["position"]["x"], m["position"]["y"]] for m in course["markers"]]
    timing = [[p["x"], p["y"]] for p in course["timing"]]
    a = np.loadtxt(study / "telemetry.csv", delimiter=",", skiprows=1)
    lap = s["lap_s"]
    time = np.minimum(np.arange(int(np.ceil(lap * 120)) + 1) / 120, lap)
    values = np.c_[
        a[:, 0:4],
        a[:, 1],
        a[:, 17] * 3.6,
        a[:, 4:6] * 100,
        np.degrees(a[:, 38]),
        a[:, 21],
        a[:, 59:61] / 9.80665,
        a[:, 70:86:4],
        a[:, 6],
        a[:, 7],
    ]
    rows = np.array([np.interp(time, a[:, 0], v) for v in values.T]).T
    html = Path(__file__).with_name("replay.html").read_text()
    for k, v in dict(
        COURSEYEAR=year,
        LAPNUMBER=s.get("lap", 1),
        LAPTIME=f"{int(lap // 60)}:{lap % 60:06.3f}",
        KILOMETRES=f"{s['path_m'] / 1000:.3f}",
        MAXSPEED=f"{s['max_kmh']:.1f}",
        LOCKDEG=f"{s['steering_max_deg']:.1f}",
        CLOSEST=time[rows[:, 17].argmin()],
        LOCKTIME=time[abs(rows[:, 8]).argmax()],
        FASTTIME=time[rows[:, 5].argmax()],
        ENDINDEX=len(time) - 1,
    ).items():
        html = html.replace(k, str(v))
    (study / "replay.html").write_text(
        html.replace(
            "DATAHERE",
            json.dumps(
                dict(
                    v=rows.round(4).tolist(), cones=cones, stripe=timing, incidents=[]
                ),
                allow_nan=False,
                separators=(",", ":"),
            ),
        )
    )


def export(study, archive):
    result = validate(study, archive)
    with np.load(study / "lap.npz") as z:
        blob = frames_for(z, archive, result)
    dashboard(study, result)
    (study / "lap.bin").write_bytes(blob)
    manifest = {
        "year": course_year(result),
        "lap": result.get("lap", 1),
        "lap_s": result["lap_s"],
        "recording_sha256": hashlib.sha256(blob).hexdigest(),
        "timing_sha256": hashlib.sha256(
            (study / "timing.json").read_bytes()
        ).hexdigest(),
    }
    (study / "replay.json").write_text(json.dumps(manifest, indent=2) + "\n")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("study", type=Path)
    parser.add_argument("archive", type=Path)
    args = parser.parse_args()
    export(args.study, args.archive)
