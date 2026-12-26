"""Class lists for games that aren't installed, made of what PMod's trainers say about them: which class, which field, which function. Only what a trainer uses is in
them, so they show whether PCEngine knows the words, not whether it would find them among thousands. exam_heard.py PMOD/src/Trainers build/corpus/games OUT"""
import re,os,sys,glob,collections
T,G,O=sys.argv[1:4]; os.makedirs(O,exist_ok=True); have={os.path.basename(x)[:-4].lower() for x in glob.glob(G+'/*.txt')}
LIT=re.compile(r'"((?:[^"\\]|\\.)*)"'); good=re.compile(r'^<?[A-Za-z_][\w>]{1,60}$'); n=0
# what the scripts' short names stand for, as each trainer sets them up
SHORT={'Hades':{'h':'Hero'},'Balatro':{'g':'GAME','r':'current_round'},'Brotato':{'p':'Player','w':'Main','gun':'Weapon','e':'Enemy'},'HallsOfTorment':{'h':'HealthComponent','p':'Player','w':'World','eh':'EnemyHealth'},'DontStarveTogether':{'c':'components','p':'player','inst':'player'},'CookieClicker':{'g':'garden','M':'minigame'}}
CONST=re.compile(r'\b(\w+)\s*=\s*"([\w.+]+)"(?=[,;])')
WORDS=set('and or not if then else elseif end for in do while local function return true false nil null var let new this self func is None pairs ipairs tostring tonumber math string table type print len push length forEach call prototype Math Object require'.split())
def script(g,s,put):
    short=SHORT[g]; text='\n'.join(LIT.findall(s))+'\n'+'\n'.join(re.findall(r'@"((?:[^"]|"")*)"',s)); known=set()
    for m in re.finditer(r"\b(?:hook|wrap)\((?:([\w.]+)\s*,\s*)?'(\w+)'",text): put((m[1] or 'Globals').replace('.prototype','').split('.')[-1],f'System.Void {m[2]}(1: System.Int32 amount)'); known.add(m[2])
    for m in re.finditer(r"\b([A-Za-z_]\w*(?:\[[^\]\n]{1,20}\])?(?:[.:][A-Za-z_]\w*(?:\[[^\]\n]{1,20}\])?)+)\s*(\(|==|[-+*/~!<>]?=\s*(true|false)\b|[-+*]?=(?!=)\s*[^\s]*|<|>)?",text):
        p=re.split(r'[.:]',re.sub(r'\[[^\]]*\]','',m[1])); c,x=p[-2],p[-1]; c=short.get(c,c)
        if x in WORDS or len(x)<3 or c in('string','math','table','Math','JSON','console') or x in known: continue
        put(c,f'System.Void {x}('+('1: System.Int32 amount' if re.match('_?(set|add|take|spend|give|change|heal|damage|remove|increase|decrease|gain|earn|hurt|on)',x,re.I) else '0: ')+')' if m[2]=='(' else f'{"System.Boolean" if m[3] or re.match(r"(is|has|can|no)_|(is|has|can)[A-Z]",x) else "System.Int32"} {x} @0x10')
def kind(src,var,name):
    v=re.escape(var) if var else None; pat=[(r'(?:F32|Single|Float)','System.Single'),(r'(?:F64|Double)','System.Double'),(r'(?:U8|Bool|B)','System.Boolean'),(r'(?:I64|Long)','System.Int64'),(r'(?:I32|Int|I)','System.Int32'),(r'(?:ReadPtr|Ptr|Obj)','System.Object')]
    for p,t in pat:
        if v and re.search(r'\b'+p+r'\([^;\n]{0,60}?\b'+v+r'\b',src) or re.search(r'\b'+p+r'\("'+re.escape(name)+'"',src): return t
    if v and re.search(r'Write\([^;\n]{0,60}\b'+v+r'\b[^;\n]{0,12},\s*(?:\(byte\)|on \?|\(on)',src): return 'System.Boolean'
    if v and re.search(r'Write\([^;\n]{0,60}\b'+v+r'\b[^;\n]{0,12},\s*(?:\(float\)|[\d.]+f)',src): return 'System.Single'
    return 'System.Boolean' if re.match(r'^(m_|_)?(is|has|can|b[A-Z]|no|unlocked|enable|infinite|unlimited|god|in[A-Z])',name) else 'System.Int32'
