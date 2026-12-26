"""Writes docs/COMPATIBILITY.md: PMod's games, and what PCEngine is proven to do with each.
usage: powershell -File tools/pmod.ps1 PMOD.exe build/pmod.json; exam_score.py ... (writes build/corpus/rows.json); python tools/matrix.py PMOD/src/Trainers"""
import collections, glob, json, os, re, sys

HERE = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
at = lambda *p: os.path.join(HERE, *p)
load = lambda p: json.load(open(at(p), encoding='utf-8-sig'))
MARK = {5: 'cheat made', 4: 'effects seen', 3: 'switched', 2: 'read live', 1: 'names only', 0: 'nothing yet'}
# what PMod's description of a trainer says about the engine, the most exact first
SAYS = [(r'(?i)il2cpp', 'Unity IL2CPP'), (r'Unity.*Mono', 'Unity Mono'), (r'Unreal Engine 5', 'Unreal 5'), (r'Unreal Engine 4', 'Unreal 4'), (r'\.NET', '.NET'), (r'LÖVE|Lua', 'Lua')]


def trainers(folder):
    """class -> (description, base class)"""
    out = {}
    for f in glob.glob(os.path.join(folder, '*.cs')):
        for m in re.finditer(r'((?:[ \t]*///[^\n]*\n)*)[ \t]*(?:(?:public|internal|sealed|abstract) )*class (\w+) : (\w+)', open(f, encoding='utf-8-sig').read()):
            out[m[2]] = (re.sub(r'\s*///\s*|</?summary>', ' ', m[1]), m[3])
    return out


def main(folder):
    known = {}
    for line in open(at('tools/matrix.txt'), encoding='utf-8'):
        if line.strip() and line[0] != '#':
            cls, engine, proof, note = line.rstrip('\n').split('|')
            known[cls] = (engine, 0 if proof == '-' else int(proof), note)
    said, scores, games = trainers(folder), load('build/corpus/rows.json'), load('build/pmod.json')
    if stray := set(known) - {g['cls'] for g in games}:
        sys.exit('not in PMod: ' + ', '.join(sorted(stray)))
    rows = []
    for g in games:
        cls = g['cls']
        text, base = said.get(cls, ('', ''))
        engine, proof, note = known.get(cls, ('', 0, ''))
        if not engine:
            engine = next((e for r, e in SAYS if re.search(r, text)), 'Lua' if base in ('LuaTrainer', 'HadesTrainer') else '')
        if not engine:
            sys.exit(f'{cls}: no engine known, add it to tools/matrix.txt')
        score = scores.get(cls) or scores.get(cls.removesuffix('Trainer'))
        rows.append((max(proof, 1 if score else 0), engine, g, score, note))
    rows.sort(key=lambda r: (-r[0], -(r[3][0] / r[3][1] if r[3] else 0), r[2]['game'].lower()))

    levels, engines = collections.Counter(r[0] for r in rows), collections.defaultdict(list)
    for r in rows:
        engines[r[1]].append(r)
    found, all_ = (sum(s[i] for s in scores.values()) for i in (0, 1))
    o = ['# PMod as a yardstick', '',
         '[PMod](https://github.com/itay2405/PMod) is a finished collection of trainers. It tells what cheats people really want in real games, and what it takes to make them. This table says what PCEngine is **proven** to do with the same games. It is written by `tools/matrix.py`; what was tried by hand stands in `tools/matrix.txt`.', '',
         f'**{len(rows)} games, {sum(r[2]["cheats"] for r in rows)} cheats in PMod.**', '',
         '| Proof | Meaning | Games |', '|---|---|--:|',
         f'| cheat made | from a number the player sees to a switch, its effect seen in the running game | {levels[5]} |',
         f'| effects seen | cheats PCEngine offered were switched on and did what they say | {levels[4]} |',
         f'| switched | offered cheats went on and off in the running game: nothing broke, saves unchanged. Whether each did what it says wasn\'t looked at | {levels[3]} |',
         f'| read live | classes and objects of the running game | {levels[2]} |',
         f'| names only | PCEngine\'s offers were compared with the trainer over the game\'s own list of names. No game ran | {levels[1]} |',
         f'| nothing yet | the reader for its engine may exist, but nothing was measured with this game | {levels[0]} |', '',
         f'**Offered** says for how many of a trainer\'s cheats PCEngine offers one by itself that touches the same field or function: {found} of {all_} in {len(scores)} games ({100 * found / all_:.0f}%). Three warnings: it compares names, not effects; the rules were written with these games in view, and the last honest measure on games nobody had looked at was 61%; and it leaves out cheats whose names couldn\'t be read from the trainer\'s source, so the numbers are smaller than PMod\'s own.', '',
         '## By engine', '', '| Engine | Games | Cheats in PMod | Proven live | Offered |', '|---|--:|--:|--:|--:|']
    for e, rs in sorted(engines.items(), key=lambda x: (-len(x[1]), x[0])):
        s = [r[3] for r in rs if r[3]]
        o.append(f'| {e} | {len(rs)} | {sum(r[2]["cheats"] for r in rs)} | {sum(r[0] >= 2 for r in rs)} | ' + (f'{100 * sum(x[0] for x in s) / sum(x[1] for x in s):.0f}% in {len(s)}' if s else '–') + ' |')
    o += ['', '## Game by game', '', '| Game | Exe | Engine | PMod was tried on | Cheats | Offered | Proof | Remarks |', '|---|---|---|---|--:|--:|---|---|']
    for proof, engine, g, s, note in rows:
        o.append('| ' + ' | '.join([g['game'], f"`{g['exe']}`", engine, g['tested'].replace('|', '/'), str(g['cheats']), f'{s[0]} of {s[1]}' if s else '–', MARK[proof], note]) + ' |')
    open(at('docs/COMPATIBILITY.md'), 'w', encoding='utf-8', newline='\n').write('\n'.join(o) + '\n')
    print(dict(sorted(levels.items(), reverse=True)))


if __name__ == '__main__':
    main(sys.argv[1])
