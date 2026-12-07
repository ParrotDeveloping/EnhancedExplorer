// IntroAtla.asi - GTA V Enhanced: skip the Rockstar logo video and the legal screen.
//
// How (v2): the game's startup loading-screen code has an internal "skip intro" bool in
// .data. When it is set, the game:
//   - does not play the rockstar_logos movie (it frees it right after loading), and
//   - marks the legal screen as done at once (sets its "advance" flag).
// Nothing in the release game sets this bool, so we set it ourselves. This is a data
// write only: no game code bytes are changed and nothing on disk is changed.
//
// The exe's code is encrypted on disk and decrypted at startup, so a background thread
// waits until the code is readable, finds the bool's address by byte pattern (two
// independent code sites must agree), then keeps the bool at 1 for the first 60 s.
//
// v1 blanked the "platform:/movies/rockstar_logos" string; that broke the movie object
// and the game failed at startup. Do not go back to that.
//
// Build (MinGW):
//   g++ -std=c++20 -O2 -shared -s -o build\mods\IntroAtla.asi mods\IntroAtla\main.cpp -static -static-libgcc -static-libstdc++

#include <windows.h>
#include <cstdio>
#include <cstring>
#include <cstdint>
#include <cstdarg>

static char g_dir[MAX_PATH];

static void Log(const char* fmt, ...)
{
    char path[MAX_PATH];
    snprintf(path, sizeof(path), "%sIntroAtla.log", g_dir);
    FILE* f = fopen(path, "a");
    if (!f) return;
    SYSTEMTIME t; GetLocalTime(&t);
    fprintf(f, "[%02d:%02d:%02d.%03d] ", t.wHour, t.wMinute, t.wSecond, t.wMilliseconds);
    va_list ap; va_start(ap, fmt); vfprintf(f, fmt, ap); va_end(ap);
    fputc('\n', f);
    fclose(f);
}

static int IniInt(const char* key, int def)
{
    char ini[MAX_PATH];
    snprintf(ini, sizeof(ini), "%sIntroAtla.ini", g_dir);
    return (int)GetPrivateProfileIntA("IntroAtla", key, def, ini);
}

struct Range { uint8_t* begin; size_t size; };

static uint8_t* g_base;
static Range g_text[4]; static int g_textCount;
static Range g_data;

static void ReadSections()
{
    g_base = (uint8_t*)GetModuleHandleA(nullptr);
    auto* nt = (IMAGE_NT_HEADERS*)(g_base + ((IMAGE_DOS_HEADER*)g_base)->e_lfanew);
    auto* sec = IMAGE_FIRST_SECTION(nt);
    for (WORD i = 0; i < nt->FileHeader.NumberOfSections; ++i, ++sec) {
        char name[9] = {}; memcpy(name, sec->Name, 8);
        Range r{ g_base + sec->VirtualAddress, sec->Misc.VirtualSize };
        if (!strcmp(name, ".text") && g_textCount < 4) g_text[g_textCount++] = r;
        else if (!strcmp(name, ".data")) g_data = r;
    }
}

static bool Readable(const void* p, size_t len)
{
    const uint8_t* a = (const uint8_t*)p;
    const uint8_t* end = a + len;
    while (a < end) {
        MEMORY_BASIC_INFORMATION mbi;
        if (!VirtualQuery(a, &mbi, sizeof(mbi)) || mbi.State != MEM_COMMIT) return false;
        DWORD pr = mbi.Protect;
        if (pr & (PAGE_GUARD | PAGE_NOACCESS)) return false;
        if (!(pr & (PAGE_READONLY | PAGE_READWRITE | PAGE_WRITECOPY | PAGE_EXECUTE_READ |
                    PAGE_EXECUTE_READWRITE | PAGE_EXECUTE_WRITECOPY))) return false;
        a = (const uint8_t*)mbi.BaseAddress + mbi.RegionSize;
    }
    return true;
}

// Pattern: bytes, with -1 as wildcard. `dispAt` = offset of a rip-relative disp32,
// `insnEnd` = offset of the end of that instruction. Returns the target or nullptr.
// Requires exactly one match across all .text sections.
static uint8_t* FindRipTarget(const int* pat, size_t n, size_t dispAt, size_t insnEnd, int* matches)
{
    uint8_t* found = nullptr; *matches = 0;
    for (int s = 0; s < g_textCount; ++s) {
        uint8_t* b = g_text[s].begin; size_t size = g_text[s].size;
        if (size < n || !Readable(b, size)) continue;
        for (size_t i = 0; i + n <= size; ++i) {
            if (b[i] != (uint8_t)pat[0]) continue;
            size_t k = 1;
            for (; k < n; ++k) if (pat[k] >= 0 && b[i + k] != (uint8_t)pat[k]) break;
            if (k != n) continue;
            int32_t disp; memcpy(&disp, b + i + dispAt, 4);
            found = b + i + insnEnd + disp;
            ++*matches;
        }
    }
    return *matches == 1 ? found : nullptr;
}

