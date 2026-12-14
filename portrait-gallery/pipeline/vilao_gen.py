#!/usr/bin/env python3
"""Generate 128x128 Master Designs using vilao.ai (reli/gpt-image-2)."""

from __future__ import annotations

import argparse
import base64
import concurrent.futures
import json
import subprocess
import tempfile
import urllib.request
from pathlib import Path

from build_prompt import build_master_prompt, build_repose_prompt
from catalog import DATA_DIR, ROOT, sync_all
from register import register_design

ENV_PATH = Path("/home/qninh/projects/openlet/.env")
DEFAULT_MODEL = "reli/gpt-image-2"


def load_env() -> tuple[str, str]:
    vals: dict[str, str] = {}
    for line in ENV_PATH.read_text(encoding="utf-8").splitlines():
        if "=" in line and not line.strip().startswith("#"):
            k, v = line.split("=", 1)
            vals[k.strip()] = v.strip().strip('"').strip("'")
    return vals["OPENAI_BASE_URL"].rstrip("/"), vals["OPENAI_API_KEY"]


def generate_one(
    group: str,
    npc_id: str,
    outfit: str = "default",
    force: bool = False,
    use_refs: bool = True,
    model_id: str = DEFAULT_MODEL,
    repose: bool = False,
) -> tuple[str, bool, str]:
    cfile = DATA_DIR / group / npc_id / "character.json"
    design_dst = DATA_DIR / group / npc_id / "designs" / f"{outfit}.png"
    if design_dst.is_file() and not force and not repose:
        return f"{group}/{npc_id}", True, "already exists (skipped)"

    d = json.loads(cfile.read_text(encoding="utf-8"))
    if repose:
        if not design_dst.is_file():
            return f"{group}/{npc_id}", False, f"cannot repose: {design_dst} does not exist"
        refs = [design_dst]
        prompt = build_repose_prompt(group, npc_id, outfit)
    else:
        all_refs = [ROOT / r for r in d["designSpec"].get("styleRefs", []) if (ROOT / r).is_file()]
        anchors_dir = DATA_DIR / "_style_refs" / "_anchors"
        anchor_adult = anchors_dir / "style_board_adult.png"
        anchor_elder = anchors_dir / "style_board_elder.png"
        if use_refs:
            refs = []
            if all_refs:
                own_ref = all_refs[0]
                if npc_id in ("evelyn", "marnie", "pam"):
                    oho_cand = DATA_DIR / "_style_refs" / "oho" / f"{npc_id}_tile0_128.png"
                    if oho_cand.is_file():
                        own_ref = oho_cand
                refs.append(own_ref)
            style_anchor = anchor_elder if d.get("age", "").lower() in {"elder", "teen", "child"} else anchor_adult
            if d["designSpec"].get("framing") and d.get("age") != "Adult":
                style_anchor = anchor_elder
            if refs and style_anchor.is_file() and style_anchor not in refs:
                refs.insert(0, style_anchor)
        else:
            refs = []
        prompt = build_master_prompt(group, npc_id, outfit, with_refs=bool(refs), with_style_ref=len(refs) > 1)
    base_url, api_key = load_env()

    if refs:
        cmd = [
            "curl", "-sS", "-X", "POST", f"{base_url}/images/edits",
            "-H", f"Authorization: Bearer {api_key}",
            "-F", f"model={model_id}",
            "-F", "size=1024x1024",
            "-F", "background=transparent",
            "-F", "output_format=png",
            "-F", f"prompt={prompt}",
        ]
        for r in refs:
            cmd.extend(["-F", f"image=@{r}"])
    else:
        payload = json.dumps({
            "model": model_id,
            "prompt": prompt,
            "size": "1024x1024",
            "background": "transparent",
            "output_format": "png",
            "n": 1,
        })
        cmd = [
            "curl", "-sS", "-X", "POST", f"{base_url}/images/generations",
            "-H", f"Authorization: Bearer {api_key}",
            "-H", "Content-Type: application/json",
            "-d", payload,
        ]

    import time

    item = None
    last_err = ""
    for attempt in range(1, 4):
        res = subprocess.run(cmd, capture_output=True, text=True, timeout=240)
        if res.returncode != 0:
            last_err = f"curl failed: {res.stderr[:200]}"
            time.sleep(6 * attempt)
            continue
        try:
            resp = json.loads(res.stdout)
            if "data" in resp and resp["data"]:
                item = resp["data"][0]
                break
            last_err = f"bad response: {res.stdout[:260]}"
            if "SERVICE_UNAVAILABLE" in res.stdout or "overloaded" in res.stdout.lower() or "rate" in res.stdout.lower():
                time.sleep(8 * attempt)
                continue
            break
        except Exception as exc:
            last_err = f"bad response: {res.stdout[:260]} ({exc})"
            time.sleep(6 * attempt)
    if item is None:
        return f"{group}/{npc_id}", False, last_err

    with tempfile.NamedTemporaryFile(suffix=".png", delete=False) as tf:
        tmp_path = Path(tf.name)
    try:
        if "b64_json" in item and item["b64_json"]:
            tmp_path.write_bytes(base64.b64decode(item["b64_json"]))
        elif "url" in item and item["url"]:
            urllib.request.urlretrieve(item["url"], tmp_path)
        else:
            return f"{group}/{npc_id}", False, f"no image payload in {str(item)[:200]}"

        register_design(
            group, npc_id, outfit, tmp_path,
            chroma="auto",
            sync=False,
        )
    finally:
        tmp_path.unlink(missing_ok=True)

    return f"{group}/{npc_id}", True, f"generated -> {design_dst}"


def main() -> None:
    p = argparse.ArgumentParser()
    p.add_argument("targets", nargs="*", help="group/npc_id or 'sve' or 'vanilla'")
    p.add_argument("--workers", type=int, default=4)
    p.add_argument("--force", action="store_true")
    p.add_argument("--repose", action="store_true", help="Edit existing designs/default.png in-place to update pose/bust only")
    p.add_argument("--no-refs", action="store_true")
    p.add_argument("--model", default=DEFAULT_MODEL)
    args = p.parse_args()

    queue: list[tuple[str, str]] = []
    for t in args.targets:
        if "/" in t:
            g, n = t.split("/", 1)
            queue.append((g, n))
        else:
            gdir = DATA_DIR / t
            for d in sorted(gdir.iterdir()):
                if d.is_dir() and (d / "character.json").is_file():
                    queue.append((t, d.name))

    mode = "REPOSE" if args.repose else "MASTER"
    print(f"Queue ({len(queue)} NPCs, mode={mode}, model={args.model}, workers={args.workers}): {[f'{g}/{n}' for g, n in queue]}")
    with concurrent.futures.ThreadPoolExecutor(max_workers=args.workers) as ex:
        futs = [ex.submit(generate_one, g, n, "default", args.force, not args.no_refs, args.model, args.repose) for g, n in queue]
        for fut in concurrent.futures.as_completed(futs):
            tag, ok, msg = fut.result()
            print(f"[{'OK' if ok else 'ERR'}] {tag}: {msg}")

    sync_all()
    print("Done batch & refreshed manifest.json")


if __name__ == "__main__":
    main()
