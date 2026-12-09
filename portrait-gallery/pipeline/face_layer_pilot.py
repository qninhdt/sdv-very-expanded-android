#!/usr/bin/env python3
"""Pilot v2: Refined Modular Face-Layer Extraction, Clean-Plate, Cross-Outfit Transfer & Pixel-Locked 128x128 Compositing."""

from __future__ import annotations

from pathlib import Path
import cv2
import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage

PILOT = Path("portrait-gallery/qa/layer3_pilot")
GEN_2X2 = Path("/home/qninh/.gemini/antigravity-cli/brain/ecacdb5e-05d6-467e-b634-530ac11c9a5e/gen_haley_head_2x2_1796797361850.jpg")
HEAD_X0, HEAD_Y0 = 40, 10


def segment_face_precise(img_rgba: np.ndarray) -> dict:
    """Precise face-interior, hair-bangs foreground, old-features, and Clean-Plate on 128x128 Oho Davi portrait."""
    h, w, _ = img_rgba.shape
    rgb = img_rgba[..., :3]
    alpha = img_rgba[..., 3] > 128
    lab = cv2.cvtColor(rgb, cv2.COLOR_RGB2LAB).astype(np.float32)
    L, A, B = lab[..., 0], lab[..., 1], lab[..., 2]
    r, g, b = rgb[..., 0].astype(np.float32), rgb[..., 1].astype(np.float32), rgb[..., 2].astype(np.float32)

    # 1. Core face skin seed strictly in upper head zone (y=16..66 so neck/chest never gets picked!)
    head_roi = np.zeros((h, w), dtype=bool)
    head_roi[16:67, 34:98] = True

    skin_seed = (
        alpha & head_roi
        & (L >= 165) & (L <= 253)
        & (A >= 131) & (A <= 155)
        & (B >= 127) & (B <= 150)
        & ((r - b) >= 10) & ((r - b) <= 78)
        & ((g - b) <= 38)
    )
    labeled, n_cc = ndimage.label(skin_seed)
    sizes = ndimage.sum(skin_seed, labeled, range(1, n_cc + 1))
    main_cc = labeled == (int(np.argmax(sizes)) + 1)

    # Refine skin using Lab distance from median of main_cc (strict against lips & blonde hair)
    med_lab = np.median(lab[main_cc], axis=0)
    d_lab = np.sqrt(
        (L - med_lab[0]) ** 2 * 0.55
        + (A - med_lab[1]) ** 2 * 1.9
        + (B - med_lab[2]) ** 2 * 1.9
    )
    # Exclude coral/rose lips and dark eye/mouth cavities
    is_lip_like = (A > med_lab[1] + 7.5) & (L < med_lab[0] - 10.0)
    is_dark = L < (med_lab[0] - 28.0)
    skin_refined = alpha & head_roi & (d_lab <= 17.5) & (B <= 150) & (~is_lip_like) & (~is_dark)
    lab2, _ = ndimage.label(skin_refined | main_cc)
    seed_lbl = int(np.bincount(lab2[main_cc])[1:].argmax()) + 1
    face_skin = lab2 == seed_lbl

    # 2. Convex hull of face_skin spans forehead, brows, eyes, nose, cheeks, mouth
    ys, xs = np.where(face_skin)
    pts = np.stack([xs, ys], axis=1).astype(np.int32)
    hull = cv2.convexHull(pts)
    hull_mask = np.zeros((h, w), dtype=np.uint8)
    cv2.fillConvexPoly(hull_mask, hull, 1)
    hull_bool = (hull_mask > 0) & alpha

    # 3. Expand slightly around eye band to capture outer plum eyelash tips (NOT blonde hair!)
    y_min, y_max = int(ys.min()), int(ys.max())
    eye_band = np.zeros((h, w), dtype=bool)
    eye_band[max(0, y_min + 5) : min(h, y_min + 26), :] = True
    is_plum_lash = alpha & eye_band & (L < 145) & (B < 135) & (r < 185)
    hull_exp = ndimage.binary_dilation(hull_bool, structure=np.ones((3, 7), dtype=bool))
    lash_wings = hull_exp & is_plum_lash
    lab_lw, _ = ndimage.label(hull_bool | lash_wings)
    core_lbl = int(np.bincount(lab_lw[face_skin])[1:].argmax()) + 1
    face_region_raw = lab_lw == core_lbl

    # 4. Separate golden/blonde hair bangs intruding into face_region_raw so hair stays ON TOP!
    bright_hair = alpha & (~face_skin) & (B >= 147)
    hair_grow = ndimage.binary_dilation(bright_hair, iterations=1) & (~face_skin) & (B >= 136) & (L >= 115)
    hair_bangs = (bright_hair | hair_grow) & face_region_raw
    is_blue_iris = (b > r + 15) & (b > 110)
    hair_bangs = hair_bangs & (~is_blue_iris)

    face_interior = face_region_raw & (~hair_bangs)
    # Protect ONLY actual dark jawline outline pixels at the bottom boundary (don't erode light skin/mouth!)
    bottom_border = face_interior & (~ndimage.binary_erosion(face_interior, structure=np.array([[0,1,0],[0,1,0],[0,1,0]], dtype=bool)))
    dark_jaw = bottom_border & (L < med_lab[0] - 35.0)
    face_interior = (face_interior & (~dark_jaw)) | lash_wings

    # Old features = everything inside face_interior that isn't clean skin
    old_features = face_interior & (~face_skin)
    old_feat_dil = ndimage.binary_dilation(old_features, iterations=1) & face_interior

    # Build Clean-Plate via OpenCV Telea inpaint strictly using face_skin pixels!
    med_rgb = np.median(rgb[face_skin], axis=0).astype(np.uint8)
    tmp_rgb = rgb.copy()
    tmp_rgb[~face_skin] = med_rgb
    inpaint_mask = ((~face_skin) & face_interior) | old_feat_dil
    clean_rgb = cv2.inpaint(tmp_rgb, inpaint_mask.astype(np.uint8) * 255, inpaintRadius=5, flags=cv2.INPAINT_TELEA)
    clean_plate = img_rgba.copy()
    clean_plate[face_interior, :3] = clean_rgb[face_interior]

    fy, fx = np.where(face_interior)
    return {
        "face_skin": face_skin,
        "face_interior": face_interior,
        "hair_bangs": hair_bangs,
        "old_features": old_features,
        "clean_plate": clean_plate,
        "med_rgb": med_rgb,
        "med_lab": med_lab,
        "centroid": (float(fx.mean()), float(fy.mean())),
        "bbox": (int(fx.min()), int(fy.min()), int(fx.max()), int(fy.max())),
    }


