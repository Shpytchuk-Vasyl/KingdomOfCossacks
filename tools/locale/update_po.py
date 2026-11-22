"""Оновлює переклади гри з коду й даних (gettext, як і Godot).

Збирає ключі (msgid — самі українські рядки):
  - з коду: Text.Tr("...") і Text.TrN("одна", "дві", n) у scripts/**/*.cs;
  - з даних: назви й тексти (name, year, briefing, outro, defeat, heading, farewell, text) у data/balance, data/campaign, data/advisor.
Пише:
  - locale/messages.pot — шаблон для перекладачів;
  - locale/uk.po — українська: однина msgstr = msgid; для множини потрібні три форми,
    третю («5 днів») пишемо руками — нову множину інструмент позначає fuzzy, і тест падає, поки її немає;
  - locale/en.po — англійська: наявні переклади зберігаються, нові ключі порожні (їх треба перекласти).
Ключі, яких більше немає в коді й даних, видаляються (друкуються).

Запуск: python -E -P tools/locale/update_po.py        (лише стандартна бібліотека Python)
        python -E -P tools/locale/update_po.py --check  (код 1, якщо файли застаріли)
"""
import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
LOCALE = ROOT / 'locale'
DATA_FILES = ['data/balance/economy.json', 'data/campaign/campaign.json', 'data/advisor/advisor.json']
DATA_FIELDS = {'name', 'year', 'briefing', 'outro', 'defeat', 'heading', 'farewell', 'text'}
# Поля-списки, кожен рядок яких — ключ перекладу (імена чайок: англійською — транслітерація).
DATA_LIST_FIELDS = {'chaika_names'}
LETTER = re.compile(r'[^\W\d_]')

CS_STRING = r'"((?:[^"\\]|\\.)*)"'
# Text.TrN("одна", "дві", n) — групи 1 і 2, Text.Tr("...") — група 3. Один вираз, щоб ключі йшли в порядку появи.
# Шукаємо по всьому файлу, а не по рядку: аргументи довгого виклику часто стоять на наступному рядку.
TR_CALL = re.compile(r'\bText\.(?:TrN\(\s*' + CS_STRING + r'\s*,\s*' + CS_STRING + r'|Tr\(\s*' + CS_STRING + r')')

HEADERS = {
    'uk': ('Ukrainian', 'uk', 'nplurals=3; plural=(n%10==1 && n%100!=11 ? 0 : n%10>=2 && n%10<=4 && (n%100<10 || n%100>=20) ? 1 : 2);'),
    'en': ('English', 'en', 'nplurals=2; plural=(n != 1);'),
}
COMMENTS = {
    'pot': ['Шаблон перекладу «Держави Козаків». Генерує tools/locale/update_po.py — руками не правити.'],
    'uk': [
        'Українська — основна мова гри. Ключі (msgid) — самі українські рядки; файл генерує',
        'tools/locale/update_po.py. Руками пишемо лише третю форму множини: msgstr[0] — 1, 21, 31…;',
        'msgstr[1] — 2–4, 22–24…; msgstr[2] — 5–20, 25–30… Тест tests/core/TextTest.cs перевіряє, що все на місці.',
    ],
    'en': [
        'Англійська («Kingdom of Cossacks»). Ключі — українські рядки; переклад колоритний: Sotnyk, Pan, Hetman, Kurin,',
        'Korchma, Kobzar, Kharakternyk, Chaika, Rada Hall, the Crown, szlachta. Мова гри — як у системі; якої немає — англійська',
        '(fallback у project.godot). Новий рядок у коді — допиши й сюди англійською (порожній показується українською).',
    ],
}


def unescape_cs(s):
    return re.sub(r'\\(.)', lambda m: {'n': '\n', 't': '\t'}.get(m.group(1), m.group(1)), s)


def escape_po(s):
    return s.replace('\\', '\\\\').replace('"', '\\"').replace('\n', '\\n').replace('\t', '\\t')


def unescape_po(s):
    return re.sub(r'\\(.)', lambda m: {'n': '\n', 't': '\t'}.get(m.group(1), m.group(1)), s)


def extract():
    """Ключі в порядку появи: msgid → {'plural': msgid_plural або None, 'refs': [...]}."""
    keys = {}

    def add(msgid, plural, ref):
        entry = keys.setdefault(msgid, {'plural': plural, 'refs': []})
        if plural and not entry['plural']:
            entry['plural'] = plural
        if ref not in entry['refs']:
            entry['refs'].append(ref)

    for path in sorted((ROOT / 'scripts').rglob('*.cs')):
        rel = path.relative_to(ROOT).as_posix()
        # Рядки-коментарі прибираємо, решту склеюємо назад з переносами.
        code = '\n'.join(line for line in path.read_text(encoding='utf-8').splitlines() if not line.lstrip().startswith('//'))
        for m in TR_CALL.finditer(code):
            if m.group(3) is None:
                add(unescape_cs(m.group(1)), unescape_cs(m.group(2)), rel)
            else:
                add(unescape_cs(m.group(3)), None, rel)

    def walk(node, rel):
        if isinstance(node, dict):
            for key, value in node.items():
                if key in DATA_FIELDS and isinstance(value, str) and LETTER.search(value):
                    add(value, None, rel)
                elif key in DATA_LIST_FIELDS and isinstance(value, list):
                    for item in value:
                        if isinstance(item, str) and LETTER.search(item):
                            add(item, None, rel)
                else:
                    walk(value, rel)
        elif isinstance(node, list):
            for item in node:
                walk(item, rel)

    for rel in DATA_FILES:
        text = (ROOT / rel).read_text(encoding='utf-8')
        # У даних дозволені коментарі // (як у DataJson); прибираємо їх поза рядками.
        text = re.sub(r'("(?:[^"\\]|\\.)*")|//[^\n]*', lambda m: m.group(1) or '', text)
        walk(json.loads(text), rel)
    return keys