// Logo-movie start: test rax,rax; jz ..; cmp byte [rip+X],0; jnz ..; lea rdx,[rsp+30h]; mov rcx,rax; call
static const int kPatA[] = { 0x48,0x85,0xC0, 0x0F,0x84,-1,-1,-1,-1, 0x80,0x3D,-1,-1,-1,-1,0x00,
                             0x0F,0x85,-1,-1,-1,-1, 0x48,0x8D,0x54,0x24,0x30, 0x48,0x89,0xC1, 0xE8 };
// Legal-screen update: sub rsp,28h; cmp byte [rip+X],0; jz short; mov dword [rip+Y],1
static const int kPatB[] = { 0x48,0x83,0xEC,0x28, 0x80,0x3D,-1,-1,-1,-1,0x00, 0x74,-1,
                             0xC7,0x05,-1,-1,-1,-1, 0x01,0x00,0x00,0x00 };

static DWORD WINAPI Worker(LPVOID)
{
    const DWORD start = GetTickCount();
    const DWORD findTimeout = (DWORD)IniInt("FindTimeoutMs", 120000);
    const DWORD holdMs = (DWORD)IniInt("HoldMs", 60000);

    volatile uint8_t* flag = nullptr;
    int scans = 0, ma = 0, mb = 0;
    while (GetTickCount() - start < findTimeout) {
        ++scans;
        uint8_t* a = FindRipTarget(kPatA, sizeof(kPatA) / sizeof(int), 11, 16, &ma);
        uint8_t* b = FindRipTarget(kPatB, sizeof(kPatB) / sizeof(int), 6, 11, &mb);
        uint8_t* t = nullptr;
        if (a && b) t = (a == b) ? a : nullptr;
        if (t && t >= g_data.begin && t < g_data.begin + g_data.size) { flag = t; break; }
        if (a && b && a != b) { Log("Patterns disagree (%p vs %p) - not touching anything.", a, b); return 0; }
        Sleep(2);
    }
    if (!flag) {
        Log("Skip flag not found after %lu ms (%d scans, matches A=%d B=%d). Game version changed? Nothing changed.",
            GetTickCount() - start, scans, ma, mb);
        return 0;
    }
    const uint8_t before = *flag;
    *flag = 1;
    Log("Skip flag at exe+0x%zX found after %lu ms (%d scans), was %u, set to 1.",
        (size_t)((uint8_t*)flag - g_base), GetTickCount() - start, scans, before);

    // Keep it set for a while, in case startup code resets it.
    int resets = 0;
    const DWORD holdStart = GetTickCount();
    while (GetTickCount() - holdStart < holdMs) {
        if (*flag != 1) { *flag = 1; ++resets; }
        Sleep(5);
    }
    Log("Done (flag re-set %d times).", resets);
    return 0;
}

BOOL APIENTRY DllMain(HMODULE mod, DWORD reason, LPVOID)
{
    if (reason != DLL_PROCESS_ATTACH) return TRUE;
    DisableThreadLibraryCalls(mod);

    GetModuleFileNameA(mod, g_dir, MAX_PATH);
    if (char* s = strrchr(g_dir, '\\')) s[1] = 0; else g_dir[0] = 0;

    char exe[MAX_PATH];
    GetModuleFileNameA(nullptr, exe, MAX_PATH);
    const char* name = strrchr(exe, '\\'); name = name ? name + 1 : exe;
    if (_stricmp(name, "GTA5_Enhanced.exe") != 0) return TRUE; // only the Enhanced game, not BE

    Log("IntroAtla v2 loaded in %s", name);
    if (!IniInt("SkipIntro", 1)) { Log("SkipIntro=0, nothing changed."); return TRUE; }

    ReadSections();
    if (!g_textCount || !g_data.begin) { Log("Unexpected exe layout, nothing changed."); return TRUE; }
    if (HANDLE h = CreateThread(nullptr, 0, Worker, nullptr, 0, nullptr)) CloseHandle(h);
    return TRUE;
}