def ecc_align_512(ref_rgb: np.ndarray, mov_rgb: np.ndarray, mask_u8: np.ndarray | None = None) -> tuple[np.ndarray, tuple[float, float]]:
    g_ref = cv2.cvtColor(ref_rgb, cv2.COLOR_RGB2GRAY).astype(np.float32) / 255.0
    g_mov = cv2.cvtColor(mov_rgb, cv2.COLOR_RGB2GRAY).astype(np.float32) / 255.0
    warp = np.eye(2, 3, dtype=np.float32)
    crit = (cv2.TERM_CRITERIA_EPS | cv2.TERM_CRITERIA_COUNT, 80, 1e-5)
    try:
        _, warp = cv2.findTransformECC(g_ref, g_mov, warp, cv2.MOTION_TRANSLATION, crit, inputMask=mask_u8, gaussFiltSize=3)
    except cv2.error:
        pass
    aligned = cv2.warpAffine(mov_rgb, warp, (ref_rgb.shape[1], ref_rgb.shape[0]), flags=cv2.INTER_LINEAR + cv2.WARP_INVERSE_MAP, borderMode=cv2.BORDER_REPLICATE)
    return aligned, (float(warp[0, 2]), float(warp[1, 2]))


def estimate_cross_outfit_transform(src_128: np.ndarray, src_seg: dict, dst_128: np.ndarray, dst_seg: dict) -> tuple[np.ndarray, bool, dict]:
    """Robustly align src face -> dst face using eye-band template matching + Euclidean ECC + 3D yaw safety gate."""
    # Build grayscale upper-face + contour map (ignoring mouth so beach open-mouth never biases alignment!)
    def upper_face_gray(img: np.ndarray, seg: dict) -> np.ndarray:
        g = cv2.cvtColor(img[..., :3], cv2.COLOR_RGB2GRAY).astype(np.float32) / 255.0
        # Zero out background; emphasize face_interior + upper eyes
        bx0, by0, bx1, by1 = seg["bbox"]
        mouth_y0 = by0 + int((by1 - by0) * 0.64)
        # Replace mouth region with median skin gray so open/closed mouth looks identical
        med_g = float(np.median(g[seg["face_skin"]]))
        out = np.full_like(g, med_g)
        # Keep face silhouette & eyes/brows/nose
        keep = ndimage.binary_dilation(seg["face_interior"], iterations=2)
        out[keep] = g[keep]
        mouth_zone = seg["face_interior"].copy()
        mouth_zone[:mouth_y0, :] = False
        out[mouth_zone] = med_g
        return out

    u_src = upper_face_gray(src_128, src_seg)
    u_dst = upper_face_gray(dst_128, dst_seg)

    # 1. Coarse translation via matchTemplate on src face bbox (always succeeds, zero local minima!)
    sx0, sy0, sx1, sy1 = src_seg["bbox"]
    pad = 4
    tx0, ty0 = max(0, sx0 - pad), max(0, sy0 - pad)
    tx1, ty1 = min(128, sx1 + pad), min(128, sy1 + pad)
    tpl = u_src[ty0:ty1, tx0:tx1]
    res = cv2.matchTemplate(u_dst, tpl, cv2.TM_CCOEFF_NORMED)
    _, tm_val, _, max_loc = cv2.minMaxLoc(res)
    # Shift mapping src -> dst: dst_x = src_x + (max_loc[0] - tx0)
    dx_init = float(tx0 - max_loc[0])  # OpenCV WARP_INVERSE_MAP expects src_x = dst_x + warp[0,2]
    dy_init = float(ty0 - max_loc[1])

    # 2. Refine with Euclidean ECC (allows tiny head tilt rotation +/- 10 deg!)
    warp = np.array([[1.0, 0.0, dx_init], [0.0, 1.0, dy_init]], dtype=np.float32)
    crit = (cv2.TERM_CRITERIA_EPS | cv2.TERM_CRITERIA_COUNT, 100, 1e-4)
    # Mask ECC to dst face neighborhood
    ecc_mask = ndimage.binary_dilation(dst_seg["face_interior"], iterations=4).astype(np.uint8) * 255
    ecc_cc = float(tm_val)
    try:
        ecc_cc, warp = cv2.findTransformECC(u_dst, u_src, warp, cv2.MOTION_EUCLIDEAN, crit, inputMask=ecc_mask, gaussFiltSize=3)
    except cv2.error:
        pass

    # 3. Compute exact face_interior IoU + eye-pair horizontal/vertical alignment check
    warped_fi = cv2.warpAffine(
        src_seg["face_interior"].astype(np.float32),
        warp,
        (128, 128),
        flags=cv2.INTER_LINEAR + cv2.WARP_INVERSE_MAP,
    ) > 0.5
    iou = float((warped_fi & dst_seg["face_interior"]).sum() / max(1, (warped_fi | dst_seg["face_interior"]).sum()))
    angle_deg = float(np.degrees(np.arctan2(warp[1, 0], warp[0, 0])))

    # 4. Also check RGB correlation strictly on the EYE BAND after warp!
    # On 3/4 right vs front-facing (winter_icef), eye-band correlation drops sharply AND face_iou drops!
    sb = src_seg["bbox"]
    db = dst_seg["bbox"]
    w_src_u = cv2.warpAffine(u_src, warp, (128, 128), flags=cv2.INTER_LINEAR + cv2.WARP_INVERSE_MAP)
    eye_m = dst_seg["face_interior"].copy()
    eye_m[db[1] + int((db[3] - db[1]) * 0.62) :, :] = False
    v1 = w_src_u[eye_m]
    v2 = u_dst[eye_m]
    eye_corr = float(np.corrcoef(v1, v2)[0, 1]) if len(v1) > 20 else 0.0

    # Check if dst head is noticeably smaller/larger (scale ratio)
    src_h = sb[3] - sb[1] + 1
    dst_h = db[3] - db[1] + 1
    scale_ratio = dst_h / max(1.0, src_h)
    # If scale differs by 4..18% (e.g. spiritseve head is ~10% smaller!), incorporate uniform scale around dst face center!
    if 0.84 <= scale_ratio <= 1.18 and abs(scale_ratio - 1.0) >= 0.05:
        scx, scy = src_seg["centroid"]
        dcx, dcy = dst_seg["centroid"]
        inv_s = 1.0 / scale_ratio
        rad = np.radians(angle_deg)
        c, s = np.cos(rad) * inv_s, np.sin(rad) * inv_s
        warp_s = np.array([
            [c, -s, scx - (c * dcx - s * dcy)],
            [s,  c, scy - (s * dcx + c * dcy)],
        ], dtype=np.float32)
        wfi_s = cv2.warpAffine(src_seg["face_interior"].astype(np.float32), warp_s, (128, 128), flags=cv2.INTER_LINEAR + cv2.WARP_INVERSE_MAP) > 0.5
        iou_s = float((wfi_s & dst_seg["face_interior"]).sum() / max(1, (wfi_s | dst_seg["face_interior"]).sum()))
        if iou_s > iou + 0.03:
            warp = warp_s
            iou = iou_s
            w_src_u = cv2.warpAffine(u_src, warp, (128, 128), flags=cv2.INTER_LINEAR + cv2.WARP_INVERSE_MAP)
            eye_corr = float(np.corrcoef(w_src_u[eye_m], u_dst[eye_m])[0, 1])

    # Safety Gate: accept transfer ONLY when both face polygon IoU and upper-face/eye structure correlation are high!
    pose_ok = (iou >= 0.72) and (eye_corr >= 0.62) and (abs(angle_deg) <= 12.0)

    warp_1024 = warp.copy()
    warp_1024[0, 2] *= 8.0
    warp_1024[1, 2] *= 8.0

    info = {
        "tm": round(float(tm_val), 3),
        "ecc": round(float(ecc_cc), 3),
        "eye_corr": round(eye_corr, 3),
        "face_iou": round(iou, 3),
        "angle": round(angle_deg, 1),
        "scale": round(scale_ratio, 2),
    }
    return warp_1024, pose_ok, info


