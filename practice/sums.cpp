// Small functions with every shape of code the decompiler has to get right. The tests run them here, run their pseudocode, and compare.
// Not part of PCEngine's download. Prints "name kind address" for each, then answers "number a b c" with the result's bits.
#define _CRT_SECURE_NO_WARNINGS
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <cmath>
#include <intrin.h>
#define T extern "C" __declspec(dllexport) __declspec(noinline)
extern "C" __declspec(dllexport) int g_buf[256]; int g_buf[256]; int g_total = 3; static const int table[8] = { 3, 1, 4, 1, 5, 9, 2, 6 };
struct Item { int kind; float weight; short count; unsigned char flags; signed char bonus; };   // 12 bytes

T int i_sum(int* b, int a, int c, int d) { int s = 0; for (int i = 0; i < (a & 31); i++) s += b[i]; return s; }
T int i_nested(int* b, int a, int c, int d) { int s = 0; for (int i = 0; i < 4; i++) for (int j = 0; j < 4; j++) if (b[i * 4 + j] > a) s += i * j; else s -= c; return s; }
T int i_switch(int* b, int a, int c, int d) { switch (a & 7) { case 0: return c + d; case 1: return c - d; case 2: return c * d; case 3: b[1] = c; return d; case 4: return c ^ d; case 5: return c & d; default: return -1; } }
T int i_keys(int* b, int a, int c, int d) { int r = 0; switch (a & 127) { case ' ': r = c; break; case 'H': r = d; b[0] = 7; break; case 'G': r = c + d; break; case 'R': r = c * 3; break; case 'N': r = 9; case 37: r += 1; break; case 39: r -= c; break; case 38: r = b[3]; break; case 40: r = b[4]; break; } return r + 1; }
T int i_div(int* b, int a, int c, int d) { return a / 7 + c / 10 + d / 100 + a / 3; }
T int i_mod(int* b, int a, int c, int d) { return a % 10 + (c % 7) * 3 + d % 60; }
T int i_udiv(int* b, int a, int c, int d) { unsigned x = a, y = c; return x / 7 + y / 10 + (unsigned)d % 1000; }
T int i_half(int* b, int a, int c, int d) { return a / 2 + c / 8 + d / 1024; }
T int i_divide(int* b, int a, int c, int d) { return a / ((c & 63) + 1) + d % ((a & 15) + 1); }
T int i_minmax(int* b, int a, int c, int d) { int x = a < c ? a : c; int y = d > x ? d : x; return y * 2 + (a > d ? c : 5); }
T int i_logic(int* b, int a, int c, int d) { if ((a > 5 && c < 100) || (d == 3 && a != c)) return 1; if (a < 0 || c < 0 || d < 0) return b[0]; return 2; }
T int i_early(int* b, int a, int c, int d) { for (int i = 0; i < 16; i++) { if (b[i] == a) return i; if (b[i] < 0) continue; if (b[i] == c) break; b[i] += d; } return -1; }
T int i_while(int* b, int a, int c, int d) { unsigned x = a; int n = 0; while (x) { n += x & 1; x >>= 1; } do { n += 3; c >>= 1; } while (c > 4); return n; }
T int i_items(int* b, int a, int c, int d) { auto p = (Item*)b; int s = 0; for (int i = 0; i < 6; i++) { if (p[i].flags & 4) s += p[i].count * p[i].bonus; if ((p[i].kind & 3) == (a & 3)) p[i].count++; } return s; }
T int i_local(int* b, int a, int c, int d) { int t[8]; for (int i = 0; i < 8; i++) t[i] = b[i] ^ a; int s = 0; for (int i = 7; i >= 0; i--) s = s * 3 + t[i & c]; return s; }
T int i_help(int* b, int a, int c, int d) { return (a > c ? a - c : c - a) + d; }
T int i_calls(int* b, int a, int c, int d) { int x = i_help(b, a, c, 1), y = i_help(b, c, d, x); g_total += y; return x * 100 + y; }
T int i_fact(int* b, int a, int c, int d) { int n = a & 7; if (n <= 1) return 1; return n * i_fact(b, n - 1, c, d); }
T int i_table(int* b, int a, int c, int d) { int s = 0; for (int i = a & 7; i < 8; i++) s += table[i] * b[i]; return s + g_total; }
T int i_swap(int* b, int a, int c, int d) { for (int i = 0; i < 8; i++) for (int j = i + 1; j < 8; j++) if (b[j] < b[i]) { int t = b[i]; b[i] = b[j]; b[j] = t; } return b[a & 7]; }
T int i_bits(int* b, int a, int c, int d) { return ((a << 3) | ((unsigned)a >> 29)) ^ (c >> (d & 31)) ^ ((c << (a & 15)) + ~d); }
T int i_bytes(int* b, int a, int c, int d) { auto p = (unsigned char*)b; int n = 0; while (n < 40 && p[n] != (unsigned char)a) { p[n] = (unsigned char)(p[n] + 1); n++; } return n * 256 + (signed char)p[1]; }
T int i_bool(int* b, int a, int c, int d) { bool x = a > c, y = d == 4; if (x != y) return x ? 10 : 20; return x + y * 2; }
T int i_swap2(int* b, int a, int c, int d) { while (c != 0 && c != -1) { int t = a % c; a = c; c = t; } return a; }
T int i_big(int* b, int a, int c, int d) { long long x = (long long)a * c + d; return (int)(x >> 16) ^ (int)x; }
T int i_unsigned(int* b, int a, int c, int d) { unsigned x = a; if (x < 100u) return 1; if (x - 200u <= 50u) return 2; return (unsigned)c > (unsigned)d ? 3 : 4; }
T int i_copy(int* b, int a, int c, int d) { Item t[3]; memcpy(t, b, sizeof t); t[a % 3 & 1].kind += c; memcpy(b + 20, t, sizeof t); return t[1].kind; }
T int i_out(int* b, int a, int c, int d) { int r = 0; for (int i = 0; i < 5; i++) { for (int j = 0; j < 5; j++) { if (b[i + j] == a) goto done; r += b[i * j]; } r ^= c; } r = -r; done: return r + d; }

