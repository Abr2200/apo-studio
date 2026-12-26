/* APO Studio's noise slider: puts a chosen part of the original mic back over the noise-free one, inside Equalizer APO.
   Input 1 is the noise-free sound, input 2 the original; both outputs get the mix. The noise canceler answers late, and how late depends on the device,
   so this finds the delay itself by comparing the two. Until it is sure, and whenever it changes, only the noise-free sound is heard: never an echo.
   Plain C without a runtime, like mic.c. Build: native\build.ps1 */
#include <windows.h>
int _fltused = 1;
void *__cdecl memset(void *, int, size_t);
#pragma function(memset)
void *__cdecl memset(void *p, int v, size_t n) { volatile char *c = (volatile char *)p; while (n--) *c++ = (char)v; return p; }
#define PAST 32768          /* sound kept, a power of two */
#define LONG_ 4096          /* samples compared: longer than any wave of a voice, so only the real delay fits */
#define MOST 6000           /* longest delay looked for */
typedef struct Fx Fx;
typedef INT_PTR (__cdecl *Host)(Fx *, int, int, INT_PTR, void *, float);
struct Fx {
    int magic; INT_PTR (__cdecl *dispatch)(Fx *, int, int, INT_PTR, void *, float); void (__cdecl *process)(Fx *, float **, float **, int); void (__cdecl *setParam)(Fx *, int, float); float (__cdecl *getParam)(Fx *, int);
    int programs, params, inputs, outputs, flags; INT_PTR r1, r2; int delay, q1, q2; float ratio; void *object, *user; int id, version; void (__cdecl *replacing)(Fx *, float **, float **, int); void *replacingDouble; char future[56];
};
typedef struct { Fx fx; float dry[PAST], wet[PAST], a[LONG_], b[LONG_ + MOST + 1]; unsigned w; double rate; volatile float keep; float mix; int have, scan, fine, lag, best, cand, agree, lock; float ea, top; } Blend;

static float sane(float v, float lo, float hi) { return v >= lo && v <= hi ? v : v > hi ? hi : lo; } /* not a number becomes lo */
/* how alike the two are at one delay, 0 to 1 (squared) */
static float alike(const Blend *m, int lag) { const float *a = m->a, *b = m->b + MOST - lag; float c = 0, e = 1e-9f; int i; for (i = 0; i < LONG_; i += 2) { c += a[i] * b[i]; e += b[i] * b[i]; } return c <= 0 ? 0 : c * c / (e * m->ea); }
static void look(Blend *m, int n) {
    int i, tries; if (!m->scan) {
        float e = 1e-9f; if (m->have < LONG_ + MOST + 1) return; for (i = 0; i < LONG_; i++) m->a[i] = m->wet[(m->w - LONG_ + i) & (PAST - 1)]; for (i = 0; i < LONG_; i += 2) e += m->a[i] * m->a[i];
        m->have = LONG_ / 2 + 1 + MOST; if (e < LONG_ / 2 * 1e-7f) return; /* nobody is talking */
        for (i = 0; i < LONG_ + MOST; i++) m->b[i] = m->dry[(m->w - LONG_ - MOST + i) & (PAST - 1)]; m->ea = e; m->scan = 1; m->fine = 0; m->lag = 0; m->top = 0; m->best = 0;
    }
    for (tries = n / 10 + 1; tries > 0; tries--) { /* a little in every call, so no call takes long */
        float v = alike(m, m->lag); if (v > m->top) { m->top = v; m->best = m->lag; } m->lag += m->fine ? 1 : 3;
        if (!m->fine && m->lag > MOST) { m->fine = m->best + 3 < MOST ? m->best + 3 : MOST; m->lag = m->best > 3 ? m->best - 3 : 0; }
        else if (m->fine && m->lag > m->fine) {
            int d = m->best - m->cand; m->scan = 0; m->have = MOST + 1; if (m->top < 0.5f) return; if (d < 0) d = -d; if (d < 3) m->agree++; else m->agree = 1; m->cand = m->best; return;
        }
    }
}
static void __cdecl replacing(Fx *fx, float **in, float **out, int n) {
    Blend *m = (Blend *)fx->object; float step = (float)(1 / (0.02 * m->rate)), keep = sane(m->keep, 0, 1); int i;
    for (i = 0; i < n; i++) {
        float a = sane(in[0][i], -16, 16), b = sane(in[1][i], -16, 16), to; int d = m->lock - m->cand; m->wet[m->w & (PAST - 1)] = a; m->dry[m->w & (PAST - 1)] = b;
        if (m->agree >= 3 && (m->lock < 0 || d > 2 || d < -2)) { if (m->mix <= 0) m->lock = m->cand; to = 0; } else to = m->lock < 0 ? 0 : keep;
        m->mix = m->mix < to ? (m->mix + step > to ? to : m->mix + step) : (m->mix - step < to ? to : m->mix - step);
        if (m->lock >= 0) a += m->mix * (m->dry[(m->w - m->lock) & (PAST - 1)] - a); m->w++; out[0][i] = out[1][i] = a;
    }
    if (m->have < LONG_ + MOST + 1) m->have += n; if (keep > 0) look(m, n);
}
static void __cdecl adding(Fx *fx, float **in, float **out, int n) { replacing(fx, in, out, n); }
static void __cdecl setParam(Fx *fx, int i, float v) { if (i == 0) ((Blend *)fx->object)->keep = v; }
static float __cdecl getParam(Fx *fx, int i) { return i == 0 ? ((Blend *)fx->object)->keep : 0; }
static INT_PTR text(void *p, const char *t) { char *d = (char *)p; if (d) while ((*d++ = *t++) != 0) { } return 1; }
static INT_PTR __cdecl dispatch(Fx *fx, int op, int index, INT_PTR value, void *ptr, float opt) {
    Blend *m = (Blend *)fx->object; (void)index; (void)value;
    switch (op) {
        case 1: HeapFree(GetProcessHeap(), 0, m); return 1;                       /* close */
        case 8: return text(ptr, "Keep");                                         /* name of the only setting */
        case 10: if (opt >= 8000 && opt <= 768000) m->rate = opt; return 1;       /* sample rate */
        case 45: case 48: return text(ptr, "APO Studio blend"); case 47: return text(ptr, "APO Studio"); case 58: return 2400;
    }
    return 0;
}
__declspec(dllexport) Fx *__cdecl VSTPluginMain(Host host) {
    Blend *m; if (!host) return 0; m = (Blend *)HeapAlloc(GetProcessHeap(), HEAP_ZERO_MEMORY, sizeof(Blend)); if (!m) return 0;
    m->rate = 48000; m->lock = m->cand = -1; m->fx.magic = 0x56737450; m->fx.dispatch = dispatch; m->fx.process = adding; m->fx.setParam = setParam; m->fx.getParam = getParam; m->fx.replacing = replacing; m->fx.params = 1; m->fx.inputs = m->fx.outputs = 2; m->fx.flags = 1 << 4; m->fx.ratio = 1; m->fx.object = m; m->fx.id = 0x4150426C; m->fx.version = 1; return &m->fx;
}
BOOL WINAPI DllMain(HINSTANCE h, DWORD why, LPVOID r) { (void)r; if (why == DLL_PROCESS_ATTACH) DisableThreadLibraryCalls(h); return TRUE; }