def downsample_block_128(img_1024: np.ndarray, mask_128: np.ndarray) -> np.ndarray:
    out = np.zeros((128, 128, 3), dtype=np.uint8)
    ys, xs = np.where(mask_128)
    for ty, tx in zip(ys, xs):
        blk = img_1024[ty * 8 : (ty + 1) * 8, tx * 8 : (tx + 1) * 8].reshape(-1, 3)
        luma = 0.299 * blk[:, 0] + 0.587 * blk[:, 1] + 0.114 * blk[:, 2]
        bright = luma >= 238
        if 0.20 <= bright.mean() <= 0.65 and (luma.max() - luma.min()) > 45:
            chosen = np.median(blk[bright], axis=0)
        else:
            p80 = float(np.percentile(luma, 80))
            p15 = float(np.percentile(luma, 15))
            stroke = luma < (p80 - 34.0)
            if 0.18 <= stroke.mean() <= 0.45 and (p80 - p15) > 38.0:
                chosen = np.median(blk[stroke], axis=0)
            else:
                chosen = np.median(blk, axis=0)
        out[ty, tx] = np.clip(np.round(chosen), 0, 255).astype(np.uint8)
    return out


def palette_lock_face(base_128: np.ndarray, face_rgb_128: np.ndarray, face_mask_128: np.ndarray) -> np.ndarray:
    out = base_128.copy()
    fg = base_128[..., 3] == 255
    master_colors = np.unique(base_128[fg, :3].reshape(-1, 3), axis=0).astype(np.float32)

    face_pts = face_rgb_128[face_mask_128].astype(np.float32)
    dists = np.sqrt(((face_pts[:, None, :] - master_colors[None, :, :]) ** 2).sum(axis=-1))
    min_d = dists.min(axis=1)

    far_mask = min_d > 20.0
    if far_mask.sum() >= 3:
        far_px = face_pts[far_mask].astype(np.uint8)
        k = min(8, len(np.unique(far_px, axis=0)))
        strip = Image.fromarray(far_px.reshape(1, -1, 3), "RGB")
        pal = strip.quantize(colors=k, method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE)
        q_far = np.array(strip.quantize(palette=pal, dither=Image.Dither.NONE).convert("RGB"))
        new_colors = np.unique(q_far.reshape(-1, 3), axis=0).astype(np.float32)
        combined = np.vstack([master_colors, new_colors])
    else:
        combined = master_colors

    c_dists = np.sqrt(((face_pts[:, None, :] - combined[None, :, :]) ** 2).sum(axis=-1))
    snapped = combined[c_dists.argmin(axis=1)].astype(np.uint8)
    luma = 0.299 * face_pts[:, 0] + 0.587 * face_pts[:, 1] + 0.114 * face_pts[:, 2]
    sparkle = luma >= 242
    snapped[sparkle] = face_pts[sparkle].astype(np.uint8)

    out[face_mask_128, :3] = snapped
    return out


