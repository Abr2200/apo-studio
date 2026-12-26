/* APO Studio's mic plugin: mixes music and sounds from the app into the microphone, inside Equalizer APO.
   The app writes sound into a file mapped by both sides; this side only reads it. Nothing arrives for 0.4 s = the app is gone: fade out and pass the voice through.
   It can also change the voice while the app asks for it: 1 deep, 2 monster, 3 high, 4 robot, 5 radio. Any change of voice is faded.
   Plain C without a runtime. The struct below is the public binary layout every VST 2 host expects. Build: native\build.ps1 */
#include <windows.h>
int _fltused = 1;
void *__cdecl memset(void *, int, size_t);
#pragma function(memset)
void *__cdecl memset(void *p, int v, size_t n) { volatile char *c = (volatile char *)p; while (n--) *c++ = (char)v; return p; }
#define RING 48000          /* one second, mono, 48 kHz */
#define TARGET 2880.0       /* 60 ms waiting, so a late app is not heard */
typedef struct { DWORD magic, version; volatile LONG64 wrote; volatile ULONGLONG tick; volatile float voice, duck, over; volatile LONG on, fx; char pad[12]; volatile float data[RING]; } Shared;
typedef struct Fx Fx;
typedef INT_PTR (__cdecl *Host)(Fx *, int, int, INT_PTR, void *, float);
struct Fx {
    int magic; INT_PTR (__cdecl *dispatch)(Fx *, int, int, INT_PTR, void *, float); void (__cdecl *process)(Fx *, float **, float **, int); void (__cdecl *setParam)(Fx *, int, float); float (__cdecl *getParam)(Fx *, int);
    int programs, params, inputs, outputs, flags; INT_PTR r1, r2; int delay, q1, q2; float ratio; void *object, *user; int id, version; void (__cdecl *replacing)(Fx *, float **, float **, int); void *replacingDouble; char future[56];
};
#define PAST 32768         /* the last sound of the mic, for the voice effects; a power of two */
typedef struct { float h[PAST], comb[4096]; unsigned w, c; double d, d2; int left, kind; float mix, phase, l1, l2, h1, h2; } Voice;
typedef struct { Fx fx; Voice v; HANDLE file, map; const Shared *s; double rate, pos, fill; LONG64 seen; int run, hold; float music, voice, duck, level; } Mic;
static HMODULE self;

static void attach(Mic *m) {
    WCHAR p[MAX_PATH]; DWORD n; LARGE_INTEGER len; if (m->s) return; n = GetModuleFileNameW(self, p, MAX_PATH - 12); if (!n || n >= MAX_PATH - 12) return; while (n && p[n - 1] != L'\\') n--;
    { const WCHAR *f = L"mic.ring"; int i = 0; do p[n + i] = f[i]; while (f[i++]); }
    m->file = CreateFileW(p, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, 0, OPEN_EXISTING, 0, 0); if (m->file == INVALID_HANDLE_VALUE) { m->file = 0; return; }
    if (GetFileSizeEx(m->file, &len) && len.QuadPart >= sizeof(Shared) && (m->map = CreateFileMappingW(m->file, 0, PAGE_READONLY, 0, 0, 0)) != 0) m->s = (const Shared *)MapViewOfFile(m->map, FILE_MAP_READ, 0, 0, sizeof(Shared));
    if (m->s && (m->s->magic != 0x4D535041 || m->s->version != 1)) { UnmapViewOfFile(m->s); m->s = 0; }
}
static void detach(Mic *m) { if (m->s) UnmapViewOfFile(m->s); if (m->map) CloseHandle(m->map); if (m->file) CloseHandle(m->file); m->s = 0; m->map = m->file = 0; }
static float toward(float v, float to, float step) { return v < to ? (v + step > to ? to : v + step) : (v - step < to ? to : v - step); }
static float sane(float v, float lo, float hi) { return v >= lo && v <= hi ? v : v > hi ? hi : lo; } /* not a number becomes lo */

