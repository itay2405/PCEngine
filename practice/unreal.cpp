// A program that lays out its memory the way Unreal Engine 5.1 does: name pool, object array, classes with properties and functions,
// thunks that unpack a call's values, and ProcessEvent running all the time on the first thread. Only for PCEngine's self-test.
#include <windows.h>
#include <cstdio>
#include <cstring>
#include <cstdint>
#include <string>
#include <map>
#include <mutex>
#include <deque>
#include <thread>
#include <vector>
#pragma optimize("", on)
typedef int64_t i64; typedef uint8_t u8;
struct FName { int at, number; };
struct Pool { void* lock; int block, cursor; u8* blocks[8192]; } pool;              // FNamePool
struct Item { void* object; int flags, cluster, serial, pad; };
struct Array { Item** chunks; void* pre; int max, num, maxChunks, numChunks; } objects; // FChunkedFixedUObjectArray

static FName N(const char* s)
{
    static std::map<std::string, int> have; auto f = have.find(s); if (f != have.end()) return { f->second, 0 };
    int len = (int)strlen(s), at = pool.cursor; *(uint16_t*)(pool.blocks[pool.block] + at) = (uint16_t)(len << 6); memcpy(pool.blocks[pool.block] + at + 2, s, len);
    pool.cursor = (at + 2 + len + 1) & ~1; int id = pool.block << 16 | at / 2; have[s] = id; return { id, 0 };
}
struct UObject { void** vt; int flags, index; struct UClass* cls; FName name; UObject* outer; };  // 28h
struct UField : UObject { UField* next; };                                                      // 30h
struct FFieldClass { FName name; };
struct FField { void* vt; FFieldClass* cls; void* owner; i64 isObject; FField* next; FName name; int flags, pad; int dim, size; uint64_t props; int rep, offset; u8 rest[0x28]; union { void* inner; u8 mask[8]; }; };
struct UStruct : UField { void* chain[2]; UStruct* super; UField* children; FField* first; int size, align; u8 script[0x50]; }; // B0h
struct Named { FName name; i64 value; }; struct UEnum : UField { wchar_t* cpp; int cppNum, cppMax; Named* names; int num, max; }; static_assert(offsetof(UEnum, names) == 0x40, "layout");
struct UClass : UStruct { u8 more[0x180]; };
struct FFrame { void* vt; void* out; struct UFunction* node; UObject* object; u8* code; u8* locals; FField* recent; u8* recentAt; u8* params; };
typedef void (*Thunk)(UObject*, FFrame&, void*);
struct UFunction : UStruct { unsigned func; u8 count, pad; uint16_t bytes, answer, rpc[2]; u8 gap[0x1a]; Thunk code; u8 tail[0x20]; };
static_assert(offsetof(FField, offset) == 0x4C && offsetof(FField, inner) == 0x78 && sizeof(UStruct) == 0xB0 && offsetof(UFunction, code) == 0xD8, "layout");

static void* table[0x120]; static UObject* package;
template <class T> static T* New(UClass* c, const char* name, int size = sizeof(T), int flags = 0)
{
    auto o = (T*)calloc(1, size + 16); o->vt = table; o->flags = flags; o->index = objects.num; o->cls = c; o->name = N(name); o->outer = package; objects.chunks[0][objects.num++] = { o, 0, 0, 0, 0 }; return o;
}
static UClass *ClassClass, *ObjectClass, *FunctionClass, *StructClass;
static UClass* Class(const char* name, UClass* super, int size, UClass* kind = nullptr) { auto c = New<UClass>(kind ? kind : ClassClass, name); c->super = super; c->size = size; if (!kind) New<UObject>(c, (std::string("Default__") + name).c_str(), size, 0x10); return c; }
static FField* Prop(UStruct* owner, const char* type, const char* name, int offset, int size, void* inner = nullptr, uint64_t props = 0)
{
    static std::map<std::string, FFieldClass*> kinds; auto& k = kinds[type]; if (!k) k = new FFieldClass{ N(type) };
    auto f = (FField*)calloc(1, sizeof(FField) + 0x20); f->vt = table; f->cls = k; f->owner = owner; f->name = N(name); f->dim = 1; f->size = size; f->offset = offset; f->props = props; f->inner = inner; auto at = &owner->first; while (*at) at = &(*at)->next; *at = f; return f;
}
static FField* Inside(FField* list, int nth, const char* type, int size, void* inner = nullptr) { UStruct none{}; auto f = Prop(&none, type, "Inner", 0, size, inner); f->owner = list; (&list->inner)[nth] = f; return f; }
static UFunction* Func(UClass* owner, const char* name, Thunk code, unsigned flags)
{
    auto f = New<UFunction>(FunctionClass, name); f->outer = owner; f->func = flags; f->code = code; auto at = &owner->children; while (*at) at = &(*at)->next; *at = f; return f;
}
static void Takes(UFunction* f, const char* type, const char* name, int size, void* inner = nullptr, uint64_t props = 0)
{
    int at = (f->bytes + (size > 8 ? 8 : size) - 1) & ~((size > 8 ? 8 : size) - 1); auto p = Prop(f, type, name, at, size, inner, props | 0x80); if (!strcmp(type, "BoolProperty")) { p->mask[0] = 1; p->mask[1] = 0; p->mask[2] = 1; p->mask[3] = 0xFF; } f->bytes = (uint16_t)(at + size); f->count++; if (props & 0x400) f->answer = (uint16_t)at;
}

