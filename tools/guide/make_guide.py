"""Builds the user guide docs/guide/<language>.md from the templates in tools/guide/templates/<language>.md.

In a template, [[key]] is replaced with the text the app shows for that key in src/CodeLooper.Core/Lang/<language>.json,
so the guide always names buttons exactly as the app does; %LANG% becomes the language code (picture folders).
A line with links to the other languages is added under the title.

    python tools/guide/make_guide.py            # all languages
    python tools/guide/make_guide.py en ru      # some of them
"""
import json
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parents[2]
TEMPLATES = pathlib.Path(__file__).resolve().parent / 'templates'
LANG_FILES = ROOT / 'src' / 'CodeLooper.Core' / 'Lang'
OUTPUT = ROOT / 'docs' / 'guide'
LANGUAGES = [('en', 'English'), ('ru', 'Русский'), ('uk', 'Українська'), ('pl', 'Polski'), ('de', 'Deutsch'),
             ('fr', 'Français'), ('es', 'Español'), ('pt', 'Português (Brasil)'), ('it', 'Italiano'),
             ('ja', '日本語'), ('zh', '中文 (简体)')]
KEEP_COLON = {'opt.accuracy'}  # the guide writes it as "playing: …", like the control next to it


def load(language: str) -> dict:
    return json.loads((LANG_FILES / f'{language}.json').read_text(encoding='utf-8'))


def render(language: str, english: dict) -> None:
    ui = load(language)
    unknown = set()

    def ui_text(match: re.Match) -> str:
        key = match.group(1)
        if key not in english:
            unknown.add(key)
            return match.group(0)
        text = re.sub(r'\s+', ' ', ui.get(key, english[key])).strip()
        return text if key in KEEP_COLON else re.sub(r'\s*[:：]$', '', text)  # "Note:" reads oddly mid-sentence

    text = re.sub(r'\[\[([\w.]+)\]\]', ui_text, (TEMPLATES / f'{language}.md').read_text(encoding='utf-8'))
    if unknown:
        raise SystemExit(f'{language}: unknown keys {sorted(unknown)}')
    text = text.replace('%LANG%', language)

    links = ' · '.join(f'**{name}**' if code == language else f'[{name}]({code}.md)' for code, name in LANGUAGES)
    title, rest = text.split('\n', 1)
    OUTPUT.mkdir(parents=True, exist_ok=True)
    (OUTPUT / f'{language}.md').write_text(f'{title}\n\n{links}\n{rest}', encoding='utf-8', newline='\r\n')
    print(f'docs/guide/{language}.md')


def main() -> None:
    english = load('en')
    for language in sys.argv[1:] or [code for code, _ in LANGUAGES]:
        render(language, english)


if __name__ == '__main__':
    main()
