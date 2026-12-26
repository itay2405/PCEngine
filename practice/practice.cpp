// The practice game: a tiny arena with the memory shapes real games have. Built for x64 and x86.
// "--quiet" runs without a window and takes commands on stdin, for PCEngine's own tests.
#include <windows.h>
#include <cstdio>
#include <cstring>
#include <cstdlib>
#include <cmath>
#include <string>

// "the next version": the same game with code and data in front, so that everything in the file moves
#ifdef NEXT
extern "C" __declspec(dllexport) char g_season[0x3210] = "winter"; static int bonus[900] = { 7 };
#pragma code_seg(push, ".text$aa")
extern "C" __declspec(dllexport) __declspec(noinline) int Season(int n) { int o = 0; for (int i = 0; i < 900; i++) { bonus[i] = bonus[i] * n + g_season[i]; o ^= bonus[i] >> (i & 7); } for (int i = 0; i < 700; i++) o += bonus[i] % (n + 3) * g_season[i * 2]; return o; }
#pragma code_seg(pop)
#endif
struct Weapon { virtual ~Weapon() {} int ammo; int damage; char name[16]; };
struct Rifle : Weapon { float recoil; };
struct Entity {
    virtual ~Entity() {}
    virtual void Hurt(int n);
    int id; float health; float maxHealth; float pos[3]; float yaw; int team; Weapon* weapon; char name[16];
};
struct Player : Entity { int gold; double xp; unsigned secret; unsigned gems; };   // secret: gold stored scrambled (gold ^ 0x5A5A5A5A). gems are kept only scrambled
struct Enemy : Entity { int bounty; };
struct Setting { void* first; void* none; int whole; float real; void* more[3]; const char* name; Setting(const char* n, int v) : none(0), whole(v), real((float)v), more(), name(n) { first = &none; } }; static Setting g_count("g_countShots", 1), g_kick("g_weaponkick", 1);   // as id Tech keeps its settings
struct World { int level; Player* player; Entity* entities[16]; int count; float gravity; int chest, tried, found, hits; };   // chest: open, the last code tried, whether the key nobody mentions was pressed, and how often H was

extern "C" __declspec(dllexport) World* g_world = nullptr;          // the static pointer everything starts from
int g_shots = 0;

// exported so PCEngine's missions know the right answer
extern "C" __declspec(dllexport) __declspec(noinline) void HurtEntity(Entity* e, int n) { e->health -= (float)n; if (e->health < 0) e->health = 0; }
__declspec(noinline) void Entity::Hurt(int n) { HurtEntity(this, n); }
#ifdef LATER   // the version after that: a shot costs more, experience is worth more, and one function is gone
#define COST 3
#define WORTH 2.25
#else
#define COST 1
#define WORTH 1.5
#endif
__declspec(noinline) void Fire(Player* p) { if (p->weapon->ammo > 0) { if (g_count.whole) p->weapon->ammo -= COST; g_shots++; } }
__declspec(noinline) void Earn(Player* p, int n) { p->gold += n; p->secret = (unsigned)p->gold ^ 0x5A5A5A5Au; p->xp += n * WORTH; }

#define GEMS 0x3C6EF35Fu
__declspec(noinline) void Gem(Player* p, int n) { p->gems = ((p->gems ^ GEMS) + n) ^ GEMS; }
static const char* g_note = ""; static char g_typed[5]; static int g_digits = -1;
// the decision a mission is about: the text leads here, one jump decides, and the code can be worked out
__declspec(noinline) void OpenChest(int code) {
    auto w = g_world; w->tried = code; if (code * 3 - 1500 != 13314) { g_note = "Wrong code"; return; }
    if (!w->chest) { w->chest = 1; Earn(w->player, 1000); } g_note = "The chest is open"; }

