// The workshop: one room for each idea of the course. A room shows something, and judges by itself whether its riddle is solved.
// Built for x64 and x86. "--quiet" runs without a window and takes commands on stdin, for PCEngine's own tests.
#include <windows.h>
#include <cmath>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <string>
#include <vector>

struct Room { char id[24]; int done; };
/// an address for the tests, turned round: as it is, it would be a short way to every answer for whoever looks for pointers
struct Spot { size_t turned; void operator=(const void* p) { turned = ~(size_t)p; } unsigned long long Real() const { return turned ? (size_t)~turned : 0; } };
extern "C" {
    __declspec(dllexport) Room g_rooms[40];
    __declspec(dllexport) int g_count = 0;
    __declspec(dllexport) int g_room = 0;            // the one that is shown; PCEngine writes here when a lesson is opened
    __declspec(dllexport) Spot g_spots[16];          // where the things of this room are, for the tests
}
static const COLORREF White = RGB(244, 240, 241), Grey = RGB(140, 127, 132), Silver = RGB(188, 178, 182), Gold = RGB(201, 168, 106), Teal = RGB(110, 200, 180), Red = RGB(214, 60, 84);

// ---- drawing ----
static HDC dc;
static HFONT big, mid, small_, mono;
static int top;                                      // where the next line goes
static void Say(int x, int y, const std::string& s, COLORREF c = White, HFONT f = 0) { SelectObject(dc, f ? f : mid); SetTextColor(dc, c); TextOutA(dc, x, y, s.c_str(), (int)s.size()); }
static void Line(const std::string& s, COLORREF c = Silver) { Say(28, top, s, c, small_); top += 21; }
static void Box(int x, int y, int w, int h, COLORREF c) { RECT r = { x, y, x + w, y + h }; HBRUSH b = CreateSolidBrush(c); FillRect(dc, &r, b); DeleteObject(b); }
static std::string F(const char* f, ...) { char b[256]; va_list a; va_start(a, f); vsprintf_s(b, f, a); va_end(a); return b; }
/// a thing with a name, what it shows, and what it should show
static void Dial(int n, const char* name, const std::string& is, const std::string& should, bool ok) {
    int x = 28 + n * 228, y = 210; Box(x, y, 212, 118, ok ? RGB(28, 40, 36) : RGB(28, 21, 24)); Box(x, y, 212, 2, ok ? Teal : RGB(96, 72, 80));
    Say(x + 14, y + 12, name, Silver, small_); Say(x + 14, y + 36, is, ok ? Teal : White, big); Say(x + 14, y + 84, should, Grey, small_); }

static std::string typed;                            // digits somebody types into a room that asks for a number
static unsigned Rnd() { static unsigned s = GetTickCount() | 1; s ^= s << 13; s ^= s >> 17; s ^= s << 5; return s; }
/// memory that is somewhere else each time, as in a real game
template<class T> static T* New() { static std::vector<void*> noise; for (int i = 0, n = 1 + Rnd() % 9; i < n; i++) { void* p = malloc(16 + Rnd() % 400); memset(p, 0xCD, 16); noise.push_back(p); } return new T(); }

// ---- copies: one real number, and copies that are only drawn ----
struct Purse { int kind; int coins; }; struct Label { int kind; int shown; float slides; };
static Purse* purse; static Label* label;
static void CopiesIn() { purse = New<Purse>(); label = New<Label>(); purse->coins = 180 + Rnd() % 90; g_spots[0] = &purse->coins; g_spots[1] = &label->shown; g_spots[2] = &label->slides; }
__declspec(noinline) static void CopiesTick() { label->shown = purse->coins; label->slides += ((float)purse->coins - label->slides) * .2f; if (fabsf(label->slides - purse->coins) < .5f) label->slides = (float)purse->coins; }
static bool CopiesOk() { return purse->coins >= 5000; }
static void CopiesDraw() { Line("The purse shows its coins twice: as a number, and as a bar that slides after it."); Line("Three places in memory show the same number. The game believes only one of them.");
    Dial(0, "Coins", F("%d", label->shown), "should be 5000 or more", CopiesOk()); Box(256, 262, 380, 14, RGB(45, 30, 36)); Box(256, 262, (int)min(380.f, max(0.f, label->slides) * 380 / 5000), 14, Gold); }