T float f_math(float* b, float x, float y, int n) { return (x + y) * 2.5f - x / (y * y + 1.0f); }
T float f_clamp(float* b, float x, float y, int n) { if (x < 0) x = 0; if (x > 100.0f) x = 100.0f; return x * y; }
T float f_sum(float* b, float x, float y, int n) { float s = 0; for (int i = 0; i < (n & 15); i++) s += b[i] * x; return s; }
T float f_length(float* b, float x, float y, int n) { return sqrtf(b[0] * b[0] + b[1] * b[1] + b[2] * b[2]) + fabsf(x) - y; }
T float f_hurt(float* b, float x, float y, int n) { b[3] -= (float)n; if (b[3] < 0) b[3] = 0; return b[3] / 100.0f; }
T float f_mix(float* b, float x, float y, int n) { int k = (int)(x * 10.0f); return (float)(k * n) + (x > y ? x : y) + (float)(1.5 * (double)y); }
T float f_neg(float* b, float x, float y, int n) { float s = n & 1 ? -x : x; for (int i = 0; i < 3; i++) { if (b[i] == y) return s; b[i] = -b[i] * s; } return s - y; }
T float f_near(float* b, float x, float y, int n) { float best = 1e9f; for (int i = 0; i < 8; i += 2) { float dx = b[i] - x, dy = b[i + 1] - y, d = dx * dx + dy * dy; if (d < best) { best = d; b[20] = (float)i; } } return best; }
T float f_calls(float* b, float x, float y, int n) { return f_math(b, y, x, n) + f_clamp(b, x, 2.0f, n) * 0.5f; }
T float f_smooth(float* b, float x, float y, int n) { b[4] += (b[5] - b[4]) * x; b[6] = b[4] > y ? b[4] : y; return b[4]; }

