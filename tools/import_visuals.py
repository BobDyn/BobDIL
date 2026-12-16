#!/usr/bin/env python3
"""Compile BobSim vehicle YAML / BobDIL frame YAML into small Unity JSON assets.

Requires PyYAML only at import time. No Python or YAML library in the player.
"""
import argparse
import hashlib
import json
import math
import re
from pathlib import Path

import yaml

ROOT = Path(__file__).resolve().parents[1]
CONFIG = ROOT / "Assets/BobDIL/Config"


class UniqueLoader(yaml.SafeLoader):
    pass


def unique_mapping(loader, node, deep=False):
    result = {}
    for key_node, value_node in node.value:
        key = loader.construct_object(key_node, deep=deep)
        if key in result:
            raise ValueError(f"Duplicate YAML key: {key}")
        result[key] = loader.construct_object(value_node, deep=deep)
    return result


UniqueLoader.add_constructor(yaml.resolver.BaseResolver.DEFAULT_MAPPING_TAG, unique_mapping)


def known_keys(data, allowed, label):
    unknown = set(data) - set(allowed)
    if unknown:
        raise ValueError(f"{label}: unsupported fields {sorted(unknown)}")


def number(value, label, positive=False):
    if isinstance(value, bool) or not isinstance(value, (int, float)) or not math.isfinite(value):
        raise ValueError(f"{label}: expected a finite number")
    if positive and value <= 0:
        raise ValueError(f"{label}: must be positive")
    if abs(value) > 3.4e38:
        raise ValueError(f"{label}: exceeds Unity float range")
    return float(value)


def point(value, label):
    if not isinstance(value, list) or len(value) != 3:
        raise ValueError(f"{label}: expected [x, y, z] in metres")
    return [number(v, label) for v in value]


def read(path):
    raw = Path(path).read_bytes()
    data = yaml.load(raw, Loader=UniqueLoader)
    if not isinstance(data, dict):
        raise ValueError("Config must be a mapping")
    return data, hashlib.sha256(raw).hexdigest()


def vehicle(path):
    data, digest = read(path)
    if data.get("schema") != "boblib.vehicle.v1":
        raise ValueError("Expected schema boblib.vehicle.v1")
    result = dict(schema="bobdil.visuals.v1", source_path=Path(path).name,
                  source_sha256=digest, name=data["vehicle"]["name"], points=[], links=[], wheels=[])
    suspension = ["upper_fore_i_m", "upper_aft_i_m", "lower_fore_i_m", "lower_aft_i_m",
                  "upper_o_m", "lower_o_m", "tie_o_m", "wheel_center_m"]
    paths = ["suspension." + k for k in suspension] + [
        "steering.rack_pickup_m", "actuation.rod_mount_m", "actuation.shock.mount_m",
        "actuation.bellcrank.pivot_m", "actuation.bellcrank.pickups_m.rod",
        "actuation.bellcrank.pickups_m.shock", "actuation.bellcrank.pickups_m.stabar",
        "actuation.stabar.arm_end_m", "actuation.stabar.bar_end_m"]
    for axle in ("front", "rear"):
        if data["architecture"][axle] != "bellcrank_stabar":
            raise ValueError(f"{axle}: visual importer currently supports bellcrank_stabar only")
        wheel = data[axle]["wheel"]
        radius = number(wheel["radius_m"], "radius_m", True)
        rim = radius * number(wheel["rim_radius_ratio"], "rim_radius_ratio", True)
        width = rim * number(wheel["rim_width_ratio"], "rim_width_ratio", True)
        if rim >= radius:
            raise ValueError("Rim radius must be smaller than tire radius")
        section = number(wheel.get("section_width_m", width*1.19), "section_width_m", True)
        tread = number(wheel.get("tread_width_m", width*1.036), "tread_width_m", True)
        if tread > section or section < width:
            raise ValueError("Tire section width must contain the tread and rim width")
        for side, sign in (("left", 1), ("right", -1)):
            prefix = f"{axle}.{side}."
            for key in paths:
                value = data[axle]
                for part in key.split("."):
                    value = value[part]
                xyz = point(value, prefix + key)
                xyz[1] *= sign
                result["points"].append(dict(id=prefix + key, position_m=xyz))
            def link(a, b, style="arm"):
                result["links"].append(dict(a=prefix+a, b=prefix+b, style=style))
            for level in ("upper", "lower"):
                for mount in ("fore", "aft"):
                    link(f"suspension.{level}_{mount}_i_m", f"suspension.{level}_o_m")
            link("suspension.upper_o_m", "suspension.lower_o_m", "upright")
            link("steering.rack_pickup_m", "suspension.tie_o_m")
            link("actuation.rod_mount_m", "actuation.bellcrank.pickups_m.rod")
            for pickup in ("rod", "shock", "stabar"):
                link("actuation.bellcrank.pivot_m", "actuation.bellcrank.pickups_m." + pickup, "upright")
            link("actuation.shock.mount_m", "actuation.bellcrank.pickups_m.shock", "shock")
            link("actuation.bellcrank.pickups_m.stabar", "actuation.stabar.arm_end_m")
            link("actuation.stabar.arm_end_m", "actuation.stabar.bar_end_m")
            result["wheels"].append(dict(center=prefix+"suspension.wheel_center_m", radius_m=radius,
                rim_radius_m=rim, width_m=width, side=sign,
                section_width_m=section,
                tread_width_m=tread,
                toe_deg=number(wheel["toe_deg"], "toe_deg"),
                camber_deg=number(wheel["camber_deg"], "camber_deg")))
        result["links"].append(dict(a=f"{axle}.left.actuation.stabar.bar_end_m",
                                    b=f"{axle}.right.actuation.stabar.bar_end_m", style="arm"))
    centers = [p["position_m"] for p in result["points"] if p["id"].endswith("wheel_center_m")]
    result["preview_origin_m"] = [sum(p[0] for p in centers)/4, 0, 0.3]
    return result


