// Memory laid out like one of Capcom's RE Engine games, so that PCEngine's reader can be tested without one: Re64.exe <67|69|71|81>.
// Record layouts from REFramework's shared/sdk (MIT, praydog). Types, fields and functions are put in a database the way each version packs them.
#include <windows.h>
#include <cstdio>
#include <cstdint>
#include <cstring>
#include <string>
#include <vector>
#include <map>
#include <deque>
#include <mutex>
#include <thread>
typedef uint8_t u8; typedef uint16_t u16; typedef uint32_t u32; typedef uint64_t u64;
static volatile int noise; static int version;

// ---- what the "game" does ----
struct Thread { int number; }; struct Info; struct Object { Info* info; int refs, pad; }; struct Vec3 { float x, y, z, w; };
struct Text : Object { int length; wchar_t text[40]; };
struct Hero : Object { float health; int gold; u8 guarded; u8 pad1[3]; int mood; Vec3 at; Text* title; Hero* target; int hits; };
struct Shared { Hero* instance; int best; }; static Shared shared;
#define FN __declspec(noinline) static
FN int TakeHit(Thread* t, Hero* h, int amount, float weak) { noise += t->number; if (h->guarded) return 0; int real = (int)(amount * weak); if (real < 1) real = 1; h->health -= real; h->hits++; if (h->health <= 0) { h->health = 0; h->target = nullptr; h->mood = 2; } return real; }
FN void Heal(Thread* t, Hero* h, float by) { noise += t->number; h->health += by; if (h->health > 100) h->health = 100; }
FN bool IsGuarded(Thread* t, Hero* h) { noise++; return h->guarded || h->mood == 1; }
FN Vec3* Where(Vec3* out, Thread* t, Hero* h, float ahead) { noise++; *out = { h->at.x + ahead, h->at.y, h->at.z, 1 }; return out; }
FN void Move(Thread* t, Hero* h, Vec3* to) { noise++; h->at = *to; }
FN Hero* Nearest(Thread* t, Hero* h, Hero* skip) { noise++; return h->target == skip ? nullptr : h->target; }
FN void FillA(Thread* t) { noise += t->number * 5; } FN void FillB(Thread* t) { noise += t->number * 9; } FN void FillC(Thread* t) { noise -= t->number; }
FN int Add(Thread* t, int a, int b) { noise += t->number; return a * 3 + b; }

// ---- the engine ----
struct Vm { u64 a[4]; void** statics; u64 b[5]; u8* tdb; Thread main; }; static Vm* vm; // the static table lies 30h before the database
__declspec(noinline) static Thread* Context(Vm* v, int which) { noise += which; return &v->main; }
template<int N> __declspec(noinline) static void Tick() { auto t = Context(vm, -1); noise += t->number * N; }
__declspec(noinline) static void Anchor() { noise = 1; }
__declspec(noinline) static void* Decode(int off) { return off ? (char*)&Anchor + off : nullptr; }
struct Info { u8* type; u64 rest[7]; };

static void Put(std::vector<u8>& b, size_t at, const void* v, size_t n) { if (b.size() < at + n) b.resize(at + n); memcpy(&b[at], v, n); }
struct Pack { u64 v = 0; int at = 0; Pack& operator()(u64 x, int bits) { v |= (x & ((1ull << bits) - 1)) << at; at += bits; return *this; } };
static std::vector<u8> strings(1), bytes(16), pars(12), consts; static std::map<std::string, u32> known;
static u32 S(const char* s) { auto& k = known[s]; if (!k) { k = (u32)strings.size(); strings.insert(strings.end(), s, s + strlen(s) + 1); } return k; }

struct FieldDef { const char* name; int type, offset, flags; long long value; }; struct ParamDef { const char* name; int type; }; struct MethodDef { const char* name; void* code; int back, flags; std::vector<ParamDef> takes; };
struct TypeDef { const char *space, *name; int parent, outer; bool value; int size; std::vector<FieldDef> fields; std::vector<MethodDef> methods; };
static std::vector<TypeDef> types(1); static int T(TypeDef t) { types.push_back(t); return (int)types.size() - 1; }
template<class V> static u8* Keep(const V& v) { auto p = (u8*)VirtualAlloc(nullptr, v.size() + 64, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE); memcpy(p, v.data(), v.size()); return p; }