// ways of writing that the newer parts of the decompiler are for: locked numbers, a frame of more than a page, four numbers at once, tests joined over several ways
T int i_lock(int* b, int a, int c, int d) { auto p = (volatile long*)b; long x = _InterlockedExchangeAdd(p + 1, a); long y = _InterlockedCompareExchange(p + 2, c, d & 3); if (_InterlockedDecrement(p + 3) == 0) x += 7; if (_InterlockedOr(p + 4, 8) & 8) y ^= 1; return x + y * 3 + _InterlockedExchange(p, a); }
T int i_page(int* b, int a, int c, int d) { volatile int big[2500]; for (int i = 0; i < 2500; i += 100) big[i] = b[i / 100] + a; int s = 0; for (int i = 0; i < 2500; i += 300) s += big[i]; return s; }
T int i_join(int* b, int a, int c, int d) { int r = 0; for (int i = 0; i < 16; i++) { bool hit = b[i] > a ? (b[i] & 1) != 0 && b[i] != c : i_help(b, a, c, i) > 50; if (!hit) continue; if (r > 1000) break; r += i + 1; } return r; }
T int i_leave(int* b, int a, int c, int d) { for (int i = 0; i < 8; i++) { if (b[i] == a) return i; if (b[i] == c) { b[i] = d; if (d & 1) break; } } b[9]++; return -1; }
T float f_four(float* b, float x, float y, int n) { __m128 v = _mm_loadu_ps(b), w = _mm_loadu_ps(b + 4), s = _mm_set1_ps(x); v = _mm_add_ps(_mm_mul_ps(v, s), _mm_shuffle_ps(w, w, 0x1B)); _mm_storeu_ps(b + 8, _mm_max_ps(v, w)); v = _mm_mul_ps(v, w); __m128 h = _mm_add_ps(v, _mm_movehl_ps(v, v)); return _mm_cvtss_f32(_mm_add_ss(h, _mm_shuffle_ps(h, h, 1))) + y; }
T float f_turn(float* b, float x, float y, int n) { __m128 v = _mm_loadu_ps(b); v = _mm_xor_ps(v, _mm_set1_ps(-0.0f)); __m128 m = _mm_cmplt_ps(v, _mm_setzero_ps()); v = _mm_or_ps(_mm_and_ps(m, _mm_set1_ps(y)), _mm_andnot_ps(m, v)); _mm_storeu_ps(b + 12, v); return b[12] * x; }