/* the sound d samples ago */
static float ago(const Voice *v, double d) { unsigned k = (unsigned)d; float f = (float)(d - k); return v->h[(v->w - 1 - k) & (PAST - 1)] * (1 - f) + v->h[(v->w - 2 - k) & (PAST - 1)] * f; }
/* Changes the pitch by reading the past at another speed. Before it runs out it jumps by the distance where both places sound most alike, usually whole waves of the voice, so the jump is not heard. */
static float pitch(Voice *v, double ratio, double rate) {
    int fade = (int)(rate * 0.008), longest = fade * 2, s = (int)(rate / 12000), t = (int)(rate / 24000), up = ratio > 1; double lo = fade; float y; if (s < 1) s = 1; if (t < 1) t = 1;
    if (v->d < lo && !up) v->d = lo; if (v->d < 1) v->d = lo; if (v->d > PAST / 2) v->d = lo;
    if (!v->left && (up ? v->d < lo : v->d > lo + longest)) {
        int lag, best = longest, i; float top = -1e30f; for (lag = fade / 2; lag <= longest; lag += t) {
            double from = up ? v->d + lag : v->d - lag; unsigned a = v->w - 1 - (unsigned)v->d, b = v->w - 1 - (unsigned)from; float c = 0, e = 1e-9f; if (from < lo) break;
            for (i = 0; i < fade; i += s) { float p = v->h[(a + i) & (PAST - 1)], q = v->h[(b + i) & (PAST - 1)]; c += p * q; e += q * q; } c = (c < 0 ? -c * c : c * c) / e; if (c > top) { top = c; best = lag; }
        }
        v->d2 = v->d; v->d += up ? best : -best; v->left = fade;
    }
    y = ago(v, v->d); if (v->left) { float g = (float)v->left / fade; y = y * (1 - g) + ago(v, v->d2 < 0 ? 0 : v->d2) * g; v->d2 += 1 - ratio; v->left--; } v->d += 1 - ratio; return y;
}
static float low(float *a, float *b, float x, float g, float *high) { float k = 1.4142f, h = (x - (k + g) * *a - *b) / (1 + g * (g + k)), m = g * h + *a, l = g * m + *b; *a = g * h + m; *b = g * m + l; if (high) *high = h; return l; }
static float tune(double hz, double rate) { double x = 3.14159265 * hz / rate; if (x > 1) x = 1; return (float)(x + x * x * x / 3); }
static float voice(Voice *v, float x, int want, double rate) {
    float y = x, step = (float)(1 / (0.012 * rate)); if (!(x > -16 && x < 16)) x = 0; v->h[v->w & (PAST - 1)] = x; v->w++; if (want < 0 || want > 5) want = 0;
    if (v->kind != want) { v->mix = toward(v->mix, 0, step); if (v->mix <= 0) { v->kind = want; v->d = rate * 0.016; v->left = 0; v->phase = v->l1 = v->l2 = v->h1 = v->h2 = 0; if (want == 4) { int i; for (i = 0; i < 4096; i++) v->comb[i] = 0; } } } else if (want) v->mix = toward(v->mix, 1, step);
    if (!v->kind) return x; if (v->kind == 1) y = pitch(v, 0.76, rate); else if (v->kind == 2) y = pitch(v, 0.58, rate) * 1.2f; else if (v->kind == 3) y = pitch(v, 1.55, rate);
    else if (v->kind == 4) { float p, *q; int len = (int)(rate * 0.0085); if (len > 4095) len = 4095; v->phase += (float)(130 / rate); if (v->phase > 1) v->phase -= 2; p = v->phase < 0 ? -v->phase : v->phase; p = 4 * v->phase * (1 - p); q = &v->comb[v->c & 4095]; y = x * p * 1.1f + 0.55f * v->comb[(v->c - len) & 4095]; *q = y; v->c++; }
    else if (v->kind == 5) { float h; y = low(&v->l1, &v->l2, x, tune(3000, rate), 0); low(&v->h1, &v->h2, y, tune(500, rate), &h); y = h * 7; y = y / (1 + (y < 0 ? -y : y)) * 0.55f; }
    return y;
}