static void CopiesKey(int k) { if (k == 'G') purse->coins += 1 + Rnd() % 9; if (k == 'S' && purse->coins > 5) purse->coins -= 1 + Rnd() % 5; }

// ---- bytes: a number written as its bytes ----
struct Lock { int kind; int number; int want; }; static Lock* lock_;
static void BytesIn() { lock_ = New<Lock>(); lock_->number = 1000 + Rnd() % 5000; lock_->want = 70000 + Rnd() % 9000; g_spots[0] = &lock_->number; g_spots[1] = &lock_->want; }
static std::string Hex(const void* p, int n) { std::string o; for (int i = 0; i < n; i++) o += F(i ? " %02X" : "%02X", ((const unsigned char*)p)[i]); return o; }
static bool BytesOk() { return lock_->number == lock_->want; }
static void BytesDraw() { Line("The lock holds a whole number. It takes four bytes, and here they are, as they lie in memory."); Line("Change the bytes until it holds the number it wants.");
    Dial(0, "The lock's bytes", Hex(&lock_->number, 4), F("they make %d", lock_->number), BytesOk()); Dial(1, "It wants", F("%d", lock_->want), "in hex: work it out", false); }
static void BytesKey(int k) { if (k == VK_SPACE) lock_->number++; }

// ---- sizes: small, middle, big ----
struct Jars { unsigned char small_; unsigned char pad; short middle; int large; }; static Jars* jars;
static void SizesIn() { jars = New<Jars>(); jars->small_ = 250; jars->middle = 120; jars->large = 90; g_spots[0] = &jars->small_; g_spots[1] = &jars->middle; g_spots[2] = &jars->large; }
static bool SizesOk() { return jars->small_ == 255 && jars->middle == 32767 && jars->large == 2147483647; }
static void SizesDraw() { Line("Three jars. One is a single byte, one takes two bytes, one takes four. The last two can hold less than nothing."); Line("Fill each to the brim: the biggest number it can hold. One more, and it is empty, or worse.");
    Dial(0, "One byte", F("%d", jars->small_), "to the brim", jars->small_ == 255); Dial(1, "Two bytes", F("%d", jars->middle), "to the brim", jars->middle == 32767); Dial(2, "Four bytes", F("%d", jars->large), "to the brim", jars->large == 2147483647); }
static void SizesKey(int k) { if (k == VK_SPACE) { jars->small_++; jars->middle++; jars->large = (int)((unsigned)jars->large + 1); } }

// ---- floats: numbers with a comma, in two sizes ----
struct Oven { int kind; float heat; double weight; }; static Oven* oven;
static void FloatsIn() { oven = New<Oven>(); oven->heat = 36.6f; oven->weight = 71.35; g_spots[0] = &oven->heat; g_spots[1] = &oven->weight; }
static bool FloatsOk() { return fabsf(oven->heat - 451.5f) < .01f && fabs(oven->weight - 0.25) < .0001; }
static void FloatsDraw() { Line("Heat and weight have digits after the comma. One is kept in four bytes, the other in eight."); Line("Bring both to what is asked. The game rounds what it shows.");
    Dial(0, "Heat", F("%.1f", oven->heat), "should be 451.5", fabsf(oven->heat - 451.5f) < .01f); Dial(1, "Weight", F("%.2f", oven->weight), "should be 0.25", fabs(oven->weight - .25) < .0001); }
static void FloatsKey(int k) { if (k == VK_UP) { oven->heat += .37f; oven->weight += .11; } if (k == VK_DOWN) { oven->heat -= .37f; oven->weight -= .11; } }