def parse_po(path):
    """Наявні переклади: msgid → {'plural': ..., 'str': [msgstr...], 'fuzzy': bool}."""
    entries = {}
    if not path.exists():
        return entries
    current, field, fuzzy = {}, None, False

    def flush():
        nonlocal current, fuzzy
        if 'msgid' in current and current['msgid'] != '':
            strs = current.get('msgstr', {})
            entries[current['msgid']] = {
                'plural': current.get('msgid_plural'),
                'str': [strs[i] for i in sorted(strs)],
                'fuzzy': fuzzy,
            }
        current, fuzzy = {}, False

    for raw in path.read_text(encoding='utf-8').splitlines():
        line = raw.strip()
        if line.startswith('#,') and 'fuzzy' in line:
            fuzzy = True
            continue
        if not line or line.startswith('#'):
            if not line and 'msgid' in current:
                flush()
            continue
        m = re.match(r'(msgid_plural|msgid|msgstr)(?:\[(\d+)\])?\s+"(.*)"$', line)
        if m:
            if m.group(1) == 'msgid' and 'msgid' in current:
                flush()
            name, index, value = m.group(1), m.group(2), unescape_po(m.group(3))
            if name == 'msgstr':
                current.setdefault('msgstr', {})[int(index or 0)] = value
                field = ('msgstr', int(index or 0))
            else:
                current[name] = value
                field = (name, None)
        elif line.startswith('"') and field:
            value = unescape_po(line[1:-1])
            if field[0] == 'msgstr':
                current['msgstr'][field[1]] += value
            else:
                current[field[0]] += value
    flush()
    return entries


def render(kind, keys, old):
    lines = [f'# {c}' for c in COMMENTS[kind]]
    lines += ['msgid ""', 'msgstr ""']
    if kind == 'pot':
        lines += ['"MIME-Version: 1.0\\n"', '"Content-Type: text/plain; charset=UTF-8\\n"', '"Content-Transfer-Encoding: 8bit\\n"']
    else:
        name, code, plural = HEADERS[kind]
        lines += [f'"Language: {code}\\n"', '"MIME-Version: 1.0\\n"', '"Content-Type: text/plain; charset=UTF-8\\n"',
                  '"Content-Transfer-Encoding: 8bit\\n"', f'"Plural-Forms: {plural}\\n"']
    forms = 3 if kind == 'uk' else 2
    for msgid, entry in keys.items():
        lines.append('')
        lines += [f'#: {ref}' for ref in entry['refs'][:3]]
        previous = old.get(msgid)
        plural = entry['plural']
        if plural:
            strs = list(previous['str']) if previous and previous['plural'] else []
            if kind == 'uk':
                strs = (strs + [''] * forms)[:forms]
                strs[0] = strs[0] or msgid
                strs[1] = strs[1] or plural
            elif kind == 'en':
                strs = (strs + [''] * forms)[:forms]
            else:
                strs = ['', '']
            if kind == 'uk' and not strs[2]:
                lines.append('#, fuzzy')
            lines += [f'msgid "{escape_po(msgid)}"', f'msgid_plural "{escape_po(plural)}"']
            lines += [f'msgstr[{i}] "{escape_po(s)}"' for i, s in enumerate(strs)]
        else:
            text = previous['str'][0] if previous and previous['str'] and not previous['plural'] else ''
            if kind == 'uk':
                # Однина українською — завжди сам ключ: інакше перейменований у uk.po ключ тихо лишав би старий текст.
                text = msgid
            elif kind == 'pot':
                text = ''
            lines += [f'msgid "{escape_po(msgid)}"', f'msgstr "{escape_po(text)}"']
    return '\n'.join(lines) + '\n'


def main():
    sys.stdout.reconfigure(encoding='utf-8')
    check = '--check' in sys.argv
    keys = extract()
    stale = []
    for kind, name in [('pot', 'messages.pot'), ('uk', 'uk.po'), ('en', 'en.po')]:
        path = LOCALE / name
        old = parse_po(path)
        for gone in sorted(set(old) - set(keys)):
            print(f'{name}: видалено ключ «{gone[:60]}»')
        text = render(kind, keys, old)
        current = path.read_text(encoding='utf-8') if path.exists() else ''
        if text != current:
            stale.append(name)
            if not check:
                path.write_text(text, encoding='utf-8', newline='\n')
    uk = parse_po(LOCALE / 'uk.po')
    for msgid in [k for k, e in keys.items() if e['plural'] and uk.get(k, {}).get('fuzzy', True)]:
        print(f'uk.po: допиши третю форму множини (msgstr[2]) для «{msgid}» і зніми «#, fuzzy»')
    print(f'ключів: {len(keys)}; ' + (f'застарілі: {", ".join(stale)}' if stale else 'усе актуально'))
    if check and stale:
        sys.exit(1)


if __name__ == '__main__':
    main()