for f in sorted(glob.glob(T+'/*.cs')):
    g=os.path.basename(f)[:-3]
    if g.lower() in have: continue
    s=re.sub(r'(?m)//.*$','',open(f,encoding='utf-8-sig').read()); live=s.find('override void Live'); s=s[:live] if live>0 else s
    names={}; out=collections.OrderedDict()
    for m in re.finditer(r'\b(\w+)\s*=\s*(?:UE\.Find|RE\.)?(?:Class|FindClass|Type)\(\s*"([\w.+/`]+)"',s): names[m[1]]=m[2]
    def put(c,l): out.setdefault(c,[]); l in out[c] or out[c].append(l)
    def cls(e): m=re.match(r'\s*(?:\w+\.)?(?:Class|FindClass|Type)\(\s*"([\w.+/`]+)"',e); return m[1] if m else names.get(e.strip()) or (e.strip().strip('"') if e.strip().startswith('"') else None)
    A=r'((?:\w+\.)?(?:Class|FindClass|Type)\([^()]*\)|"[\w.+/`]+"|\w+)'
    for m in re.finditer(r'(?:(\w+)(?:\["?\w*"?\])?\s*=\s*)?\b(Field|StaticAddress|Static|Method|StableMethod)\(\s*'+A+r'\s*,\s*([^,()]+)(?:,\s*(\d+))?',s):
        c=cls(m[3]); lit=re.match(r'\$?"([^"]+)"$',m[4].strip())
        if not c or re.search(r'^UnityEngine|^System\.',c): continue
        ns=[lit[1]] if lit else [x for x in LIT.findall(s[max(0,s.rfind('foreach',0,m.start())):m.start()]) if good.match(x)][:80] if s.rfind('foreach',0,m.start())>m.start()-3000 else []
        for x in ns:
            if not good.match(x): continue
            if 'Method' in m[2]:
                k=int(m[5] or 0); r='System.Boolean' if re.match(r'(get_)?(Is|Has|Can|Should|Try|is|can|has)[A-Z]',x) else 'System.Int32' if re.match(r'(get_|Get)',x) else 'System.Void'; put(c,f'{r} {x}({k}: '+', '.join(['System.Int32 amount']*k)+')')
            else: put(c,('static ' if 'Static' in m[2] else '')+f'{kind(s,m[1],x)} {x} @0x10')
    if g in SHORT: script(g,s,put)
    con=dict(CONST.findall(s)) # Terraria: F(Pl, "statLife")
    for m in re.finditer(r'(?:(\w+)\s*=\s*)?\b(F|S)\((\w+),\s*"(\w+)"\)',s):
        if m[3] in con: put(con[m[3]],('static ' if m[2]=='S' else '')+f'{kind(s,m[1],m[4])} {m[4]} @0x10')
    for m in re.finditer(r'\b(I|F|B|U8|W[IFB]?)\((\w+(?:\(\))?),\s*"([\w<>]+)"',s):
        if 'RE.' in s: put({'d':'PlayerSaveData','Data()':'PlayerSaveData'}.get(m[2],'PlayerManager'),f'{"System.Single" if m[1][-1]=="F" else "System.Boolean" if m[1][-1] in "B8" else "System.Int32"} {m[3]} @0x10')
    # Unreal and RE Engine: fields by name on an object whose class the trainer needn't know
    ue='UE.' in s or 'RE.' in s
    if ue:
        for m in re.finditer(r'\b(?:UE|RE)\.(At|Obj|Prop|Offset|Call|Field|Method|Get|Set|Bit|Flag)\(\s*([\w.()]+)\s*,\s*"([\w ]+)"',s):
            c='PlayerCharacter'; n_=m[3]
            if n_ in('PlayerState','Pawn','Controller','GameState','RootComponent','CharacterMovement','Instance'): continue
            put(c,f'System.Void {n_}('+('1: System.Int32 amount' if re.match('(BP[FE]_|K2_)?(Set|Add|Take|Spend|Give|Change|Heal|Remove|Increase|On)',n_) else '0: ')+')' if m[1] in('Call','Method') else f'{"System.Object" if m[1]=="Obj" else kind(s,None,n_)} {n_} @0x10')
    if not out or sum(map(len,out.values()))<4: print('nothing to learn from in',g); continue
    for c,l in out.items(): # said once as a number and once as a switch: a number
        num={x.split(' ')[-2] for x in l if re.match(r'(static )?System\.(Int|Sin|Dou)',x) and '@' in x}; l[:]=[x for x in l if not ('System.Boolean' in x and '@' in x and x.split(' ')[-2] in num)]; one=set(); l[:]=[x for x in l if (k:=re.split(r'[ (]',x.replace('static ',''))[1]) not in one and not one.add(k)]
    n+=1
    with open(f'{O}/{g}.txt','w',encoding='utf-8') as w:
        w.write('# '+g+', from its trainer\n')
        for c,l in out.items():
            c=c.replace('/','.').replace('+','.'); w.write(f'class {c} : MonoBehaviour [Assembly-CSharp]\n'); [w.write('  '+x+'\n') for x in l]
print(n,'games')