def frame(path, visual):
    data, digest = read(path)
    known_keys(data, ("schema", "name", "kind", "finish", "powder_color", "nodes", "tubes", "panels"), "frame")
    if data.get("schema") != "bobdil.frame.v1":
        raise ValueError("Expected schema bobdil.frame.v1")
    if data.get("kind") not in ("spaceframe", "monocoque"):
        raise ValueError("Frame kind must be spaceframe or monocoque")
    result = dict(schema="bobdil.frame.v1", name=data.get("name", "Frame"), kind=data["kind"],
                  source_sha256=digest, nodes=[], tubes=[], panels=[])
    finish, color = data.get("finish", "steel"), data.get("powder_color", "#2675C9")
    if finish not in ("steel", "powder_coat"):
        raise ValueError("Frame finish must be steel or powder_coat")
    if not isinstance(color, str) or not re.fullmatch(r"#[0-9a-fA-F]{6}", color):
        raise ValueError("Powder coat color must be #RRGGBB")
    result.update(finish=finish, powder_color=color)
    hardpoints = {p["id"]: p["position_m"] for p in visual["points"]}
    positions = {}
    for node in data.get("nodes", []):
        known_keys(node, ("id", "hardpoint", "position_m"), "node")
        ident = node.get("id")
        if not isinstance(ident, str) or not ident.strip() or ident in positions:
            raise ValueError(f"Invalid or duplicate node id: {ident}")
        if ("hardpoint" in node) == ("position_m" in node):
            raise ValueError(f"{ident}: specify either hardpoint or position_m")
        if "hardpoint" in node:
            ref = node["hardpoint"]
            if ref not in hardpoints:
                raise ValueError(f"{ident}: unknown hardpoint {ref}")
            xyz = hardpoints[ref]
            result["nodes"].append(dict(id=ident, hardpoint=ref))
        else:
            xyz = point(node["position_m"], ident)
            result["nodes"].append(dict(id=ident, position_m=xyz))
        positions[ident] = xyz
    for collection, keys in (("tubes", ("a", "b")), ("panels", ("a", "b", "c"))):
        ids, edges = set(), set()
        for element in data.get(collection, []):
            known_keys(element, ("id", "a", "b", "diameter_m") if collection == "tubes" else ("id", "a", "b", "c"), collection)
            ident = element.get("id")
            if not isinstance(ident, str) or not ident.strip() or ident in ids:
                raise ValueError(f"Invalid or duplicate {collection} id: {ident}")
            ids.add(ident)
            refs = [element.get(k) for k in keys]
            if any(r not in positions for r in refs) or len(set(refs)) != len(refs):
                raise ValueError(f"{ident}: missing or repeated endpoint")
            edge = tuple(sorted(refs))
            if edge in edges:
                raise ValueError(f"{ident}: duplicate connection")
            edges.add(edge)
            a, b = (positions[r] for r in refs[:2])
            ab = [y-x for x, y in zip(a, b)]
            if sum(x*x for x in ab) < 1e-12:
                raise ValueError(f"{ident}: zero-length connection")
            record = dict(id=ident, **dict(zip(keys, refs)))
            if collection == "tubes":
                record["diameter_m"] = number(element["diameter_m"], ident+" diameter", True)
            else:
                ac = [y-x for x, y in zip(a, positions[refs[2]])]
                cross = [ab[1]*ac[2]-ab[2]*ac[1], ab[2]*ac[0]-ab[0]*ac[2], ab[0]*ac[1]-ab[1]*ac[0]]
                if sum(x*x for x in cross) < 1e-16:
                    raise ValueError(f"{ident}: degenerate panel")
            result[collection].append(record)
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--vehicle", type=Path)
    parser.add_argument("--frame", type=Path)
    parser.add_argument("--output", type=Path, default=CONFIG)
    args = parser.parse_args()
    if not args.vehicle and not args.frame:
        parser.error("Supply --vehicle and/or --frame")
    visual = vehicle(args.vehicle) if args.vehicle else json.loads((args.output / "vehicle.json").read_text())
    # Validate both before writing either output.
    chassis = frame(args.frame, visual) if args.frame else None
    if not args.frame and (args.output / "frame.yaml").exists():
        chassis = frame(args.output / "frame.yaml", visual)
    args.output.mkdir(parents=True, exist_ok=True)
    for name, content in (("vehicle", visual if args.vehicle else None), ("frame", chassis)):
        if content is not None:
            target = args.output / (name + ".json")
            temporary = target.with_suffix(".json.tmp")
            temporary.write_text(json.dumps(content, indent=2, allow_nan=False) + "\n")
            temporary.replace(target)
            print(f"Imported {target}")


if __name__ == "__main__":
    main()
