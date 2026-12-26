"""Makes the class lists the exam reads (build/corpus/games) out of dumps and decompiled sources. Private: they never leave this PC."""
import re,os,glob,sys,shutil
S=sys.argv[1]; R='build/corpus/raw/'; O='build/corpus/games/'
dumps={'EscapeTheBackrooms':['backrooms-dump2'],'BallXPit':['bxp-dump.cs'],'Kakarot':['dbz-dump'],'GolfWithYourFriends':['dec-golf.dump'],'OriDE':['dec-ori.dump'],'DeepRockGalactic':['drg-dump'],'FarFarWest':['ffw-dump'],'HighOnLife':['hol-dump','hol-dump2'],'MonsterTrain2':['mt2-dump'],'CodeVein':['pmod-cv-dump'],'Wuchang':['wu-dump','wu-dump2'],'RvThereYet':['rv-dump'],'Satisfactory':['satis-dump'],'SerpentsGaze':['sg-dump'],'Sifu':['sifu-dump'],'Subnautica2':['sn2-dump'],'Zomborg':['zomborg-dump']}
src={'ArtisanTD':'atd-src','CarMechanicSimulator2018':'cms-src cmsu-src','CloneDrone':'cd-src','HowToFish':'fish-src','Furi':'furi-src','HouseFlipper':'hf-src','Muck':'muck-src','MyFriendPedro':'pedro-src','RiskOfRain2':'ror-src','TerraTech':'tt-src','TrainValley':'tv-src','Ultrakill':'uk-src','Deathbulge':'','Silksong':'dec/silk','StickFight':'dec/StickFightTheGame','Deisim':'dec/Deisim'}
def path(n):
    for e in ('','.txt'):
        if os.path.exists(R+n+e): return R+n+e
for g,l in dumps.items():
    seen=set(); out=[]
    for n in l:
        for b in re.split(r'(?m)^(?=class )',open(path(n),encoding='utf-8',errors='replace').read()):
            h=b.split('\n',1)[0]
            if h and h not in seen: seen.add(h); out.append(b if b.endswith('\n') else b+'\n')
    open(O+g+'.txt','w',encoding='utf-8').writelines(out)
T={'int':'System.Int32','uint':'System.UInt32','float':'System.Single','double':'System.Double','bool':'System.Boolean','string':'System.String','long':'System.Int64','ulong':'System.UInt64','short':'System.Int16','ushort':'System.UInt16','byte':'System.Byte','void':'System.Void','object':'System.Object'}
ty=lambda t:T.get(t.strip(),re.sub(r'\s+','',t))
M=r'(?:(?:public|private|protected|internal|static|readonly|override|virtual|sealed|abstract|new|async|extern|unsafe|volatile|const)\s+)+'
cls=re.compile(r'^(\t*)(?:'+M+r')?(?:partial )?(class|struct|enum|interface) (\w+)(?:<[^>]*>)?(?: : ([\w.]+))?'); fld=re.compile(r'^(\t+)('+M+r')([\w.<>\[\], ?]+?) (@?\w+)(?: = .*|;)'); mth=re.compile(r'^(\t+)('+M+r')([\w.<>\[\], ?]+?) (\w+)\((.*?)\)(?: where.*)?$'); prp=re.compile(r'^(\t+)('+M+r')([\w.<>\[\], ?]+?) (\w+)(?: \{.*| =>.*)?$')
for g,ds in src.items():
    n=0
    if not ds: continue
    with open(O+g+'.txt','w',encoding='utf-8') as o:
        for d in ds.split():
            for f in glob.glob(f'{S}/{d}/**/*.cs',recursive=True):
                stack=[]; bodies={}; order=[]
                for l in open(f,encoding='utf-8-sig',errors='replace').read().split('\n'):
                    l=l.rstrip('\r'); ind=len(l)-len(l.lstrip('\t')); m=cls.match(l)
                    if m:
                        while stack and stack[-1][0]>=ind: stack.pop()
                        name='.'.join([x[1] for x in stack]+[m[3]]); stack.append((ind,m[3],m[2])); up='Enum' if m[2]=='enum' else m[4] or 'Object'; bodies[name]=[f'class {name} : {up}']; order.append(name); continue
                    if not stack or ind!=stack[-1][0]+1 or stack[-1][2]=='enum':
                        if stack and ind<=stack[-1][0] and l.strip()=='}': stack.pop()
                        continue
                    b=bodies['.'.join(x[1] for x in stack)]; q=mth.match(l)
                    if q:
                        ps=[p.split(' = ')[0].split() for p in re.split(r',(?![^<]*>)',q[5]) if p.strip()]; ps=[[x for x in p if x not in('ref','out','params','this','in')] for p in ps]
                        b.append(f"  {'static ' if 'static' in q[2] else ''}{ty(q[3])} {q[4]}({len(ps)}: {', '.join(ty(' '.join(p[:-1]))+' '+p[-1] for p in ps if len(p)>1)})"); continue
                    q=fld.match(l)
                    if q and '(' not in l.split('=')[0]: b.append(f"  {'static ' if 'static' in q[2] or 'const' in q[2] else ''}{ty(q[3])} {q[4]} @0x10"); continue
                    q=prp.match(l)
                    if q and q[3] not in('class','return'):
                        s='static ' if 'static' in q[2] else ''; b+= [f'  {s}{ty(q[3])} get_{q[4]}(0: )']+([f'  {s}System.Void set_{q[4]}(1: {ty(q[3])} value)',f'  {s}{ty(q[3])} <{q[4]}>k__BackingField @0x10'] if 'get;' in l else [])
                for k in order: o.write('\n'.join(bodies[k])+'\n'); n+=1
    print(g,n,end=' | ')
# Monster Hunter Rise, in the RE Engine's own way: "81645 snow.player.PlayerData : System.Object", then "    System.Int32 _vitalMax @8"
if path('mhr-dump'):
    out=[]; keep=False
    for l in open(path('mhr-dump'),encoding='utf-8',errors='replace'):
        m=re.match(r'\d+ ([\w.+`<>\[\],]+) : (\S*)',l)
        if m: keep=m[1].startswith('snow.') and '`' not in m[1] and '<' not in m[1]; keep and out.append(f'class {m[1]} : {m[2] or "System.Object"} [application]\n')
        elif keep and (f:=re.match(r'    (static )?(\S+) (\S+) @(\w+)',l)): out.append(f'  {f[1] or ""}{f[2]} {f[3]} @0x{f[4]}\n')
    open(O+'MonsterHunterRise.txt','w',encoding='utf-8').writelines(out)
