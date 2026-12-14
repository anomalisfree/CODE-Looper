"""Regenerates the pictures of the user guide: docs/images/<language>/*.png.

The app runs in a sandbox (CodeLooper.exe --guide <folder> --lang <code>): demo loops and presets, nothing is
heard, the amp is left alone and no setting is saved. The PNG files are then shrunk to a 256-colour palette
if Pillow is installed (pip install pillow).

    python tools/guide/make_pictures.py            # all languages, Release build
    python tools/guide/make_pictures.py en ru      # some of them
"""
import pathlib
import subprocess
import sys

LANGUAGES = ['en', 'ru', 'uk', 'pl', 'de', 'fr', 'es', 'pt', 'it', 'ja', 'zh']
ROOT = pathlib.Path(__file__).resolve().parents[2]
EXE = ROOT / 'src' / 'CodeLooper.App' / 'bin' / 'Release' / 'net9.0-windows' / 'CodeLooper.exe'


def shrink(path: pathlib.Path) -> None:
    from PIL import Image
    image = Image.open(path)
    if image.mode != 'P':
        image = image.convert('RGB').quantize(colors=256, method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE)
        image.save(path, optimize=True)


def main() -> None:
    languages = sys.argv[1:] or LANGUAGES
    subprocess.run(['dotnet', 'build', str(ROOT / 'src' / 'CodeLooper.App'), '-c', 'Release', '-nologo', '-v', 'q'], check=True)
    try:
        import PIL  # noqa: F401
        can_shrink = True
    except ImportError:
        can_shrink = False
        print('Pillow is not installed: the pictures stay as rendered (larger files).')
    for lang in languages:
        out = ROOT / 'docs' / 'images' / lang
        subprocess.run([str(EXE), '--guide', str(out), '--lang', lang], check=True, timeout=120)
        report = out / 'guide-pictures.txt'
        print(report.read_text(encoding='utf-8').strip())
        report.unlink()
        if can_shrink:
            for png in sorted(out.glob('*.png')):
                shrink(png)
        size = sum(p.stat().st_size for p in out.glob('*.png'))
        print(f'{lang}: {size // 1024} KB\n')


if __name__ == '__main__':
    main()