static Weapon* Gun(const char* n, int ammo, int dmg) { auto r = new Rifle(); r->ammo = ammo; r->damage = dmg; r->recoil = .35f; strcpy_s(r->name, n); return r; }
static void Fill(Entity* e, int id, const char* n, float hp, int team, float x, float y) {
    e->id = id; e->health = e->maxHealth = hp; e->team = team; e->pos[0] = x; e->pos[1] = y; e->pos[2] = 0; e->yaw = 0; strcpy_s(e->name, n); }

static void NewWorld() {
    // noise first, so addresses differ on every run like in a real game
    srand(GetTickCount()); for (int i = 0, n = 50 + rand() % 200; i < n; i++) memset(malloc(64 + rand() % 900), 0xCD, 64);
    auto w = new World(); memset(w, 0, sizeof *w); w->level = 1; w->gravity = 9.81f;
    auto p = new Player(); Fill(p, 1, "Hero", 100, 1, 120, 150); p->gold = 0; p->xp = 0; p->gems = GEMS; Gem(p, 5); p->weapon = Gun("Rifle", 30, 12); Earn(p, 250);
    w->player = p; w->entities[w->count++] = p;
    const char* names[] = { "Ghoul", "Knight", "Wisp", "Warden" };
    for (int i = 0; i < 4; i++) { auto e = new Enemy(); Fill(e, 10 + i, names[i], 60.f + i * 20, 2, 360.f + (i % 2) * 130, 90.f + i * 55); e->bounty = 25 * (i + 1); e->weapon = Gun("Claws", 1, 5 + i); w->entities[w->count++] = e; }
    auto old = g_world; g_world = w; g_note = ""; g_digits = -1;
    // games throw the old level away. It is wiped but not given back: who still holds an address there writes into nothing that matters
    if (old) { for (int i = 1; i < old->count; i++) memset((void*)old->entities[i], 0xDD, sizeof(Enemy)); memset((void*)old->player, 0xDD, sizeof(Player)); memset((void*)old, 0xDD, sizeof(World)); }
}

static void Attack() {
    auto p = g_world->player; if (p->weapon->ammo <= 0) return; Fire(p);
    for (int i = 1; i < g_world->count; i++) { auto e = (Enemy*)g_world->entities[i]; if (e->health <= 0) continue;
        e->Hurt(p->weapon->damage); if (e->health <= 0) Earn(p, e->bounty); return; }
}

// a camera as games have it: view and projection, and both in one, as rows that Direct3D multiplies from the left
struct Camera { float yaw; alignas(16) float view[16]; alignas(16) float proj[16]; alignas(16) float both[16]; }; static Camera* g_camera;
static void Look(float yaw) {
    if (!g_camera) g_camera = (Camera*)_aligned_malloc(sizeof(Camera), 16); auto& c = *g_camera; memset(&c, 0, sizeof c); c.yaw = yaw; float a = yaw * 3.14159265f / 180, tilt = -.35f, eye[3] = { 120, 150, 60 };
    float f[3] = { cosf(tilt) * cosf(a), cosf(tilt) * sinf(a), sinf(tilt) }, r[3] = { -sinf(a), cosf(a), 0 }, u[3] = { f[1] * r[2] - f[2] * r[1], f[2] * r[0] - f[0] * r[2], f[0] * r[1] - f[1] * r[0] }; const float* axis[3] = { r, u, f };
    for (int k = 0; k < 3; k++) { for (int i = 0; i < 3; i++) { c.view[i * 4 + k] = axis[k][i]; c.view[12 + k] -= axis[k][i] * eye[i]; } } c.view[15] = 1;
    float t = tanf(30 * 3.14159265f / 180), zn = .1f, zf = 1000; c.proj[0] = 9 / (16 * t); c.proj[5] = 1 / t; c.proj[10] = zf / (zf - zn); c.proj[11] = 1; c.proj[14] = -zn * zf / (zf - zn);
    for (int i = 0; i < 4; i++) for (int j = 0; j < 4; j++) for (int k = 0; k < 4; k++) c.both[i * 4 + j] += c.view[i * 4 + k] * c.proj[k * 4 + j];
}

