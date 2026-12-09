# -*- coding: utf-8 -*-
import os
import shutil
import zipfile

def main():
    base_dir = os.path.dirname(os.path.abspath(__file__))
    deploy_dir = os.path.join(base_dir, "bin", "LabelMaster")
    
    # 1. 기존 배포 폴더 정리 및 신규 생성
    if os.path.exists(deploy_dir):
        shutil.rmtree(deploy_dir)
    os.makedirs(deploy_dir, exist_ok=True)
    os.makedirs(os.path.join(deploy_dir, "Info"), exist_ok=True)

    # 2. 실행 파일 복사 (난독화된 파일 우선)
    obf_exe = os.path.join(base_dir, "bin", "Release", "Obfuscated", "LabelMaster.exe")
    rel_exe = os.path.join(base_dir, "bin", "Release", "LabelMaster.exe")
    target_exe = obf_exe if os.path.exists(obf_exe) else rel_exe
    if os.path.exists(target_exe):
        shutil.copy2(target_exe, os.path.join(deploy_dir, "LabelMaster.exe"))
        print(f"[OK] Copied executable: {target_exe} -> LabelMaster.exe")
    else:
        print("[ERROR] LabelMaster.exe not found in Release or Obfuscated!")

    # 2-1. 다국어 위성 리소스 어셈블리 (11개 언어 폴더) 복사
    lang_codes = ["ko", "en", "ja", "zh", "de", "es", "fr", "id", "pt", "ru", "vi"]
    rel_dir = os.path.join(base_dir, "bin", "Release")
    dbg_dir = os.path.join(base_dir, "bin", "Debug")
    copied_langs = 0
    for lang in lang_codes:
        res_src = os.path.join(rel_dir, lang, "LabelMaster.resources.dll")
        if not os.path.exists(res_src):
            res_src = os.path.join(dbg_dir, lang, "LabelMaster.resources.dll")
        if os.path.exists(res_src):
            lang_dst_dir = os.path.join(deploy_dir, lang)
            os.makedirs(lang_dst_dir, exist_ok=True)
            shutil.copy2(res_src, os.path.join(lang_dst_dir, "LabelMaster.resources.dll"))
            copied_langs += 1
        else:
            print(f"[WARN] Missing satellite resource: {lang}/LabelMaster.resources.dll")
    print(f"[OK] Copied {copied_langs}/{len(lang_codes)} language satellite resource DLLs")

    # 3. 필수 문서 및 샘플 엑셀 파일 복사 (다국어 Docs/ko, Docs/en 분리 + 루트 LICENSES.txt)
    root_files = ["LICENSES.txt"]
    for filename in root_files:
        src = os.path.join(base_dir, filename)
        if os.path.exists(src):
            shutil.copy2(src, os.path.join(deploy_dir, filename))
            print(f"[OK] Copied file: {filename}")

    docs_ko_dir = os.path.join(deploy_dir, "Docs", "ko")
    docs_en_dir = os.path.join(deploy_dir, "Docs", "en")
    os.makedirs(docs_ko_dir, exist_ok=True)
    os.makedirs(docs_en_dir, exist_ok=True)

    ko_docs = [
        "샘플_상품라벨_출력목록.xlsx",
        "사용자_매뉴얼.html",
        "README_사용자안내.txt",
        "엑셀파일_사용_가이드.txt",
    ]
    en_docs = [
        "Sample_Product_Labels.xlsx",
        "User_Manual_EN.html",
        "README_EN.txt",
        "Excel_Guide_EN.txt",
    ]
    for filename in ko_docs:
        src = os.path.join(base_dir, filename)
        if os.path.exists(src):
            shutil.copy2(src, os.path.join(docs_ko_dir, filename))
            print(f"[OK] Copied Docs/ko/{filename}")
        else:
            print(f"[WARN] File not found: {filename}")
    for filename in en_docs:
        src = os.path.join(base_dir, filename)
        if os.path.exists(src):
            shutil.copy2(src, os.path.join(docs_en_dir, filename))
            print(f"[OK] Copied Docs/en/{filename}")
        else:
            print(f"[WARN] File not found: {filename}")

    # 4. Info/app_settings.json 복사 (배너 파일은 원격 고정이므로 패키지 제외)
    settings_src = os.path.join(base_dir, "Info", "app_settings.json")
    if os.path.exists(settings_src):
        shutil.copy2(settings_src, os.path.join(deploy_dir, "Info", "app_settings.json"))
        print("[OK] Copied Info/app_settings.json")

    # 배포 디렉터리 내 배너 관련 파일 정리 (패키지 제외 규정)
    for excluded_file in ["banner_url.txt", "quick_tools.html", "banner.html"]:
        excluded_path = os.path.join(deploy_dir, "Info", excluded_file)
        if os.path.exists(excluded_path):
            os.remove(excluded_path)
            print(f"[CLEAN] Removed excluded banner file: {excluded_file}")

    # 5. 버전 읽기
    version_file = os.path.join(base_dir, "version.txt")
    version = "1.0.1"
    if os.path.exists(version_file):
        with open(version_file, "r", encoding="utf-8") as f:
            version = f.read().strip()
    print(f"[INFO] Deploy Version: v{version}")

    # 6. ZIP 압축 생성 (LabelMaster_v{version}.zip & LabelMaster.zip)
    bin_dir = os.path.join(base_dir, "bin")
    zip_ver_path = os.path.join(bin_dir, f"LabelMaster_v{version}.zip")
    zip_latest_path = os.path.join(bin_dir, "LabelMaster.zip")

    for zip_path in [zip_ver_path, zip_latest_path]:
        if os.path.exists(zip_path):
            os.remove(zip_path)
        with zipfile.ZipFile(zip_path, "w", zipfile.ZIP_DEFLATED) as zipf:
            for root, dirs, files in os.walk(deploy_dir):
                for file in files:
                    file_path = os.path.join(root, file)
                    rel_path = os.path.relpath(file_path, deploy_dir)
                    zipf.write(file_path, arcname=os.path.join("LabelMaster", rel_path))
        print(f"[OK] Created zip archive: {os.path.basename(zip_path)} ({os.path.getsize(zip_path):,} bytes)")

    print("\n[SUCCESS] 배포 패키지 구성 완료!")
    print(f"배포 폴더: {deploy_dir}")
    print(f"파일 목록:")
    for root, dirs, files in os.walk(deploy_dir):
        for f in files:
            p = os.path.join(root, f)
            print(f" - {os.path.relpath(p, deploy_dir)} ({os.path.getsize(p):,} bytes)")

if __name__ == "__main__":
    main()