int main(int argc, char** argv)
{
    version = argc > 1 ? atoi(argv[1]) : 81; bool v67 = version == 67, v69 = version == 69; const int Static = 0x10, Literal = 0x40; u32 start = v67 || v69 ? 0x10 : 0x10;
    int object = T({ "System", "Object", 0 }), number = T({ "System", "ValueType", object }), list = T({ "System", "Enum", number }), nothing = T({ "System", "Void", number, 0, true });
    int i32 = T({ "System", "Int32", number, 0, true, 4 }), f32 = T({ "System", "Single", number, 0, true, 4 }), yes = T({ "System", "Boolean", number, 0, true, 1 }); int text = T({ "System", "String", object, 0, false, 8, { { "_stringLength", i32, 0 } } });
    int vec = T({ "via", "vec3", number, 0, true, 16, { { "x", f32, 0 }, { "y", f32, 4 }, { "z", f32, 8 } } }); int hero = (int)types.size(), mood = hero + 1;
    #define O(f) (int)(offsetof(Hero, f) - 0x10)
    T({ "app", "PracticeHero", object, 0, false, 0x60, { { "Health", f32, O(health) }, { "<Gold>k__BackingField", i32, O(gold) }, { "Guarded", yes, O(guarded) }, { "Mood", mood, O(mood) }, { "Place", vec, O(at) }, { "Title", text, O(title) }, { "Target", hero, O(target) }, { "Hits", i32, O(hits) }, { "_Instance", hero, 0, Static }, { "Best", i32, 8, Static } },
        { { "TakeHit", TakeHit, i32, 0, { { "amount", i32 }, { "weak", f32 } } }, { "Heal", Heal, nothing, 0, { { "by", f32 } } }, { "IsGuarded", IsGuarded, yes }, { "Where", Where, vec, 0, { { "ahead", f32 } } }, { "Move", Move, nothing, 0, { { "to", vec } } }, { "Nearest", Nearest, hero, 0, { { "skip", hero } } }, { "Add", Add, i32, Static, { { "a", i32 }, { "b", i32 } } }, { "OnScream", nullptr, nothing, 0x400 } } });
    T({ "", "Mood", list, hero, true, 4, { { "value__", i32, 0 }, { "Calm", mood, 0, Static | Literal, 0 }, { "Brave", mood, 0, Static | Literal, 1 }, { "Beaten", mood, 0, Static | Literal, 2 } } }); int boss = T({ "app", "PracticeBoss", hero, 0, false, 0x60, {}, { { "Heal", Heal, nothing, 0, { { "by", f32 } } } } });
    static char names[60000][12]; void* some[] = { FillA, FillB, FillC }; for (int i = 0; i < 60000; i++) { sprintf(names[i], "Fill%d", i); T({ "app.filler", names[i], object, 0, false, 16, { { "x", i32, 0 } }, { { "A", some[i % 3], nothing }, { "B", some[i % 2], nothing } } }); } // real games have about this many

    std::vector<u8> ty, im(0x30), me, mi(12), fi, fm(12); int size = v67 ? 0x78 : version == 71 ? 0x48 : 0x50, nf = 0, nm = 0; std::vector<Info*> infos(types.size()); ty.reserve(types.size() * size); infos[0] = nullptr;
    for (int t = 0; t < (int)types.size(); t++)
    {
        auto& d = types[t]; std::vector<u8> r(size); auto Q = [&](int o, u64 v) { Put(r, o, &v, 8); }; auto D = [&](int o, u32 v) { Put(r, o, &v, 4); }; auto info = new Info[2](); if (d.value || !t) info = nullptr; else { *(int*)&info[0].rest[6] = start; info++; infos[t] = info; } u32 impl = t; int kind = d.value ? 5 : t == text ? 3 : 1;
        if (v67) { Q(0, Pack()(t, 17)(0, 13)(d.parent, 17)(d.outer, 17).v); if (t) { D(0x18, S(d.name)); D(0x1C, S(d.space)); } r[0x26] = (u8)kind; D(0x2C, d.size); D(0x38, (u32)Pack()(d.methods.size(), 12)(nm, 19).v); D(0x3C, (u32)Pack()(d.fields.size(), 12)(nf, 19).v); Q(0x70, (u64)info); }
        else if (v69) { Q(0, Pack()(t, 18)(d.parent, 18)(d.outer, 18)(0, 7)(kind, 3).v); Q(8, Pack()(0, 36)(impl, 18).v); D(0x28, nm); D(0x2C, nf); Q(0x48, (u64)info); }
        else { Q(0, Pack()(t, 19)(d.parent, 19)(d.outer, 19).v); Q(8, Pack()(0, 38)(impl, 18).v); Q(0x20, Pack()(0, 22)(nm, 22)(nf, version == 71 ? 19 : 20).v); D(0x2C, (u32)Pack()(0, 26)(kind, 3).v); Q(0x40, (u64)info); }
        Put(ty, (size_t)t * size, r.data(), size); memset(r.data(), 0, size); if (t && !v67) { u32 n[4] = { S(d.name), S(d.space), (u32)d.size, 0 }; Put(im, impl * 0x30ull, n, 16); u16 many = (u16)d.methods.size(); u32 f = v69 ? (u32)d.fields.size() : (u32)d.fields.size() << 1; Put(im, impl * 0x30ull + (v69 ? 0x12 : 0x18), &many, 2); Put(im, impl * 0x30ull + 0x14, &f, 4); u64 z = 0; Put(im, impl * 0x30ull + 0x28, &z, 8); }
        for (auto& f : d.fields)
        {
            u32 init = 0; if (f.flags & Literal) { int at = (int)bytes.size(); Put(bytes, at, &f.value, 8); init = (u32)consts.size() / 4; Put(consts, consts.size(), &at, 4); } else if (consts.empty()) consts.resize(4);
            if (v67) { std::vector<u8> x(0x18); u64 a = Pack()(t, 17)(f.type, 17).v; Put(x, 0, &a, 8); u32 b[] = { S(f.name), (u32)f.flags | init << 16, (u32)f.offset, 0 }; Put(x, 8, b, 16); Put(fi, nf * 0x18ull, x.data(), 0x18); }
            else { int k = (int)fm.size() / 12; u64 a = v69 ? Pack()(t, 18)(k, 20)(f.offset, 26).v : Pack()(t, 19)(k, 19)(f.type, 19)(init >> 10, 6).v; Put(fi, nf * 8ull, &a, 8); u32 b[] = { (u32)(v69 ? f.flags : f.flags << 1) << 16, v69 ? (u32)f.type | init << 18 : (u32)f.offset | init << 26, v69 ? S(f.name) | init >> 14 << 30 : S(f.name) | (init >> 6 & 15) << 28 }; Put(fm, k * 12ull, b, 12); }
            nf++;
        }
        for (auto& m : d.methods)
        {
            while (bytes.size() % 8) bytes.push_back(0); u32 at = (u32)bytes.size(); int n = (int)m.takes.size();
            if (v67) { for (auto& p : m.takes) { u64 x = Pack()(p.type, 17)(0, 16)(S(p.name), 31).v; Put(bytes, bytes.size(), &x, 8); } u64 r4[4] = { Pack()(t, 17)(0, 16)(n, 6)(0, 8)(m.back, 17).v, (u64)S(m.name) << 32, (u64)(u32)m.flags | (u64)at << 32, (u64)m.code }; Put(me, nm * 0x20ull, r4, 0x20); }
            else
            {
                auto Par = [&](const char* s, int type) { u32 k = (u32)pars.size() / 12, x[] = { 0, s ? S(s) : 0, (u32)type }; Put(pars, k * 12ull, x, 12); return k; }; std::vector<u32> l = { (u32)n, m.back == nothing ? 0 : Par(nullptr, m.back) }; for (auto& p : m.takes) l.push_back(Par(p.name, p.type)); Put(bytes, at, l.data(), l.size() * 4);
                u32 k = (u32)mi.size() / 12, x[] = { 0, (u32)m.flags, S(m.name) }; Put(mi, k * 12ull, x, 12); if (v69) { u64 a[] = { Pack()(t, 18)(k, 20)(at, 26).v, (u64)m.code }; Put(me, nm * 16ull, a, 16); } else { u32 a[] = { (u32)t | at << 19, k | at >> 13 << 19, m.code ? (u32)(int)((char*)m.code - (char*)&Anchor) : 0 }; Put(me, nm * 12ull, a, 12); }
            }
            nm++;
        }
    }
    std::vector<u32> h = { 0x424454, (u32)version }; u32 nt = (u32)types.size(), ni = (u32)im.size() / 0x30, np = (u32)pars.size() / 12, nc = (u32)consts.size() / 4; bytes.resize(bytes.size() + 16); std::vector<u8*> t;
    if (v67) { for (u32 x : { 1u, nt, (u32)nm, (u32)nf, 0u, 0u, 0u, 0u, 0u, nc, 0u, 0u, 0u, 0u, (u32)strings.size(), (u32)bytes.size() }) h.push_back(x); u8* none = nullptr; t = { none, Keep(ty), Keep(me), Keep(fi), none, none, none, Keep(consts), none, none, Keep(strings), Keep(bytes) }; for (int k = 0; k < 1; k++) t[7] = t[7]; }
    else { if (version == 81) h.insert(h.end(), { nt, 0, 0 }); else h.insert(h.end(), { 1, nt }); for (u32 x : { (u32)nm, (u32)nf, ni, (u32)fm.size() / 12, (u32)mi.size() / 12, 0u, 0u, 0u, np, 0u, nc, 0u, 0u, 0u, 0u, 0u, (u32)strings.size(), (u32)bytes.size() }) h.push_back(x); if (h.size() % 2) h.push_back(0); u8* none = nullptr; t = { none, Keep(ty), Keep(im), Keep(me), Keep(mi), Keep(fi), Keep(fm), none, none, none, Keep(pars), none, Keep(consts) }; if (!v69) t.push_back(none); t.push_back(none); t.push_back(Keep(strings)); t.push_back(Keep(bytes)); }
    std::vector<u8> head; Put(head, 0, h.data(), h.size() * 4); Put(head, head.size(), t.data(), t.size() * 8); head.resize(0x400); u8* base = v67 ? t[1] : t[1]; for (size_t x = 0; x < infos.size(); x++) if (infos[x]) infos[x]->type = base + x * size; memset(ty.data(), 0, ty.size());
    vm = (Vm*)VirtualAlloc(nullptr, 0x30000, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE); vm->tdb = Keep(head); vm->main.number = 1; vm->statics = (void**)calloc(types.size(), 8); vm->statics[hero] = &shared; Info *of[3] = { infos[hero], infos[boss], infos[text] };
    auto New = [&, of](int type, const wchar_t* name) { auto o = (Hero*)calloc(1, sizeof(Hero)); o->info = of[type == boss]; o->refs = 1; o->health = 100; o->gold = 250; o->at = { 10, 20, 30, 1 }; o->title = (Text*)calloc(1, sizeof(Text)); o->title->info = of[2]; o->title->refs = 1; o->title->length = (int)wcslen(name); wcscpy(o->title->text, name); return o; };
    memset(infos.data(), 0, infos.size() * 8); auto player = New(hero, L"Knight"), foe = New(boss, L"Ogre"); player->target = foe; foe->target = player; shared = { player, 7 }; if (!Decode(nm > 5 ? 16 : 0)) return 1;

    static std::mutex gate; static std::deque<std::string> asked; std::thread([] { char l[64]; while (fgets(l, 64, stdin)) { std::lock_guard<std::mutex> g(gate); asked.push_back(l); } _exit(0); }).detach(); puts("ready"); fflush(stdout);
    for (;;)
    {
        Tick<1>(); Tick<2>(); Tick<3>(); Tick<4>(); Tick<5>(); Tick<6>(); Tick<7>(); Tick<8>(); Tick<9>(); Tick<10>(); Tick<11>(); Tick<12>(); Tick<13>(); Tick<14>(); auto me = &vm->main; std::string l; { std::lock_guard<std::mutex> g(gate); if (!asked.empty()) { l = asked.front(); asked.pop_front(); } }
        IsGuarded(me, player); int real = 0; if (l[0] == 'h') { real = TakeHit(me, player, 10, 1.5f); Heal(me, foe, 1); Vec3 v; Where(&v, me, player, 1); Move(me, foe, &v); Nearest(me, player, foe); noise += Add(me, 1, 2); }
        if (!l.empty()) { printf("%g %d %d\n", player->health, player->hits, real); fflush(stdout); } Sleep(5);
    }
}
