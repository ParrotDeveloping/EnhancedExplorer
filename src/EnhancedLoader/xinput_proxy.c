// Enhanced Loader: a minimal ASI loader for GTA V Enhanced.
//
// The game imports XINPUT1_4.dll, and Windows looks in the game folder first, so a
// xinput1_4.dll placed next to GTA5_Enhanced.exe is loaded at startup. This proxy
// forwards every XInput export to the real System32 DLL and loads each *.asi file
// from the game folder. It writes what it did to EnhancedLoader.log.
//
// Build (MinGW-w64): see build.ps1 in this folder.

#include <windows.h>
#include <stdio.h>
#include <stdint.h>

typedef uintptr_t (WINAPI *Generic6)(uintptr_t, uintptr_t, uintptr_t, uintptr_t, uintptr_t, uintptr_t);

static HMODULE g_real;
static Generic6 g_fn[16];

// Export slot -> (name or ordinal) in the real DLL.
static const char *const g_names[16] = {
    "XInputGetState",            // 0  ord 2
    "XInputSetState",            // 1  ord 3
    "XInputGetCapabilities",     // 2  ord 4
    "XInputEnable",              // 3  ord 5
    "XInputGetBatteryInformation", // 4 ord 7
    "XInputGetKeystroke",        // 5  ord 8
    "XInputGetAudioDeviceIds",   // 6  ord 10
    (const char *)100,           // 7  XInputGetStateEx
    (const char *)101,           // 8  XInputWaitForGuideButton
    (const char *)102,           // 9  XInputCancelGuideButtonWait
    (const char *)103,           // 10 XInputPowerOffController
    (const char *)104,           // 11 XInputGetBaseBusInformation
    (const char *)108,           // 12 XInputGetCapabilitiesEx
    (const char *)109,           // 13 (unnamed, newer Windows)
    NULL, NULL
};

static FILE *g_log;

static void logf_(const char *fmt, ...)
{
    if (!g_log) return;
    SYSTEMTIME st; GetLocalTime(&st);
    fprintf(g_log, "[%02d:%02d:%02d.%03d] ", st.wHour, st.wMinute, st.wSecond, st.wMilliseconds);
    va_list a; va_start(a, fmt); vfprintf(g_log, fmt, a); va_end(a);
    fputc('\n', g_log); fflush(g_log);
}

static void load_real(void)
{
    wchar_t path[MAX_PATH];
    UINT n = GetSystemDirectoryW(path, MAX_PATH);
    lstrcpyW(path + n, L"\\xinput1_4.dll");
    g_real = LoadLibraryW(path);
    if (!g_real) { logf_("ERROR: real xinput1_4.dll could not be loaded (%lu)", GetLastError()); return; }
    for (int i = 0; i < 16; i++)
        if (g_names[i]) g_fn[i] = (Generic6)GetProcAddress(g_real, g_names[i]);
}

static void load_asis(const wchar_t *dir)
{
    wchar_t pattern[MAX_PATH];
    wsprintfW(pattern, L"%s\\*.asi", dir);
    WIN32_FIND_DATAW fd;
    HANDLE h = FindFirstFileW(pattern, &fd);
    if (h == INVALID_HANDLE_VALUE) { logf_("no .asi files found"); return; }
    do {
        if (fd.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) continue;
        wchar_t full[MAX_PATH];
        wsprintfW(full, L"%s\\%s", dir, fd.cFileName);
        HMODULE m = LoadLibraryW(full);
        if (m) logf_("loaded %ls", fd.cFileName);
        else   logf_("ERROR: %ls could not be loaded (%lu)", fd.cFileName, GetLastError());
    } while (FindNextFileW(h, &fd));
    FindClose(h);
}

// ---------------------------------------------------------------------------------------------
// Plugins are NOT loaded from DllMain: at that point the game's (packed) code is not unpacked
// yet and plugins that scan it crash. Like Ultimate ASI Loader, the exe's entry point is patched
// with a jump to EntryHook; EntryHook puts the original bytes back, loads the plugins, then runs
// the real entry point. By then the loader lock is released and the process is fully mapped.