// ---- bits: eight answers in one byte ----
struct Hero { int kind; unsigned char can; unsigned char pad[3]; int lamps; }; static Hero* hero; static unsigned char could;
static const char* skills[] = { "swim", "climb", "read", "jump", "see in the dark", "fly", "whistle", "cook" };
static void BitsIn() { hero = New<Hero>(); could = hero->can = 0x4D; g_spots[0] = &hero->can; }   // swim, read, jump, whistle
static bool BitsOk() { return hero->can == (could | 0x20); }
static void BitsDraw() { Line("What the hero can do is kept in one single byte: eight bits, eight answers."); Line("Let the hero fly. Everything else has to stay as it is.");
    for (int i = 0; i < 8; i++) { bool on = hero->can >> i & 1; Box(28 + i % 4 * 170, 190 + i / 4 * 62, 158, 50, on ? RGB(28, 40, 36) : RGB(28, 21, 24)); Say(40 + i % 4 * 170, 204 + i / 4 * 62, F("%s  %s", on ? "yes" : "no ", skills[i]), on ? Teal : Grey, small_); }
    Say(28, 326, F("the byte: %02X", hero->can), Grey, small_); }
static void BitsKey(int k) { if (k == 'S') could = hero->can ^= 1; if (k == 'W') could = hero->can ^= 0x40; }

// ---- disguise: what is shown isn't what is kept ----
struct Shop { int kind; int cents; float fuel; unsigned until; }; static Shop* shop;
static void DisguiseIn() { shop = New<Shop>(); shop->cents = 1250; shop->fuel = .42f; shop->until = GetTickCount() + 60000; g_spots[0] = &shop->cents; g_spots[1] = &shop->fuel; g_spots[2] = &shop->until; }
static int Left() { return (int)(shop->until - GetTickCount()) / 1000; }
static bool DisguiseOk() { return shop->cents >= 100000 && shop->fuel >= .999f && shop->fuel <= 1.001f && Left() > 3600; }
static void DisguiseTick() { if ((int)(shop->until - GetTickCount()) < 0) shop->until = GetTickCount() + 60000; }
static void DisguiseDraw() { Line("What you see is worked out from what is kept. None of the three numbers below stands in memory as it is shown."); Line("Get 1000.00 or more, a full tank, and more than an hour of time.");
    Dial(0, "Money", F("%d.%02d", shop->cents / 100, shop->cents % 100), "should be 1000.00", shop->cents >= 100000); Dial(1, "Fuel", F("%.0f %%", shop->fuel * 100), "should be 100 %", shop->fuel >= .999f && shop->fuel <= 1.001f); Dial(2, "Time left", F("%d:%02d", Left() / 60, Left() % 60), "should be over 60:00", Left() > 3600); }
static void DisguiseKey(int k) { if (k == 'G') shop->cents += 25; if (k == 'F') shop->fuel = shop->fuel > .05f ? shop->fuel - .03f : 1; if (k == 'T') shop->until += 5000; }

// ---- text: one byte a letter, two bytes a letter, and how long it is ----
struct Door { int kind; char sign[16]; wchar_t owner[24]; int letters; }; static Door* door;
static void TextIn() { door = New<Door>(); strcpy_s(door->sign, "CLOSED"); wcscpy_s(door->owner, L"Guest"); door->letters = 5; g_spots[0] = door->sign; g_spots[1] = door->owner; g_spots[2] = &door->letters; }
static std::string Owner() { char b[64] = ""; int n = min(max(door->letters, 0), 23); for (int i = 0; i < n; i++) b[i] = door->owner[i] < 128 && door->owner[i] ? (char)door->owner[i] : '.'; return b; }
static bool TextOk() { return !strncmp(door->sign, "OPENED", 15) && door->letters > 5 && door->letters < 24 && (int)wcsnlen(door->owner, 24) == door->letters; }
static void TextDraw() { Line("The sign keeps one byte for each letter and ends with a zero. The owner's name takes two bytes a letter, and beside it stands how long it is."); Line("Make the sign say OPENED, and write a name with more than five letters. All of it has to show.");
    Dial(0, "The sign", std::string(door->sign, strnlen(door->sign, 15)), "should say OPENED", !strncmp(door->sign, "OPENED", 15)); Dial(1, "Belongs to", Owner(), "a longer name", TextOk()); }

