# -*- coding: utf-8 -*-
import glob
import os
import re
import shutil
import subprocess
from PIL import Image


def read_version(base_dir):
    version_file = os.path.join(base_dir, "version.txt")
    version = "1.2.6"
    if os.path.exists(version_file):
        with open(version_file, "r", encoding="utf-8") as f:
            raw = f.read().strip()
            if raw:
                version = raw
    parts = [p for p in version.split(".") if p.isdigit()]
    while len(parts) < 4:
        parts.append("0")
    msix_version = ".".join(parts[:4])
    return version, msix_version


def make_square_icon(src_img, size, pad_ratio=0.10):
    canvas = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    target = max(1, int(round(size * (1.0 - 2.0 * pad_ratio))))
    icon = src_img.copy()
    icon.thumbnail((target, target), Image.LANCZOS)
    x = (size - icon.width) // 2
    y = (size - icon.height) // 2
    canvas.paste(icon, (x, y), icon)
    return canvas


def make_wide_icon(src_img, width=310, height=150):
    canvas = Image.new("RGBA", (width, height), (0, 0, 0, 0))
    target = int(round(height * 0.72))
    icon = src_img.copy()
    icon.thumbnail((target, target), Image.LANCZOS)
    x = (width - icon.width) // 2
    y = (height - icon.height) // 2
    canvas.paste(icon, (x, y), icon)
    return canvas


def generate_assets(base_dir):
    assets_dir = os.path.join(base_dir, "Packaging", "Assets")
    os.makedirs(assets_dir, exist_ok=True)

    candidates = [
        os.path.join(base_dir, "resource", "LabelMaster_Logo.png"),
        os.path.join(base_dir, "resource", "Logo_LM.jpg"),
    ]
    src_path = next((p for p in candidates if os.path.exists(p)), None)
    if not src_path:
        raise FileNotFoundError("Logo source image not found in Windows/resource/")

    with Image.open(src_path) as im:
        src_rgba = im.convert("RGBA")
        make_square_icon(src_rgba, 50, pad_ratio=0.08).save(os.path.join(assets_dir, "StoreLogo.png"))
        make_square_icon(src_rgba, 44, pad_ratio=0.08).save(os.path.join(assets_dir, "Square44x44Logo.png"))
        make_square_icon(src_rgba, 150, pad_ratio=0.14).save(os.path.join(assets_dir, "Square150x150Logo.png"))
        make_wide_icon(src_rgba, 310, 150).save(os.path.join(assets_dir, "Wide310x150Logo.png"))

    print(f"[OK] Generated Store Assets in {assets_dir}")
    return assets_dir


def find_makeappx():
    kits_root = r"C:\Program Files (x86)\Windows Kits\10\bin"
    for arch in ["x64", "x86", "arm64"]:
        matches = sorted(glob.glob(os.path.join(kits_root, "*", arch, "makeappx.exe")), reverse=True)
        if matches:
            return matches[0]
    found = shutil.which("makeappx.exe")
    if found:
        return found
    raise FileNotFoundError("makeappx.exe not found in Windows Kits 10.")


def main():
    base_dir = os.path.dirname(os.path.abspath(__file__))
    version, msix_version = read_version(base_dir)
    print(f"[INFO] Building MSIX package v{version} (AppxManifest Version={msix_version})")

    deploy_dir = os.path.join(base_dir, "bin", "LabelMaster")
    if not os.path.exists(os.path.join(deploy_dir, "LabelMaster.exe")):
        import package_deploy
        package_deploy.main()

    assets_dir = generate_assets(base_dir)

    stage_dir = os.path.join(base_dir, "bin", "MsixStage")
    if os.path.exists(stage_dir):
        shutil.rmtree(stage_dir)
    shutil.copytree(deploy_dir, stage_dir)

    manifest_src = os.path.join(base_dir, "Packaging", "Package.appxmanifest")
    with open(manifest_src, "r", encoding="utf-8") as f:
        manifest_xml = f.read()
    manifest_xml = re.sub(
        r'(<Identity\b[^>]*\bVersion=")[^"]*(")',
        rf'\g<1>{msix_version}\g<2>',
        manifest_xml,
        count=1,
    )
    with open(os.path.join(stage_dir, "AppxManifest.xml"), "w", encoding="utf-8") as f:
        f.write(manifest_xml)

    shutil.copytree(assets_dir, os.path.join(stage_dir, "Assets"), dirs_exist_ok=True)

    out_msix = os.path.join(base_dir, "bin", f"LabelMaster_v{version}.msix")
    if os.path.exists(out_msix):
        os.remove(out_msix)

    makeappx = find_makeappx()
    print(f"[INFO] Using makeappx: {makeappx}")
    subprocess.run([makeappx, "pack", "/d", stage_dir, "/p", out_msix, "/o"], check=True)
    print(f"[OK] Created MSIX package: {out_msix} ({os.path.getsize(out_msix):,} bytes)")


if __name__ == "__main__":
    main()
