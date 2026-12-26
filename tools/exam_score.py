"""Scores PCEngine's cheat finder against PMod's hand-made trainers: for each cheat, does one offered cheat touch a member the trainer uses?
usage: exam_score.py PMOD/src/Trainers build/corpus/games IDEAS [-v GAME]"""
import re,os,glob,sys,json,collections
T,G,I=sys.argv[1:4]; verbose=sys.argv[5:] if '-v' in sys.argv else []
MAKE=re.compile(r'\b(Toggle|Slider|Number|Button|Tune|Stat|Res|Give|Set|Count|Money|Points?|Amount|Edit|Flag|Speed|Val|Scale\w*|\w+)\(\s*\$?"([A-Z+][^"{}]{2,60})"\s*,')
ID=re.compile(r'[A-Za-z_]\w*'); STR=re.compile(r'"((?:[^"\\]|\\.)*)"')
bare=lambda x: re.sub(r'^<(.+)>k__BackingField$',r'\1',re.sub(r'^(get_|set_)(?=[A-Z])','',x))
class Names(set):
    """<HealthMax>k__BackingField in the trainer is HealthMax in a class list that says so"""
    def __contains__(self,x): return set.__contains__(self,x) or set.__contains__(self,bare(x))
def close(s,i):
    d=0; q=False
    while i<len(s):
        c=s[i]
        if q:
            if c=='\\': i+=1
            elif c=='"': q=False
        elif c=='"': q=True
        elif c in '([{': d+=1
        elif c in ')]}':
            d-=1
            if d==0: return i+1
        i+=1
    return i
def key(src,members):
    """cheat title -> names of the game's members it uses, through the trainer's own variables and helpers"""
    s=re.sub(r'(?m)//.*$','',src); live=s.find('override void Live'); s=s[:live] if live>0 else s
    s=re.sub(r'"((?:[^"\\]|\\.)*)"',lambda m: next((f'"{p}{m[1]}"' for p in glue if set.__contains__(members,p+m[1])),m[0]),s) if (glue:=set(re.findall(r'"(\w+_)"\s*\+',s))) else s # "Command_" + name, put together by a helper
    use=collections.defaultdict(set)
    # variables: x = Field(cls, "name"), Method(...), StaticAddress(...), and helpers: everything in their body
    for m in re.finditer(r'\b([A-Za-z_]\w*)(?:\["?(\w+)"?\])?\s*=(?!=|>)\s*([^;{}]*?\b(?:Field|Method|StaticAddress|Static|Prop|Fn|Func|Offset|F|M|At)\([^;]*?);',s): use[m[1]]|={x for x in STR.findall(m[3]) if x in members}
    for m in re.finditer(r'\b([A-Za-z_]\w*)\s*=\s*(?:Field|Method|StaticAddress|Static)\((?:[^()]|\([^()]*\))*\)',s): use[m[1]]|={x for x in STR.findall(m[0]) if x in members}
    body={}
    for m in re.finditer(r'(?m)^\s{8}(?!return|if|else|var |foreach|for )(?:[\w<>\[\],.?]+\s+)+(\w+)\s*(\([^\n]*?\))?\s*(=>|\{|$)',s):
        if m[1] in('Build','class'): continue
        j=m.end()
        if m[3]=='=>': e=s.find(';\n',j); e=e if e>0 else j
        else:
            k=s.find('{',m.start(3)); e=close(s,k) if 0<=k<j+12 else j
        body[m[1]]=s[j:e]
    def reach(t): # two helpers deep, level by level: the answer mustn't depend on which name is followed first
        o=set(); seen=set(); level=[t]
        for depth in range(3):
            o|={x for t in level for x in STR.findall(t) if x in members}|{y for t in level for x in STR.findall(t) for y in re.split(r'[^\w<>]+' if heard else r'[.>/ ]',x) if len(y)>3 and y in members}
            names={w for t in level for w in ID.findall(re.sub(STR,'',t))}; o|={x for w in names if w in use for x in use[w]}; level=[body[w] for w in sorted(names-seen) if w in body]; seen|=names
        return o
    i=s.find('void Build()'); b=s[i:] if i>0 else s; out={}
    for m in MAKE.finditer(b):
        if m[1] in('Category','Class','Field','Method','StaticAddress','Note','Log','Check','Find','Static','FindClass','Has','Exception','Call','Ask','Cheat','BadAddress') : continue
        e=close(b,m.start()+len(m[1])); out[m[2]]=reach(b[m.end():e])|({m[2]} if m[2] in members else set())
    return out