// ---- pointers: the treasure moves, the way to it doesn't ----
struct Coin { int kind; int worth; }; struct Chest { int kind; float weight; Coin* coin; }; struct Cave { int kind; int depth; Chest* chest; };
static Cave* cave; static int moves; static bool kept;
static void Move() { auto c = New<Cave>(); c->depth = 3; c->chest = New<Chest>(); c->chest->weight = 12.5f; c->chest->coin = New<Coin>(); c->chest->coin->worth = 50 + Rnd() % 40;
    if (cave) { cave->chest->coin->worth = 0; } cave = c; g_spots[0] = &cave; g_spots[1] = &c->chest->coin->worth; }
static void PointersIn() { moves = 0; kept = false; Move(); }
static bool PointersOk() { return kept; }
static void PointersTick() { static DWORD at; if (GetTickCount() - at < 100) return; at = GetTickCount(); if (cave->chest->coin->worth == 1000 && moves >= 3) kept = true; }
static void PointersDraw() { Line("A coin in a chest in a cave. Press M: everything is moved to another place, and the coin is an ordinary one again."); Line("Make it worth 1000, and let it be worth 1000 after three moves. Holding the old place doesn't help.");
    Dial(0, "The coin is worth", F("%d", cave->chest->coin->worth), "should be 1000", cave->chest->coin->worth == 1000); Dial(1, "Moves with 1000", F("%d", moves), "should be 3", moves >= 3); }
static void PointersKey(int k) { if (k == 'M') { bool was = cave->chest->coin->worth == 1000; Move(); moves = was ? moves + 1 : 0; } }

// ---- lists: a bag that moves when it grows ----
struct Item { int id; int amount; }; struct Bag { int kind; Item* items; int count; int room; }; static Bag* bag; static int grown;
static const char* goods[] = { "Stone", "Rope", "Apple", "Lamp", "Arrow", "Coal", "Herb", "Shell" };
static void Add(int id, int n) { if (bag->count == bag->room) { int room = bag->room * 2; auto more = (Item*)malloc(room * sizeof(Item)); memcpy(more, bag->items, bag->count * sizeof(Item)); memset(bag->items, 0xDD, bag->count * sizeof(Item)); bag->items = more; bag->room = room; grown++; }
    bag->items[bag->count++] = { id, n }; g_spots[1] = bag->items; }
static void ListsIn() { bag = New<Bag>(); bag->room = 4; bag->items = (Item*)malloc(4 * sizeof(Item)); bag->count = 0; grown = 0; for (int i = 0; i < 3; i++) Add(i, 3 + i * 2); g_spots[0] = bag; }
static bool ListsOk() { return grown > 0 && bag->count >= 5 && bag->count <= bag->room && bag->items[2].amount == 99 && bag->items[4].amount == 99; }
static void ListsDraw() { Line("A bag. It has room for four kinds of things; put in a fifth with A, and the game takes a bigger one and carries everything over."); Line("Let the bag grow once, and then have 99 apples and 99 of the fifth thing.");
    for (int i = 0; i < min(bag->count, 8); i++) { auto& t = bag->items[i]; bool ok = (i == 2 || i == 4) && t.amount == 99; Box(28 + i % 4 * 170, 190 + i / 4 * 62, 158, 50, RGB(28, 21, 24)); Say(40 + i % 4 * 170, 204 + i / 4 * 62, F("%d  %s", t.amount, goods[t.id & 7]), ok ? Teal : White, small_); }
    Say(28, 326, F("%d things, room for %d", bag->count, bag->room), Grey, small_); }
static void ListsKey(int k) { if (k == 'A' && bag->count < 8) Add(bag->count, 1 + Rnd() % 6); }