__declspec(noinline) void Tell(const char* s, int n) { g_total += s[0] + n; }
// texts: their length, a copy and a comparison, which the compiler writes out as loops
T int i_len(int* b, int a, int c, int d) { char* s = (char*)b; s[a & 31] = 0; s[90] = 0; return (int)strlen(s + (c & 3)) * 3 + d; }
T int i_len2(int* b, int a, int c, int d) { char* s = (char*)b; s[a & 31] = s[90] = 0; int n = (int)strlen(s) + 1; if (n > (c & 15)) { b[40] = n; Tell(s, n); } return n + d; }
T int i_named(int* b, int a, int c, int d) { const char* w[] = { "sword", "shield of the old king" }; b[3] = (int)strlen("a text of its own"); return (int)strlen(w[a & 1]) + c; }
T int i_cpy(int* b, int a, int c, int d) { char* s = (char*)b; s[a & 31] = s[90] = 0; strcpy(s + 100, s + (c & 7)); return s[101] + d; }
T int i_cmp(int* b, int a, int c, int d) { char* s = (char*)b; s[a & 31] = 0; memcpy(s + 64, s, 32); s[64 + (c & 31)] = (char)d; s[96] = s[60] = 0; return strcmp(s, s + 64) == 0 ? c : -d; }
T int i_cmp2(int* b, int a, int c, int d) { char* s = (char*)b; s[a & 7] = 0; memcpy(s + 64, s, 32); s[64 + (c & 7)] = (char)d; s[96] = s[60] = 0; int r = strcmp(s, s + 64); return r < 0 ? c : r > 0 ? d : 7; }
T int i_wide(int* b, int a, int c, int d) { wchar_t* s = (wchar_t*)b; s[a & 31] = s[50] = 0; return (int)wcslen(s + (c & 3)) * 5 + d; }
T int i_wcpy(int* b, int a, int c, int d) { wchar_t* s = (wchar_t*)b; s[a & 31] = s[50] = 0; wcscpy(s + 100, s + (c & 7)); return s[101] + d; }
T int i_wcmp(int* b, int a, int c, int d) { wchar_t* s = (wchar_t*)b; s[a & 15] = 0; memcpy(s + 64, s, 64); s[64 + (c & 15)] = (wchar_t)d; s[96] = s[60] = 0; return wcscmp(s, s + 64) == 0 ? c : -d; }
T int i_two(int* b, int a, int c, int d) { char* s = (char*)b; s[90] = 0; const char* t = "nothing"; if (c > 5) { s[a & 31] = 0; t = s; } else if (d > 5) t = s + 8; return (int)strlen(t) + g_total; }
T int i_view(int* b, int a, int c, int d) { char* s = (char*)b; memcpy(s + 64, s, 32); s[64 + (c & 31)] = (char)d; int n = a & 31, r = 0; const char* p = s, * q = s + 64; for (int i = 0; i < n; i++) if (p[i] != q[i]) { r = p[i] < q[i] ? -1 : 1; break; } return r * 2 + (c > d) - (c < d); }
T int i_view2(int* b, int a, int c, int d) { unsigned char* s = (unsigned char*)b; memcpy(s + 64, s, 32); s[64 + (c & 31)] = (unsigned char)d; int n = a & 31; unsigned char* p = s, * q = s + 64; while (n > 0) { if (*p != *q) return *p < *q ? c : d; p++; q++; n--; } return 77; }
T int i_bitset(int* b, int a, int c, int d) { int i = a & 1023; return (b[i / 32 & 31] >> (i % 32) & 1) + (((unsigned long long*)b)[(c % 512) / 64 & 7] >> (c % 64) & 1 ? d : 5); }
T int i_wide64(int* b, int a, int c, int d) { long long x = ((long long*)b)[a & 7], y = (long long)c * 1000 + d; long long r = x * y; if (y != 0) r += x / y - x % y; return (int)(r >> (a & 63)) + (int)(r >> 40); }
T int i_wide_u(int* b, int a, int c, int d) { unsigned long long x = ((unsigned long long*)b)[a & 7], y = (unsigned)c + 3ull; ((unsigned long long*)b)[9] = x << (c & 63); return (int)(x / y) ^ (int)(x % (y + 5)) ^ (int)(x >> (d & 31)); }
T int i_spell(int* b, int a, int c, int d) { char* s = (char*)b; strcpy(s + 8, "Score: 100"); return s[8 + (a & 7)] + c; }
T int i_chars(int* b, int a, int c, int d) { const char* s = (const char*)b; int n = 0; for (int i = 0; i < 40; i++) { char x = s[i]; if (x == '-') n -= c; else if (x == '+') n += d; else if (x == 'x') n ^= a; } return n; }
T int i_over(int* b, int a, int c, int d) { b[2] -= a * 220 / 60000; b[3] = (unsigned char)(c * (d & 255) / 255); return b[a & 7] / 1000 + b[3]; }
T int i_names(int* b, int a, int c, int d) { Tell("Climb_Vault", a); return ((unsigned long long*)b)[a & 7] == 0x223A13F9D20822B9ULL ? c : d; }
struct Health {}; struct Mana {}; template <class P> struct Part { static int id; }; template <class P> int Part<P>::id = -1; int parts;
template <class P> __declspec(noinline) void Give() { Tell(__FUNCSIG__, parts); Part<P>::id = parts++; }
T int i_types(int* b, int a, int c, int d) { Give<Health>(); Give<Mana>(); parts = 0; return b[Part<Health>::id] * c + b[Part<Mana>::id] * d + a; }
struct Once { int n; Once(int k) { n = k * 3 + g_total * 0; } ~Once() { g_total = 0; } }; T int i_once(int* b, int a, int c, int d) { static Once o(7); return o.n + c; }
struct F { const char* n; void* f; }; static const F all[] = {
#define A(x) { #x, (void*)x }
    A(i_sum), A(i_nested), A(i_switch), A(i_keys), A(i_div), A(i_mod), A(i_udiv), A(i_half), A(i_divide), A(i_minmax), A(i_logic), A(i_early), A(i_while), A(i_items), A(i_local), A(i_help), A(i_calls), A(i_fact), A(i_table), A(i_swap), A(i_bits), A(i_bytes), A(i_bool), A(i_swap2), A(i_big), A(i_unsigned), A(i_copy), A(i_out), A(i_lock), A(i_page), A(i_join), A(i_leave), A(i_len), A(i_len2), A(i_named), A(i_cpy), A(i_cmp), A(i_cmp2), A(i_wide), A(i_wcpy), A(i_wcmp), A(i_two), A(i_view), A(i_view2), A(i_bitset), A(i_wide64), A(i_wide_u), A(i_spell), A(i_chars), A(i_over), A(i_once), A(i_names), A(i_types),
    A(f_math), A(f_clamp), A(f_sum), A(f_length), A(f_hurt), A(f_mix), A(f_neg), A(f_near), A(f_calls), A(f_smooth), A(f_four), A(f_turn) };