nav=re.compile(r'(?i)^(get_active|_?instance|.*instance>.*|player|_?player|playercontroller|pawn|owner|world|gamestate|transform|gameobject|get_\w*(instance|player|transform|current|main)\w*|main|current|update|start|awake|lateupdate|items|_items|_size|count|value|name|id|type|cheatmanager|controller|data|list|controllers?|character|inventory|stats)$')
LINE=re.compile(r'^  (?:fn (\S+?)\(|(?:static )?.+? (\S+?)(?:\(\d+| @0x))')
BODY=re.compile(r'(?i)^(fly through walls|fly(ing)? speed|save position|(teleport|go) to saved position|field of view|hide the hud|walk on air( \(lock height\))?|(raise|lower) height|(rise|lower) 10 m)$') # what the engine itself answers, in every Unity and Unreal game (src/Work/Bodies.cs)
skipped=[]; moved=0; tot=got=0; miss=collections.Counter(); rows=[]; allmiss=[]
for f in sorted(glob.glob(T+'/*.cs')):
    g=os.path.basename(f)[:-3]; p=f'{G}/{ {"Peak":"PEAK","Repo":"REPO"}.get(g,g)}.txt'
    if not os.path.exists(p): continue
    members=set(); heard='from its trainer' in open(p,encoding='utf-8').readline()
    for l in open(p,encoding='utf-8'):
        m=LINE.match(l)
        if m: members.add(m[1] or m[2])
    members|={bare(x) for x in members}; members=Names(members)
    k=key(open(f,encoding='utf-8-sig').read(),members); ideas=[l.rstrip('\n').split('\t') for l in open(f'{I}/{os.path.basename(p)}',encoding='utf-8')]
    if any(l.startswith('  fn ') for l in open(p,encoding='utf-8')): ideas+=[['','','','CharacterMovement.'+x,'','"'+x+'"','best'] for x in ('MaxWalkSpeed','JumpZVelocity','GravityScale','CustomTimeDilation','JumpMaxCount','AirControl')] # offered in every Unreal game once a body is there
    best=sum(1 for i in ideas if i[-1]=='best'); shown=set()
    low=lambda x: re.sub(r'^(get_|set_)|^<|>k__BackingField$|^m_|^_','',x).lower()
    offered=collections.defaultdict(list)
    for n,i in enumerate(ideas):
        for x in re.findall(r'"([^"]+)"',i[5]): offered[low(re.sub(r'\.(CurrentValue|BaseValue)$','',x).split('.')[-1])].append(n)
        if i[3]: offered[low(re.sub(r'\.(CurrentValue|BaseValue)$','',i[3]).split('.')[-1].split(' ')[0])].append(n)
    body=any(w in open(p,encoding='utf-8').read() for w in ('MonoBehaviour','\n  fn '))
    uses=collections.Counter(x for u in k.values() for x in u); common={x for x,n in uses.items() if n>=6 and n>.35*len(k)} # what most of a trainer's cheats pass through on their way: finding that finds none of them
    h=0; c=0; b=0; ml=[]; classes={re.split(r'[./+]',l.split(' ')[1])[-1] for l in open(p,encoding='utf-8') if l.startswith('class ')}
    for t,u in k.items():
        if (t in classes or t in members) and re.match(r'^[A-Z][A-Za-z]*[a-z][A-Z]\w*$',t): skipped.append(g+': '+t); continue # Field("BallMovement", ...) in a helper: the name of a class or a function, no cheat's title
        u={x for x in u if not nav.match(x)}
        if re.search(r'(?i)game speed|time scale|^slow',t): c+=1; h+=1; b+=1; continue # PCEngine changes the speed of every game
        if not u: continue
        u=u-common or u
        c+=1; by=any(low(x) in offered for x in u); extra=body and not by and bool(BODY.match(t)); moved+=extra
        if extra: h+=1; b+=1
        elif any(low(x) in offered for x in u): h+=1; b+=any(ideas[n][-1]=='best' for x in u for n in offered.get(low(x),()))
        else: ml.append((t,sorted(u)[:7]))
    if not c: continue
    tot+=c; got+=h; rows.append((h/c,g,h,c,best,b,len(ideas))); allmiss+= [(g,)+x for x in ml]
    if g in verbose or 'all' in verbose: print('==',g,h,'of',c); [print('   MISS',t,u) for t,u in ml]
LATER={"LiesOfP"} # joined after the set was drawn, and only to learn from: the set stays what it was
held=set() # until 2026-12-26 every third game was never looked into: 231 of 381, 60.6%, was the measure for games nothing was learned from. The owner wanted every cheat learned from, so there is none any more
for r in sorted(rows): print(f'{r[1]:26}{r[2]:3} of {r[3]:3}  {r[0]*100:3.0f}%   {r[5]} of them among the {r[4]} shown first, {r[6]} in all{"   (held back)" if r[1] in held else ""}') if '-q' not in sys.argv else None
for n,x in (('learned from',[r for r in rows if r[1] not in held]),('held back',[r for r in rows if r[1] in held])):
    if x: print(f'{n}: {len(x)} games, {sum(r[2] for r in x)} of {sum(r[3] for r in x)}, {100*sum(r[2] for r in x)/sum(r[3] for r in x):.1f}%, of those {100*sum(r[5] for r in x)/sum(r[3] for r in x):.1f}% among the {sum(r[4] for r in x)//len(x)} shown first; {sum(r[6] for r in x)//len(x)} in all')
print(f'ALL {len(rows)} games: {got} of {tot} cheats, {100*got/tot:.1f}%, {moved} of them only through the engine (fly, saved places, view)')
json.dump([m for m in allmiss if m[0] not in held],open('build/corpus/miss.json','w'))
json.dump({r[1]:[r[2],r[3]] for r in rows},open('build/corpus/rows.json','w'))
if 'all' in verbose: print('no titles, left out:',', '.join(skipped))