// ---- places: in the file, on the heap, on the stack ----
static int fixed_ = 0; static int* loose; static int* passing;
static void PlacesIn() { fixed_ = 11; loose = New<int>(); *loose = 22; if (passing) *passing = 33; g_spots[0] = &fixed_; g_spots[1] = loose; g_spots[2] = passing; }
static bool PlacesOk() { return fixed_ == 100 && *loose == 100 && *passing == 100; }
static void PlacesDraw() { Line("Three numbers in three kinds of places: one in the program's own file, one on the heap, one on the stack."); Line("Set all three to 100, and look at each address: how do they differ?");
    Dial(0, "First", F("%d", fixed_), "should be 100", fixed_ == 100); Dial(1, "Second", F("%d", *loose), "should be 100", *loose == 100); Dial(2, "Third", F("%d", *passing), "should be 100", *passing == 100); }
static void PlacesKey(int k) { if (k == VK_SPACE) { fixed_++; ++*loose; ++*passing; } }

// ---- save: a file that notices when it was changed ----
static int gold; static std::string note; static bool loaded;
static std::string File() { char b[MAX_PATH]; GetTempPathA(MAX_PATH, b); return std::string(b) + (sizeof(void*) == 8 ? "pcengine-workshop-save-64.txt" : "pcengine-workshop-save-32.txt"); }
__declspec(noinline) static int Sum(const char* s) { int o = 0; while (*s) o += (unsigned char)*s++; return o; }
static void SaveIn() { gold = 250; note = ""; loaded = false; g_spots[0] = &gold; }
static bool SaveOk() { return loaded; }
static void SaveDraw() { Line("S writes your gold into a file, L reads it back. Edit the file, and the game says that it is damaged: it checks a sum."); Line("Load a save with 100000 gold or more that you wrote yourself, with the game's gold left alone.");
    Dial(0, "Gold", F("%d", gold), "should be 100000", loaded); Say(28, 336, note, Silver, small_); }
static void SaveKey(int k) {
    if (k == 'G') gold += 10;
    if (k == 'S') { auto s = F("name=Hero;gold=%d;", gold); FILE* f; if (!fopen_s(&f, File().c_str(), "wb")) { fprintf(f, "%scheck=%d", s.c_str(), Sum(s.c_str())); fclose(f); note = "Saved in " + File(); } }
    if (k == 'L') { char b[256] = ""; FILE* f; if (fopen_s(&f, File().c_str(), "rb")) { note = "There is no save yet. Press S."; return; } b[fread(b, 1, 255, f)] = 0; fclose(f);
        char* c = strstr(b, "check="); char* g = strstr(b, "gold="); if (!c || !g) { note = "This isn't a save of this game."; return; } int check = atoi(c + 6); *c = 0;
        if (Sum(b) != check) { note = "The save is damaged."; return; } int was = gold; gold = atoi(g + 5); note = "Loaded."; loaded = gold >= 100000 && was < 100000; } }

// ---- leak: four pipes run all the time, one of them drains the tank ----
struct Tank { int kind; float water; int turns[4]; }; static Tank* tank; static DWORD fullSince; static int turnsThen[4];
__declspec(noinline) static void Pump(Tank* t) { t->turns[0]++; if (t->water > 100) t->water = 100; }
__declspec(noinline) static void Filter(Tank* t) { t->turns[1] += 2; if (t->turns[1] > 900000) t->turns[1] = 0; }
__declspec(noinline) static void Drain(Tank* t) { t->turns[2]++; t->water -= .35f; }
__declspec(noinline) static void Valve(Tank* t) { t->turns[3] ^= 3; if (t->water < 0) t->water = 0; }
static void LeakIn() { tank = New<Tank>(); tank->water = 80; fullSince = 0; g_spots[0] = &tank->water; g_spots[1] = tank->turns; }
static void LeakTick() { static DWORD at; if (GetTickCount() - at < 30) return; at = GetTickCount(); Pump(tank); Filter(tank); Drain(tank); Valve(tank);
    static float before; bool still = tank->water >= 50 && tank->water == before; before = tank->water; if (!still) { fullSince = 0; return; } if (!fullSince) { fullSince = at; memcpy(turnsThen, tank->turns, sizeof turnsThen); } }