// what a caller does with an answer tells whether there is one
static volatile int si; static volatile float sf; static void Use(int a) { auto b = g_buf; auto f = (float*)g_buf;
#define I(x) si = x(b, a, si, si);
#define F_(x) sf = x(f, sf, sf, a);
    I(i_sum) I(i_nested) I(i_switch) I(i_keys) I(i_div) I(i_mod) I(i_udiv) I(i_half) I(i_divide) I(i_minmax) I(i_logic) I(i_early) I(i_while) I(i_items) I(i_local) I(i_calls) I(i_table) I(i_swap) I(i_bits) I(i_bytes) I(i_bool) I(i_swap2) I(i_big) I(i_unsigned) I(i_copy) I(i_out) I(i_lock) I(i_page) I(i_join) I(i_leave) I(i_len) I(i_len2) I(i_named) I(i_cpy) I(i_cmp) I(i_cmp2) I(i_wide) I(i_wcpy) I(i_wcmp) I(i_two) I(i_view) I(i_view2) I(i_bitset) I(i_wide64) I(i_wide_u) I(i_spell) I(i_chars) I(i_over) I(i_once) I(i_names) I(i_types)
    F_(f_sum) F_(f_length) F_(f_hurt) F_(f_mix) F_(f_neg) F_(f_near) F_(f_calls) F_(f_smooth) F_(f_four) F_(f_turn) }

int main(int argc, char**) {
    if (argc > 3) Use(argc);
    printf("%llx %d\n", (unsigned long long)(size_t)g_buf, (int)(sizeof all / sizeof *all)); for (auto& f : all) printf("%s %llx\n", f.n, (unsigned long long)(size_t)f.f); fflush(stdout);
    char line[128]; while (fgets(line, sizeof line, stdin)) {
        int k; unsigned a, c, d; if (sscanf_s(line, "%d %x %x %x", &k, &a, &c, &d) != 4) return 0; unsigned r; auto f = all[k];
        if (f.n[0] == 'i') r = ((int(*)(int*, int, int, int))f.f)(g_buf, (int)a, (int)c, (int)d); else { float x, y, z; memcpy(&x, &a, 4); memcpy(&y, &c, 4); z = ((float(*)(float*, float, float, int))f.f)((float*)g_buf, x, y, (int)d); memcpy(&r, &z, 4); }
        printf("%x\n", r); fflush(stdout); }
}