struct Vector { double x, y, z; }; struct FString { wchar_t* text; int num, max; };
struct TArray { void* data; int num, max; }; struct TMap { TArray pairs; unsigned used[4]; unsigned* wide; int bits, room; int gap, gaps; u8 hash[0x18]; }; struct Pair { u8 key; float value; int next, slot; }; struct Priced { FString key; int value; int next, slot; }; struct Words_ { void* code; int uses, more; FString* shown; void* rest[2]; }; struct FText { Words_* data; void* counter; unsigned flags; }; static_assert(sizeof(TMap) == 0x50, "layout");
struct Entry { int extra; u8 kind; int value; }; // a stat among others in one list
struct Hero : UObject // 28h: PrimaryActorTick, 40h: controller
{
    u8 tick[0x18]; UObject* controller; float health; int gold; u8 guarded : 1, angry : 1; u8 pad[7]; Vector at; FString title; Hero* target; int hits; float clock; int stamina; u8 mood; FName tag; TArray bag, way; TMap stats; FText label; TArray words; TMap prices, found; TArray sheet;
    __declspec(noinline) int TakeHit(int amount, float weak); __declspec(noinline) void Heal(double by); __declspec(noinline) bool IsGuarded(); __declspec(noinline) void Rename(FString& to); __declspec(noinline) Vector Where(float ahead); __declspec(noinline) Hero* Nearest(Hero* skip); __declspec(noinline) bool RestoreMaxStat(u8 stat);
};
static volatile int noise;
int Hero::TakeHit(int amount, float weak) { if (guarded) return 0; int real = (int)(amount * weak); if (real < 1) real = 1; health -= real; hits++; if (health <= 0) { health = 0; target = nullptr; noise++; } return real; }
void Hero::Heal(double by) { health += (float)by; if (health > 100) health = 100; noise++; }
bool Hero::IsGuarded() { noise++; return guarded || health <= 0; }
void Hero::Rename(FString& to) { wcsncpy(title.text, to.text, 31); title.num = (int)wcslen(title.text) + 1; noise++; }
Vector Hero::Where(float ahead) { noise++; return { at.x + ahead, at.y, at.z }; }
bool Hero::RestoreMaxStat(u8 stat) { noise++; if (stat == 1) health = 100; else if (stat == 3) stamina = 80; else return false; return true; }
Hero* Hero::Nearest(Hero* skip) { noise++; return target == skip ? nullptr : target; }
__declspec(noinline) static int Add(int a, int b) { noise++; return a * 3 + b; }