static HFONT big, small_;
static void Bar(HDC d, int x, int y, int w, float f, COLORREF c) {
    RECT r = { x, y, x + w, y + 6 }; HBRUSH b = CreateSolidBrush(RGB(45, 30, 36)); FillRect(d, &r, b); DeleteObject(b);
    if (f > 1) f = 1; r.right = x + (int)(w * f); b = CreateSolidBrush(c); FillRect(d, &r, b); DeleteObject(b); }
static void Text(HDC d, int x, int y, const char* s, COLORREF c = RGB(244, 240, 241)) { SetTextColor(d, c); TextOutA(d, x, y, s, (int)strlen(s)); }

static void Paint(HWND h) {
    PAINTSTRUCT ps; HDC w = BeginPaint(h, &ps); RECT r; GetClientRect(h, &r); HDC d = CreateCompatibleDC(w); HBITMAP bmp = CreateCompatibleBitmap(w, r.right, r.bottom); auto old = SelectObject(d, bmp);
    HBRUSH bg = CreateSolidBrush(RGB(11, 8, 9)); FillRect(d, &r, bg); DeleteObject(bg); SetBkMode(d, TRANSPARENT);
    auto p = g_world->player; char s[128];
    for (int i = 0; i < g_world->count; i++) { auto e = g_world->entities[i]; if (e->health <= 0) continue; int x = (int)e->pos[0], y = (int)e->pos[1];
        HBRUSH b = CreateSolidBrush(e == p ? RGB(177, 23, 59) : RGB(120, 108, 114)); auto o = SelectObject(d, b); auto pn = SelectObject(d, GetStockObject(NULL_PEN)); Ellipse(d, x - 16, y - 16, x + 16, y + 16); SelectObject(d, o); SelectObject(d, pn); DeleteObject(b);
        SelectObject(d, small_); Text(d, x - 20, y + 20, e->name, RGB(173, 163, 167)); Bar(d, x - 22, y - 28, 44, e->health / e->maxHealth, e == p ? RGB(201, 33, 63) : RGB(173, 163, 167)); }
    SelectObject(d, big);
    sprintf_s(s, "Health %d", (int)p->health); Text(d, 20, r.bottom - 88, s); sprintf_s(s, "Ammo %d", p->weapon->ammo); Text(d, 170, r.bottom - 88, s); sprintf_s(s, "Gold %d", p->gold); Text(d, 300, r.bottom - 88, s, RGB(201, 168, 106));
    sprintf_s(s, "Gems %d", (int)(p->gems ^ GEMS)); Text(d, 450, r.bottom - 88, s, RGB(120, 190, 200));
    HBRUSH box = CreateSolidBrush(g_world->chest ? RGB(201, 168, 106) : RGB(96, 72, 44)); RECT q = { 104, 252, 136, 274 }; FillRect(d, &q, box); DeleteObject(box); SelectObject(d, small_); Text(d, 104, 278, g_world->chest ? "Open" : "Chest", RGB(173, 163, 167));
    if (g_digits >= 0) { sprintf_s(s, "Code: %s%s", g_typed, &"____"[g_digits]); Text(d, 146, 256, s); } else Text(d, 146, 256, g_note);
    Text(d, 20, r.bottom - 48, "Space shoot     H get hit     G find gold     J find a gem     R reload     C open the chest", RGB(140, 127, 132)); Text(d, 20, r.bottom - 28, "N new world     Arrows move     Q E look around", RGB(140, 127, 132));
    BitBlt(w, 0, 0, r.right, r.bottom, d, 0, 0, SRCCOPY); SelectObject(d, old); DeleteObject(bmp); DeleteDC(d); EndPaint(h, &ps);
}
static void Key(int k) {
    auto p = g_world->player;
    if (g_digits >= 0) { if (k >= '0' && k <= '9') { g_typed[g_digits++] = (char)k; g_typed[g_digits] = 0; if (g_digits == 4) { g_digits = -1; OpenChest(atoi(g_typed)); } return; } g_digits = -1; }
    switch (k) { case VK_SPACE: Attack(); break; case 'J': Gem(p, 1 + rand() % 3); break; case 'C': g_digits = 0; g_typed[0] = 0; break; case 'K': g_world->found = 1; p->weapon = Gun("Cannon", 99, 60); g_note = "You found the cannon"; break; case 'H': g_world->hits++; p->Hurt(7 + rand() % 9); if (p->health <= 0) p->health = p->maxHealth; break; case 'G': Earn(p, 5 + rand() % 40); break;
        case 'Q': case 'E': Look(g_camera->yaw + (k == 'E' ? 10 : -10)); break; case 'R': p->weapon->ammo = 30; break; case 'N': NewWorld(); break; case VK_LEFT: p->pos[0] -= 6; break; case VK_RIGHT: p->pos[0] += 6; break; case VK_UP: p->pos[1] -= 6; break; case VK_DOWN: p->pos[1] += 6; break; }
}
static LRESULT CALLBACK Proc_(HWND h, UINT m, WPARAM w, LPARAM l) {
    switch (m) { case WM_PAINT: Paint(h); return 0; case WM_ERASEBKGND: return 1; case WM_TIMER: InvalidateRect(h, 0, 0); return 0; case WM_KEYDOWN: Key((int)w); return 0; case WM_DESTROY: PostQuitMessage(0); return 0; }
    return DefWindowProc(h, m, w, l);
}
static int* g_shown;
/* sixty copies that always change together, of which the game shows one */
static void Copies(int n) { static int* all; if (!all) all = (int*)calloc(60 * 8, sizeof(int)); for (int i = 0; i < 60; i++) all[i * 8] += n; g_shown = all + 37 * 8; }
/* the number is kept once, as a float; what is shown is worked out from it: in the same object, and in one that only points to it */
struct Purse { void* pad; float coins; int shown; }; struct Hud { Purse* of; int last; }; static Purse* g_purse; static Hud* g_hud;
__declspec(noinline) void Pay(Purse* p, int n) { p->coins += (float)n * 1.0f; p->shown = (int)p->coins; }
__declspec(noinline) float Shown(Purse* p) { return p->coins; }
__declspec(noinline) void Say(int* n) { char b[16]; sprintf_s(b, "%d", *n); g_note = b[0] ? "" : "x"; }
__declspec(noinline) void Draw_(Hud* h) { int n = (int)Shown(h->of); if (n == h->last) return; Say(&n); h->last = n; }
static void Coins(int n, bool hud) { if (!g_purse) { g_purse = (Purse*)calloc(1, sizeof(Purse)); g_hud = (Hud*)calloc(1, sizeof(Hud)); g_hud->of = g_purse; } Pay(g_purse, n); Draw_(g_hud); g_shown = hud ? &g_hud->last : &g_purse->shown; }
/* fuel is counted in thousandths, so the number that is shown stands nowhere */
struct Tank { void* pad; long long fuel; }; static Tank* g_tank; __declspec(noinline) void Burn(Tank* t, int n) { t->fuel += n * 1000ll; }
/* one small function takes from every kind of number, as a game's own number type does: only who called it says what was meant */
struct Dummy { int life, breath, moves[24]; }; extern "C" __declspec(dllexport) Dummy g_dummies[2] = { { 100, 100 }, { 100, 100 } };
__declspec(noinline) void Take(int* a, int n) { *a -= n; }
__declspec(noinline) void Wound(Dummy* d, int n) { for (int i = 0; i < 24; i += 2) d->moves[i] = d->moves[i + 1] * 3 + n; Take(&d->life, n); if (d->life < 0) d->life = 0; for (int i = 1; i < 23; i++) d->moves[i] ^= d->moves[i + 1]; }
__declspec(noinline) void Tire(Dummy* d, int n) { for (int i = 1; i < 24; i += 2) d->moves[i] = d->moves[i - 1] * 5 - n; Take(&d->breath, n); if (d->breath < 0) d->breath = 100; for (int i = 23; i > 1; i--) d->moves[i] += d->moves[i - 1]; }
/* some copy protections hide the game's thread from debuggers: Windows then gives its breakpoints to the game itself */
static void Hide() { typedef LONG(WINAPI* Set)(HANDLE, int, void*, ULONG); ((Set)GetProcAddress(GetModuleHandleA("ntdll.dll"), "NtSetInformationThread"))(GetCurrentThread(), 17, 0, 0); }
/* a busy game: threads come and go and messages are written all the time */
static volatile int g_busy; static DWORD WINAPI Short(void*) { return 0; }
static DWORD WINAPI Busy(void*) { while (g_busy) { OutputDebugStringA("busy"); if (HANDLE h = CreateThread(0, 0, Short, 0, 0, 0)) CloseHandle(h); Sleep(1); } return 0; }
static int Quiet() {   // k75 presses the key K
    char line[64]; auto say = [] { auto p = g_world->player; printf("%llx %llx %g %d %d %llx\n", (unsigned long long)(size_t)&g_world, (unsigned long long)(size_t)p, p->health, p->weapon->ammo, g_tank ? (int)(g_tank->fuel / 1000) : g_shown ? *g_shown : p->gold, (unsigned long long)(size_t)&p->weapon->ammo); fflush(stdout); };
    say(); while (fgets(line, sizeof line, stdin)) { int n = atoi(line + 1); auto p = g_world->player;
        switch (line[0]) { case 'h': p->Hurt(n); break; case 'f': Fire(p); break; case 'g': Earn(p, n); break; case 'u': if (!g_tank) { g_tank = (Tank*)calloc(1, sizeof(Tank)); g_tank->fuel = 137; } Burn(g_tank, n); break; case 'n': g_shown = 0; g_tank = 0; NewWorld(); break; case 'm': Copies(n); break; case 'w': Coins(n, false); break; case 'v': Coins(n, true); break; case 'x': *(volatile int*)0x10 = n; break; case 'b': { static void* big; if (big) VirtualFree(big, 0, MEM_RELEASE); big = n ? VirtualAlloc(0, (size_t)n << 20, MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE) : 0; break; } case 'y': Look((float)n); break; case 'j': Gem(p, n); break; case 'c': OpenChest(n); break; case 'k': Key(n); break; case 'i': Hide(); break; case 't': (n & 2 ? Tire : Wound)(&g_dummies[n & 1], 10); break; case 'o': if (!g_busy && n) { g_busy = 1; CloseHandle(CreateThread(0, 0, Busy, 0, 0, 0)); } else g_busy = n; break; case 'q': return 0; } say(); }
    return 0;
}
int WINAPI WinMain(HINSTANCE i, HINSTANCE, LPSTR cmd, int show) {
    NewWorld(); Look(30); if (strstr(cmd, "--quiet")) return Quiet();
    SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_SYSTEM_AWARE);
    WNDCLASSA c = {}; c.lpfnWndProc = Proc_; c.hInstance = i; c.lpszClassName = "PCEnginePractice"; c.hCursor = LoadCursor(0, IDC_ARROW); RegisterClassA(&c);
    big = CreateFontA(-20, 0, 0, 0, 600, 0, 0, 0, 0, 0, 0, CLEARTYPE_QUALITY, 0, "Segoe UI"); small_ = CreateFontA(-13, 0, 0, 0, 400, 0, 0, 0, 0, 0, 0, CLEARTYPE_QUALITY, 0, "Segoe UI");
    HWND h = CreateWindowA("PCEnginePractice", "PCEngine Practice", WS_OVERLAPPEDWINDOW & ~(WS_THICKFRAME | WS_MAXIMIZEBOX), CW_USEDEFAULT, CW_USEDEFAULT, 660, 470, 0, 0, i, 0); ShowWindow(h, show); SetTimer(h, 1, 33, 0);
    MSG m; while (GetMessage(&m, 0, 0, 0) > 0) { TranslateMessage(&m); DispatchMessage(&m); } return 0;
}
