"""Checks PCEngine's cheats in a real game you own, unattended: starts it without a window, copies its saves, plays a little by script,
lets PCEngine prove each cheat (on, does the game come by, off, did everything go back), closes the game and puts the saves back.
usage: python tools/live.py NAME [--keep]      NAME is a file in tools/live, see tools/live/README.md
Only for games played alone. It never runs while the game itself is already open."""
import functools, hashlib, json, os, re, shutil, subprocess, sys, time

print = functools.partial(print, flush=True)
HERE = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
PCE = os.path.join(HERE, 'build', 'dev', 'PCEngine.exe')
MANY = ('find', 'prove', 'saves')


def read(name):
    d = {k: [] for k in MANY} | {'args': '-batchmode -nographics', 'wait': '18', 'settle': '5', 'start': '', 'play': '', 'seconds': '4', 'most': '6'}
    for n, line in enumerate(open(os.path.join(HERE, 'tools', 'live', name + '.txt'), encoding='utf-8'), 1):
        line = line.strip()
        if not line or line[0] == '#':
            continue
        k, _, v = line.partition(' ')
        if k in MANY:
            d[k].append(v.strip())
        elif k in ('start', 'play'):
            d[k] += v.strip() + '\n'
        elif k in ('game', 'folder', 'exe', 'steam', 'args', 'registry', 'wait', 'settle', 'seconds', 'most'):
            d[k] = v.strip()
        else:
            sys.exit(f'{name}.txt line {n}: there is no word {k}')
    return d


def folder(name):
    """A game's folder in any of Steam's libraries, or the path itself."""
    if os.path.isabs(name):
        return name
    import winreg
    with winreg.OpenKey(winreg.HKEY_CURRENT_USER, r'Software\Valve\Steam') as k:
        steam = winreg.QueryValueEx(k, 'SteamPath')[0]
    libs = re.findall(r'"path"\s+"([^"]+)"', open(os.path.join(steam, 'steamapps', 'libraryfolders.vdf'), encoding='utf-8').read())
    for lib in libs:
        p = os.path.join(lib.replace('\\\\', '\\'), 'steamapps', 'common', name)
        if os.path.isdir(p):
            return p
    sys.exit(f'{name} is not installed in Steam here.')


def files(root):
    o = {}
    for d, _, fs in os.walk(root):
        for f in fs:
            if not f.lower().endswith('.log'):
                p = os.path.join(d, f)
                o[os.path.relpath(p, root)] = hashlib.sha256(open(p, 'rb').read()).hexdigest()
    return o


def restore(root, copy, before, left):
    """Everything as it was. What the test game wrote anew is moved out of the way, not deleted."""
    back = 0
    for f, h in files(root).items():
        if f not in before:
            to = os.path.join(left, f)
            os.makedirs(os.path.dirname(to), exist_ok=True)
            shutil.move(os.path.join(root, f), to)
            back += 1
    now = files(root)
    for f, h in before.items():
        if now.get(f) != h:
            os.makedirs(os.path.dirname(os.path.join(root, f)), exist_ok=True)
            shutil.copy2(os.path.join(copy, f), os.path.join(root, f))
            back += 1
    return back, files(root) == before


def back(u):
    """Saves and registry as they were before a check. True when that is so."""
    ok = True
    for root, copy, before, left in u['kept']:
        n, same = restore(root, copy, before, left)
        ok &= same
        print('saves:', 'as before' if n == 0 and same else f'{n} files put back, now as before' if same else 'NOT as before, the copy is in ' + copy)
    if u['reg'] and os.path.exists(u['reg']):
        ok &= subprocess.run(['reg', 'import', u['reg']], capture_output=True).returncode == 0
    return ok


def running(exe):
    return exe.lower() in subprocess.run(['tasklist', '/FO', 'CSV', '/NH'], capture_output=True, text=True, errors='replace').stdout.lower()