static bool LeakOk() { return fullSince && GetTickCount() - fullSince > 3000 && tank->turns[0] > turnsThen[0] + 20 && tank->turns[1] != turnsThen[1] && tank->turns[2] > turnsThen[2] + 20; }
static void LeakDraw() { Line("Four machines work on this tank, all the time. One of them lets the water out."); Line("Stop the leak: 50 litres or more, and not a drop less for three seconds. All four machines have to go on turning.");
    Dial(0, "Water", F("%.0f l", tank->water), fullSince ? "it holds..." : "it is leaking", LeakOk()); Box(256, 262, 380, 14, RGB(45, 30, 36)); Box(256, 262, (int)(max(0.f, min(100.f, tank->water)) * 3.8f), 14, RGB(90, 150, 220)); }
static void LeakKey(int k) { if (k == VK_SPACE) tank->water = 80; }

// ---- all rooms ----
struct Plan { const char* id; const char* name; const char* keys; void (*in)(); void (*draw)(); bool (*ok)(); void (*key)(int); void (*tick)(); };
static const Plan plans[] = {
    { "copies", "Three that look the same", "G earn    S spend", CopiesIn, CopiesDraw, CopiesOk, CopiesKey, CopiesTick },
    { "bytes", "Four bytes", "Space one more", BytesIn, BytesDraw, BytesOk, BytesKey },
    { "sizes", "To the brim", "Space one more in each", SizesIn, SizesDraw, SizesOk, SizesKey },
    { "floats", "After the comma", "Up, Down change both a little", FloatsIn, FloatsDraw, FloatsOk, FloatsKey },
    { "bits", "Eight answers", "S swim    W whistle", BitsIn, BitsDraw, BitsOk, BitsKey },
    { "disguise", "In disguise", "G earn a quarter    F burn fuel    T five seconds more", DisguiseIn, DisguiseDraw, DisguiseOk, DisguiseKey, DisguiseTick },
    { "text", "The sign on the door", "", TextIn, TextDraw, TextOk },
    { "pointers", "The coin in the chest in the cave", "M move everything", PointersIn, PointersDraw, PointersOk, PointersKey, PointersTick },
    { "lists", "A bag that grows", "A put something in", ListsIn, ListsDraw, ListsOk, ListsKey },
    { "places", "Three kinds of places", "Space one more in each", PlacesIn, PlacesDraw, PlacesOk, PlacesKey },
    { "save", "A save that notices", "G find gold    S save    L load", SaveIn, SaveDraw, SaveOk, SaveKey },
    { "leak", "Four machines", "Space fill it up again", LeakIn, LeakDraw, LeakOk, LeakKey, LeakTick },
};
static int in = -1;
static const int Rooms_ = sizeof plans / sizeof *plans;
/// goes into the room that is wanted, and looks whether its riddle is solved
static void Tick() {
    if (g_room < 0 || g_room >= Rooms_) g_room = in < 0 ? 0 : in;
    if (g_room != in) { in = g_room; memset(g_spots, 0, sizeof g_spots); typed.clear(); plans[in].in(); }
    if (plans[in].tick) plans[in].tick();
    if (plans[in].ok()) g_rooms[in].done = 1;
}
static void Key(int k) { if (k == VK_PRIOR) g_room = (in + Rooms_ - 1) % Rooms_; else if (k == VK_NEXT) g_room = (in + 1) % Rooms_; else if (k == VK_BACK && in >= 0) { int now = in; in = -1; g_rooms[now].done = 0; } else if (plans[in].key) plans[in].key(k); Tick(); }

