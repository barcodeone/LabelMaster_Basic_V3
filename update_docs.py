import os
import re
import shutil


def update_docs():
    base_dir = os.path.dirname(os.path.abspath(__file__))

    # 0. version.txt에서 최신 버전 읽기
    version = "1.3.1"
    ver_path = os.path.join(base_dir, "version.txt")
    if os.path.exists(ver_path):
        with open(ver_path, "r", encoding="utf-8") as f:
            content = f.read().strip()
            if content:
                version = content

    # 1. 사용자_매뉴얼.html 버전 동기화 및 docs/user_manual.html 동일 복제
    html_path = os.path.join(base_dir, "사용자_매뉴얼.html")
    docs_html_path = os.path.join(base_dir, "docs", "user_manual.html")
    if os.path.exists(html_path):
        with open(html_path, "r", encoding="utf-8") as f:
            c = f.read()
        c = re.sub(r'<span class="badge">v\d+\.\d+(\.\d+)*</span>', f'<span class="badge">v{version}</span>', c)
        c = re.sub(r'v\d+\.\d+(\.\d+)*\s*\(WPF Modern Edition\)', f'v{version} (WPF Modern Edition)', c)
        with open(html_path, "w", encoding="utf-8") as f:
            f.write(c)
        print(f"[+] 사용자_매뉴얼.html 갱신 완료 (v{version})")

        os.makedirs(os.path.dirname(docs_html_path), exist_ok=True)
        shutil.copy2(html_path, docs_html_path)
        print(f"[+] docs/user_manual.html 동기화 완료 (v{version})")

    # 2. README_사용자안내.txt
    readme_path = os.path.join(base_dir, "README_사용자안내.txt")
    if os.path.exists(readme_path):
        with open(readme_path, "r", encoding="utf-8") as f:
            c = f.read()
        c = re.sub(r'버전:\s*v[0-9.]+', f'버전: v{version}', c)
        with open(readme_path, "w", encoding="utf-8") as f:
            f.write(c)
        print(f"[+] README_사용자안내.txt 갱신 완료 (v{version})")

    # 3. 엑셀파일_사용_가이드.txt
    excel_guide_path = os.path.join(base_dir, "엑셀파일_사용_가이드.txt")
    if os.path.exists(excel_guide_path):
        print("[+] 엑셀파일_사용_가이드.txt 확인 완료")

    # 4. User_Manual_EN.html
    en_html_path = os.path.join(base_dir, "User_Manual_EN.html")
    if os.path.exists(en_html_path):
        with open(en_html_path, "r", encoding="utf-8") as f:
            c = f.read()
        c = re.sub(r'<span class="badge">v[0-9.]+</span>', f'<span class="badge">v{version}</span>', c)
        with open(en_html_path, "w", encoding="utf-8") as f:
            f.write(c)
        print(f"[+] User_Manual_EN.html 갱신 완료 (v{version})")

    # 5. README_EN.txt
    en_readme_path = os.path.join(base_dir, "README_EN.txt")
    if os.path.exists(en_readme_path):
        with open(en_readme_path, "r", encoding="utf-8") as f:
            c = f.read()
        c = re.sub(r'Version:\s*v[0-9.]+', f'Version: v{version}', c)
        with open(en_readme_path, "w", encoding="utf-8") as f:
            f.write(c)
        print(f"[+] README_EN.txt 갱신 완료 (v{version})")

    # 6. LICENSES.txt
    license_path = os.path.join(base_dir, "LICENSES.txt")
    if os.path.exists(license_path):
        with open(license_path, "r", encoding="utf-8") as f:
            c = f.read()
        c = re.sub(r'(- Version / 버전:\s*)v[0-9.]+', rf'\g<1>v{version}', c)
        with open(license_path, "w", encoding="utf-8") as f:
            f.write(c)
        print(f"[+] LICENSES.txt 갱신 완료 (v{version})")


if __name__ == "__main__":
    update_docs()