def main():
    name = sys.argv[1] if len(sys.argv) > 1 else ''
    if not name or name.startswith('-'):
        sys.exit(__doc__ + '\ngames: ' + ', '.join(sorted(f[:-4] for f in os.listdir(os.path.join(HERE, 'tools', 'live')) if f.endswith('.txt'))))
    d = read(name)
    where = folder(d['folder'])
    if running(os.path.basename(d['exe'])):
        sys.exit(d['exe'] + ' already runs: left alone.')
    home = os.path.join(HERE, 'build', 'live', name)
    data, copies, stamp = os.path.join(home, 'data'), os.path.join(home, 'saves'), time.strftime('%Y%m%d-%H%M%S')
    open_ = os.path.join(home, 'unfinished.json')
    shutil.rmtree(data, ignore_errors=True)  # nothing kept from the last time
    os.makedirs(data, exist_ok=True)
    if os.path.exists(open_):
        print('The last check was cut off. Putting its saves back first.')
        if not back(json.load(open(open_, encoding='utf-8'))):
            sys.exit('That did not work, so nothing is started.')
        os.remove(open_)
    open(os.path.join(data, 'agreed.txt'), 'w').write(time.ctime())

    def ask(tool, *a, t=60):
        try:
            r = subprocess.run([PCE, '--ask', tool, *a, '--data', data], capture_output=True, text=True, encoding='utf-8', errors='replace', timeout=t)
            return (r.stdout or r.stderr).strip()
        except subprocess.TimeoutExpired:
            return f'no answer in {t} s'

    # nothing is started before every save has a copy that was read back
    kept = []
    for i, s in enumerate(d['saves']):
        root = os.path.normpath(os.path.expandvars(s))
        if not os.path.isdir(root):
            print('no saves yet at', s)
            continue
        copy = os.path.join(copies, stamp, str(i))
        before = files(root)
        shutil.copytree(root, copy)
        if {f: h for f, h in files(copy).items()} != before:
            sys.exit(f'The saves changed while they were copied ({s}). Is something using them?')
        kept.append((root, copy, before, os.path.join(home, 'left', stamp, str(i))))
    reg = os.path.join(home, f'registry-{stamp}.reg')
    if 'registry' in d:
        subprocess.run(['reg', 'export', d['registry'], reg, '/y'], capture_output=True)

    # should this script be killed on the way, its next start puts the saves back first
    json.dump({'kept': kept, 'reg': reg if 'registry' in d else None}, open(open_, 'w', encoding='utf-8'))

    si = subprocess.STARTUPINFO()
    si.dwFlags |= subprocess.STARTF_USESHOWWINDOW
    env = dict(os.environ)
    if 'steam' in d:
        env |= {'SteamAppId': d['steam'], 'SteamGameId': d['steam']}
    log = os.path.join(home, 'player.log')
    p = subprocess.Popen([os.path.join(where, d['exe']), *d['args'].split(), *(['-logFile', log] if '-batchmode' in d['args'] else [])], cwd=os.path.dirname(os.path.join(where, d['exe'])), startupinfo=si, env=env, stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    out, ok, alive = [], True, True
    try:
        time.sleep(float(d['wait']))
        print(ask('attach', f'game={p.pid}', t=90).splitlines()[-1])
        if d['start']:
            for n in range(12):  # menus take their time
                t = ask('lua', 'text=' + d['start'])
                if not re.match(r'Line \d+: ', t):
                    break
                time.sleep(4)
            print('start:', t)
            time.sleep(float(d['settle']))
        if d['play']:
            print('play:', ask('script', 'do=write', 'name=Player', 'lua=true', 'on=true', 'text=' + d['play']))
        jobs = [['line=' + x] for x in d['prove']] + [['find=' + x, 'max=' + d['most']] for x in d['find']]
        for j in jobs:
            t = ask('cheats', 'do=prove', 'seconds=' + d['seconds'], *j, t=300)
            for w, title, line, says in re.findall(r'^([A-Z][^:\n]*): (.*?)   (.*)\n  (.*)$', t, re.M):
                out.append({'word': w, 'title': title, 'line': line, 'says': says})
                print(f'  {w:22} {line if title == "This line" else title + "   " + line}'[:170])
                if w in ("Can't start", "Doesn't go back"):
                    print('      ' + says)
            if not re.search(r'^([A-Z][^:\n]*): ', t, re.M):
                print('  ?', j[0], t[:200])
            if p.poll() is not None:
                alive = False
                print('  The game has ended by itself.')
                break
        if '--keep' in sys.argv and alive:
            input('The game is still open for you (its data folder: ' + data + '). Enter ends it.')
        if d['play']:
            ask('cheats', 'do=remove', 'name=Player')
    finally:
        print(ask('detach'))
        # the PCEngine that was started for this check, known by its folder, has let go and isn't needed any more
        subprocess.run(['powershell', '-NoProfile', '-Command', f"Get-CimInstance Win32_Process -Filter \"Name='PCEngine.exe'\" | Where-Object {{ $_.CommandLine -like '*{data}*' }} | ForEach-Object {{ Stop-Process $_.ProcessId -Force }}"], capture_output=True)
        if p.poll() is None:
            p.kill()
            p.wait(20)
        time.sleep(1.5)
        ok = back({'kept': kept, 'reg': reg if 'registry' in d else None})
        if ok:
            os.remove(open_)
    works, bad = sum(x['word'] in ('Works', 'In use') for x in out), sum(x['word'] == "Doesn't go back" for x in out)
    json.dump({'game': d.get('game', name), 'when': stamp, 'alive': alive, 'saves': ok, 'cheats': out}, open(os.path.join(home, 'result.json'), 'w', encoding='utf-8'), indent=1, ensure_ascii=False)
    print(f'\n{works} of {len(out)} cheats seen working, {len(out) - bad} of {len(out)} went back' + ('' if alive else ', but the game ended by itself'))
    if works and not bad and ok and alive:
        print(f"for tools/matrix.txt:  {d.get('game', name)}||4|{works} of {len(out)} offered cheats were seen working in the running game (`tools/live.py {name}`); everything went back")


main()