static void Paint(HWND h) {
    PAINTSTRUCT ps; HDC w = BeginPaint(h, &ps); RECT r; GetClientRect(h, &r); dc = CreateCompatibleDC(w); HBITMAP bmp = CreateCompatibleBitmap(w, r.right, r.bottom); auto old = SelectObject(dc, bmp);
    Box(0, 0, r.right, r.bottom, RGB(11, 8, 9)); SetBkMode(dc, TRANSPARENT); auto& p = plans[in]; bool ok = g_rooms[in].done != 0;
    Say(28, 22, F("Room %d of %d", in + 1, Rooms_), Grey, small_); Say(28, 44, p.name, White, big); if (ok) Say(r.right - 130, 48, "Solved", Teal, mid);
    top = 96; p.draw();
    Box(0, r.bottom - 58, r.right, 1, RGB(45, 34, 38)); Say(28, r.bottom - 46, p.keys, Silver, small_); Say(28, r.bottom - 26, "Page Up, Page Down other rooms    Backspace start this one again", Grey, small_);
    BitBlt(w, 0, 0, r.right, r.bottom, dc, 0, 0, SRCCOPY); SelectObject(dc, old); DeleteObject(bmp); DeleteDC(dc); EndPaint(h, &ps);
}
static LRESULT CALLBACK Proc_(HWND h, UINT m, WPARAM w, LPARAM l) {
    switch (m) { case WM_PAINT: Paint(h); return 0; case WM_ERASEBKGND: return 1; case WM_TIMER: Tick(); InvalidateRect(h, 0, 0); return 0; case WM_KEYDOWN: Key((int)w); InvalidateRect(h, 0, 0); return 0; case WM_DESTROY: PostQuitMessage(0); return 0; }
    return DefWindowProc(h, m, w, l);
}
/// k71 presses G, r3 goes to a room, an empty line only looks: it always answers with the room, whether it is solved, and where its things are
static int Quiet() {
    char line[64]; for (;;) { Tick(); printf("%d %s %d", in, plans[in].id, g_rooms[in].done); for (int i = 0; i < 6; i++) printf(" %llx", g_spots[i].Real()); printf("\n"); fflush(stdout);
        if (!fgets(line, sizeof line, stdin)) return 0; int n = atoi(line + 1); if (line[0] == 'k') Key(n); if (line[0] == 'r') { g_room = n; } }
}
int WINAPI WinMain(HINSTANCE i, HINSTANCE, LPSTR cmd, int show) {
    int here = 33; passing = &here;                  // the number that lives on the stack, for as long as the program runs
    g_count = Rooms_; for (int k = 0; k < Rooms_; k++) strcpy_s(g_rooms[k].id, plans[k].id);
    Tick(); if (strstr(cmd, "--quiet")) return Quiet();
    SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_SYSTEM_AWARE);
    WNDCLASSA c = {}; c.lpfnWndProc = Proc_; c.hInstance = i; c.lpszClassName = "PCEngineWorkshop"; c.hCursor = LoadCursor(0, IDC_ARROW); RegisterClassA(&c);
    auto font = [](int size, int weight, const char* face) { return CreateFontA(-size, 0, 0, 0, weight, 0, 0, 0, 0, 0, 0, CLEARTYPE_QUALITY, 0, face); };
    big = font(26, 600, "Segoe UI"); mid = font(18, 600, "Segoe UI"); small_ = font(14, 400, "Segoe UI"); mono = font(15, 400, "Consolas");
    HWND h = CreateWindowA("PCEngineWorkshop", "PCEngine Workshop", WS_OVERLAPPEDWINDOW & ~(WS_THICKFRAME | WS_MAXIMIZEBOX), CW_USEDEFAULT, CW_USEDEFAULT, 760, 500, 0, 0, i, 0); ShowWindow(h, show); SetTimer(h, 1, 33, 0);
    MSG m; while (GetMessage(&m, 0, 0, 0) > 0) { TranslateMessage(&m); DispatchMessage(&m); } return 0;
}