__declspec(noinline) static void Step(FFrame& s, void* into, int size) { s.locals += (s.locals - s.params) % size ? size - (s.locals - s.params) % size : 0; memcpy(into, s.locals, size); s.locals += size; noise++; }
#define DONE s.code += s.code != nullptr
static void execTakeHit(UObject* o, FFrame& s, void* r) { int a; float w; Step(s, &a, 4); Step(s, &w, 4); DONE; *(int*)r = ((Hero*)o)->TakeHit(a, w); }
static void execHeal(UObject* o, FFrame& s, void* r) { double a; Step(s, &a, 8); DONE; ((Hero*)o)->Heal(a); }
static void execIsGuarded(UObject* o, FFrame& s, void* r) { DONE; *(bool*)r = ((Hero*)o)->IsGuarded(); }
static void execRename(UObject* o, FFrame& s, void* r) { FString t; memcpy(&t, s.locals, 16); s.locals += 16; DONE; ((Hero*)o)->Rename(t); }
static void execWhere(UObject* o, FFrame& s, void* r) { float a; Step(s, &a, 4); DONE; *(Vector*)r = ((Hero*)o)->Where(a); }
static void execNearest(UObject* o, FFrame& s, void* r) { Hero* a; Step(s, &a, 8); DONE; *(Hero**)r = ((Hero*)o)->Nearest(a); }
static void execRestore(UObject* o, FFrame& s, void* r) { u8 a; Step(s, &a, 1); DONE; *(bool*)r = ((Hero*)o)->RestoreMaxStat(a); }
static void execAdd(UObject* o, FFrame& s, void* r) { int a, b; Step(s, &a, 4); Step(s, &b, 4); DONE; *(int*)r = Add(a, b); }
static void execGold(UObject* o, FFrame& s, void* r) { DONE; *(int*)r = ((Hero*)o)->gold; } // written into the thunk, as the compiler often does

// ---- what was drawn in Blueprints: the engine's own small instructions, only those the practice functions need ----
struct Script { u8* code; int num, max; }; static Script& ScriptOf(UStruct* f) { return *(Script*)f->script; }
template <class T> static T Take(u8*& c) { T v; memcpy(&v, c, sizeof(T)); c += sizeof(T); return v; }
static u8* Place(UObject* o, u8* locals, u8*& c) { u8 op = *c++; auto f = Take<FField*>(c); return (op == 1 ? (u8*)o : locals) + f->offset; }
static void Eval(UObject* o, u8* locals, u8*& c, u8* into)
{
    u8 op = *c; switch (op)
    {
    case 0x00: case 0x01: case 0x48: { u8* p = c + 1; int size = Take<FField*>(p)->size; memcpy(into, Place(o, locals, c), size); return; }
    case 0x1D: case 0x1E: c++; *(int*)into = Take<int>(c); return; case 0x24: c++; *into = *c++; return; case 0x25: case 0x26: c++; *(int*)into = op - 0x25; return; case 0x27: case 0x28: c++; *into = op == 0x27; return;
    case 0x1F: { c++; int n = (int)strlen((char*)c) + 1; auto t = (wchar_t*)calloc(n, 2); for (int i = 0; i < n; i++) t[i] = c[i]; c += n; *(FString*)into = { t, n, n }; return; }
    case 0x34: { c++; int n = (int)wcslen((wchar_t*)c) + 1; auto t = (wchar_t*)calloc(n, 2); memcpy(t, c, n * 2); c += n * 2; *(FString*)into = { t, n, n }; return; }
    case 0x1C: case 0x46: case 0x68:
    {
        c++; auto f = Take<UFunction*>(c); u8 params[128] = {}; for (auto p = f->first; p; p = p->next) if (p->props & 0x80 && !(p->props & 0x400)) Eval(o, locals, c, params + p->offset); c++; /* EndFunctionParms */
        u8 back[64] = {}; FFrame s = {}; s.node = f; s.object = o; s.params = s.locals = params; f->code(o, s, back); if (into) for (auto p = f->first; p; p = p->next) if (p->props & 0x400) memcpy(into, back, p->size); return;
    }
    default: printf("unknown instruction %02X\n", op); fflush(stdout); _exit(3);
    }
}
static void ProcessInternal(UObject* o, FFrame& s, void* r)
{
    DONE; auto f = s.node; u8* base = ScriptOf(f).code; if (!base) return; u8 locals[256] = {}; memcpy(locals, s.params, f->bytes); u8* c = base; for (;;)
    {
        u8 op = *c; if (op == 0x53) break; if (op == 0x04) { c++; if (*c != 0x0B) Eval(o, locals, c, locals + f->answer); break; } if (op == 0x06) { c++; c = base + Take<int>(c); continue; }
        if (op == 0x07) { c++; int to = Take<int>(c); u8 yes[64] = {}; Eval(o, locals, c, yes); if (!yes[0]) c = base + to; continue; }
        if (op == 0x0F || op == 0x14) { c++; if (op == 0x0F) Take<void*>(c); u8* p = c + 1; int size = Take<FField*>(p)->size; u8* at = Place(o, locals, c); u8 v[64] = {}; Eval(o, locals, c, v); memcpy(at, v, size); continue; }
        Eval(o, locals, c, nullptr);
    }
    memcpy(s.params, locals, f->bytes);
}
struct Code
{
    std::vector<u8> b; Code& op(u8 v) { b.push_back(v); return *this; } template <class T> Code& put(T v) { auto p = (u8*)&v; b.insert(b.end(), p, p + sizeof(T)); return *this; } Code& var(u8 kind, FField* f) { return op(kind).put(f); } Code& num(int v) { return v == 0 || v == 1 ? op((u8)(0x25 + v)) : op(0x1D).put(v); }
    Code& let(u8 kind, FField* f) { return op(0x0F).put(f).var(kind, f); } Code& call(u8 kind, UFunction* f) { return op(kind).put(f); } Code& text(const char* t) { op(0x1F); while (*t) op((u8)*t++); return op(0); } int hole(u8 kind) { op(kind).put(0); return (int)b.size() - 4; } void fill(int at) { int to = (int)b.size(); memcpy(&b[at], &to, 4); }
    void into(UFunction* f) { op(0x04).op(0x0B).op(0x53); auto c = (u8*)malloc(b.size()); memcpy(c, b.data(), b.size()); ScriptOf(f) = { c, (int)b.size(), (int)b.size() }; }
};
#define SUM(name, type, what) static void exec##name(UObject*, FFrame& s, void* r) { int a, b; Step(s, &a, 4); Step(s, &b, 4); DONE; *(type*)r = what; }
SUM(Plus, int, a + b) SUM(Minus, int, a - b) SUM(Times, int, a * b) SUM(More, bool, a > b) SUM(Less, bool, a < b) SUM(Same, bool, a == b)

