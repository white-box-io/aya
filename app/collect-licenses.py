"""Collects the license texts that travel with the installer into app/licenses.
Run it again after adding or updating a library: python app/collect-licenses.py (needs gh and cargo)."""
import json
import shutil
import subprocess
import sys
import urllib.request
from pathlib import Path

APP = Path(__file__).parent
OUTPUT = APP / "licenses"
NVIDIA_PDF = (
    "https://www.nvidia.com/content/dam/en-zz/Solutions/license-agreements/enterprise-software/"
    "nvidia-open-model-license-agreements-24-10-2025.pdf"
)
REPOSITORIES = {
    "sherpa-onnx": "k2-fsa/sherpa-onnx",
    "onnxruntime": "microsoft/onnxruntime",
    "NAudio": "naudio/NAudio",
    "FlaUI": "FlaUI/FlaUI",
    "Jint": "sebastienros/jint",
    "Acornima": "adams85/acornima",
    "dotnet-runtime": "dotnet/runtime",
    "dotnet-winforms": "dotnet/winforms",
    "lobe-icons": "lobehub/lobe-icons",
}
LICENSE_NAMES = ("license", "licence", "copying", "notice", "copyright", "unlicense")


def library_license(repository):
    command = ["gh", "api", f"repos/{repository}/license", "-H", "Accept: application/vnd.github.raw"]
    return subprocess.run(command, capture_output=True, check=True).stdout


def rust_packages():
    command = ["cargo", "metadata", "--format-version", "1", "--locked", "--filter-platform", "x86_64-pc-windows-msvc"]
    answer = subprocess.run(command, cwd=APP / "src-tauri", capture_output=True, check=True)
    return [package for package in json.loads(answer.stdout)["packages"] if package["source"]]


def rust_licenses():
    parts = []
    without_text = []
    for package in sorted(rust_packages(), key=lambda package: package["name"]):
        folder = Path(package["manifest_path"]).parent
        files = [file for file in sorted(folder.iterdir()) if file.is_file() and file.name.lower().startswith(LICENSE_NAMES)]
        title = f"{package['name']} {package['version']} ({package['license']})\n{package['repository'] or ''}"
        texts = [file.read_text(encoding="utf8", errors="replace").strip() for file in files]
        if not texts:
            without_text.append(f"{package['name']} ({package['license']})")
        parts.append("\n\n".join([f"{'=' * 80}\n{title}", *texts]))
    return "\n\n".join(parts), without_text


def main():
    sys.stdout.reconfigure(encoding="utf8")
    shutil.rmtree(OUTPUT, ignore_errors=True)
    OUTPUT.mkdir()
    for name, repository in REPOSITORIES.items():
        (OUTPUT / f"{name}.txt").write_bytes(library_license(repository))
    shutil.copy(APP / "LICENSE-coucou-MIT", OUTPUT / "coucou.txt")
    for font in (APP / "dist/fonts").iterdir():
        if font.suffix not in (".woff2", ".woff", ".ttf"):
            shutil.copy(font, OUTPUT / f"font-{font.stem}.txt")
    text, without_text = rust_licenses()
    (OUTPUT / "rust-packages.txt").write_text(text, encoding="utf8", newline="\n")
    request = urllib.request.Request(NVIDIA_PDF, headers={"User-Agent": "Mozilla/5.0"})
    pdf = urllib.request.urlopen(request, timeout=60).read()
    if not pdf.startswith(b"%PDF"):
        raise SystemExit("The NVIDIA license is not a PDF any more.")
    (OUTPUT / "nvidia-open-model-license.pdf").write_bytes(pdf)
    for file in sorted(OUTPUT.iterdir()):
        print(f"{file.stat().st_size:>9}  {file.name}")
    print("Rust packages without a license file:", ", ".join(without_text) or "none")


main()