def make_anger_mark_sprite() -> np.ndarray:
    grid = [
        "....OO.OO....",
        "....OR.RO....",
        "....OR.RO....",
        "..OOOR.ROOO..",
        "OORRR...RRROO",
        "ORRO.....ORRO",
        ".............",
        "ORRO.....ORRO",
        "OORRR...RRROO",
        "..OOOR.ROOO..",
        "....OR.RO....",
        "....OR.RO....",
        "....OO.OO....",
    ]
    h, w = len(grid), len(grid[0])
    spr = np.zeros((h, w, 4), dtype=np.uint8)
    for y, row in enumerate(grid):
        for x, ch in enumerate(row):
            if ch == "O":
                spr[y, x] = (145, 32, 58, 255)
            elif ch == "R":
                spr[y, x] = (242, 74, 96, 255)
    return spr


def paste_emote_top_right(img_128: np.ndarray, spr: np.ndarray) -> np.ndarray:
    out = img_128.copy()
    sh, sw, _ = spr.shape
    alpha = out[..., 3] > 0
    best_pos = (111, 8)
    best_ov = 9999
    for y in range(6, 28, 2):
        for x in range(114 - sw, 88, -2):
            ov = int(alpha[y : y + sh, x : x + sw].sum())
            if ov < best_ov:
                best_ov = ov
                best_pos = (x, y)
                if ov == 0:
                    break
        if best_ov == 0:
            break
    px, py = best_pos
    sa = spr[..., 3] > 0
    sub = out[py : py + sh, px : px + sw]
    sub[sa] = spr[sa]
    out[py : py + sh, px : px + sw] = sub
    return out