__declspec(noinline) static void ProcessEvent(UObject* o, UFunction* f, u8* params)
{
    if (o->flags & 0x8000) return; if (!(f->func & 0x400)) noise++; // Blueprint functions go another way
    FFrame s = {}; s.node = f; s.object = o; s.params = s.locals = params; f->code(o, s, params + f->answer);
}
__declspec(noinline) static void Other(UObject* o) { noise += o->index; }

int main()
{
    pool.blocks[0] = (u8*)calloc(1, 0x20000); pool.blocks[1] = (u8*)calloc(1, 0x20000); N("None"); pool.block = 1; pool.cursor = 0;
    objects.max = 0x20000; objects.maxChunks = 2; objects.numChunks = 1; objects.chunks = (Item**)calloc(2, 8); objects.chunks[0] = (Item*)calloc(0x10000, sizeof(Item)); for (auto& t : table) t = (void*)Other; table[0x4C] = (void*)ProcessEvent;
    ClassClass = New<UClass>(nullptr, "Class"); ClassClass->cls = ClassClass; ObjectClass = New<UClass>(ClassClass, "Object"); package = nullptr; package = New<UObject>(ObjectClass, "/Script/CoreUObject"); FunctionClass = Class("Function", ObjectClass, 0x100); StructClass = Class("ScriptStruct", ObjectClass, 0xC0);
    auto vec = Class("Vector", nullptr, 24, StructClass); Prop(vec, "DoubleProperty", "X", 0, 8); Prop(vec, "DoubleProperty", "Y", 8, 8); Prop(vec, "DoubleProperty", "Z", 16, 8); auto tick = Class("ActorTickFunction", nullptr, 0x18, StructClass);
    package = nullptr; package = New<UObject>(ObjectClass, "/Script/Engine"); auto actor = Class("Actor", ObjectClass, 0x40); Prop(actor, "StructProperty", "PrimaryActorTick", 0x28, 0x18, tick); auto controllerClass = Class("PlayerController", actor, 0x48); auto pawn = Class("Pawn", actor, sizeof(Hero)); Prop(pawn, "FloatProperty", "CustomTimeDilation", offsetof(Hero, clock), 4); Prop(pawn, "ObjectProperty", "Controller", 0x40, 8, controllerClass); Prop(controllerClass, "ObjectProperty", "Pawn", 0x40, 8, pawn);
    package = nullptr; package = New<UObject>(ObjectClass, "/Script/Practice"); auto hero = Class("PracticeHero", pawn, sizeof(Hero)); auto EnumClass = Class("Enum", ObjectClass, sizeof(UEnum)); auto stats = New<UEnum>(EnumClass, "EPracticeStat"); const char* stat[] = { "None", "E_HEALTH_CURRENT", "E_HEALTH_MAX", "E_STAMINA_CURRENT", "E_STAMINA_MAX", "E_POISON_CURRENT", "E_POISON_MAX", "EPracticeStat_MAX" }; stats->names = new Named[8]; stats->num = stats->max = 8; for (int i = 0; i < 8; i++) stats->names[i] = { N((std::string("EPracticeStat::") + stat[i]).c_str()), i };
    Prop(hero, "ByteProperty", "Mood", offsetof(Hero, mood), 1, stats); Prop(hero, "NameProperty", "Tag", offsetof(Hero, tag), 8); Prop(hero, "IntProperty", "Stamina", offsetof(Hero, stamina), 4); Prop(hero, "FloatProperty", "Health", offsetof(Hero, health), 4); Prop(hero, "IntProperty", "Gold", offsetof(Hero, gold), 4); int bits = offsetof(Hero, gold) + 4;
    Inside(Prop(hero, "ArrayProperty", "Bag", offsetof(Hero, bag), 16), 0, "IntProperty", 4); Inside(Prop(hero, "ArrayProperty", "Way", offsetof(Hero, way), 16), 0, "StructProperty", 24, vec); auto map = Prop(hero, "MapProperty", "Stats", offsetof(Hero, stats), 0x50); Inside(map, 0, "ByteProperty", 1, stats); Inside(map, 1, "FloatProperty", 4);
    { auto base = Class("PracticeStatBase", nullptr, 12, StructClass); Prop(base, "ByteProperty", "StatType", offsetof(Entry, kind), 1, stats); Prop(base, "IntProperty", "Value", offsetof(Entry, value), 4); auto row = Class("PracticeStatRow", base, 12, StructClass); Prop(row, "IntProperty", "Extra", 0, 4); Inside(Prop(hero, "ArrayProperty", "Sheet", offsetof(Hero, sheet), 16), 0, "StructProperty", 12, row); }
    Prop(hero, "TextProperty", "Label", offsetof(Hero, label), sizeof(FText)); Inside(Prop(hero, "ArrayProperty", "Words", offsetof(Hero, words), 16), 0, "StrProperty", 16); auto costs = Prop(hero, "MapProperty", "Prices", offsetof(Hero, prices), 0x50); Inside(costs, 0, "StrProperty", 16); Inside(costs, 1, "IntProperty", 4); Inside(Prop(hero, "SetProperty", "Found", offsetof(Hero, found), 0x50), 0, "NameProperty", 8);
    for (int b = 0; b < 2; b++) { auto p = Prop(hero, "BoolProperty", b ? "bAngry" : "bGuarded", bits, 1); p->mask[0] = 1; p->mask[1] = 0; p->mask[2] = p->mask[3] = (u8)(1 << b); }
    Prop(hero, "StructProperty", "Place", offsetof(Hero, at), 24, vec); Prop(hero, "StrProperty", "Title", offsetof(Hero, title), 16); Prop(hero, "ObjectProperty", "Target", offsetof(Hero, target), 8, hero); Prop(hero, "IntProperty", "Hits", offsetof(Hero, hits), 4);
    const uint64_t Out = 0x100, Answer = 0x580; auto f = Func(hero, "TakeHit", execTakeHit, 0x4020400); Takes(f, "IntProperty", "Amount", 4); Takes(f, "FloatProperty", "Weak", 4); Takes(f, "IntProperty", "ReturnValue", 4, nullptr, Answer);
    f = Func(hero, "Heal", execHeal, 0x4020400); Takes(f, "DoubleProperty", "By", 8); f = Func(hero, "IsGuarded", execIsGuarded, 0x14020400); Takes(f, "BoolProperty", "ReturnValue", 1, nullptr, Answer); auto look = f; f = Func(hero, "Rename", execRename, 0x4020400); Takes(f, "StrProperty", "NewTitle", 16, nullptr, 0x8000000 | Out | 2);
    f = Func(hero, "Where", execWhere, 0x4820400); Takes(f, "FloatProperty", "Ahead", 4); Takes(f, "StructProperty", "ReturnValue", 24, vec, Answer); f = Func(hero, "Nearest", execNearest, 0x4020400); Takes(f, "ObjectProperty", "Skip", 8, hero); Takes(f, "ObjectProperty", "ReturnValue", 8, hero, Answer);
    f = Func(hero, "GetGold", execGold, 0x14020400); Takes(f, "IntProperty", "ReturnValue", 4, nullptr, Answer); f = Func(hero, "RestoreMaxStat", execRestore, 0x4020400); Takes(f, "ByteProperty", "Stat", 1, stats); Takes(f, "BoolProperty", "ReturnValue", 1, nullptr, Answer); auto scream = Func(hero, "OnScream", ProcessInternal, 0x8020800); auto lib = Class("PracticeLibrary", ObjectClass, 0x28); f = Func(lib, "Add", execAdd, 0x4022400); Takes(f, "IntProperty", "A", 4); Takes(f, "IntProperty", "B", 4); Takes(f, "IntProperty", "ReturnValue", 4, nullptr, Answer);
    package = nullptr; package = New<UObject>(ObjectClass, "/Script/Engine"); auto math = Class("KismetMathLibrary", ObjectClass, 0x28); auto sum = [&](const char* name, Thunk code, bool ask) { auto f = Func(math, name, code, 0x14022401); Takes(f, "IntProperty", "A", 4); Takes(f, "IntProperty", "B", 4); if (ask) Takes(f, "BoolProperty", "ReturnValue", 1, nullptr, Answer); else Takes(f, "IntProperty", "ReturnValue", 4, nullptr, Answer); return f; };
    auto plus = sum("Add_IntInt", execPlus, false), minus = sum("Subtract_IntInt", execMinus, false), times = sum("Multiply_IntInt", execTimes, false), more = sum("Greater_IntInt", execMore, true), less = sum("Less_IntInt", execLess, true); sum("EqualEqual_IntInt", execSame, true);
    auto of = [](UStruct* s, const char* n) { auto f = s->first; while (f->name.at != N(n).at) f = f->next; return f; }; auto called = [](UStruct* s, const char* n) { UField* f = s->children; while (f->name.at != N(n).at) f = f->next; return (UFunction*)f; }; auto hits = of(hero, "Hits"), gold = of(hero, "Gold");
    { Code c; c.let(1, hits).call(0x68, plus).var(1, hits).num(100).op(0x16); c.into(scream); }
    auto reward = Func(hero, "Reward", ProcessInternal, 0x8020800); Takes(reward, "IntProperty", "Kills", 4); Takes(reward, "IntProperty", "Coins", 4, nullptr, Out); auto kills = of(reward, "Kills"), coins = of(reward, "Coins");
    auto write = [=](UFunction* f) { Code c; int no = c.hole(0x07); c.call(0x68, more).var(0, kills).num(3).op(0x16); c.let(0x48, coins).call(0x68, times).var(0, kills).num(2).op(0x16); int end = c.hole(0x06); c.fill(no); c.let(0x48, coins).num(1); c.fill(end); c.into(f); }; write(reward);
    { auto f = Func(hero, "Shout", ProcessInternal, 0x8020800); Takes(f, "BoolProperty", "Loud", 1); Code c; int no = c.hole(0x07); c.var(0, f->first); c.call(0x1C, called(hero, "Rename")).text("Loud").op(0x16); int end = c.hole(0x06); c.fill(no); c.call(0x1C, called(hero, "Rename")).text("Soft").op(0x16); c.fill(end); c.into(f); }
    { auto f = Func(hero, "Dig", ProcessInternal, 0x8020800); Takes(f, "IntProperty", "Times", 4); auto i = Prop(f, "IntProperty", "Index", 8, 4); Code c; c.let(0, i).num(0); int top = (int)c.b.size(), no = c.hole(0x07); c.call(0x68, less).var(0, i).var(0, f->first).op(0x16); c.let(1, gold).call(0x68, minus).var(1, gold).num(7).op(0x16); c.let(0, i).call(0x68, plus).var(0, i).num(1).op(0x16); c.op(0x06).put(top); c.fill(no); c.into(f); }
    auto player = New<Hero>(hero, "PracticeHero_1"), foe = New<Hero>(hero, "PracticeHero_2"); for (auto h : { player, foe }) { h->health = 100; h->gold = 250; h->clock = 1; h->stamina = 80; h->mood = 3; h->tag = N("Knight_Tag"); h->title.text = (wchar_t*)calloc(64, 2); h->title.max = 32; wcscpy(h->title.text, h == player ? L"Knight" : L"Slime"); h->title.num = (int)wcslen(h->title.text) + 1; h->at = { 10.5, 20, 30 }; h->bag = { new int[4]{ 3, 5 }, 2, 4 }; h->way = { new Vector[2]{ { 1, 2, 3 }, { 4, 5, 6 } }, 2, 2 }; h->stats.pairs = { new Pair[3]{ { 2, 100 }, { 5, 9 }, { 4, 80 } }, 3, 3 }; h->sheet = { new Entry[4]{ { 7, 3, h == player ? 33 : 22 }, { 7, 4, 80 }, { 7, 1, 50 }, { 7, 2, 90 } }, 4, 4 }; h->stats.used[0] = 5; h->stats.bits = 3; h->stats.room = 128;
        auto say = [](const wchar_t* t, int room) { FString s = { (wchar_t*)calloc(room, 2), (int)wcslen(t) + 1, room }; wcscpy(s.text, t); return s; }; h->label = { new Words_{ table, 1, 1, new FString(say(L"The brave", 16)) }, nullptr, 0 }; h->words = { new FString[2]{ say(L"left", 8), say(L"right", 8) }, 2, 2 }; h->prices.pairs = { new Priced[2]{ { say(L"Sword", 8), 120 }, { say(L"Shield", 8), 75 } }, 2, 2 }; h->prices.used[0] = 3; h->prices.bits = 2; h->prices.room = 128; struct One { FName is; int next, slot; }; auto got = (One*)calloc(3, sizeof(One)); got[0].is = N("Old_Key"); got[2].is = N("Red_Gem"); h->found.pairs = { got, 3, 3 }; h->found.used[0] = 5; h->found.bits = 3; h->found.room = 128; } player->target = foe; auto pc = New<Hero>(controllerClass, "PlayerController_1"); *(UObject**)((u8*)pc + 0x40) = player; player->controller = pc;
    while (objects.num < 1200) New<UObject>(ObjectClass, "Filler");
    static std::mutex gate; static std::deque<std::string> asked; std::thread([] { char l[64]; while (fgets(l, 64, stdin)) { std::lock_guard<std::mutex> g(gate); asked.push_back(l); } _exit(0); }).detach(); puts("ready"); fflush(stdout);
    for (;;)
    {
        u8 buf[64] = {}; ProcessEvent(player, look, buf); std::string l; { std::lock_guard<std::mutex> g(gate); if (!asked.empty()) { l = asked.front(); asked.pop_front(); } }
        if (l[0] == 'h') { *(int*)buf = 10; *(float*)(buf + 4) = 1.5f; for (UField* q = hero->children; q; q = q->next) if (q->name.at == N("TakeHit").at) ProcessEvent(player, (UFunction*)q, buf); }
        if (l[0] == 'l') { /* a level brings the function anew, and the old one is thrown away */ package = nullptr; auto f = New<UFunction>(FunctionClass, "Reward"); int index = f->index; UField* next = reward->next; memcpy((u8*)f + 0x30, (u8*)reward + 0x30, sizeof(UFunction) - 0x30); f->outer = hero; f->index = index; f->next = next; write(f); for (auto at = &hero->children; *at; at = &(*at)->next) if (*at == reward) *at = f; reward->name = N("None"); reward->flags |= 0x8000; ScriptOf(reward).num = 0; reward = f; }
        if (!l.empty()) { printf("%g %d %d %ls\n", player->health, player->hits, *(int*)(buf + 8), player->title.text); fflush(stdout); } Sleep(5);
    }
}
