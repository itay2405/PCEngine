// Larian's story engine by itself, for the self-test: loads the Osiris.dll and the compiled story of an installed game and plays the game's part.
// Osiris64.exe Osiris.dll story.div.osi     then on its input: x = what the heroes have now, t N = N turns of the server, q = end
#include <windows.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <string>
#include <map>
#include <vector>
struct Arg { Arg* next; union { int i; long long l; float f; const char* s; }; unsigned char type; };
struct Mapping { const char* name; unsigned id; int count; unsigned char* types; };
struct Functions { unsigned (*handle)(unsigned, unsigned, unsigned, unsigned); bool (*call)(unsigned, Arg*); bool (*query)(unsigned, Arg*); void (*error)(const char*); void (*assertion)(bool, const char*, bool); };
struct Allocator { virtual void* Take(size_t n, int); virtual void Give(void* p); virtual void* More(size_t n, int); virtual void Less(void* p); };
void* Allocator::Take(size_t n, int) { return calloc(1, n); } void Allocator::Give(void* p) { free(p); } void* Allocator::More(size_t n, int) { return calloc(1, n); } void Allocator::Less(void* p) { free(p); }

static const char* ASTARION = "S_Player_Astarion_c7c13742-bacd-460a-8f65-f864fe41f255"; static const char* GALE = "S_Player_Gale_ad9af97d-75da-406a-ae13-7071c563f604"; static const char* GOBLIN = "S_Goblin_11111111-2222-3333-4444-555555555555";
struct Hero { int hp = 30, most = 30, gold = 250, immortal = 0; std::string boosts; std::map<std::string, std::string> vars; float at[3] = { 12.5f, 20, -3.25f }; }; static std::map<std::string, Hero> heroes; static std::map<unsigned, std::string> names; static std::string last; static int calls;
static std::string Id(const char* s) { size_t n = s ? strlen(s) : 0; return n < 36 ? "" : std::string(s + n - 36); }
static Hero* Who(const char* s) { auto i = heroes.find(Id(s)); return i == heroes.end() ? nullptr : &i->second; }
static bool Call(unsigned id, Arg* a)
{
    auto& n = names[id]; calls++; last = n;
    if (n == "SetHitpoints") { auto h = Who(a->s); if (!h) return false; h->hp = a->next->i > h->most ? h->most : a->next->i; return true; }
    if (n == "AddGold") { auto h = Who(a->s); if (!h) return false; h->gold += a->next->i; return true; }
    if (n == "SetImmortal") { auto h = Who(a->s); if (!h) return false; h->immortal = a->next->i; return true; }
    if (n == "AddBoosts") { auto h = Who(a->s); if (!h) return false; h->boosts += std::string("[") + a->next->s + "]"; return true; }
    if (n == "RemoveBoosts") { auto h = Who(a->s); if (!h) return false; auto b = std::string("[") + a->next->s + "]"; auto at = h->boosts.find(b); if (at != std::string::npos) h->boosts.erase(at, b.size()); return true; }
    if (n == "SetVarString") { auto h = Who(a->s); if (!h) return false; h->vars[a->next->s] = a->next->next->s; return true; }
    if (n == "PartyAddGold") { if (!Who(a->s)) return false; heroes[Id(ASTARION)].gold += a->next->i; return true; }
    if (n == "ApplyDamage") { auto h = Who(a->s); if (!h) return false; h->hp -= a->next->i; return true; }
    if (n == "TeleportToPosition") { auto h = Who(a->s); if (!h) return false; a = a->next; for (int i = 0; i < 3; i++, a = a->next) h->at[i] = a->f; return true; }
    if (n == "SetHitpointsPercentage") { auto h = Who(a->s); if (!h) return false; h->hp = (int)(h->most * a->next->f / 100); return true; }
    return true;
}
// a text the game answers with is only lent: the next thing that happens writes over it
static char lent[4096]; static const char* Lent(const char* s) { return strcpy(lent, s); }
static bool Query(unsigned id, Arg* a)
{
    auto& n = names[id]; calls++; last = n;
    if (n == "GetHitpoints") { auto h = Who(a->s); if (!h) return false; a->next->i = h->hp; return true; }
    if (n == "GetMaxHitpoints") { auto h = Who(a->s); if (!h) return false; a->next->i = h->most; return true; }
    if (n == "IntegerSubtract") { a->next->next->i = a->i - a->next->i; return true; } if (n == "IntegerMax") { a->next->next->i = max(a->i, a->next->i); return true; } if (n == "IntegerMin") { a->next->next->i = min(a->i, a->next->i); return true; }
    if (n == "RealProduct") { a->next->next->f = a->f * a->next->f; return true; } if (n == "RealDivide") { a->next->next->f = a->f / a->next->f; return true; } if (n == "IntegerToReal") { a->next->f = (float)a->i; return true; } if (n == "RealToInteger") { a->next->i = (int)a->f; return true; }
    if (n == "GetGold") { auto h = Who(a->s); if (!h) return false; a->next->i = h->gold; return true; }
    if (n == "GetHostCharacter") { a->s = Lent(ASTARION); return true; }
    if (n == "GetPosition") { auto h = Who(a->s); if (!h) return false; a = a->next; for (int i = 0; i < 3; i++, a = a->next) a->f = h->at[i]; return true; }
    if (n == "GetReservedUserID") { a->next->i = 65537; return Who(a->s) != nullptr; } if (n == "GetCurrentCharacter") { a->next->s = GALE; return a->i == 65537; }
    if (n == "GetVarString") { auto h = Who(a->s); if (!h) return false; a->next->next->s = Lent(h->vars[a->next->s].c_str()); return true; } if (n == "IsEnemy") { a->next->next->i = 1; return true; }
    return false;
}
static unsigned Handle(unsigned kind, unsigned part, unsigned id, unsigned other) { return kind & 7 | (id & 0x1FFFF) << 3 | (part & 0xFF) << 20; }
static void Error(const char* s) { fprintf(stderr, "%s", s); } static void Assertion(bool ok, const char* s, bool) { if (!ok) fprintf(stderr, "assertion: %s\n", s); }

