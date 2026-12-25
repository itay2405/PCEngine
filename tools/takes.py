# tools/takes.py: makes src/Library/takes.gz: what the functions of Windows and of C call their parameters, and names for some of their numbers.
# Read from the headers of the Windows SDK, which stay where they are: only the names are kept.
import re,glob,gzip,os,sys
root=sorted(glob.glob('C:/Program Files (x86)/Windows Kits/10/Include/10.*'))[-1]
um='winbase processthreadsapi memoryapi fileapi synchapi handleapi heapapi errhandlingapi debugapi libloaderapi profileapi sysinfoapi processenv threadpoolapiset threadpoollegacyapiset namedpipeapi consoleapi consoleapi2 consoleapi3 stringapiset winnls datetimeapi timezoneapi utilapiset interlockedapi ioapiset jobapi psapi tlhelp32 winuser wingdi winreg winsvc securitybaseapi wincrypt bcrypt shellapi shlobj_core shlwapi objbase combaseapi mmeapi timeapi joystickapi playsoundapi mmiscapi Xinput WinSock2 ws2tcpip winhttp WinInet d3d9 d3d11 d3d12 d3dcompiler dsound dinput xaudio2 dbghelp winver dwmapi hidsdi imm wow64apiset fibersapi realtimeapiset enclaveapi winternl minidumpapiset'.split()
files=[p for n in um for d in ('um','shared') for p in glob.glob(f'{root}/{d}/{n}.h')]+glob.glob(f'{root}/shared/dxgi*.h')+glob.glob(f'{root}/um/gl/GL.h')+glob.glob(f'{root}/ucrt/*.h')
crt=glob.glob('C:/Program Files/Microsoft Visual Studio/2022/*/VC/Tools/MSVC/*/include/vcruntime*.h'); files+=crt
def split(s):
    o=[];d=0;c=''
    for ch in s:
        if ch in '([{<': d+=1
        if ch in ')]}>': d-=1
        if ch==',' and d==0: o.append(c);c=''
        else: c+=ch
    return o+[c]
sal=re.compile(r'\b(_\w+_|__\w+)\s*(\((?:[^()]|\((?:[^()]|\([^()]*\))*\))*\))?')
takes={}
EIGHT=r'\b(LARGE_INTEGER|ULARGE_INTEGER|POINT|SIZE|POINTS|ULONGLONG|LONGLONG|DWORDLONG|DWORD64|ULONG64|LONG64|UINT64|INT64|uint64_t|int64_t|__int64|GLint64|GLuint64|REFERENCE_TIME|QWORD|TaskWorkItemPtr)\b'
def kind(t):
    # % a decimal number, # eight bytes: how a value is handed over depends on it
    if '*' in t or '&' in t: return ''
    if re.search(r'\b(double|DOUBLE|GLdouble|GLclampd|DATE)\b',t): return '%#'
    if re.search(r'\b(float|FLOAT|GLfloat|GLclampf)\b',t): return '%'
    return '#' if re.search(EIGHT,t) else ''
def add(name,args,how=''):
    a=[]
    for x in split(args):
        x=x.strip()
        if x in('...',): a.append('...'); continue
        x=re.sub(r'\b__(cdecl|stdcall|unaligned|ptr64|int64|int32|int16|int8)\b',lambda m:'long' if 'int' in m[1] else ' ',x)
        x=sal.sub(lambda m:m[0] if x.strip().endswith(m[0]) and not m[2] and not m[1].endswith('_') else ' ',x); x=re.sub(r'\b(OPTIONAL|IN|OUT|FAR|NEAR|CONST)\b',' ',x); x=re.sub(r'\[[^\]]*\]','',x); x=re.sub(r'=.*','',x).strip()
        if x.lower()=='void' or x=='': continue
        fp=re.search(r'\*\s*(\w+)\s*\)\s*\(',x); m=fp or re.search(r'(\w+)\s*$',x)
        n=m[1].strip('_') if m else ''
        if not fp and len(re.findall(r'\w+',x))<2: n=''
        a.append(('' if fp else kind(x[:m.start(1)] if m and n else x))+n)
    if name not in takes and (not a or any(a)): takes[name]=(how,a)
for f in files:
    t=open(f,encoding='latin-1').read(); t=re.sub(r'/\*.*?\*/',' ',t,flags=re.S); t=re.sub(r'//[^\n]*','',t); t=re.sub(r'\\\n',' ',t); t=re.sub(r'(?m)^\s*#.*$','',t)
    for m in re.finditer(r'(?:WINAPI|APIENTRY|WSAAPI|PASCAL|NTAPI|STDAPICALLTYPE|LWSTDAPI\w*\s*\(?[\w ]*\)?|STDAPI(?:_\s*\([^)]*\))?|IMAGEAPI|__cdecl|__stdcall|__CRTDECL|STDMETHODCALLTYPE|NTSYSAPI[^;(]*?|BCRYPT\w*|INTERNETAPI\w*)\s+(?:DECLSPEC_\w+\s+)?(\w+)\s*\(((?:[^();{}]|\((?:[^();{}]|\((?:[^();{}]|\([^();{}]*\))*\))*\))*)\)\s*(?:;|\{|const|\w+\s*;)',t): 
        before=t[max(0,m.start()-60):m.start()]; add(m[1],m[2],('' if 'ucrt' not in f and 'vcruntime' not in f else ';')+('~' if re.search(r'\b(double|float)\s*$',before) else ''))
# numbers that have names
want={'VK_':'winuser','PAGE_':'winnt','MEM_':'winnt','GENERIC_':'winnt','FILE_SHARE_':'winnt','WM_':'winuser','SW_':'winuser','SM_':'winuser','PROCESS_':'winnt'}
nums=[]
for pre,h in want.items():
    t=open(f'{root}/um/{h}.h',encoding='latin-1').read(); seen=set()
    for m in re.finditer(r'(?m)^\s*#define\s+('+pre+r'\w+)\s+\(?(0x[0-9A-Fa-f]+|\d+)L?\)?\s*(?:/[/*].*)?$',t):
        v=int(m[2],0)
        if v not in seen and not (pre=='MEM_' and v<0x1000) and not re.search('FIRST|LAST|_MAX$|MASK|_MIN$',m[1]): seen.add(v); nums.append(f'{m[1]}={v}')
    if pre=='VK_': nums+=[f'VK_{chr(c)}={c}' for c in list(range(48,58))+list(range(65,91))]
out='\n'.join(n+':'+how+','.join(a) for n,(how,a) in sorted(takes.items()))+'\n=\n'+'\n'.join(nums)
os.makedirs('src/Library',exist_ok=True); open('src/Library/takes.gz','wb').write(gzip.compress(out.encode(),9,mtime=0))
print(len(takes),'functions',len(nums),'numbers',os.path.getsize('src/Library/takes.gz'),'bytes')
for n in sys.argv[1:]: print(n,takes.get(n))