static wchar_t g_dir[MAX_PATH];
static BYTE *g_entry;
static BYTE g_saved[12];

typedef DWORD (WINAPI *EntryFn)(void *);

static DWORD WINAPI EntryHook(void *peb)
{
    DWORD old;
    VirtualProtect(g_entry, sizeof g_saved, PAGE_EXECUTE_READWRITE, &old);
    memcpy(g_entry, g_saved, sizeof g_saved);
    VirtualProtect(g_entry, sizeof g_saved, old, &old);
    FlushInstructionCache(GetCurrentProcess(), g_entry, sizeof g_saved);

    logf_("entry point reached, loading plugins");
    load_asis(g_dir);
    logf_("plugins loaded, starting the game");
    return ((EntryFn)g_entry)(peb);
}

static BOOL hook_entry_point(void)
{
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    IMAGE_DOS_HEADER *dos = (IMAGE_DOS_HEADER *)base;
    IMAGE_NT_HEADERS *nt = (IMAGE_NT_HEADERS *)(base + dos->e_lfanew);
    g_entry = base + nt->OptionalHeader.AddressOfEntryPoint;

    BYTE patch[12] = { 0x48, 0xB8 };            // mov rax, imm64
    *(UINT64 *)(patch + 2) = (UINT64)(uintptr_t)&EntryHook;
    patch[10] = 0xFF; patch[11] = 0xE0;         // jmp rax

    DWORD old;
    if (!VirtualProtect(g_entry, sizeof patch, PAGE_EXECUTE_READWRITE, &old)) return FALSE;
    memcpy(g_saved, g_entry, sizeof g_saved);
    memcpy(g_entry, patch, sizeof patch);
    VirtualProtect(g_entry, sizeof patch, old, &old);
    FlushInstructionCache(GetCurrentProcess(), g_entry, sizeof patch);
    return TRUE;
}

BOOL WINAPI DllMain(HINSTANCE inst, DWORD reason, LPVOID reserved)
{
    (void)reserved;
    if (reason != DLL_PROCESS_ATTACH) return TRUE;
    DisableThreadLibraryCalls(inst);

    GetModuleFileNameW(NULL, g_dir, MAX_PATH);
    wchar_t *slash = wcsrchr(g_dir, L'\\');
    const wchar_t *exeName = slash ? slash + 1 : g_dir;
    wchar_t name[MAX_PATH];
    lstrcpyW(name, exeName);
    if (slash) *slash = 0;

    wchar_t logPath[MAX_PATH];
    wsprintfW(logPath, L"%s\\EnhancedLoader.log", g_dir);
    g_log = _wfopen(logPath, L"w");
    logf_("Enhanced Loader started in %ls", name);

    load_real();

    // Only load plugins into the game itself, not into launchers or helpers that
    // happen to share the folder.
    if (lstrcmpiW(name, L"GTA5_Enhanced.exe") != 0)
        logf_("not the game executable, plugins skipped");
    else if (hook_entry_point())
        logf_("waiting for the game's entry point");
    else
        logf_("ERROR: entry point could not be patched (%lu), plugins not loaded", GetLastError());
    return TRUE;
}

#define FWD(i, name) \
    uintptr_t WINAPI name(uintptr_t a, uintptr_t b, uintptr_t c, uintptr_t d, uintptr_t e, uintptr_t f) \
    { return g_fn[i] ? g_fn[i](a, b, c, d, e, f) : ERROR_DEVICE_NOT_CONNECTED; }

FWD(0, P_XInputGetState)
FWD(1, P_XInputSetState)
FWD(2, P_XInputGetCapabilities)
FWD(3, P_XInputEnable)
FWD(4, P_XInputGetBatteryInformation)
FWD(5, P_XInputGetKeystroke)
FWD(6, P_XInputGetAudioDeviceIds)
FWD(7, P_Ord100)
FWD(8, P_Ord101)
FWD(9, P_Ord102)
FWD(10, P_Ord103)
FWD(11, P_Ord104)
FWD(12, P_Ord108)
FWD(13, P_Ord109)
