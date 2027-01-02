/* APO Studio's "too loud" light: looks at the mic before any effect, inside Equalizer APO, and passes the sound on unchanged.
   It writes only how loud the mic is and how often it was cut off into a file mapped by both sides, never any sound.
   Plain C without a runtime, like mic.c. Build: native\build.ps1 */
#include <windows.h>
int _fltused = 1;
typedef struct { DWORD magic, version; volatile ULONGLONG tick; volatile float peak; volatile LONG top, flat; char pad[36]; } Shared; /* top: cut off at the highest value; flat: cut off lower, inside the mic itself */
typedef struct Fx Fx;
typedef INT_PTR (__cdecl *Host)(Fx *, int, int, INT_PTR, void *, float);
struct Fx {
    int magic; INT_PTR (__cdecl *dispatch)(Fx *, int, int, INT_PTR, void *, float); void (__cdecl *process)(Fx *, float **, float **, int); void (__cdecl *setParam)(Fx *, int, float); float (__cdecl *getParam)(Fx *, int);
    int programs, params, inputs, outputs, flags; INT_PTR r1, r2; int delay, q1, q2; float ratio; void *object, *user; int id, version; void (__cdecl *replacing)(Fx *, float **, float **, int); void *replacingDouble; char future[56];
};
typedef struct { float first; int same, high; } Side;
typedef struct { Fx fx; HANDLE file, map; Shared *s; double rate; float level; Side side[2]; } Level;
static HMODULE self;

/* Only Windows' own sound program may report. Measuring tools and the app's own preview run the same effects on other sounds. */
static int real(void) {
    WCHAR p[MAX_PATH], v[4]; const WCHAR *w = L"audiodg.exe"; DWORD n = GetModuleFileNameW(0, p, MAX_PATH), i; if (GetEnvironmentVariableW(L"APO_STUDIO_LEVEL", v, 4)) return 1; /* tests */
    if (n < 12 || n >= MAX_PATH || p[n - 12] != L'\\') return 0; for (i = 0; i < 11; i++) { WCHAR c = p[n - 11 + i]; if (c >= L'A' && c <= L'Z') c += 32; if (c != w[i]) return 0; } return 1;
}
static void attach(Level *m) {
    WCHAR p[MAX_PATH]; DWORD n; LARGE_INTEGER len; if (m->s || !real()) return; n = GetModuleFileNameW(self, p, MAX_PATH - 12); if (!n || n >= MAX_PATH - 12) return; while (n && p[n - 1] != L'\\') n--;
    { const WCHAR *f = L"level.ring"; int i = 0; do p[n + i] = f[i]; while (f[i++]); }
    m->file = CreateFileW(p, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, 0, OPEN_EXISTING, 0, 0); if (m->file == INVALID_HANDLE_VALUE) { m->file = 0; return; }
    if (GetFileSizeEx(m->file, &len) && len.QuadPart >= sizeof(Shared) && (m->map = CreateFileMappingW(m->file, 0, PAGE_READWRITE, 0, sizeof(Shared), 0)) != 0) m->s = (Shared *)MapViewOfFile(m->map, FILE_MAP_WRITE, 0, 0, sizeof(Shared));
    if (m->s && (m->s->magic != 0x4C535041 || m->s->version != 1)) { UnmapViewOfFile(m->s); m->s = 0; }
}
static void detach(Level *m) { if (m->s) UnmapViewOfFile(m->s); if (m->map) CloseHandle(m->map); if (m->file) CloseHandle(m->file); m->s = 0; m->map = m->file = 0; }

static void __cdecl replacing(Fx *fx, float **in, float **out, int n) {
    Level *m = (Level *)fx->object; Shared *s = m->s; int i, c, top = 0, flat = 0; float fall = 1 - (float)(10 / m->rate);
    for (i = 0; i < n; i++) {
        m->level *= fall; for (c = 0; c < 2; c++) {
            float v = in[c][i], a = v < 0 ? -v : v, d; Side *q = &m->side[c]; out[c][i] = v; if (!s) continue; if (!(a < 16)) a = 0; if (a > m->level) m->level = a;
            if (a > 0.985f) { if (++q->high == 3) top++; } else q->high = 0;
            /* a voice never stands still for 8 samples: a flat top means it was cut off earlier */
            d = v - q->first; if (a > 0.25f && a <= 0.985f && d < 0.000046f && d > -0.000046f) { if (++q->same == 7) flat++; } else { q->first = v; q->same = 0; }
        }
    }
    if (m->level < 1e-9f) m->level = 0; if (!s) return; s->peak = m->level; if (top) InterlockedExchangeAdd(&s->top, top); if (flat) InterlockedExchangeAdd(&s->flat, flat); s->tick = GetTickCount64();
}
static void __cdecl adding(Fx *fx, float **in, float **out, int n) { replacing(fx, in, out, n); }
static void __cdecl setParam(Fx *fx, int i, float v) { (void)fx; (void)i; (void)v; }
static float __cdecl getParam(Fx *fx, int i) { (void)fx; (void)i; return 0; }
static INT_PTR text(void *p, const char *t) { char *d = (char *)p; if (d) while ((*d++ = *t++) != 0) { } return 1; }
static INT_PTR __cdecl dispatch(Fx *fx, int op, int index, INT_PTR value, void *ptr, float opt) {
    Level *m = (Level *)fx->object; (void)index;
    switch (op) {
        case 1: detach(m); HeapFree(GetProcessHeap(), 0, m); return 1;            /* close */
        case 10: if (opt >= 8000 && opt <= 768000) m->rate = opt; return 1;       /* sample rate */
        case 12: if (value) attach(m); return 1;                                  /* on */
        case 45: case 48: return text(ptr, "APO Studio level"); case 47: return text(ptr, "APO Studio"); case 58: return 2400;
    }
    return 0;
}
__declspec(dllexport) Fx *__cdecl VSTPluginMain(Host host) {
    Level *m; if (!host) return 0; m = (Level *)HeapAlloc(GetProcessHeap(), HEAP_ZERO_MEMORY, sizeof(Level)); if (!m) return 0;
    m->rate = 48000; m->fx.magic = 0x56737450; m->fx.dispatch = dispatch; m->fx.process = adding; m->fx.setParam = setParam; m->fx.getParam = getParam; m->fx.replacing = replacing; m->fx.inputs = m->fx.outputs = 2; m->fx.flags = 1 << 4; m->fx.ratio = 1; m->fx.object = m; m->fx.id = 0x41504C76; m->fx.version = 1; attach(m); return &m->fx;
}
BOOL WINAPI DllMain(HINSTANCE h, DWORD why, LPVOID r) { (void)r; if (why == DLL_PROCESS_ATTACH) { self = h; DisableThreadLibraryCalls(h); } return TRUE; }