def run_pilot() -> None:
    def_128 = np.array(Image.open("portrait-gallery/data/vanilla/haley/designs/default.png").convert("RGBA"))
    def_seg = segment_face_precise(def_128)
    def_clean_1024 = np.array(Image.fromarray(def_seg["clean_plate"]).resize((1024, 1024), Image.Resampling.NEAREST))

    gen_img = np.array(Image.open(GEN_2X2).convert("RGB"))
    if gen_img.shape[:2] != (1024, 1024):
        gen_img = cv2.resize(gen_img, (1024, 1024), interpolation=cv2.INTER_AREA)

    bg_g = np.zeros((128, 128, 3), dtype=np.uint8)
    bg_g[:] = (0, 255, 0)
    a_d = def_128[..., 3:4] / 255.0
    def_green_128 = (def_128[..., :3] * a_d + bg_g * (1.0 - a_d)).astype(np.uint8)
    master_head_512 = np.array(
        Image.fromarray(def_green_128[HEAD_Y0 : HEAD_Y0 + 64, HEAD_X0 : HEAD_X0 + 64]).resize((512, 512), Image.Resampling.NEAREST)
    )

    fi_head_64 = def_seg["face_interior"][HEAD_Y0 : HEAD_Y0 + 64, HEAD_X0 : HEAD_X0 + 64]
    align_ring_64 = (~fi_head_64) & (def_128[HEAD_Y0 : HEAD_Y0 + 64, HEAD_X0 : HEAD_X0 + 64, 3] > 128)
    align_ring_512 = cv2.resize(align_ring_64.astype(np.uint8) * 255, (512, 512), interpolation=cv2.INTER_NEAREST)

    expr_names = ["happy", "sad", "blush", "angry"]
    quad_boxes = [(0, 0, 512, 512), (512, 0, 1024, 512), (0, 512, 512, 1024), (512, 512, 1024, 1024)]

    expr_layers = {}
    fi_1024 = cv2.resize(def_seg["face_interior"].astype(np.uint8), (1024, 1024), interpolation=cv2.INTER_NEAREST) > 0
    fi_soft_1024 = cv2.GaussianBlur(fi_1024.astype(np.float32), (9, 9), 2.5)

    for name, (qx0, qy0, qx1, qy1) in zip(expr_names, quad_boxes):
        quad = gen_img[qy0:qy1, qx0:qx1]
        aligned_512, _ = ecc_align_512(master_head_512, quad, align_ring_512)
        full_expr_1024 = def_clean_1024[..., :3].copy()
        full_expr_1024[HEAD_Y0 * 8 : (HEAD_Y0 + 64) * 8, HEAD_X0 * 8 : (HEAD_X0 + 64) * 8] = aligned_512

        delta = full_expr_1024.astype(np.float32) - def_clean_1024[..., :3].astype(np.float32)
        delta_mag = np.sqrt((delta ** 2).sum(axis=-1))
        feat_alpha = np.clip((delta_mag - 32.0) / 28.0, 0.0, 1.0) * fi_soft_1024
        expr_layers[name] = {
            "full_1024": full_expr_1024,
            "delta_1024": delta,
            "feat_alpha_1024": feat_alpha,
        }

    outfits = ["default", "beach", "winter", "spiritseve", "flowerdance", "winter_icef"]
    anger_spr = make_anger_mark_sprite()
    results = {}

    print("=== CROSS-OUTFIT TRANSFER & POSE-GATE v2 ===")
    for o in outfits:
        dst_128 = np.array(Image.open(f"portrait-gallery/data/vanilla/haley/designs/{o}.png").convert("RGBA"))
        dst_seg = segment_face_precise(dst_128)
        dst_clean_1024 = np.array(Image.fromarray(dst_seg["clean_plate"]).resize((1024, 1024), Image.Resampling.NEAREST))

        if o == "default":
            warp_1024 = np.array([[1.0, 0.0, 0.0], [0.0, 1.0, 0.0]], dtype=np.float32)
            info = {"tm": 1.0, "ecc": 1.0, "eye_corr": 1.0, "face_iou": 1.0, "angle": 0.0, "scale": 1.0}
            pose_ok = True
        else:
            warp_1024, pose_ok, info = estimate_cross_outfit_transform(def_128, def_seg, dst_128, dst_seg)

        status = "OK_TRANSFER" if pose_ok else "POSE_MISMATCH (FALLBACK_GEN)"
        print(f"  {o:12s}: {status:28s} | {info}")

        dst_fi_128 = dst_seg["face_interior"]
        skin_shift = dst_seg["med_rgb"].astype(np.float32) - def_seg["med_rgb"].astype(np.float32)

        outfit_frames = {"master": dst_128}
        for name in expr_names:
            el = expr_layers[name]
            if o == "default":
                comp_1024 = el["full_1024"].copy()
            else:
                w_rgb = cv2.warpAffine(el["full_1024"], warp_1024, (1024, 1024), flags=cv2.INTER_LINEAR + cv2.WARP_INVERSE_MAP, borderMode=cv2.BORDER_REPLICATE)
                w_delta = cv2.warpAffine(el["delta_1024"], warp_1024, (1024, 1024), flags=cv2.INTER_LINEAR + cv2.WARP_INVERSE_MAP, borderMode=cv2.BORDER_CONSTANT, borderValue=0)
                w_fa = cv2.warpAffine(el["feat_alpha_1024"], warp_1024, (1024, 1024), flags=cv2.INTER_LINEAR + cv2.WARP_INVERSE_MAP, borderMode=cv2.BORDER_CONSTANT, borderValue=0)

                base_clean = dst_clean_1024[..., :3].astype(np.float32)
                blush_applied = np.clip(base_clean + w_delta * 0.95, 0, 255)
                feat_tinted = np.clip(w_rgb.astype(np.float32) + skin_shift * 0.25, 0, 255)
                comp_f = blush_applied * (1.0 - w_fa[..., None]) + feat_tinted * w_fa[..., None]
                comp_1024 = np.clip(comp_f, 0, 255).astype(np.uint8)

            face_128_rgb = downsample_block_128(comp_1024, dst_fi_128)
            final_128 = palette_lock_face(dst_128, face_128_rgb, dst_fi_128)
            assert int((np.any(final_128 != dst_128, axis=-1) & (~dst_fi_128)).sum()) == 0
            if name == "angry":
                final_128 = paste_emote_top_right(final_128, anger_spr)
            outfit_frames[name] = final_128
        results[o] = {"pose_ok": pose_ok, "info": info, "frames": outfit_frames}

    # Build Showcase PNG + Diff Proof + Animated Flipbook GIF
    cols_names = ["master", "happy", "sad", "blush", "angry"]
    col_labels = ["Master (Layer 2)", "Happy (s1)", "Sad (s2)", "Blush (s4)", "Angry + Emote (s5)"]
    tile_sz = 192
    pad = 8
    left_w = 148
    W = left_w + len(cols_names) * (tile_sz + pad) + pad
    H = 34 + len(outfits) * (tile_sz + pad) + pad

    board = Image.new("RGB", (W, H), (22, 22, 28))
    draw = ImageDraw.Draw(board)
    for ci, lbl in enumerate(col_labels):
        draw.text((left_w + ci * (tile_sz + pad) + 4, 10), lbl, fill=(255, 240, 160))

    bg_chk = np.zeros((128, 128, 3), dtype=np.uint8)
    for y in range(128):
        for x in range(128):
            bg_chk[y, x] = (224, 224, 232) if ((x // 8 + y // 8) % 2 == 0) else (206, 206, 216)

    def render_tile(rgba: np.ndarray, sz: int) -> Image.Image:
        a = rgba[..., 3:4] / 255.0
        rgb = (rgba[..., :3] * a + bg_chk * (1.0 - a)).astype(np.uint8)
        return Image.fromarray(rgb).resize((sz, sz), Image.Resampling.NEAREST)

    for ri, o in enumerate(outfits):
        y = 34 + ri * (tile_sz + pad)
        pok = results[o]["pose_ok"]
        tag = "OK_TRANSFER" if pok else "FLAG: RE-GEN (3D)"
        col_txt = (120, 255, 160) if pok else (255, 110, 110)
        inf = results[o]["info"]
        draw.text((8, y + 58), f"haley:{o}", fill=(245, 245, 245))
        draw.text((8, y + 74), tag, fill=col_txt)
        draw.text((8, y + 90), f"IoU={inf['face_iou']} eye={inf['eye_corr']}", fill=(180, 200, 220))
        draw.text((8, y + 104), f"rot={inf['angle']}d s={inf['scale']}", fill=(180, 200, 220))
        for ci, cn in enumerate(cols_names):
            x = left_w + ci * (tile_sz + pad)
            board.paste(render_tile(results[o]["frames"][cn], tile_sz), (x, y))

    board.save(PILOT / "pilot_showcase_haley.png")

    # Diff Proof on default, beach, winter, spiritseve
    diff_outfits = ["default", "beach", "winter", "spiritseve"]
    W2 = left_w + 4 * (tile_sz + pad) + pad
    H2 = 34 + len(diff_outfits) * (tile_sz + pad) + pad
    dboard = Image.new("RGB", (W2, H2), (18, 18, 22))
    ddraw = ImageDraw.Draw(dboard)
    ddraw.text((10, 10), "PIXEL-LOCK DIFF PROOF (RED = changed px | GRAY = 100.00% bit-identical to Layer 2 Master)", fill=(255, 230, 140))
    for ri, o in enumerate(diff_outfits):
        y = 34 + ri * (tile_sz + pad)
        ddraw.text((10, y + 80), f"haley:{o}", fill=(245, 245, 245))
        m0 = results[o]["frames"]["master"]
        for ci, cn in enumerate(["happy", "sad", "blush", "angry"]):
            x = left_w + ci * (tile_sz + pad)
            fk = results[o]["frames"][cn]
            changed = np.any(fk != m0, axis=-1)
            fg = (m0[..., 3] > 0) | (fk[..., 3] > 0)
            pct = changed.sum() / max(1, fg.sum()) * 100.0
            gray = (0.299 * fk[..., 0] + 0.587 * fk[..., 1] + 0.114 * fk[..., 2]).astype(np.float32)
            hm = np.where(fg[..., None], np.stack([gray * 0.5] * 3, axis=-1), np.full((128, 128, 3), 32.0))
            hm[changed] = (255, 45, 60)
            dboard.paste(Image.fromarray(hm.astype(np.uint8)).resize((tile_sz, tile_sz), Image.Resampling.NEAREST), (x, y))
            ddraw.text((x + 4, y + 4), f"{cn}: {pct:.1f}% fg", fill=(255, 255, 160))
    dboard.save(PILOT / "pilot_diff_proof_haley.png")

    # Animated Flipbook GIF for the 5 matched outfits
    gif_outfits = ["default", "beach", "winter", "spiritseve", "flowerdance"]
    gif_frames = []
    for cn, lbl in zip(cols_names, col_labels):
        gf = Image.new("RGB", (len(gif_outfits) * 200 + 8, 232), (24, 24, 30))
        gd = ImageDraw.Draw(gf)
        gd.text((10, 6), f"Layer 3 Modular Face-Layer Flipbook (1 AI call -> 5 outfits!) — {lbl}", fill=(255, 240, 150))
        for i, o in enumerate(gif_outfits):
            gd.text((8 + i * 200, 24), f"haley:{o}", fill=(190, 225, 255))
            gf.paste(render_tile(results[o]["frames"][cn], 192), (8 + i * 200, 38))
        gif_frames.append(gf)
    gif_frames[0].save(PILOT / "pilot_flipbook_haley.gif", save_all=True, append_images=gif_frames[1:], duration=850, loop=0)
    print("Updated pilot_showcase_haley.png, pilot_diff_proof_haley.png, pilot_flipbook_haley.gif")


if __name__ == "__main__":
    run_pilot()