static LONG CALLBACK Down(EXCEPTION_POINTERS* e)
{
    auto r = e->ExceptionRecord; if (r->ExceptionCode != EXCEPTION_ACCESS_VIOLATION) return EXCEPTION_CONTINUE_SEARCH; char* m = (char*)GetModuleHandleW(L"Osiris.dll"); void* f[24]; int n = CaptureStackBackTrace(0, 24, f, nullptr);
    printf("exe %llX ", (long long)((char*)GetModuleHandleW(nullptr) - m)); printf("down at Osiris+%llX %s %llX last %s, from", (long long)((char*)r->ExceptionAddress - m), r->ExceptionInformation[0] ? "writing" : "reading", (long long)r->ExceptionInformation[1], last.c_str()); for (int i = 0; i < n; i++) printf(" %llX", (long long)((char*)f[i] - m)); printf("\n"); fflush(stdout); ExitProcess(3);
}

int wmain(int n, wchar_t** a)
{
    AddVectoredExceptionHandler(1, Down); setvbuf(stdout, nullptr, _IONBF, 0);
    if (n < 3) return 2; HMODULE m = LoadLibraryExW(a[1], nullptr, LOAD_WITH_ALTERED_SEARCH_PATH); if (!m) { printf("no library %lu\n", GetLastError()); return 1; }
#define F(ret, name, sym, ...) auto name = (ret (*)(__VA_ARGS__))GetProcAddress(m, sym); if (!name) { printf("no %s\n", sym); return 1; }
    F(void, Create, "?CreateOsirisObject@COsiris@@SAXPEAVIMemoryAllocator@@@Z", Allocator*) F(void*, Get, "?GetOsirisObject@COsiris@@SAPEAV1@XZ", void) F(void, Register, "?RegisterDIVFunctions@COsiris@@QEAAXPEAUTOsirisInitFunction@@@Z", void*, Functions*)
    F(void*, IoFile, "??0COsiSmartBufIOFile@@QEAA@PEB_W_N@Z", void*, const wchar_t*, bool) F(void*, Buf, "??0COsiSmartBuf@@QEAA@PEAVCOsiSmartBufIO@@_N_KE@Z", void*, void*, bool, size_t, unsigned char) F(bool, Load, "?Load@COsiris@@QEAA_NAEAVCOsiSmartBuf@@@Z", void*, void*)
    F(bool, Init, "?InitGame@COsiris@@QEAA_NXZ", void*) F(void, Maps, "?GetFunctionMappings@COsiris@@QEAAXPEAPEAUMappingInfo@@PEAI@Z", void*, Mapping**, unsigned*) F(int, Event, "?Event@COsiris@@QEAA?AW4ReturnCode@osi@@IPEAVCOsiArgumentDesc@@@Z", void*, unsigned, Arg*)
    static Allocator alloc; Create(&alloc); void* osi = Get(); static Functions fns = { Handle, Call, Query, Error, Assertion }; Register(osi, &fns); if (n > 3) { F(bool, Log, "?OpenLogFile@COsiris@@QEAA_NPEB_WH@Z", void*, const wchar_t*, int) Log(osi, a[3], 0xffff); } static char io[0x400], buf[0x4000]; IoFile(io, a[2], true); Buf(buf, io, true, 0x10000, 0);
    if (auto s = _wgetenv(L"OSIWAIT")) Sleep(_wtoi(s)); // the main menu, before a save is loaded
    if (!Load(osi, buf)) { F(const char*, Why, "?GetPersistenceError@COsiris@@QEBAPEBDXZ", void*) printf("the story isn't read: %s\n", Why(osi)); return 1; } Mapping* all; unsigned count; Maps(osi, &all, &count); unsigned text = 0; for (unsigned i = 0; i < count; i++) { names[all[i].id] = all[i].name; if (!strcmp(all[i].name, "TextEvent")) text = all[i].id; }
    heroes[Id(ASTARION)]; heroes[Id(GALE)].hp = 7; heroes[Id(GOBLIN)].hp = 12; bool ready = Init(osi); printf("ready %u functions %d\n", count, ready); fflush(stdout);
    HANDLE in = GetStdHandle(STD_INPUT_HANDLE); std::string line;
    for (;;)
    {   // the server thread: a story event now and then, and what the test asks
        memset(lent, 0, sizeof lent); strcpy(lent, "somebody else"); Arg t = {}; t.type = 4; t.s = "PracticeTick"; Event(osi, text, &t); Sleep(5); DWORD have = 0; if (!PeekNamedPipe(in, nullptr, 0, nullptr, &have, nullptr)) return 0; char c; DWORD got; if (!have) continue; if (!ReadFile(in, &c, 1, &got, nullptr) || !got) return 0; if (c == '\r') continue; if (c != '\n') { line += c; continue; }
        if (line == "q") return 0; if (line == "x") { for (auto& h : heroes) printf("%d %d %d %s| ", h.second.hp, h.second.gold, h.second.immortal, h.second.boosts.c_str()); printf("%d %s\n", calls, last.c_str()); fflush(stdout); } line.clear();
    }
}