static void __cdecl replacing(Fx *fx, float **in, float **out, int n) {
    Mic *m = (Mic *)fx->object; const Shared *s = m->s; int live = 0, i, kind = 0; LONG64 wrote = 0; double step = 0, have; float voiceTo = 1, duckTo = 1, over = 1, x2 = 0, ms = (float)(1000.0 / m->rate);
    if (s && s->on) { ULONGLONG t = s->tick, now = GetTickCount64(); live = now < t || now - t < 400; }
    if (live) {
        wrote = s->wrote; kind = s->fx; voiceTo = sane(s->voice, 0, 1); duckTo = sane(s->duck, 0, 1); over = sane(s->over, 0.0001f, 1); have = (double)wrote - m->pos;
        if (m->run && (have < n * 48000.0 / m->rate * 1.006 + 4 || have > RING / 2)) m->run = 0; /* ran dry, or fell far behind */
        if (!m->run && wrote != m->seen && wrote > (LONG64)TARGET + 4) { m->run = 1; m->pos = (double)wrote - TARGET; m->fill = have = TARGET; m->music = 0; }
        m->seen = wrote;
        if (m->run) { double off; m->fill += (have - m->fill) * 0.02; off = (m->fill - TARGET) / TARGET * 0.01; if (off > 0.005) off = 0.005; if (off < -0.005) off = -0.005; step = 48000.0 / m->rate * (1 + off); } /* the two clocks never run at exactly the same speed */
    } else m->run = 0;
    for (i = 0; i < n; i++) {
        float a = in[0][i], b = in[1][i], x = 0, l = a < 0 ? -a : a, r = b < 0 ? -b : b; if (r > l) l = r;
        x2 = voice(&m->v, (a + b) * 0.5f, kind, m->rate); if (m->v.kind) { a = a * (1 - m->v.mix) + x2 * m->v.mix; b = b * (1 - m->v.mix) + x2 * m->v.mix; }
        if (m->run) {
            LONG64 k = (LONG64)m->pos; float f = (float)(m->pos - (double)k), p0 = s->data[(k - 1) % RING], p1 = s->data[k % RING], p2 = s->data[(k + 1) % RING], p3 = s->data[(k + 2) % RING];
            x = p1 + 0.5f * f * (p2 - p0 + f * (2 * p0 - 5 * p1 + 4 * p2 - p3 + f * (3 * (p1 - p2) + p3 - p0))); x = sane(x, -2, 2); m->pos += step;
        }
        m->level = l > m->level ? l : m->level * (1 - 0.02f * ms); if (m->level > over) m->hold = (int)(0.5 * m->rate); else if (m->hold > 0) m->hold--;
        m->duck = toward(m->duck, m->hold > 0 ? duckTo : 1, ms / (m->hold > 0 ? 80 : 400)); m->music = toward(m->music, m->run ? 1.0f : 0.0f, ms / 10); m->voice = toward(m->voice, voiceTo, ms / 30); x *= m->music * m->duck;
        out[0][i] = a * m->voice + x; out[1][i] = b * m->voice + x;
    }
    if (m->level < 1e-9f) m->level = 0;
}
static void __cdecl adding(Fx *fx, float **in, float **out, int n) { replacing(fx, in, out, n); }
static void __cdecl setParam(Fx *fx, int i, float v) { (void)fx; (void)i; (void)v; }
static float __cdecl getParam(Fx *fx, int i) { (void)fx; (void)i; return 0; }
static INT_PTR text(void *p, const char *t) { char *d = (char *)p; if (d) while ((*d++ = *t++) != 0) { } return 1; }
static INT_PTR __cdecl dispatch(Fx *fx, int op, int index, INT_PTR value, void *ptr, float opt) {
    Mic *m = (Mic *)fx->object; (void)index;
    switch (op) {
        case 1: detach(m); HeapFree(GetProcessHeap(), 0, m); return 1;            /* close */
        case 10: if (opt >= 8000 && opt <= 768000) m->rate = opt; return 1;       /* sample rate */
        case 12: if (value) attach(m); return 1;                                  /* on */
        case 45: case 48: return text(ptr, "APO Studio mic"); case 47: return text(ptr, "APO Studio"); case 58: return 2400;
    }
    return 0;
}
__declspec(dllexport) Fx *__cdecl VSTPluginMain(Host host) {
    Mic *m; if (!host) return 0; m = (Mic *)HeapAlloc(GetProcessHeap(), HEAP_ZERO_MEMORY, sizeof(Mic)); if (!m) return 0;
    m->rate = 48000; m->voice = m->duck = 1; m->fx.magic = 0x56737450; m->fx.dispatch = dispatch; m->fx.process = adding; m->fx.setParam = setParam; m->fx.getParam = getParam; m->fx.replacing = replacing; m->fx.inputs = m->fx.outputs = 2; m->fx.flags = 1 << 4; m->fx.ratio = 1; m->fx.object = m; m->fx.id = 0x41506D63; m->fx.version = 1; attach(m); return &m->fx;
}
BOOL WINAPI DllMain(HINSTANCE h, DWORD why, LPVOID r) { (void)r; if (why == DLL_PROCESS_ATTACH) { self = h; DisableThreadLibraryCalls(h); } return TRUE; }
