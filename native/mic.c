/* APO Studio's mic plugin: mixes music and sounds from the app into the microphone, inside Equalizer APO.
   The app writes sound into a file mapped by both sides; this side only reads it. Nothing arrives for 0.4 s = the app is gone: fade out and pass the voice through.
   Plain C without a runtime. The struct below is the public binary layout every VST 2 host expects. Build: native\build.ps1 */
#include <windows.h>
int _fltused = 1;
#define RING 48000          /* one second, mono, 48 kHz */
#define TARGET 2880.0       /* 60 ms waiting, so a late app is not heard */
typedef struct { DWORD magic, version; volatile LONG64 wrote; volatile ULONGLONG tick; volatile float voice, duck, over; volatile LONG on; char pad[16]; volatile float data[RING]; } Shared;
typedef struct Fx Fx;
typedef INT_PTR (__cdecl *Host)(Fx *, int, int, INT_PTR, void *, float);
struct Fx {
    int magic; INT_PTR (__cdecl *dispatch)(Fx *, int, int, INT_PTR, void *, float); void (__cdecl *process)(Fx *, float **, float **, int); void (__cdecl *setParam)(Fx *, int, float); float (__cdecl *getParam)(Fx *, int);
    int programs, params, inputs, outputs, flags; INT_PTR r1, r2; int delay, q1, q2; float ratio; void *object, *user; int id, version; void (__cdecl *replacing)(Fx *, float **, float **, int); void *replacingDouble; char future[56];
};
typedef struct { Fx fx; HANDLE file, map; const Shared *s; double rate, pos, fill; LONG64 seen; int run, hold; float music, voice, duck, level; } Mic;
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

static void __cdecl replacing(Fx *fx, float **in, float **out, int n) {
    Mic *m = (Mic *)fx->object; const Shared *s = m->s; int live = 0, i; LONG64 wrote = 0; double step = 0, have; float voiceTo = 1, duckTo = 1, over = 1, ms = (float)(1000.0 / m->rate);
    if (s && s->on) { ULONGLONG t = s->tick, now = GetTickCount64(); live = now < t || now - t < 400; }
    if (live) {
        wrote = s->wrote; voiceTo = sane(s->voice, 0, 1); duckTo = sane(s->duck, 0, 1); over = sane(s->over, 0.0001f, 1); have = (double)wrote - m->pos;
        if (m->run && (have < n * 48000.0 / m->rate * 1.006 + 4 || have > RING / 2)) m->run = 0; /* ran dry, or fell far behind */
        if (!m->run && wrote != m->seen && wrote > (LONG64)TARGET + 4) { m->run = 1; m->pos = (double)wrote - TARGET; m->fill = have = TARGET; m->music = 0; }
        m->seen = wrote;
        if (m->run) { double off; m->fill += (have - m->fill) * 0.02; off = (m->fill - TARGET) / TARGET * 0.01; if (off > 0.005) off = 0.005; if (off < -0.005) off = -0.005; step = 48000.0 / m->rate * (1 + off); } /* the two clocks never run at exactly the same speed */
    } else m->run = 0;
    for (i = 0; i < n; i++) {
        float a = in[0][i], b = in[1][i], x = 0, l = a < 0 ? -a : a, r = b < 0 ? -b : b; if (r > l) l = r;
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
